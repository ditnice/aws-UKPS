using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Hosting;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.InternalServices.Outbox;
using UKPS.Api.Application.InternalServices.UserOnboarding;
using UKPS.Api.Application.Users.Dtos;
using UKPS.Api.Application.Users.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;
using OnboardingUserResult = UKPS.Api.Application.Common.Result<
    int,
    UKPS.Api.Application.Users.Errors.OnboardUserError
>;
using ResendOnboardingEmailResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.Users.Errors.ResendOnboardingEmailError>;

namespace UKPS.Api.Application.Users;

internal sealed partial class UserAdministrationService(
    AppDbContext dbContext,
    IOrganisationAuthoriser organisationAuthoriser,
    ICurrentUserInfoService currentUserInfoService,
    IEmailService emailService,
    IOutbox outbox,
    ISetupLinkCreator setupLinkCreator,
    UserOnboardingService userOnboardingService,
    ILogger<UserAdministrationService> logger
) : IUserAdministrationService
{
    public async Task<OnboardingUserResult> OnboardUser(
        OnboardUserCommandDto command,
        CancellationToken cancellationToken
    )
    {
        currentUserInfoService.ThrowIfOrganisationNotSelected(command.OrganisationId);

        var authorised = organisationAuthoriser.CanPerformOperationOnOrganisation(
            Operation.SignUpUser,
            command.OrganisationId
        );
        if (!authorised)
        {
            return OnboardingUserResult.Err(new OnboardUserError.NotAllowed());
        }
        // Onboarding joins this transaction, so the user and their email are saved together.
        // Disposing it without committing rolls back any changes.
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            cancellationToken
        );
        Result<UserOnboardingOutcome, OnboardUserError> onboardingResult =
            await userOnboardingService.OnboardUserToOrganisation(
                command,
                OnboardingFlow.Invite,
                cancellationToken
            );
        return await onboardingResult.Match(
            onOk: async outcome =>
            {
                // Not cancellable: a new user now exists in Cognito, so must be saved here too.
                if (outcome.IsNewUser)
                {
                    await AddUserSignUpRequestedEmail(
                        outcome.User,
                        command.OrganisationId,
                        CancellationToken.None
                    );
                }
                else
                {
                    await AddUserAddedToOrganisationEmail(
                        outcome.User,
                        command.OrganisationId,
                        CancellationToken.None
                    );
                }
                await dbContext.SaveChangesAsync(CancellationToken.None);
                await transaction.CommitAsync(CancellationToken.None);
                outbox.TriggerDrain();
                return OnboardingUserResult.Ok(outcome.User.Id);
            },
            onErr: err => Task.FromResult(OnboardingUserResult.Err(err))
        );
    }

    public async Task<ResendOnboardingEmailResult> ResendOnboardingEmail(
        ResendOnboardingEmailCommandDto command,
        CancellationToken cancellationToken
    )
    {
        currentUserInfoService.ThrowIfOrganisationNotSelected(command.OrganisationId);

        bool authorised = organisationAuthoriser.CanPerformOperationOnOrganisation(
            Operation.SignUpUser,
            command.OrganisationId
        );
        if (!authorised)
        {
            return ResendOnboardingEmailResult.Err(new ResendOnboardingEmailError.NotAllowed());
        }

        UserOrgMembership? membership = await dbContext
            .UserOrgMemberships.Include(m => m.User)
                .ThenInclude(u => u!.OnboardingRecord)
            .SingleOrDefaultAsync(
                m => m.UserId == command.UserId && m.OrganisationId == command.OrganisationId,
                cancellationToken
            );
        if (membership?.User is not { } user)
        {
            return ResendOnboardingEmailResult.Err(new ResendOnboardingEmailError.UserNotFound());
        }

        if (
            membership.Status != UserOrgMembershipStatus.AwaitingSetup
            || user.OnboardingRecord is not { } existingRecord
            || existingRecord.ConsumptionState
                == UserOnboardingRecord.SetupTokenConsumptionState.Consumed
        )
        {
            return ResendOnboardingEmailResult.Err(
                new ResendOnboardingEmailError.SetupNotPending()
            );
        }

        // An admin resend restores the user's full self-service resend allowance.
        var newRecord = await userOnboardingService.ReplaceUnusedOnboardingRecord(
            existingRecord,
            resendCount: 0,
            cancellationToken
        );
        if (newRecord is null)
        {
            return ResendOnboardingEmailResult.Err(
                await GetLostRaceError(existingRecord, cancellationToken)
            );
        }

        // The old link is already dead, so the caller disconnecting must not stop the new one being sent.
        bool sent = await TrySendSetupLinkEmail(
            user,
            newRecord,
            command.OrganisationId,
            CancellationToken.None
        );
        return sent
            ? ResendOnboardingEmailResult.Ok()
            : ResendOnboardingEmailResult.Err(new ResendOnboardingEmailError.EmailNotSent());
    }

    private async Task<ResendOnboardingEmailError> GetLostRaceError(
        UserOnboardingRecord record,
        CancellationToken cancellationToken
    )
    {
        bool replacedByAnotherResend = await dbContext.UserOnboardingRecords.AnyAsync(
            x =>
                x.ResultingUserId == record.ResultingUserId
                && x.SetupToken != record.SetupToken
                && x.ConsumptionState == UserOnboardingRecord.SetupTokenConsumptionState.Unused,
            cancellationToken
        );
        // The other resend's email may still fail to send, so don't report success on its behalf.
        return replacedByAnotherResend
            ? new ResendOnboardingEmailError.EmailNotSent()
            : new ResendOnboardingEmailError.SetupNotPending();
    }

