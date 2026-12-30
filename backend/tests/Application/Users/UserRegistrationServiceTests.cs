using Bogus;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shouldly;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Application.Users;
using UKPS.Api.Application.Users.Dtos;
using UKPS.Api.Application.Users.Errors;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.AssertionHelpers;
using UKPS.Api.Tests.Utilities.Data;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;
using GetUserDetails = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Users.Dtos.RegisterUserDetailsDto,
    UKPS.Api.Application.Users.Errors.GetUserDetailsError
>;
using RegisterUserConfirmation = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Users.Dtos.RegisterUserConfirmationDto,
    UKPS.Api.Application.Users.Errors.RegisterUserError
>;

namespace UKPS.Api.Tests.Application.Users;

[Collection(DatabaseCollection.Name)]
public class UserRegistrationServiceTests : DatabaseTestBase
{
    private readonly IServiceTestHarness<IUserRegistrationService> _harness;
    private readonly RegisterUserCommandDtoFaker _registerUserCommandDtoFaker = new();
    private readonly Faker<Organisation> _organisationFaker;
    private readonly Organisation _organisation;
    private readonly IReadOnlyDictionary<UserRole, User> _mockUserLookup;
    private readonly User _defaultUser;
    private readonly DateTime _currentTime = new DateTime(2023, 12, 12, 2, 4, 12, DateTimeKind.Utc);

