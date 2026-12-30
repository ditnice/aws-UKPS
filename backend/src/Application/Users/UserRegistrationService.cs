using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Hosting;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.InternalServices.Outbox;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Application.InternalServices.UserOnboarding;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Application.Users.Dtos;
using UKPS.Api.Application.Users.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Users;

internal class UserRegistrationService : IUserRegistrationService
{
    private readonly IOrganisationAuthoriser _organisationAuthoriser;
    private readonly ICurrentUserInfoService _currentUserInfoService;
    private readonly UserOnboardingService _userOnboardingService;
    private readonly CurrentDbUserEntityService _currentDbUserEntityService;
    private readonly IOutbox _outbox;
    private readonly ISetupLinkCreator _setupLinkCreator;
    private readonly AppDbContext _dbContext;
    private readonly IDateTimeProvider _dateTimeProvider;

    public UserRegistrationService(
        AppDbContext dbContext,
        IDateTimeProvider dateTimeProvider,
        IOrganisationAuthoriser organisationAuthoriser,
        ICurrentUserInfoService currentUserInfoService,
        UserOnboardingService userOnboardingService,
        CurrentDbUserEntityService currentDbUserEntityService,
        IOutbox outbox,
        ISetupLinkCreator setupLinkCreator
    )
    {
        _dbContext = dbContext;
        _dateTimeProvider = dateTimeProvider;
        _organisationAuthoriser = organisationAuthoriser;
        _currentUserInfoService = currentUserInfoService;
        _userOnboardingService = userOnboardingService;
        _currentDbUserEntityService = currentDbUserEntityService;
        _outbox = outbox;
        _setupLinkCreator = setupLinkCreator;
    }

    public async Task<Result<RegisterUserConfirmationDto, RegisterUserError>> RegisterUser(
        int organisationId,
        RegisterUserCommandDto registerUserCommandDto,
        CancellationToken cancellationToken
    )
    {
        bool organisationExists = await _dbContext.Organisations.AnyAsync(
            o => o.Id == organisationId && o.Status == UserOrgStatus.Active,
            cancellationToken
        );
        if (organisationExists)
        {
            var userRegister = new UserRegistrationRequest
            {
                OrganisationId = organisationId,
                FullName = registerUserCommandDto.FullName,
                PhoneNumber = registerUserCommandDto.PhoneNumber,
                WorkEmail = registerUserCommandDto.WorkEmail,
                CreatedAt = _dateTimeProvider.GetUtcNow(),
            };
            // The email needs the request's ID, so it takes a second save.
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(
                cancellationToken
            );
            _dbContext.UserRegistrationRequests.Add(userRegister);
            await _dbContext.SaveChangesAsync(cancellationToken);
            var request = await _dbContext
                .UserRegistrationRequests.AsNoTracking()
                .Include(x => x.Organisation)
                .SingleAsync(x => x.Id == userRegister.Id, cancellationToken);

            var dto = MapToConfirmationDto(request);
            await AddEmail(
                userRegister.Id,
                PersonIdentifier.FromRegistrationId(userRegister.Id),
                userRegister.WorkEmail,
                new UserRegisterEmail()
                {
                    OrganisationName = request.Organisation!.OrganisationName,
                },
                cancellationToken
            );
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            _outbox.TriggerDrain();

            return Result<RegisterUserConfirmationDto, RegisterUserError>.Ok(dto);
        }
        return Result<RegisterUserConfirmationDto, RegisterUserError>.Err(
            new RegisterUserError.OrganisationNotFound()
        );
    }

    public async Task<GetUserRegistrationByIdResult> GetUserRegistrationById(
        int organisationId,
        int id,
        CancellationToken cancellationToken
    )
    {
        _currentUserInfoService.ThrowIfOrganisationNotSelected(organisationId);

        // Authorise against the requested organisation before looking the request up, so an
        // unauthorised caller gets the same response whether or not the request exists.
        bool isAuthorised = _organisationAuthoriser.CanPerformOperationOnOrganisation(
            Operation.SignUpUser,
            organisationId
        );
        if (!isAuthorised)
        {
            return GetUserRegistrationByIdResult.Err(new GetUserDetailsError.UserNotAuthorised());
        }
        var request = await _dbContext
            .UserRegistrationRequests.AsNoTracking()
            .Include(x => x.Organisation)
            .Where(x => x.OrganisationId == organisationId && x.Id == id)
            .SingleOrDefaultAsync(cancellationToken);

        if (request is null)
        {
            return GetUserRegistrationByIdResult.Err(new GetUserDetailsError.IdNotFound(id));
        }
        var dto = MapToDetailsDto(request);
        return GetUserRegistrationByIdResult.Ok(dto);
    }