#pragma warning disable CA1031
    private async Task<bool> TrySendSetupLinkEmail(
        User user,
        UserOnboardingRecord record,
        int organisationId,
        CancellationToken cancellationToken
    )
    {
        Uri link = setupLinkCreator.GetSetupLink(record.SetupToken);
        string sanitisedGuid = Sanitise(record.SetupToken);
        var email = new SendEmailCommand()
        {
            PersonIdentifier = user.CognitoUsername,
            RecipientAddress = user.WorkEmail,
            Email = UserOnboardingService.CreateSetupLinkEmail(record.OnboardingFlow, link),
            RelatedEntity = new(EmailRelatedEntityType.Organisation, organisationId),
        };
        try
        {
            await emailService.SendEmail(email, cancellationToken);
        }
        catch (Exception ex)
        {
            LogOnboardingEmailResendFailed(ex, sanitisedGuid);
            return false;
        }

        LogOnboardingEmailResent(sanitisedGuid);
        return true;
    }
#pragma warning restore CA1031

    private async Task AddUserAddedToOrganisationEmail(
        User user,
        int organisationId,
        CancellationToken cancellationToken
    )
    {
        string organisationName = await dbContext
            .Organisations.Where(o => o.Id == organisationId)
            .Select(o => o.OrganisationName)
            .SingleAsync(cancellationToken);

        await outbox.AddEmails(
            OutboxEntityKey.ForUser(user.Id),
            [
                new SendEmailCommand()
                {
                    PersonIdentifier = user.CognitoUsername,
                    RecipientAddress = user.WorkEmail,
                    Email = new UserAddedToOrganisationEmail()
                    {
                        OrganisationName = organisationName,
                    },
                    RelatedEntity = new(EmailRelatedEntityType.Organisation, organisationId),
                },
            ],
            cancellationToken
        );
    }

    private async Task AddUserSignUpRequestedEmail(
        User user,
        int organisationId,
        CancellationToken cancellationToken
    )
    {
        Uri link = setupLinkCreator.GetSetupLink(user.OnboardingRecord!.SetupToken);
        if (user.OnboardingRecord is null)
        {
            throw new InvalidOperationException("Onboarding record was not set as expected.");
        }
        await outbox.AddEmails(
            OutboxEntityKey.ForUser(user.Id),
            [
                new SendEmailCommand()
                {
                    PersonIdentifier = user.CognitoUsername,
                    RecipientAddress = user.WorkEmail,
                    Email = new UserSignUpRequestEmail() { Link = link },
                    RelatedEntity = new(EmailRelatedEntityType.Organisation, organisationId),
                },
            ],
            cancellationToken
        );
        string sanitisedGuid = Sanitise(user.OnboardingRecord.SetupToken);
        LogSendingUserSignUpRequestEmail(sanitisedGuid);
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "User onboarding email added to the outbox [Token = {token}...]."
    )]
    private partial void LogSendingUserSignUpRequestEmail(string token);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "User onboarding email resent [Token = {token}...]."
    )]
    private partial void LogOnboardingEmailResent(string token);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "User onboarding email could not be resent [Token = {token}...]."
    )]
    private partial void LogOnboardingEmailResendFailed(Exception ex, string token);

    private static string Sanitise(Guid guid) => guid.ToString().Substring(0, 8);
}
