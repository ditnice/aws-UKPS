using System.Data.Common;
using Amazon.CognitoIdentityProvider.Model;
using Bogus;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Hosting;
using UKPS.Api.Application.Users;
using UKPS.Api.Application.Users.Dtos;
using UKPS.Api.Application.Users.Errors;
using UKPS.Api.Persistence;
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
using ResendOnboardingEmailResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.Users.Errors.ResendOnboardingEmailError>;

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

    [Fact]
    public async Task ResendOnboardingEmail_ShouldReplaceTheOnboardingRecordWithoutIncrementingResendCount()
    {
        User user = await AddUserAwaitingSetup();
        UserOnboardingRecord oldRecord = user.OnboardingRecord.ShouldNotBeNull();
        await Context
            .UserOnboardingRecords.Where(x => x.SetupToken == oldRecord.SetupToken)
            .ExecuteUpdateAsync(x => x.SetProperty(r => r.ResendCount, 2), Ct);

        ResendOnboardingEmailResult result = await _harness.Service.ResendOnboardingEmail(
            CreateResendCommand(user),
            Ct
        );

        result.ShouldBeSuccess();
        UserOnboardingRecord newRecord = await GetOnboardingRecord(user);
        newRecord.SetupToken.ShouldNotBe(oldRecord.SetupToken);
        newRecord.CreatedAt.ShouldBe(_currentTime);
        newRecord.CreatedByUserId.ShouldBe(oldRecord.CreatedByUserId);
        newRecord.OnboardingFlow.ShouldBe(oldRecord.OnboardingFlow);
        newRecord.ConsumptionState.ShouldBe(UserOnboardingRecord.SetupTokenConsumptionState.Unused);
        newRecord.ResendCount.ShouldBe(2);
    }

    [Fact]
    public async Task ResendOnboardingEmail_WhenInvited_ShouldEmailTheNewSetupLink()
    {
        (IEmail sent, Uri expectedLink) = await ResendAndGetEmail(OnboardingFlow.Invite);

        sent.ShouldBeOfType<UserSignUpRequestEmail>().Link.ShouldBe(expectedLink);
    }

    [Fact]
    public async Task ResendOnboardingEmail_WhenSelfSignedUp_ShouldEmailTheNewSetupLink()
    {
        (IEmail sent, Uri expectedLink) = await ResendAndGetEmail(OnboardingFlow.SelfSignUp);

        sent.ShouldBeOfType<UserMembershipRequestApprovedNotificationEmail>()
            .Link.ShouldBe(expectedLink);
    }

    [Theory]
    [InlineData(UserRole.Super, true)]
    [InlineData(UserRole.Champion, true)]
    [InlineData(UserRole.Standard, false)]
    public async Task ResendOnboardingEmail_ForSameOrganisation_ShouldOnlyAllowSuperUsersAndChampions(
        UserRole userRole,
        bool allowed
    )
    {
        User user = await AddUserAwaitingSetup();
        ResendOnboardingEmailCommandDto command = CreateResendCommand(user);
        var harness = GetTestHarness()
            .UpdateCurrentUser(x =>
                x with
                {
                    UserRole = userRole,
                    OrganisationId = command.OrganisationId,
                }
            );

        ResendOnboardingEmailResult result = await harness.Service.ResendOnboardingEmail(
            command,
            Ct
        );

        if (allowed)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            result.ShouldBeError().ShouldBeOfType<ResendOnboardingEmailError.NotAllowed>();
            await ShouldNotHaveResent(harness, user);
        }
    }

    [Theory]
    [InlineData(UserRole.Champion)]
    [InlineData(UserRole.Standard)]
    public async Task ResendOnboardingEmail_ForOtherOrganisation_WhenNotASuperUser_ShouldReturnNotAllowed(
        UserRole userRole
    )
    {
        User user = await AddUserAwaitingSetup();
        var harness = GetTestHarness().UpdateCurrentUser(x => x with { UserRole = userRole });

        ResendOnboardingEmailResult result = await harness.Service.ResendOnboardingEmail(
            CreateResendCommand(user),
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<ResendOnboardingEmailError.NotAllowed>();
        await ShouldNotHaveResent(harness, user);
    }

    [Fact]
    public async Task ResendOnboardingEmail_WhenOrganisationIsSelectableButNotSelected_ShouldThrowMismatch()
    {
        User user = await AddUserAwaitingSetup();
        ResendOnboardingEmailCommandDto command = CreateResendCommand(user);
        var harness = GetTestHarness()
            .UpdateCurrentUser(x =>
                x with
                {
                    SelectableOrganisationIds = [command.OrganisationId],
                }
            );

        await Should.ThrowAsync<SelectedOrganisationMismatchException>(() =>
            harness.Service.ResendOnboardingEmail(command, Ct)
        );

        await ShouldNotHaveResent(harness, user);
    }

    [Fact]
    public async Task ResendOnboardingEmail_WhenUserDoesNotExist_ShouldReturnUserNotFound()
    {
        User user = await AddUserAwaitingSetup();

        ResendOnboardingEmailResult result = await _harness.Service.ResendOnboardingEmail(
            CreateResendCommand(user) with
            {
                UserId = 999_999,
            },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<ResendOnboardingEmailError.UserNotFound>();
        _harness.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task ResendOnboardingEmail_WhenUserIsNotAMemberOfTheOrganisation_ShouldReturnUserNotFound()
    {
        User user = await AddUserAwaitingSetup();
        User otherOrganisationUser = await AddUserAwaitingSetup();

        ResendOnboardingEmailResult result = await _harness.Service.ResendOnboardingEmail(
            CreateResendCommand(otherOrganisationUser) with
            {
                UserId = user.Id,
            },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<ResendOnboardingEmailError.UserNotFound>();
        await ShouldNotHaveResent(_harness, user);
    }

    [Fact]
    public async Task ResendOnboardingEmail_WhenMembershipIsNotAwaitingSetup_ShouldReturnSetupNotPending()
    {
        User user = await AddUserAwaitingSetup();
        user.FinaliseSetup(_currentTime);
        await Context.SaveChangesAsync(Ct);

        ResendOnboardingEmailResult result = await _harness.Service.ResendOnboardingEmail(
            CreateResendCommand(user),
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<ResendOnboardingEmailError.SetupNotPending>();
        await ShouldNotHaveResent(_harness, user);
    }

    [Fact]
    public async Task ResendOnboardingEmail_WhenUserHasNoOnboardingRecord_ShouldReturnSetupNotPending()
    {
        User user = await AddUserAwaitingSetup();
        await Context
            .UserOnboardingRecords.Where(x => x.ResultingUserId == user.Id)
            .ExecuteDeleteAsync(Ct);

        ResendOnboardingEmailResult result = await _harness.Service.ResendOnboardingEmail(
            CreateResendCommand(user),
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<ResendOnboardingEmailError.SetupNotPending>();
        _harness.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task ResendOnboardingEmail_WhenSetupTokenIsConsumed_ShouldReturnSetupNotPending()
    {
        User user = await AddUserAwaitingSetup();
        user.OnboardingRecord.ShouldNotBeNull().MarkAsConsumed(_currentTime);
        await Context.SaveChangesAsync(Ct);

        ResendOnboardingEmailResult result = await _harness.Service.ResendOnboardingEmail(
            CreateResendCommand(user),
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<ResendOnboardingEmailError.SetupNotPending>();
        await ShouldNotHaveResent(_harness, user);
    }

    [Fact]
    public async Task ResendOnboardingEmail_WhenSetupIsInProgress_ShouldReturnSetupNotPending()
    {
        User user = await AddUserAwaitingSetup();
        await Context
            .UserOnboardingRecords.Where(x => x.ResultingUserId == user.Id)
            .ExecuteUpdateAsync(
                x =>
                    x.SetProperty(
                        r => r.ConsumptionState,
                        UserOnboardingRecord.SetupTokenConsumptionState.InProgress
                    ),
                Ct
            );

        ResendOnboardingEmailResult result = await _harness.Service.ResendOnboardingEmail(
            CreateResendCommand(user),
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<ResendOnboardingEmailError.SetupNotPending>();
        await ShouldNotHaveResent(_harness, user);
    }

    [Fact]
    public async Task ResendOnboardingEmail_ShouldNotSendTheEmailWithTheRequestsCancellationToken()
    {
        User user = await AddUserAwaitingSetup();
        using var request = new CancellationTokenSource();

        await _harness.Service.ResendOnboardingEmail(CreateResendCommand(user), request.Token);

        await _harness
            .Emails.Mock.Received(1)
            .SendEmail(Arg.Any<SendEmailCommand>(), CancellationToken.None);
    }

    [Fact]
    public async Task ResendOnboardingEmail_WhenEmailFailsToSend_ShouldReturnEmailNotSentAndAllowRetry()
    {
        User user = await AddUserAwaitingSetup();
        var harness = GetTestHarness();
        harness
            .Emails.Mock.SendEmail(Arg.Any<SendEmailCommand>(), Arg.Any<CancellationToken>())
            .Returns(
                Task.FromException(new InvalidOperationException("Queue unavailable.")),
                Task.CompletedTask
            );

        ResendOnboardingEmailResult failed = await harness.Service.ResendOnboardingEmail(
            CreateResendCommand(user),
            Ct
        );
        ResendOnboardingEmailResult retried = await harness.Service.ResendOnboardingEmail(
            CreateResendCommand(user),
            Ct
        );

        failed.ShouldBeError().ShouldBeOfType<ResendOnboardingEmailError.EmailNotSent>();
        retried.ShouldBeSuccess();
    }

    [Fact]
    public async Task ResendOnboardingEmail_ShouldNotCommitWithTheRequestsCancellationToken()
    {
        User user = await AddUserAwaitingSetup();
        using var request = new CancellationTokenSource();
        var interceptor = new TransactionInterceptor();
        await using AppDbContext context = Fixture.CreateContext(interceptor);

        await GetTestHarness(context)
            .Service.ResendOnboardingEmail(CreateResendCommand(user), request.Token);

        interceptor.CommitToken.ShouldBe(CancellationToken.None);
    }

    [Fact]
    public async Task ResendOnboardingEmail_WhenAnotherResendWinsTheRace_ShouldSucceedWithoutSendingAgain()
    {
        User user = await AddUserAwaitingSetup();
        ResendOnboardingEmailCommandDto command = CreateResendCommand(user);
        var interceptor = new TransactionInterceptor
        {
            BeforeStart = async () =>
                (await _harness.Service.ResendOnboardingEmail(command, Ct)).ShouldBeSuccess(),
        };
        await using AppDbContext context = Fixture.CreateContext(interceptor);
        var harness = GetTestHarness(context);

        ResendOnboardingEmailResult result = await harness.Service.ResendOnboardingEmail(
            command,
            Ct
        );

        result.ShouldBeSuccess();
        _harness.Emails.Sent.ShouldHaveSingleItem();
        harness.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task ResendOnboardingEmail_WhenSetupWinsTheRace_ShouldReturnSetupNotPending()
    {
        User user = await AddUserAwaitingSetup();
        var interceptor = new TransactionInterceptor
        {
            BeforeStart = () =>
                Context
                    .UserOnboardingRecords.Where(x => x.ResultingUserId == user.Id)
                    .ExecuteUpdateAsync(
                        x =>
                            x.SetProperty(
                                r => r.ConsumptionState,
                                UserOnboardingRecord.SetupTokenConsumptionState.InProgress
                            ),
                        Ct
                    ),
        };
        await using AppDbContext context = Fixture.CreateContext(interceptor);
        var harness = GetTestHarness(context);

        ResendOnboardingEmailResult result = await harness.Service.ResendOnboardingEmail(
            CreateResendCommand(user),
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<ResendOnboardingEmailError.SetupNotPending>();
        await ShouldNotHaveResent(harness, user);
    }

    private sealed class TransactionInterceptor : DbTransactionInterceptor
    {
        public Func<Task>? BeforeStart { get; init; }
        public CancellationToken? CommitToken { get; private set; }

        public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
            DbConnection connection,
            TransactionStartingEventData eventData,
            InterceptionResult<DbTransaction> result,
            CancellationToken cancellationToken = default
        )
        {
            if (BeforeStart is not null)
            {
                await BeforeStart();
            }
            return result;
        }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        )
        {
            CommitToken = cancellationToken;
            return ValueTask.FromResult(result);
        }
    }

    private IServiceTestHarness<IUserAdministrationService> GetTestHarness(
        AppDbContext? context = null
    )
    {
        var harness = new ServiceTestHarness<IUserAdministrationService>(context ?? Context)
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

    private async Task<User> AddUserAwaitingSetup(
        OnboardingFlow onboardingFlow = OnboardingFlow.Invite
    )
    {
        OnboardUserCommandDto details = await GenerateValidOnboardingCommand();
        return await AddEntity(
            User.CreateInitialisedUser(
                new()
                {
                    OnboardingFlow = onboardingFlow,
                    CognitoUsername = CognitoUsername.GenerateNew(),
                    FullName = details.FullName,
                    WorkEmail = $"{Guid.NewGuid()}@email.com",
                    WorkTelephone = details.ContactNumber,
                    OrganisationId = details.OrganisationId,
                    CurrentUserId = _creator.Id,
                    Now = _currentTime.AddDays(-1),
                }
            ),
            Ct
        );
    }

    private static ResendOnboardingEmailCommandDto CreateResendCommand(User user) =>
        new()
        {
            UserId = user.Id,
            OrganisationId = user.UserOrgMemberships.ShouldHaveSingleItem().OrganisationId,
        };

    private async Task<(IEmail Email, Uri ExpectedLink)> ResendAndGetEmail(
        OnboardingFlow onboardingFlow
    )
    {
        _setupLinkCreator
            .GetSetupLink(Arg.Any<Guid>())
            .Returns(callInfo => CreateTestLink(callInfo.Arg<Guid>()));
        User user = await AddUserAwaitingSetup(onboardingFlow);
        ResendOnboardingEmailCommandDto command = CreateResendCommand(user);

        ResendOnboardingEmailResult result = await _harness.Service.ResendOnboardingEmail(
            command,
            Ct
        );

        result.ShouldBeSuccess();
        SendEmailCommand sent = _harness.Emails.SentCommands.ShouldHaveSingleItem();
        sent.PersonIdentifier.ShouldBe(user.CognitoUsername);
        sent.RecipientAddress.ShouldBe(user.WorkEmail);
        sent.RelatedEntity.ShouldBe(
            new EmailRelatedEntity(EmailRelatedEntityType.Organisation, command.OrganisationId)
        );
        UserOnboardingRecord newRecord = await GetOnboardingRecord(user);
        return (sent.Email, CreateTestLink(newRecord.SetupToken));
    }

    private static Uri CreateTestLink(Guid setupToken) => new($"https://example.com/{setupToken}");

    private Task<UserOnboardingRecord> GetOnboardingRecord(User user) =>
        _harness
            .GetClearedContext()
            .UserOnboardingRecords.SingleAsync(x => x.ResultingUserId == user.Id, Ct);

    private async Task ShouldNotHaveResent(
        IServiceTestHarness<IUserAdministrationService> harness,
        User user
    )
    {
        harness.Emails.Sent.ShouldBeEmpty();
        UserOnboardingRecord record = await GetOnboardingRecord(user);
        record.SetupToken.ShouldBe(user.OnboardingRecord.ShouldNotBeNull().SetupToken);
    }
}
