using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Hosting;
using UKPS.Api.Application.InternalServices.Identity;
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

namespace UKPS.Api.Application.Users;

internal sealed partial class UserAdministrationService(
    AppDbContext dbContext,
    IOrganisationAuthoriser organisationAuthoriser,
    ICurrentUserInfoService currentUserInfoService,
    IEmailService emailService,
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
        Result<UserOnboardingOutcome, OnboardUserError> onboardingResult =
            await userOnboardingService.OnboardUserToOrganisation(
                command,
                OnboardingFlow.Invite,
                cancellationToken
            );
        return await onboardingResult.Match(
            onOk: async outcome =>
            {
                if (outcome.IsNewUser)
                {
                    await SendUserSignUpRequestedEmail(
                        outcome.User,
                        command.OrganisationId,
                        cancellationToken
                    );
                }
                else
                {
                    await SendUserAddedToOrganisationEmail(
                        outcome.User,
                        command.OrganisationId,
                        cancellationToken
                    );
                }
                return OnboardingUserResult.Ok(outcome.User.Id);
            },
            onErr: err => Task.FromResult(OnboardingUserResult.Err(err))
        );
    }

    private async Task SendUserAddedToOrganisationEmail(
        User user,
        int organisationId,
        CancellationToken cancellationToken
    )
    {
        string organisationName = await dbContext
            .Organisations.Where(o => o.Id == organisationId)
            .Select(o => o.OrganisationName)
            .SingleAsync(cancellationToken);

        await emailService.SendEmail(
            new SendEmailCommand()
            {
                PersonIdentifier = user.CognitoUsername,
                RecipientAddress = user.WorkEmail,
                Email = new UserAddedToOrganisationEmail() { OrganisationName = organisationName },
                RelatedEntity = new(EmailRelatedEntityType.Organisation, organisationId),
            },
            cancellationToken
        );
    }

    private async Task SendUserSignUpRequestedEmail(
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
        await emailService.SendEmail(
            new SendEmailCommand()
            {
                PersonIdentifier = user.CognitoUsername,
                RecipientAddress = user.WorkEmail,
                Email = new UserSignUpRequestEmail() { Link = link },
                RelatedEntity = new(EmailRelatedEntityType.Organisation, organisationId),
            },
            cancellationToken
        );
        string sanitisedGuid = Sanitise(user.OnboardingRecord.SetupToken);
        LogSendingUserSignUpRequestEmail(sanitisedGuid);
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "User onboarding email sent [Token = {token}...]."
    )]
    private partial void LogSendingUserSignUpRequestEmail(string token);

    private static string Sanitise(Guid guid) => guid.ToString().Substring(0, 8);
}