    public UserRegistrationServiceTests(PostgresFixture fixture)
        : base(fixture)
    {
        _organisationFaker = new OrganisationFaker().RuleFor(
            o => o.Status,
            _ => UserOrgStatus.Active
        );
        _organisation = _organisationFaker
            .RuleFor(o => o.Status, _ => UserOrgStatus.Active)
            .Generate();
        var userMembershipFaker = new UserOrgMembershipFaker().RuleFor(
            x => x.Organisation,
            _ => _organisation
        );
        var userFaker = new UserFaker();
        _mockUserLookup = Enum.GetValues<UserRole>()
            .ToDictionary(
                role => role,
                role =>
                {
                    return userFaker
                        .RuleFor(
                            x => x.UserOrgMemberships,
                            _ =>
                                userMembershipFaker
                                    .RuleFor(x => x.UserRole, _ => role)
                                    .RuleFor(x => x.Organisation, _ => _organisation)
                                    .Generate(1)
                        )
                        .Generate();
                }
            );
        _defaultUser = _mockUserLookup[UserRole.Super];

        _harness = new ServiceTestHarness<IUserRegistrationService>(Context)
            .UpdateCurrentTime(_currentTime)
            .UpdateCurrentUser(_defaultUser);
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        await AddEntities(_mockUserLookup.Values, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RegisterUser_AllFieldsProvided_ReturnsDto()
    {
        RegisterUserCommandDto registerUserCommandDto = _registerUserCommandDtoFaker.Generate();
        RegisterUserConfirmation result = await _harness.Service.RegisterUser(
            _organisation.Id,
            registerUserCommandDto,
            TestContext.Current.CancellationToken
        );
        RegisterUserConfirmationDto user = result.ShouldBeSuccess();
        user.ShouldBe(
            new RegisterUserConfirmationDto
            {
                OrganisationName = user.OrganisationName,
                FullName = registerUserCommandDto.FullName,
                WorkEmail = registerUserCommandDto.WorkEmail,
                PhoneNumber = registerUserCommandDto.PhoneNumber,
            }
        );
    }

    [Fact]
    public async Task RegisterUser_OrganisationNotFound_ReturnsError()
    {
        RegisterUserCommandDto registerUserCommandDto = _registerUserCommandDtoFaker.Generate();
        RegisterUserConfirmation result = await _harness.Service.RegisterUser(
            999,
            registerUserCommandDto,
            TestContext.Current.CancellationToken
        );
        result.ShouldBeError().ShouldBeOfType<RegisterUserError.OrganisationNotFound>();
    }

    [Fact]
    public async Task RegisterUser_SetsCreatedAtOnTheRegistrationEntity()
    {
        RegisterUserCommandDto registerUserCommandDto = _registerUserCommandDtoFaker.Generate();
        RegisterUserConfirmation result = await _harness.Service.RegisterUser(
            _organisation.Id,
            registerUserCommandDto,
            TestContext.Current.CancellationToken
        );
        result.ShouldBeSuccess();
        var entity = await _harness
            .GetClearedContext()
            .UserRegistrationRequests.FirstOrDefaultAsync(
                x =>
                    x.WorkEmail == registerUserCommandDto.WorkEmail
                    && x.OrganisationId == _organisation.Id,
                TestContext.Current.CancellationToken
            );
        entity.ShouldNotBeNull();
        entity.CreatedAt.ShouldBe(_currentTime);
    }

    [Fact]
    public async Task RegisterUser_ShouldSendEmail()
    {
        RegisterUserCommandDto registerUserCommandDto = _registerUserCommandDtoFaker.Generate();

        var result = await _harness.Service.RegisterUser(
            _organisation.Id,
            registerUserCommandDto,
            CancellationToken.None
        );

        result.ShouldBeSuccess();

        await _harness.DrainOutbox();
        SendEmailCommand command = _harness.Emails.SentCommands.Single();
        command.Email.ShouldBeOfType<UserRegisterEmail>();
        int requestId = await Context
            .UserRegistrationRequests.Select(r => r.Id)
            .SingleAsync(TestContext.Current.CancellationToken);
        command.RelatedEntity.ShouldBe(
            new EmailRelatedEntity(EmailRelatedEntityType.UserRegistration, requestId)
        );
    }

    [Fact]
    public async Task GetUserRegistrationById_UserExists_ReturnsDto()
    {
        UserRegistrationRequest request = new UserRegistrationRequestFaker()
            .RuleFor(x => x.Organisation, _ => _organisation)
            .Generate();
        Context.UserRegistrationRequests.Add(request);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        GetUserDetails result = await _harness.Service.GetUserRegistrationById(
            _organisation.Id,
            request.Id,
            TestContext.Current.CancellationToken
        );

        RegisterUserDetailsDto user = result.ShouldBeSuccess();

        user.ShouldBe(
            new RegisterUserDetailsDto
            {
                Id = request.Id,
                FullName = request.FullName,
                WorkEmail = request.WorkEmail,
                PhoneNumber = request.PhoneNumber,
            }
        );
    }

    [Fact]
    public async Task GetUserRegistrationById_UserDoesNotExist_ReturnsIdNotFound()
    {
        int organisationId = 999;
        int id = 999;

        GetUserDetails result = await _harness.Service.GetUserRegistrationById(
            organisationId,
            id,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<GetUserDetailsError.IdNotFound>();
    }

    [Fact]
    public async Task GetUserRegistrationById_WhenOrganisationIsNotSelected_ThrowsMismatch()
    {
        var request = await CreateRegistrationRequest();

        SelectedOrganisationMismatchException exception =
            await Should.ThrowAsync<SelectedOrganisationMismatchException>(() =>
                _harness
                    .UpdateCurrentUser(ChampionWithAnotherOrganisationSelected)
                    .Service.GetUserRegistrationById(
                        _organisation.Id,
                        request.Id,
                        TestContext.Current.CancellationToken
                    )
            );

        exception.OrganisationId.ShouldBe(_organisation.Id);
    }

    [Fact]
    public async Task GetUserRegistrationById_WhenOrganisationIsNotSelectedAndRequestIsNotInIt_ThrowsMismatch()
    {
        await Should.ThrowAsync<SelectedOrganisationMismatchException>(() =>
            _harness
                .UpdateCurrentUser(ChampionWithAnotherOrganisationSelected)
                .Service.GetUserRegistrationById(
                    _organisation.Id,
                    999,
                    TestContext.Current.CancellationToken
                )
        );
    }

    [Fact]
    public async Task GetUserRegistrationById_WhenOrganisationIsNotSelectedAndRoleDoesNotPermit_ThrowsMismatch()
    {
        var request = await CreateRegistrationRequest();

        await Should.ThrowAsync<SelectedOrganisationMismatchException>(() =>
            _harness
                .UpdateCurrentUser(user =>
                    ChampionWithAnotherOrganisationSelected(user) with
                    {
                        UserRole = UserRole.Standard,
                    }
                )
                .Service.GetUserRegistrationById(
                    _organisation.Id,
                    request.Id,
                    TestContext.Current.CancellationToken
                )
        );
    }

    [Fact]
    public async Task GetUserRegistrationById_WhenAStandardUser_ReturnsNotAuthorised()
    {
        var request = await CreateRegistrationRequest();

        GetUserDetails result = await _harness
            .UpdateCurrentUser(_mockUserLookup[UserRole.Standard])
            .Service.GetUserRegistrationById(
                _organisation.Id,
                request.Id,
                TestContext.Current.CancellationToken
            );

        result.ShouldBeError().ShouldBeOfType<GetUserDetailsError.UserNotAuthorised>();
    }

    [Fact]
    public async Task GetUserRegistrationById_WhenNotAuthorisedForOrganisation_ReturnsNotAuthorisedWhetherOrNotRequestExists()
    {
        var otherOrg = await AddEntity(
            _organisationFaker.Generate(),
            TestContext.Current.CancellationToken
        );
        var existingRequest = await CreateRegistrationRequest(organisationOverride: otherOrg.Id);
        var harness = _harness.UpdateCurrentUser(_mockUserLookup[UserRole.Champion]);

        GetUserDetails existingResult = await harness.Service.GetUserRegistrationById(
            otherOrg.Id,
            existingRequest.Id,
            TestContext.Current.CancellationToken
        );
        GetUserDetails guessedResult = await harness.Service.GetUserRegistrationById(
            otherOrg.Id,
            existingRequest.Id + 1000,
            TestContext.Current.CancellationToken
        );

        existingResult.ShouldBeError().ShouldBeOfType<GetUserDetailsError.UserNotAuthorised>();
        guessedResult.ShouldBeError().ShouldBeOfType<GetUserDetailsError.UserNotAuthorised>();
    }

    [Fact]
    public async Task ApproveRequest_ShouldMarkTheRequestAsApproved()
    {
        var request = await CreateRegistrationRequest();
        var result = await _harness.Service.ApproveRequest(
            _organisation.Id,
            request.Id,
            TestContext.Current.CancellationToken
        );
        result.ShouldBeSuccess();

        var foundValue = await _harness
            .GetClearedContext()
            .UserRegistrationRequests.Include(x => x.ApprovedByUser)
            .Include(x => x.ResultingUser)
            .FirstOrDefaultAsync(x => x.Id == request.Id, TestContext.Current.CancellationToken);

        foundValue.ShouldNotBeNull();
        foundValue.GetState().ShouldBe(UserRegistrationRequest.State.Approved);
        foundValue.ApprovedAt.ShouldNotBeNull().ShouldBe(_currentTime);
        foundValue.ApprovedByUser.ShouldNotBeNull().Id.ShouldBe(_defaultUser.Id);
        var createdUser = foundValue.ResultingUser.ShouldNotBeNull();
        createdUser.WorkEmail.ShouldBe(request.Command.WorkEmail);
        foundValue.ResultingUserId.ShouldBe(createdUser.Id);
    }

    [Fact]
    public async Task ApproveRequest_WhenAStandardUser_ShouldNotBeAbleToApproveRequests()
    {
        var request = await CreateRegistrationRequest();
        var result = await _harness
            .UpdateCurrentUser(_mockUserLookup[UserRole.Standard])
            .Service.ApproveRequest(
                _organisation.Id,
                request.Id,
                TestContext.Current.CancellationToken
            );
        result.ShouldBeError().ShouldBeOfType<ApproveRequestError.NotAllowed>();
    }

    [Fact]
    public async Task ApproveRequest_WhenAChampionUser_ShouldOnlyBeAbleToApproveRequestsForMyOrganisation()
    {
        var harness = _harness.UpdateCurrentUser(_mockUserLookup[UserRole.Champion]);

        async Task RunTestForMyOrganisation()
        {
            var request = await CreateRegistrationRequest();
            var result = await harness.Service.ApproveRequest(
                _organisation.Id,
                request.Id,
                TestContext.Current.CancellationToken
            );
            result.ShouldBeSuccess();
        }

        async Task RunTestForOtherOrganisation()
        {
            var otherOrg = await AddEntity(
                _organisationFaker.Generate(),
                TestContext.Current.CancellationToken
            );
            var request = await CreateRegistrationRequest(organisationOverride: otherOrg.Id);
            var result = await harness.Service.ApproveRequest(
                otherOrg.Id,
                request.Id,
                TestContext.Current.CancellationToken
            );
            result.ShouldBeError().ShouldBeOfType<ApproveRequestError.NotAllowed>();
        }

        await RunTestForMyOrganisation();
        await RunTestForOtherOrganisation();
    }

    [Fact]
    public async Task ApproveRequest_ShouldSetupANewUserInTheDatabase()
    {
        var request = await CreateRegistrationRequest();
        var result = await _harness.Service.ApproveRequest(
            _organisation.Id,
            request.Id,
            TestContext.Current.CancellationToken
        );
        result.ShouldBeSuccess();

        var user = await _harness
            .GetClearedContext()
            .Users.Include(x => x.UserOrgMemberships)
            .Include(x => x.OnboardingRecord)
            .FirstOrDefaultAsync(
                x => x.WorkEmail == request.Command.WorkEmail,
                TestContext.Current.CancellationToken
            );

        user.ShouldNotBeNull();
        user.OnboardingRecord.ShouldNotBeNull().OnboardingFlow.ShouldBe(OnboardingFlow.SelfSignUp);
        var membership = user.UserOrgMemberships.ShouldHaveSingleItem();

        membership.Status.ShouldBe(UserOrgMembershipStatus.AwaitingSetup);
        membership.OrganisationId.ShouldBe(_organisation.Id);
    }

    [Fact]
    public async Task ApproveRequest_WhenUserAlreadyInOrganisation_ShouldRollBackRequestApproval()
    {
        var request = await CreateRegistrationRequest();

        User existingUser = new UserFaker()
            .RuleFor(x => x.WorkEmail, _ => request.Command.WorkEmail)
            .Generate();
        await AddEntity(
            new UserOrgMembershipFaker()
                .RuleFor(x => x.Status, _ => UserOrgMembershipStatus.Active)
                .Generate()
                .Update(x =>
                {
                    x.User = existingUser;
                    x.OrganisationId = _organisation.Id;
                }),
            TestContext.Current.CancellationToken
        );

        var result = await _harness.Service.ApproveRequest(
            _organisation.Id,
            request.Id,
            TestContext.Current.CancellationToken
        );
        result.ShouldBeError().ShouldBeOfType<ApproveRequestError.UserAlreadyInOrganisation>();

        var foundValue = await _harness
            .GetClearedContext()
            .UserRegistrationRequests.SingleAsync(
                x => x.Id == request.Id,
                TestContext.Current.CancellationToken
            );
        foundValue.GetState().ShouldBe(UserRegistrationRequest.State.Pending);
        foundValue.ApprovedAt.ShouldBeNull();
        foundValue.ApprovedByUserId.ShouldBeNull();
        foundValue.ResultingUserId.ShouldBeNull();
    }

    [Fact]
    public async Task ApproveRequest_WhenUserExists_ShouldAddMembershipToExistingUser()
    {
        var request = await CreateRegistrationRequest();
        // The requester already has an account, but is not in this organisation
        await AddEntity(
            new UserFaker().RuleFor(x => x.WorkEmail, _ => request.Command.WorkEmail).Generate(),
            TestContext.Current.CancellationToken
        );

        var result = await _harness.Service.ApproveRequest(
            _organisation.Id,
            request.Id,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();

        var user = await _harness
            .GetClearedContext()
            .Users.Include(x => x.UserOrgMemberships)
            .FirstOrDefaultAsync(
                x => x.WorkEmail == request.Command.WorkEmail,
                TestContext.Current.CancellationToken
            );

        user.ShouldNotBeNull();
        var membership = user.UserOrgMemberships.ShouldHaveSingleItem();
        membership.Status.ShouldBe(UserOrgMembershipStatus.Active);
        membership.OrganisationId.ShouldBe(_organisation.Id);
    }

    [Fact]
    public async Task RejectRequest_WhenTheEmailCannotBeQueued_ShouldSucceedAndSendItOnceTheQueueRecovers()
    {
        var request = await CreateRegistrationRequest();
        await _harness.DrainOutbox();
        _harness.Emails.Clear();
        int attempts = 0;
        _harness
            .Emails.Mock.When(x =>
                x.SendEmail(Arg.Any<SendEmailCommand>(), Arg.Any<CancellationToken>())
            )
            .Do(_ =>
            {
                if (++attempts == 1)
                {
                    throw new InvalidOperationException("Queue unavailable.");
                }
            });

        var result = await _harness.Service.RejectRequest(
            _organisation.Id,
            request.Id,
            TestContext.Current.CancellationToken
        );
        await _harness.DrainOutbox();

        result.ShouldBeSuccess();
        attempts.ShouldBe(1);
        _harness.UpdateCurrentTime(_harness.CurrentTime.AddHours(1));
        await _harness.DrainOutbox();
        attempts.ShouldBe(2);
        bool waiting = await Context.OutboxMessages.AnyAsync(TestContext.Current.CancellationToken);
        waiting.ShouldBeFalse();
    }

    [Fact]
    public async Task ApproveRequest_ShouldSendTheUserAnEmailNotifyingThemThatTheirRequestHasBeenApproved()
    {
        var request = await CreateRegistrationRequest();
        _ = await _harness.Service.ApproveRequest(
            _organisation.Id,
            request.Id,
            TestContext.Current.CancellationToken
        );

        await _harness.DrainOutbox();
        _harness.Emails.Sent.Count.ShouldBe(2);
        _harness.Emails.Sent.First().ShouldBeOfType<UserRegisterEmail>();
        _harness
            .Emails.Sent.Skip(1)
            .First()
            .ShouldBeOfType<UserMembershipRequestApprovedNotificationEmail>();
        _harness
            .Emails.SentCommands.Last()
            .RelatedEntity.ShouldBe(
                new EmailRelatedEntity(EmailRelatedEntityType.UserRegistration, request.Id)
            );
    }

    [Fact]
    public async Task ApproveRequest_WhenUserExists_ShouldSendExistingUserApprovalEmail()
    {
        var request = await CreateRegistrationRequest();
        // The requester already has an account, but is not in this organisation
        await AddEntity(
            new UserFaker().RuleFor(x => x.WorkEmail, _ => request.Command.WorkEmail).Generate(),
            TestContext.Current.CancellationToken
        );

        var result = await _harness.Service.ApproveRequest(
            _organisation.Id,
            request.Id,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();

        await _harness.DrainOutbox();
        _harness.Emails.Sent.Count.ShouldBe(2);
        _harness.Emails.Sent.First().ShouldBeOfType<UserRegisterEmail>();
        UserMembershipRequestApprovedExistingUserEmail email = _harness
            .Emails.Sent.Skip(1)
            .First()
            .ShouldBeOfType<UserMembershipRequestApprovedExistingUserEmail>();
        email.OrganisationName.ShouldBe(_organisation.OrganisationName);
        _harness
            .Emails.SentCommands.Last()
            .RelatedEntity.ShouldBe(
                new EmailRelatedEntity(EmailRelatedEntityType.UserRegistration, request.Id)
            );
    }

    [Fact]
    public async Task ApproveRequest_WhenOrganisationIdDoesNotExist_ShouldReturnNotFound()
    {
        var request = await CreateRegistrationRequest();
        var result = await _harness.Service.ApproveRequest(
            999,
            request.Id,
            TestContext.Current.CancellationToken
        );
        result.ShouldBeError().ShouldBeOfType<ApproveRequestError.RequestNotFound>();
    }

    [Fact]
    public async Task ApproveRequest_RegistrationRequestIdIdDoesNotExist_ShouldReturnNotFound()
    {
        var result = await _harness.Service.ApproveRequest(
            _organisation.Id,
            999,
            TestContext.Current.CancellationToken
        );
        result.ShouldBeError().ShouldBeOfType<ApproveRequestError.RequestNotFound>();
    }

    [Fact]
    public async Task ApproveRequest_WhenRequestHasAlreadyApproved_ShouldShowSuccessAndNotSendANewEmail()
    {
        var request = await CreateRegistrationRequest();
        var resultA = await _harness.Service.ApproveRequest(
            _organisation.Id,
            request.Id,
            TestContext.Current.CancellationToken
        );
        var resultB = await _harness.Service.ApproveRequest(
            _organisation.Id,
            request.Id,
            TestContext.Current.CancellationToken
        );

        resultA.ShouldBeSuccess();
        resultB.ShouldBeSuccess();

        await _harness.DrainOutbox();
        _harness.Emails.Sent.Count.ShouldBe(2);
    }

    [Fact]
    public async Task RejectRequest_ShouldMarkUserRequestAsRejected()
    {
        var request = await CreateRegistrationRequest();
        await _harness.Service.RejectRequest(
            _organisation.Id,
            request.Id,
            TestContext.Current.CancellationToken
        );

        var foundValue = await _harness
            .GetClearedContext()
            .UserRegistrationRequests.Include(x => x.RejectedByUser)
            .FirstOrDefaultAsync(x => x.Id == request.Id, TestContext.Current.CancellationToken);

        foundValue.ShouldNotBeNull();
        foundValue.GetState().ShouldBe(UserRegistrationRequest.State.Rejected);
        foundValue.RejectedAt.ShouldNotBeNull().ShouldBe(_currentTime);
        foundValue.RejectedByUser.ShouldNotBeNull().Id.ShouldBe(_defaultUser.Id);
        foundValue.RejectedByUserId.ShouldBe(_defaultUser.Id);
        foundValue.ResultingUserId.ShouldBeNull();
    }

    [Fact]
    public async Task RejectRequest_ShouldSendTheUserAnEmailNotifyingThem()
    {
        var request = await CreateRegistrationRequest();
        _ = await _harness.Service.RejectRequest(
            _organisation.Id,
            request.Id,
            TestContext.Current.CancellationToken
        );

        await _harness.DrainOutbox();
        _harness.Emails.Sent.Count.ShouldBe(2);
        _harness.Emails.Sent.First().ShouldBeOfType<UserRegisterEmail>();
        _harness
            .Emails.Sent.Skip(1)
            .First()
            .ShouldBeOfType<UserMembershipRequestRejectedNotificationEmail>();
        _harness
            .Emails.SentCommands.Last()
            .RelatedEntity.ShouldBe(
                new EmailRelatedEntity(EmailRelatedEntityType.UserRegistration, request.Id)
            );
    }

    [Fact]
    public async Task RejectRequest_OrganisationIdIdDoesNotExist_ShouldReturnNotFound()
    {
        var request = await CreateRegistrationRequest();
        var result = await _harness.Service.RejectRequest(
            999,
            request.Id,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<RejectRequestError.RequestNotFound>();
    }

    [Fact]
    public async Task RejectRequest_RegistrationRequestIdIdDoesNotExist_ShouldReturnNotFound()
    {
        var result = await _harness.Service.RejectRequest(
            _organisation.Id,
            999,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<RejectRequestError.RequestNotFound>();
    }

    [Fact]
    public async Task RejectRequest_WhenAStandardUser_ShouldNotBeAbleToRejectRequests()
    {
        var request = await CreateRegistrationRequest();
        var result = await _harness
            .UpdateCurrentUser(_mockUserLookup[UserRole.Standard])
            .Service.RejectRequest(
                _organisation.Id,
                request.Id,
                TestContext.Current.CancellationToken
            );
        result.ShouldBeError().ShouldBeOfType<RejectRequestError.NotAllowed>();
    }

    [Fact]
    public async Task RejectRequest_WhenAChampionUser_ShouldOnlyBeAbleToRejectRequestsForMyOrganisation()
    {
        var harness = _harness.UpdateCurrentUser(_mockUserLookup[UserRole.Champion]);

        async Task RunTestForMyOrganisation()
        {
            var request = await CreateRegistrationRequest();
            var result = await harness.Service.RejectRequest(
                _organisation.Id,
                request.Id,
                TestContext.Current.CancellationToken
            );
            result.ShouldBeSuccess();
        }

        async Task RunTestForOtherOrganisation()
        {
            var otherOrg = await AddEntity(
                _organisationFaker.Generate(),
                TestContext.Current.CancellationToken
            );
            var request = await CreateRegistrationRequest(organisationOverride: otherOrg.Id);
            var result = await harness.Service.RejectRequest(
                otherOrg.Id,
                request.Id,
                TestContext.Current.CancellationToken
            );
            result.ShouldBeError().ShouldBeOfType<RejectRequestError.NotAllowed>();
        }

        await RunTestForMyOrganisation();
        await RunTestForOtherOrganisation();
    }

    private async Task<RegistrationContext> CreateRegistrationRequest(
        int? organisationOverride = null,
        Func<RegisterUserCommandDto, RegisterUserCommandDto>? registerUserCommandModifier = null
    )
    {
        RegisterUserCommandDto originalCommand = _registerUserCommandDtoFaker.Generate();
        var modified = registerUserCommandModifier is not null
            ? registerUserCommandModifier(originalCommand)
            : originalCommand;
        RegisterUserConfirmation result = await _harness.Service.RegisterUser(
            organisationOverride ?? _organisation.Id,
            modified,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();
        var savedRequest = await _harness
            .GetClearedContext()
            .UserRegistrationRequests.SingleAsync(
                x => x.WorkEmail == modified.WorkEmail,
                TestContext.Current.CancellationToken
            );

        return new(savedRequest.Id, modified);
    }

    private sealed class RegisterUserCommandDtoFaker : Faker<RegisterUserCommandDto>
    {
        public RegisterUserCommandDtoFaker()
        {
            RuleFor(x => x.FullName, f => f.Name.FullName());
            RuleFor(x => x.WorkEmail, f => f.Internet.Email());
            RuleFor(x => x.PhoneNumber, _ => new TelephoneNumberFaker().Generate());
        }
    }

    private sealed record RegistrationContext(int Id, RegisterUserCommandDto Command);

    private CurrentUser ChampionWithAnotherOrganisationSelected(CurrentUser user) =>
        user with
        {
            UserRole = UserRole.Champion,
            OrganisationId = _organisation.Id + 1000,
            SelectableOrganisationIds = [_organisation.Id + 1000, _organisation.Id],
        };
}