    public async Task<Result<ApproveRequestError>> ApproveRequest(
        int organisationId,
        int registrationRequestId,
        CancellationToken cancellationToken
    )
    {
        _currentUserInfoService.ThrowIfOrganisationNotSelected(organisationId);

        bool isAuthorised = _organisationAuthoriser.CanPerformOperationOnOrganisation(
            Operation.Update,
            organisationId
        );
        if (!isAuthorised)
            return Result<ApproveRequestError>.Err(new ApproveRequestError.NotAllowed());
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(
            cancellationToken
        );
        UserRegistrationRequest? registrationRequest =
            await _dbContext.UserRegistrationRequests.FirstOrDefaultAsync(
                x => x.OrganisationId == organisationId && x.Id == registrationRequestId,
                cancellationToken
            );
        if (registrationRequest is null)
            return Result<ApproveRequestError>.Err(new ApproveRequestError.RequestNotFound());

        Result<ApproveRequestError>? validStateResult = CheckRegistrationUpdateResult(
            registrationRequest
        );

        if (validStateResult is not null)
            return validStateResult.Value;

        var currentUser = await _currentDbUserEntityService.GetCurrentUser(cancellationToken);
        registrationRequest.Approve(currentUser, _dateTimeProvider.GetUtcNow());

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<ApproveRequestError>.Err(new ApproveRequestError.ConcurrencyError());
        }
        var result = await _userOnboardingService.OnboardUserToOrganisation(
            MapToOnboardUserCommandDto(registrationRequest),
            OnboardingFlow.SelfSignUp,
            cancellationToken,
            externalTx: transaction
        );
        return await result.Match(
            outcome =>
                HandleOnboardingSuccess(
                    transaction,
                    registrationRequest,
                    outcome,
                    cancellationToken
                ),
            err => HandleUserOnBoardingError(transaction, err, cancellationToken)
        );
    }

    public async Task<Result<RejectRequestError>> RejectRequest(
        int organisationId,
        int registrationRequestId,
        CancellationToken cancellationToken
    )
    {
        _currentUserInfoService.ThrowIfOrganisationNotSelected(organisationId);

        bool isAuthorised = _organisationAuthoriser.CanPerformOperationOnOrganisation(
            Operation.Update,
            organisationId
        );
        if (!isAuthorised)
        {
            return Result<RejectRequestError>.Err(new RejectRequestError.NotAllowed());
        }
        var registrationRequest = await _dbContext.UserRegistrationRequests.FirstOrDefaultAsync(
            x => x.OrganisationId == organisationId && x.Id == registrationRequestId,
            cancellationToken
        );
        if (registrationRequest is null)
        {
            return Result<RejectRequestError>.Err(new RejectRequestError.RequestNotFound());
        }

        Result<RejectRequestError>? validStateResult = registrationRequest.GetState() switch
        {
            UserRegistrationRequest.State.Approved => Result<RejectRequestError>.Err(
                new RejectRequestError.RegistrationApproved()
            ),
            UserRegistrationRequest.State.Rejected => Result<RejectRequestError>.Ok(),
            _ => null,
        };
        if (validStateResult is not null)
        {
            return validStateResult.Value;
        }

        var currentUser = await _currentDbUserEntityService.GetCurrentUser(cancellationToken);
        registrationRequest.Reject(currentUser, _dateTimeProvider.GetUtcNow());
        await AddEmail(
            registrationRequest.Id,
            PersonIdentifier.FromRegistrationId(registrationRequest.Id),
            registrationRequest.WorkEmail,
            new UserMembershipRequestRejectedNotificationEmail(),
            cancellationToken
        );

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<RejectRequestError>.Err(new RejectRequestError.ConcurrencyError());
        }
        _outbox.TriggerDrain();
        return Result<RejectRequestError>.Ok();
    }

    private static Result<ApproveRequestError>? CheckRegistrationUpdateResult(
        UserRegistrationRequest registrationRequest
    )
    {
        return registrationRequest.GetState() switch
        {
            UserRegistrationRequest.State.Approved => Result<ApproveRequestError>.Ok(),
            UserRegistrationRequest.State.Rejected => Result<ApproveRequestError>.Err(
                new ApproveRequestError.RegistrationRejected()
            ),
            _ => null,
        };
    }

    private async Task<Result<ApproveRequestError>> HandleOnboardingSuccess(
        IDbContextTransaction transaction,
        UserRegistrationRequest registrationRequest,
        UserOnboardingOutcome outcome,
        CancellationToken cancellationToken
    )
    {
        registrationRequest.ResultingUser = outcome.User;
        await AddEmail(
            registrationRequest.Id,
            outcome.User.CognitoUsername,
            outcome.User.WorkEmail,
            await BuildApprovalEmail(registrationRequest, outcome, cancellationToken),
            cancellationToken
        );
        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        _outbox.TriggerDrain();
        return Result<ApproveRequestError>.Ok();
    }

    private async Task<IEmail> BuildApprovalEmail(
        UserRegistrationRequest registrationRequest,
        UserOnboardingOutcome outcome,
        CancellationToken cancellationToken
    )
    {
        if (outcome.IsNewUser)
        {
            // TODO 536: Update AWS cognito approach so that it is more failure tolerant and ensure consistency
            Uri link = _setupLinkCreator.GetSetupLink(outcome.User.OnboardingRecord!.SetupToken);
            return new UserMembershipRequestApprovedNotificationEmail() { Link = link };
        }

        string organisationName = await _dbContext
            .Organisations.Where(o => o.Id == registrationRequest.OrganisationId)
            .Select(o => o.OrganisationName)
            .SingleAsync(cancellationToken);
        return new UserMembershipRequestApprovedExistingUserEmail()
        {
            OrganisationName = organisationName,
        };
    }

    private Task AddEmail(
        int registrationRequestId,
        PersonIdentifier recipient,
        string recipientAddress,
        IEmail email,
        CancellationToken cancellationToken
    ) =>
        _outbox.AddEmails(
            OutboxEntityKey.ForUserRegistration(registrationRequestId),
            [
                new SendEmailCommand()
                {
                    PersonIdentifier = recipient,
                    RecipientAddress = recipientAddress,
                    Email = email,
                    RelatedEntity = new(
                        EmailRelatedEntityType.UserRegistration,
                        registrationRequestId
                    ),
                },
            ],
            cancellationToken
        );

    private static async Task<Result<ApproveRequestError>> HandleUserOnBoardingError(
        IDbContextTransaction transaction,
        OnboardUserError err,
        CancellationToken cancellationToken
    )
    {
        await transaction.RollbackAsync(cancellationToken);
        return err.Match(
            usernameAlreadyExists: x =>
                throw new InvalidOperationException("The generated username already exists."),
            invalidOrganisation: x =>
                Result<ApproveRequestError>.Err(new ApproveRequestError.InvalidOrganisation()),
            notAllowed: x => Result<ApproveRequestError>.Err(new ApproveRequestError.NotAllowed()),
            userAlreadyInOrganisation: _ =>
                Result<ApproveRequestError>.Err(new ApproveRequestError.UserAlreadyInOrganisation())
        );
    }

    private static RegisterUserConfirmationDto MapToConfirmationDto(
        UserRegistrationRequest userRegistrationRequest
    )
    {
        return new()
        {
            OrganisationName = userRegistrationRequest.Organisation!.OrganisationName,
            FullName = userRegistrationRequest.FullName,
            WorkEmail = userRegistrationRequest.WorkEmail,
            PhoneNumber = userRegistrationRequest.PhoneNumber,
        };
    }

    private static RegisterUserDetailsDto MapToDetailsDto(
        UserRegistrationRequest userRegistrationRequest
    )
    {
        return new()
        {
            Id = userRegistrationRequest.Id,
            FullName = userRegistrationRequest.FullName,
            WorkEmail = userRegistrationRequest.WorkEmail,
            PhoneNumber = userRegistrationRequest.PhoneNumber,
        };
    }

    private static OnboardUserCommandDto MapToOnboardUserCommandDto(
        UserRegistrationRequest registrationRequest
    )
    {
        return new()
        {
            FullName = registrationRequest.FullName,
            NewUserEmail = registrationRequest.WorkEmail,
            OrganisationId = registrationRequest.OrganisationId,
            ContactNumber = registrationRequest.PhoneNumber,
        };
    }
}
