using Amazon.CognitoIdentityProvider.Model;
using Bogus;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Hosting;
using UKPS.Api.Application.Users;
using UKPS.Api.Application.Users.Dtos;
using UKPS.Api.Application.Users.Errors;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.AssertionHelpers;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;
using OnboardUserResult = UKPS.Api.Application.Common.Result<
    int,
    UKPS.Api.Application.Users.Errors.OnboardUserError
>;

namespace UKPS.Api.Tests.Application.Users;

[Collection(DatabaseCollection.Name)]
public class UserAdministrationServiceTests : DatabaseTestBase
{
    private readonly IServiceTestHarness<IUserAdministrationService> _harness;
    private readonly DateTime _currentTime = new DateTime(
        2022,
        10,
        10,
        12,
        56,
        20,
        DateTimeKind.Utc
    );
    private readonly TimeSpan _pendingEmailTimeout = TimeSpan.FromHours(2);
    private readonly string _targetUserEmail = "target.user@email.com";
    private readonly string _currentUserEmail = "current.user@email.com";
    private readonly User _creator = new UserFaker().Generate();
    private readonly ISetupLinkCreator _setupLinkCreator = Substitute.For<ISetupLinkCreator>();
    private readonly Faker<MockUser> _mockUserFaker =
        new MockAmazonCognitoIdentityProvider.MockUserFaker();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public UserAdministrationServiceTests(PostgresFixture fixture)
        : base(fixture)
    {
        _harness = GetTestHarness();
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await AddEntity(_creator, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task OnboardUser_ShouldCreateANewOnboardingRecordInTheDatabase()
    {
        OnboardUserCommandDto command = await GenerateValidOnboardingCommand();
        OnboardUserResult result = await _harness.Service.OnboardUser(
            command,
            TestContext.Current.CancellationToken
        );
        result.ShouldBeSuccess();

        var foundUserRecord = await _harness
            .GetClearedContext()
            .UserOnboardingRecords.SingleOrDefaultAsync(
                x => x.ResultingUser!.WorkEmail == command.NewUserEmail,
                TestContext.Current.CancellationToken
            );

        foundUserRecord.ShouldNotBeNull();
        foundUserRecord.OnboardingFlow.ShouldBe(OnboardingFlow.Invite);
        foundUserRecord.CreatedAt.ShouldBe(_currentTime);
        foundUserRecord.CreatedByUserId.ShouldBe(_creator.Id);
        foundUserRecord.ResultingUserId.ShouldBe(result.ShouldBeSuccess());

        _harness.Cognito.Users.ShouldContain(x => x.Email == command.NewUserEmail);
    }

    [Fact]
    public async Task OnboardUser_ShouldCreateANewCognitoUser()
    {
        OnboardUserCommandDto command = await GenerateValidOnboardingCommand();
        OnboardUserResult result = await _harness.Service.OnboardUser(
            command,
            TestContext.Current.CancellationToken
        );
        result.ShouldBeSuccess();

        _harness.Cognito.Users.ShouldContain(x => x.Email == command.NewUserEmail);
    }

    [Fact]
    public async Task OnboardUser_ShouldCreateANewUserInTheDatabase()
    {
        OnboardUserCommandDto command = await GenerateValidOnboardingCommand();
        OnboardUserResult result = await _harness.Service.OnboardUser(
            command,
            TestContext.Current.CancellationToken
        );
        result.ShouldBeSuccess();

        User? foundUser = await _harness
            .GetClearedContext()
            .Users.Include(x => x.UserOrgMemberships)
            .SingleOrDefaultAsync(
                x => x.WorkEmail == command.NewUserEmail,
                TestContext.Current.CancellationToken
            );

        foundUser.ShouldNotBeNull();
        foundUser.CreatedAt.ShouldBe(_currentTime);
        foundUser.FullName.ShouldBe(command.FullName);
        foundUser.WorkTelephone.ShouldBe(command.ContactNumber);
        var membership = foundUser.UserOrgMemberships.ShouldHaveSingleItem();
        membership.CreatedAt.ShouldBe(_currentTime);
        membership.OrganisationId.ShouldBe(command.OrganisationId);
        membership.UserRole.ShouldBe(UserRole.Standard);
    }

    [Fact]
    public async Task OnboardUser_ShouldSendAUserSignUpRequestEmailIncludingALinkGeneratedFromTheSetupLinkCreator()
    {
        var testLink = new Uri("https://example.com");
        _setupLinkCreator.GetSetupLink(Arg.Any<Guid>()).Returns(testLink);

        OnboardUserCommandDto command = await GenerateValidOnboardingCommand();
        OnboardUserResult result = await _harness.Service.OnboardUser(
            command,
            TestContext.Current.CancellationToken
        );
        result.ShouldBeSuccess();

        SendEmailCommand sent = _harness.Emails.SentCommands.ShouldHaveSingleItem();
        UserSignUpRequestEmail email = sent.Email.ShouldBeOfType<UserSignUpRequestEmail>();

        email.Link.ShouldBe(testLink);
        sent.RelatedEntity.ShouldBe(
            new EmailRelatedEntity(EmailRelatedEntityType.Organisation, command.OrganisationId)
        );
    }

    [Fact]
    public async Task OnboardUser_WhenAUserHasAPendingEmailThatMatchesTheOnboardedValue_ErrorReturned()
    {
        var emailAddress = "test@email.com";
        var existingUser = new UserFaker()
            .RuleFor(x => x.UserOrgMemberships, _ => [GenerateActiveMembership()])
            .FinishWith(
                (_, user) => user.UpdateEmail(emailAddress, "verification-token", DateTime.UtcNow)
            )
            .Generate();
        await AddEntity(existingUser, Ct);
        OnboardUserCommandDto command = await GenerateValidOnboardingCommand() with
        {
            NewUserEmail = emailAddress,
        };
        OnboardUserResult result = await _harness.Service.OnboardUser(
            command,
            TestContext.Current.CancellationToken
        );
        result.ShouldBeError().ShouldBeOfType<OnboardUserError.UserAlreadyInOrganisation>();
    }

    [Fact]
    public async Task OnboardUser_WhenAUserHasAnExpiredPendingEmailThatMatchesTheOnboardedValue_ShouldOnboardUser()
    {
        var emailAddress = "test@email.com";
        var existingUser = new UserFaker()
            .RuleFor(x => x.UserOrgMemberships, _ => [GenerateActiveMembership()])
            .FinishWith(
                (_, user) =>
                    user.UpdateEmail(
                        emailAddress,
                        "verification-token",
                        _currentTime - _pendingEmailTimeout
                    )
            )
            .Generate();
        await AddEntity(existingUser, Ct);
        OnboardUserCommandDto command = await GenerateValidOnboardingCommand() with
        {
            NewUserEmail = emailAddress,
        };

        OnboardUserResult result = await _harness.Service.OnboardUser(command, Ct);

        int newUserId = result.ShouldBeSuccess();
        User? foundUser = await _harness
            .GetClearedContext()
            .Users.SingleOrDefaultAsync(x => x.WorkEmail == emailAddress, Ct);
        foundUser.ShouldNotBeNull();
        foundUser.Id.ShouldBe(newUserId);
        foundUser.Id.ShouldNotBe(existingUser.Id);
    }

    [Fact]
    public async Task OnboardUser_ForOtherOtherOrganisations_ShouldReturnNotAllowedResultUnlessASuperUser()
    {
        IEnumerable<UserRole> noneSuperAdminRoles = Enum.GetValues<UserRole>()
            .Except([UserRole.Super]);

        foreach (var userRole in noneSuperAdminRoles)
        {
            IServiceTestHarness<IUserAdministrationService> harnessWithNoneSuperUserAuth =
                GetTestHarness().UpdateCurrentUser(x => x with { UserRole = userRole });
            OnboardUserCommandDto command = await GenerateValidOnboardingCommand();
            OnboardUserResult result = await harnessWithNoneSuperUserAuth.Service.OnboardUser(
                command,
                TestContext.Current.CancellationToken
            );
            result.ShouldBeError().ShouldBeOfType<OnboardUserError.NotAllowed>();
        }
    }

    [Theory]
    [InlineData(UserRole.Super, true)]
    [InlineData(UserRole.Champion, true)]
    [InlineData(UserRole.Standard, false)]
    public async Task OnboardUser_ForSameOrganisation_ShouldReturnNotAllowedResultUnlessASuperUserOrChampion(
        UserRole userRole,
        bool allowed
    )
    {
        OnboardUserCommandDto command = await GenerateValidOnboardingCommand();
        IServiceTestHarness<IUserAdministrationService> harnessWithNoneSuperUserAuth =
            GetTestHarness()
                .UpdateCurrentUser(x =>
                    x with
                    {
                        UserRole = userRole,
                        OrganisationId = command.OrganisationId,
                    }
                );
        OnboardUserResult result = await harnessWithNoneSuperUserAuth.Service.OnboardUser(
            command,
            TestContext.Current.CancellationToken
        );

        if (allowed)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            result.ShouldBeError().ShouldBeOfType<OnboardUserError.NotAllowed>();
        }
    }

    [Fact]
    public async Task OnboardUser_ShouldReturnInvalidOrganisationErrorIfReferencingOrganisationThatDoesNotExist()
    {
        OnboardUserCommandDto command = await GenerateValidOnboardingCommand() with
        {
            OrganisationId = 999,
        };
        OnboardUserResult result = await _harness.Service.OnboardUser(
            command,
            TestContext.Current.CancellationToken
        );
        result.ShouldBeError().ShouldBeOfType<OnboardUserError.InvalidOrganisation>();
    }

    [Fact]
    public async Task OnboardUser_WhenExistingUserAndOrganisationDoesNotExist_ShouldReturnInvalidOrganisationError()
    {
        OnboardUserCommandDto existing = await OnboardExistingUser();
        OnboardUserCommandDto command = existing with { OrganisationId = 999 };

        OnboardUserResult result = await _harness.Service.OnboardUser(command, Ct);

        result.ShouldBeError().ShouldBeOfType<OnboardUserError.InvalidOrganisation>();
    }

    [Fact]
    public async Task OnboardUser_WhenNewUser_ShouldAuditTheCreationAsTheCaller()
    {
        OnboardUserCommandDto command = await GenerateValidOnboardingCommand();

        OnboardUserResult result = await _harness.Service.OnboardUser(command, Ct);

        int userId = result.ShouldBeSuccess();
        UserAudit audit = await _harness
            .GetClearedContext()
            .UserAudits.SingleAsync(a => a.UserId == userId, Ct);
        audit.EventType.ShouldBe(IamEventType.Created);
        audit.OrganisationId.ShouldBe(command.OrganisationId);
        audit.UpdatedBy.ShouldBe(_creator.Id);
        audit.UpdatedAt.ShouldBe(_currentTime);
    }

    [Fact]
    public async Task OnboardUser_WhenExistingUser_ShouldAuditTheNewMembershipAsTheCaller()
    {
        OnboardUserCommandDto existing = await OnboardExistingUser();
        OnboardUserCommandDto command = await GenerateValidOnboardingCommand() with
        {
            NewUserEmail = existing.NewUserEmail,
        };

        OnboardUserResult result = await _harness.Service.OnboardUser(command, Ct);

        int userId = result.ShouldBeSuccess();
        UserAudit audit = await _harness
            .GetClearedContext()
            .UserAudits.SingleAsync(
                a => a.UserId == userId && a.OrganisationId == command.OrganisationId,
                Ct
            );
        audit.EventType.ShouldBe(IamEventType.StatusChanged);
        audit.FieldPath.ShouldBe(UserAuditFieldPaths.MembershipStatus);
        audit.OldValue.ShouldBeNull();
        audit.NewValue.ShouldBe(nameof(UserOrgMembershipStatus.AwaitingSetup));
        audit.UpdatedBy.ShouldBe(_creator.Id);
        audit.UpdatedAt.ShouldBe(_currentTime);
    }

    [Fact]
    public async Task OnboardUser_WhenUsernameAlreadyInUse_ShouldReturnUsernameAlreadyInUseResult()
    {
        var harness = GetTestHarness();
        harness
            .Cognito.Mock.WhenForAnyArgs(x => x.AdminCreateUserAsync(default!, default!))
            .Throws(new UsernameExistsException());

        OnboardUserCommandDto command = await GenerateValidOnboardingCommand();
        OnboardUserResult result = await harness.Service.OnboardUser(
            command,
            TestContext.Current.CancellationToken
        );
        result.ShouldBeError().ShouldBeOfType<OnboardUserError.UsernameAlreadyExists>();
    }

    [Fact]
    public async Task OnboardUser_WhenExistingUserIsMidSetup_ShouldAddAwaitingSetupMembership()
    {
        OnboardUserCommandDto existing = await OnboardExistingUser();
        OnboardUserCommandDto command = await GenerateValidOnboardingCommand() with
        {
            NewUserEmail = existing.NewUserEmail,
        };

        OnboardUserResult result = await _harness.Service.OnboardUser(
            command,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();
        User? foundUser = await _harness
            .GetClearedContext()
            .Users.Include(x => x.UserOrgMemberships)
            .SingleOrDefaultAsync(
                x => x.WorkEmail == command.NewUserEmail,
                TestContext.Current.CancellationToken
            );

        foundUser.ShouldNotBeNull();
        ICollection<UserOrgMembership> memberships = foundUser.UserOrgMemberships.ShouldNotBeNull();
        memberships.Count.ShouldBe(2);
        memberships
            .Single(x => x.OrganisationId == existing.OrganisationId)
            .Status.ShouldBe(UserOrgMembershipStatus.AwaitingSetup);
        memberships
            .Single(x => x.OrganisationId == command.OrganisationId)
            .Status.ShouldBe(UserOrgMembershipStatus.AwaitingSetup);
    }

    [Fact]
    public async Task OnboardUser_WhenExistingUserHasCompletedSetup_ShouldAddActiveMembership()
    {
        OnboardUserCommandDto existing = await OnboardExistingUser();

        User existingUser = await Context
            .Users.Include(x => x.UserOrgMemberships)
            .SingleAsync(
                x => x.WorkEmail == existing.NewUserEmail,
                TestContext.Current.CancellationToken
            );
        existingUser.FinaliseSetup(_currentTime);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        OnboardUserCommandDto command = await GenerateValidOnboardingCommand() with
        {
            NewUserEmail = existing.NewUserEmail,
        };

        OnboardUserResult result = await _harness.Service.OnboardUser(
            command,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();
        User? foundUser = await _harness
            .GetClearedContext()
            .Users.Include(x => x.UserOrgMemberships)
            .SingleOrDefaultAsync(
                x => x.WorkEmail == command.NewUserEmail,
                TestContext.Current.CancellationToken
            );

        foundUser.ShouldNotBeNull();
        ICollection<UserOrgMembership> memberships = foundUser.UserOrgMemberships.ShouldNotBeNull();
        memberships.Count.ShouldBe(2);
        memberships
            .Single(x => x.OrganisationId == existing.OrganisationId)
            .Status.ShouldBe(UserOrgMembershipStatus.Active);
        memberships
            .Single(x => x.OrganisationId == command.OrganisationId)
            .Status.ShouldBe(UserOrgMembershipStatus.Active);
    }

    [Fact]
    public async Task OnboardUser_WhenExistingUser_ShouldSendAddedToOrganisationEmail()
    {
        OnboardUserCommandDto existing = await OnboardExistingUser();
        OnboardUserCommandDto command = await GenerateValidOnboardingCommand() with
        {
            NewUserEmail = existing.NewUserEmail,
        };

        OnboardUserResult result = await _harness.Service.OnboardUser(
            command,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();

        SendEmailCommand sent = _harness.Emails.SentCommands.ShouldHaveSingleItem();
        UserAddedToOrganisationEmail email =
            sent.Email.ShouldBeOfType<UserAddedToOrganisationEmail>();
        sent.RelatedEntity.ShouldBe(
            new EmailRelatedEntity(EmailRelatedEntityType.Organisation, command.OrganisationId)
        );

        string expectedName = await Context
            .Organisations.Where(o => o.Id == command.OrganisationId)
            .Select(o => o.OrganisationName)
            .SingleAsync(TestContext.Current.CancellationToken);

        email.OrganisationName.ShouldBe(expectedName);
    }

    [Fact]
    public async Task OnboardUser_WhenExistingUser_ShouldNotCreateNewCognitoAccount()
    {
        OnboardUserCommandDto existing = await OnboardExistingUser();
        OnboardUserCommandDto command = await GenerateValidOnboardingCommand() with
        {
            NewUserEmail = existing.NewUserEmail,
        };

        OnboardUserResult result = await _harness.Service.OnboardUser(
            command,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();

        _harness.Cognito.Users.ShouldNotContain(x => x.Email == command.NewUserEmail);
    }

    [Fact]
    public async Task OnboardUser_WhenExistingUserInTargetOrganisation_ShouldReturnUserAlreadyInOrganisation()
    {
        OnboardUserCommandDto existing = await OnboardExistingUser();

        OnboardUserResult result = await _harness.Service.OnboardUser(
            existing,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<OnboardUserError.UserAlreadyInOrganisation>();

        _harness.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task OnboardUser_ShouldTrimWhitespaceFromUsersWorkEmail()
    {
        var email = "    \tnew-user@email.com   \n";
        OnboardUserCommandDto command = await GenerateValidOnboardingCommand() with
        {
            NewUserEmail = email,
        };
        OnboardUserResult result = await _harness.Service.OnboardUser(
            command,
            TestContext.Current.CancellationToken
        );
        result.ShouldBeSuccess();

        var foundUser = await _harness
            .GetClearedContext()
            .Users.GetByEmailOrDefault(
                command.NewUserEmail.Trim(),
                TestContext.Current.CancellationToken
            );

        foundUser.ShouldNotBeNull();
        foundUser.WorkEmail.ShouldBe(email.Trim());
    }

    private IServiceTestHarness<IUserAdministrationService> GetTestHarness()
    {
        var harness = new ServiceTestHarness<IUserAdministrationService>(Context)
            .UpdateCurrentUser(x =>
                x with
                {
                    CognitoUsername = _creator.CognitoUsername,
                    Email = _currentUserEmail,
                }
            )
            .UpdateCurrentTime(_currentTime)
            .ConfigureServices(services =>
            {
                services
                    .AddOptions<AccountRecoveryOptions>()
                    .Configure(options =>
                        options.PendingEmailChangeTimeoutSeconds = (int)
                            _pendingEmailTimeout.TotalSeconds
                    );
                return services.AddTransient(_ => _setupLinkCreator);
            });

        harness.Cognito.AddCurrentUser(
            _mockUserFaker.Generate() with
            {
                Username = _targetUserEmail,
            }
        );

        return harness;
    }

    private async Task<OnboardUserCommandDto> GenerateValidOnboardingCommand()
    {
        Faker faker = new Faker();
        OnboardUserCommandDtoFaker _onBoardUserCommandFaker = new();
        OrganisationFaker organisationFaker = new();
        var entity = organisationFaker.Generate();
        entity.Id = faker.Random.Int(min: 1_000, max: 1_000_000);
        Organisation organisation = await AddEntity(entity, TestContext.Current.CancellationToken);
        return _onBoardUserCommandFaker.Generate() with { OrganisationId = organisation.Id };
    }

    private sealed class OnboardUserCommandDtoFaker : Faker<OnboardUserCommandDto>
    {
        public OnboardUserCommandDtoFaker()
        {
            UseSeed(12);
            RuleFor(x => x.FullName, f => f.Name.FullName());
            RuleFor(x => x.ContactNumber, _ => new TelephoneNumberFaker().Generate());
            RuleFor(x => x.NewUserEmail, f => f.Internet.Email());
        }
    }

    private async Task<OnboardUserCommandDto> OnboardExistingUser()
    {
        OnboardUserCommandDto firstCommand = await GenerateValidOnboardingCommand();
        OnboardUserResult setupResult = await GetTestHarness()
            .Service.OnboardUser(firstCommand, TestContext.Current.CancellationToken);
        setupResult.ShouldBeSuccess();
        return firstCommand;
    }

    private static UserOrgMembership GenerateActiveMembership() =>
        new UserOrgMembershipFaker()
            .RuleFor(x => x.Status, _ => UserOrgMembershipStatus.Active)
            .RuleFor(x => x.Organisation, _ => new OrganisationFaker().Generate())
            .Generate();
}
