using System.Data.Common;
using System.Diagnostics;
using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;
using Bogus;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.Authentication.SecurityNotification;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Hosting;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Users;
using UKPS.Api.Application.Users.Dtos;
using UKPS.Api.Application.Users.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Application.Common;
using UKPS.Api.Tests.Utilities.AssertionHelpers;
using UKPS.Api.Tests.Utilities.Data;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;
using GetUserInformationAdminViewResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Users.Dtos.UserInformationAdminViewDto,
    UKPS.Api.Application.Users.Errors.GetUsersError
>;
using GetUserInformationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Users.Dtos.UserInformationDto,
    UKPS.Api.Application.Users.Errors.GetUsersError
>;
using GetUsersResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Common.PaginatedResponseDto<UKPS.Api.Application.Users.Dtos.UserListItemDto>,
    UKPS.Api.Application.Users.Errors.GetUsersError
>;
using SortDirection = UKPS.Api.Application.Common.SortDirection;

namespace UKPS.Api.Tests.Application.Users;

[Collection(DatabaseCollection.Name)]
public class UserServiceTests : DatabaseTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly OrganisationFaker _organisationFaker = new();
    private readonly UserFaker _userFaker = new();
    private readonly Faker<MockUser> _mockUserFaker =
        new MockAmazonCognitoIdentityProvider.MockUserFaker();
    private readonly UserOrgMembershipFaker _userOrgMembershipFaker = new();
    private readonly UpdateUserDetailsCommandFaker _updateUserDetailsCommandFaker = new();
    private IServiceTestHarness<IUserService> _harness;
    private IUserService Service => _harness.Service;
    private readonly IEmailVerificationLinkCreator _mockEmailVerificationLinkCreator =
        Substitute.For<IEmailVerificationLinkCreator>();
    private readonly ISignInLinkCreator _mockSignInLinkCreator =
        Substitute.For<ISignInLinkCreator>();
    private const string StepUpToken = "the-token";
    private readonly IReauthenticationService _mockReauthenticationService =
        Substitute.For<IReauthenticationService>();

    private readonly DateTime _currentDateTime = new DateTime(
        2003,
        4,
        12,
        12,
        12,
        44,
        DateTimeKind.Utc
    );

    private static readonly TimeSpan _pendingEmailTimeout = TimeSpan.FromMinutes(30);

    // Mirrors the labels shown by the frontend (userLabels.ts), which Role and Status sort by.
    private static readonly Dictionary<UserRole, string> _roleLabels = new()
    {
        [UserRole.Champion] = "Champion user",
        [UserRole.Standard] = "Standard user",
        [UserRole.Super] = "Super user",
    };

    private static readonly Dictionary<UserOrgStatus, string> _statusLabels = new()
    {
        [UserOrgStatus.Active] = "Active",
        [UserOrgStatus.AwaitingSetup] = "Pending",
        [UserOrgStatus.Deactivated] = "Deactivated",
        [UserOrgStatus.Inactive] = "Inactive",
        [UserOrgStatus.Rejected] = "Rejected",
        [UserOrgStatus.RequestedAccess] = "Requested",
        [UserOrgStatus.Removed] = "Removed",
    };

    private readonly GetUsersQueryDto _getAllUserQuery = new GetUsersQueryDto() { PageSize = 1000 };
    private readonly Faker _faker = new Faker();
    private readonly IReadOnlyCollection<UserRegistrationRequest> _userRegistrationRequests;
    private readonly IReadOnlyCollection<User> _seededUsers;

    private IEnumerable<User> ViewableUsers => _seededUsers;
    private IEnumerable<UserOrgMembership> SeededMemberships =>
        _seededUsers.SelectMany(x => x.UserOrgMemberships!);
    private IEnumerable<UserOrgMembership> ViewableMemberships => SeededMemberships;
    private int TotalExpectedValues =>
        ViewableMemberships.Count() + _userRegistrationRequests.Count(x => x.RejectedAt is null);

    public UserServiceTests(PostgresFixture fixture)
        : base(fixture)
    {
        Randomizer.Seed = new Random(342);

        _mockReauthenticationService
            .TryConsumeStepUpToken(StepUpToken, Arg.Any<CancellationToken>())
            .Returns(
                new ConsumedStepUpToken(
                    userId: 1,
                    tokenHash: "hash",
                    expiresAt: _currentDateTime.AddMinutes(5),
                    tokensValidAfter: null
                )
            );
        _harness = new ServiceTestHarness<IUserService>(Context)
            .UpdateCurrentTime(_currentDateTime)
            .ConfigureServices(services =>
            {
                services
                    .AddOptions<AccountRecoveryOptions>()
                    .Configure(options =>
                        options.PendingEmailChangeTimeoutSeconds = (int)
                            _pendingEmailTimeout.TotalSeconds
                    );
                return services
                    .AddSingleton(_mockEmailVerificationLinkCreator)
                    .AddSingleton(_mockSignInLinkCreator)
                    .AddSingleton(_mockReauthenticationService);
            });

        var organisations = _organisationFaker.Generate(3);
        var userFaker = new UserFaker().RuleFor(
            x => x.UserOrgMemberships,
            (f, u) =>
            {
                return f.PickRandom(
                        organisations,
                        f.Random.Int(min: 1, max: Math.Min(3, organisations.Count))
                    )
                    .Select(o =>
                        _userOrgMembershipFaker.RuleFor(x => x.Organisation, _ => o).Generate()
                    )
                    .ToArray();
            }
        );
        _userRegistrationRequests = new UserRegistrationRequestFaker()
            .RuleFor(x => x.Organisation, f => f.PickRandom(organisations))
            .Generate(20);
        _seededUsers = userFaker.Generate(50);
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await AddEntities(_seededUsers, TestContext.Current.CancellationToken);
        await AddEntities(_userRegistrationRequests, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task GetCurrentUser_ShouldReturnTheDetailsForTheCurrentUser()
    {
        foreach (var _ in Enumerable.Range(0, 10))
        {
            User currentUser = _faker.PickRandom(ViewableUsers);
            UserOrgMembership currentUserMembership = _faker.PickRandom(
                currentUser.UserOrgMemberships
            );
            _harness.UpdateCurrentUser(x =>
                x with
                {
                    OrganisationId = currentUserMembership.OrganisationId,
                    UserRole = currentUserMembership.UserRole,
                    Email = currentUser.WorkEmail,
                    CognitoUsername = currentUser.CognitoUsername,
                }
            );
            CurrentUserInformationDto result = await Service.GetCurrentUser(
                TestContext.Current.CancellationToken
            );
            result.ShouldBe(
                new CurrentUserInformationDto()
                {
                    UserId = currentUser.Id,
                    FullName = currentUser.FullName,
                    WorkEmail = currentUser.WorkEmail,
                    WorkTelephone = currentUser.WorkTelephone ?? string.Empty,
                    OrganisationMembershipId = currentUserMembership.Id,
                    OrganisationId = currentUserMembership.OrganisationId,
                    OrganisationName = currentUserMembership.Organisation!.OrganisationName,
                    OrganisationType = currentUserMembership.Organisation.OrganisationType,
                    UserRole = currentUserMembership.UserRole,
                    Status = currentUserMembership.Status.ConvertToUserOrgStatus(),
                    HasMultipleOrganisations = currentUser.HasMultipleSelectableOrganisations(),
                    MfaInformation = MfaInformationDto.UnknownInformation(),
                    AllowedPharmaceuticalEntity = currentUserMembership
                        .Organisation
                        .AllowedPharmaceuticalEntity,
                    Actions = result.Actions, // Actions are ignored for this test
                }
            );
        }
    }

    [Fact]
    public async Task GetCurrentUser_ShouldReturnTheRoleAndEmailFromTheSessionClaims()
    {
        (User user, UserOrgMembership[] memberships) = await AddUserWithManyMemberships(
            1,
            organisationStatus: UserOrgStatus.Active
        );
        UserRole claimRole =
            memberships[0].UserRole == UserRole.Champion ? UserRole.Standard : UserRole.Champion;
        const string claimEmail = "claim.email@example.com";
        _harness.UpdateCurrentUser(x =>
            x with
            {
                OrganisationId = memberships[0].OrganisationId,
                UserRole = claimRole,
                Email = claimEmail,
                CognitoUsername = user.CognitoUsername,
            }
        );

        CurrentUserInformationDto result = await Service.GetCurrentUser(
            TestContext.Current.CancellationToken
        );

        result.UserRole.ShouldBe(claimRole);
        result.WorkEmail.ShouldBe(claimEmail);
    }

    [Theory]
    [InlineData(
        "SMS_MFA",
        typeof(MfaInformationDto.AuthAppMfaInformationNotEnabled),
        typeof(MfaInformationDto.SmsMfaInformationSet)
    )]
    [InlineData(
        "SOFTWARE_TOKEN_MFA",
        typeof(MfaInformationDto.AuthAppMfaInformationSet),
        typeof(MfaInformationDto.SmsMfaInformationNotEnabled)
    )]
    public async Task GetCurrentUser_ShouldFallbackToPreferredMfaSetting_WhenUserMfaSettingListIsEmpty(
        string preferredMfaSetting,
        Type expectedAuthApp,
        Type expectedSms
    )
    {
        User currentUser = _faker.PickRandom(ViewableUsers);
        UserOrgMembership currentUserMembership = _faker.PickRandom(currentUser.UserOrgMemberships);
        _harness.UpdateCurrentUser(x =>
            x with
            {
                OrganisationId = currentUserMembership.OrganisationId,
                UserRole = currentUserMembership.UserRole,
                Email = currentUser.WorkEmail,
                CognitoUsername = currentUser.CognitoUsername,
            }
        );

        _harness
            .Cognito.Mock.AdminGetUserAsync(
                Arg.Is<AdminGetUserRequest>(r => r.Username == currentUser.CognitoUsername.Value),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Task.FromResult(
                    new AdminGetUserResponse
                    {
                        Username = currentUser.CognitoUsername.Value,
                        UserAttributes = [],
                        UserMFASettingList = [],
                        PreferredMfaSetting = preferredMfaSetting,
                    }
                )
            );

        CurrentUserInformationDto result = await Service.GetCurrentUser(Ct);

        result.MfaInformation.AuthApp.ShouldBeOfType(expectedAuthApp);
        result.MfaInformation.Sms.ShouldBeOfType(expectedSms);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public async Task GetCurrentUser_ShouldReturnWhetherTheUserHasMultipleOrganisations(
        int numberOfMemberships,
        bool expected
    )
    {
        (User user, UserOrgMembership[] memberships) = await AddUserWithManyMemberships(
            numberOfMemberships,
            organisationStatus: UserOrgStatus.Active
        );
        _harness.UpdateCurrentUser(x =>
            x with
            {
                OrganisationId = memberships[0].OrganisationId,
                Email = user.WorkEmail,
                CognitoUsername = user.CognitoUsername,
            }
        );

        CurrentUserInformationDto result = await Service.GetCurrentUser(
            TestContext.Current.CancellationToken
        );

        result.HasMultipleOrganisations.ShouldBe(expected);
    }

    [Fact]
    public async Task GetCurrentUser_ShouldNotCountOrganisationsThatCannotBeSelected()
    {
        (User user, UserOrgMembership[] memberships) = await AddUserWithManyMemberships(
            2,
            organisationStatus: UserOrgStatus.Active
        );
        await Context
            .Organisations.Where(x => x.Id == memberships[1].OrganisationId)
            .ExecuteUpdateAsync(
                x => x.SetProperty(o => o.Status, UserOrgStatus.Inactive),
                TestContext.Current.CancellationToken
            );
        _harness.UpdateCurrentUser(x =>
            x with
            {
                OrganisationId = memberships[0].OrganisationId,
                Email = user.WorkEmail,
                CognitoUsername = user.CognitoUsername,
            }
        );

        CurrentUserInformationDto result = await Service.GetCurrentUser(
            TestContext.Current.CancellationToken
        );

        result.HasMultipleOrganisations.ShouldBeFalse();
    }

    [Fact]
    public async Task GetCurrentUser_WhenPendingEmailHasTimedOut_ShouldNotReturnPendingEmail()
    {
        User currentUser = await CreateExistingCurrentUser();
        _ = await RequestEmailUpdate(currentUser);
        AdvanceTimeToPendingEmailTimeout();

        var userInformation = await Service.GetCurrentUser(TestContext.Current.CancellationToken);

        userInformation.PendingWorkEmail.ShouldBeNull();
    }

    [Theory]
    [InlineData(UserRole.Super)]
    [InlineData(UserRole.Champion)]
    [InlineData(UserRole.Standard)]
    public async Task GetCurrentUser_OnlyOffersManagingOwnDetails(UserRole role)
    {
        (User user, UserOrgMembership[] memberships) = await AddUserWithManyMemberships(
            1,
            organisationStatus: UserOrgStatus.Active
        );
        _harness.UpdateCurrentUser(x =>
            x with
            {
                OrganisationId = memberships[0].OrganisationId,
                UserRole = role,
                CognitoUsername = user.CognitoUsername,
            }
        );

        CurrentUserInformationDto result = await Service.GetCurrentUser(
            TestContext.Current.CancellationToken
        );

        result.Actions.ShouldBe([UserMembershipAction.ManageUserDetails]);
    }

    [Fact]
    public async Task GetUsers_WhenThereAreMultipleMembershipRequests_ShouldGetTheLatestOne()
    {
        var userEmail = "example563@email.com";
        var organisation = await AddEntity(
            _organisationFaker.Generate(),
            TestContext.Current.CancellationToken
        );
        var faker = new UserRegistrationRequestFaker()
            .RuleFor(x => x.Organisation, _ => organisation)
            .RuleFor(x => x.WorkEmail, _ => userEmail)
            .RuleFor(x => x.RejectedAt, _ => null)
            .RuleFor(x => x.RejectedByUserId, _ => null);
        var registrationRequests = await AddEntities(
            faker.Generate(5),
            TestContext.Current.CancellationToken
        );
        var latestRequest = registrationRequests.OrderBy(x => x.CreatedAt).Last();
        GetUsersResult result = await Service.GetUsers(
            new GetUsersQueryDto() { OrganisationId = organisation.Id },
            TestContext.Current.CancellationToken
        );
        var data = result.ShouldBeSuccess();
        data.Items.ShouldHaveSingleItem().RegistrationRequestId.ShouldBe(latestRequest.Id);
    }

    [Fact]
    public async Task GetUsers_WhenThereIsARejectedMembershipRequest_ShouldNotShowThatRequestAsAUser()
    {
        var organisation = await AddEntity(
            _organisationFaker.Generate(),
            TestContext.Current.CancellationToken
        );
        var faker = new UserRegistrationRequestFaker()
            .RuleFor(x => x.Organisation, _ => organisation)
            .FinishWith(
                (f, x) =>
                    x.Reject(
                        _userFaker.Generate(),
                        DateTime.SpecifyKind(f.Date.Past(), DateTimeKind.Utc)
                    )
            );
        await AddEntity(faker.Generate(), TestContext.Current.CancellationToken);

        GetUsersResult result = await Service.GetUsers(
            new GetUsersQueryDto() { OrganisationId = organisation.Id },
            TestContext.Current.CancellationToken
        );
        var data = result.ShouldBeSuccess();
        data.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetUsers_WhenThereIsAnApprovedMembershipRequest_ShouldNotShowThatRequestAsAUser()
    {
        var organisation = await AddEntity(
            _organisationFaker.Generate(),
            TestContext.Current.CancellationToken
        );
        var faker = new UserRegistrationRequestFaker()
            .RuleFor(x => x.Organisation, _ => organisation)
            .FinishWith(
                (f, x) =>
                    x.Approve(
                        _userFaker.Generate(),
                        DateTime.SpecifyKind(f.Date.Past(), DateTimeKind.Utc)
                    )
            );
        await AddEntity(faker.Generate(), TestContext.Current.CancellationToken);

        GetUsersResult result = await Service.GetUsers(
            new GetUsersQueryDto() { OrganisationId = organisation.Id },
            TestContext.Current.CancellationToken
        );
        var data = result.ShouldBeSuccess();
        data.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetUsers_ReturnsUserWaitingForAccessToBeGranted()
    {
        GetUsersResult result = await Service.GetUsers(
            _getAllUserQuery,
            TestContext.Current.CancellationToken
        );

        var data = result.ShouldBeSuccess();
        data.Items.ShouldContain(x => x.Status == UserOrgStatus.RequestedAccess);
    }

    [Fact]
    public async Task GetUsers_ReturnsOrganisationNotFoundError_WhenOrganisationDoesNotExist()
    {
        GetUsersResult result = await Service.GetUsers(
            CreateGetUsersQuery(organisationId: 99),
            TestContext.Current.CancellationToken
        );

        result.IsErr.ShouldBeTrue();
        GetUsersError.OrganisationNotFound notFound =
            result.Error.ShouldBeOfType<GetUsersError.OrganisationNotFound>();
        notFound.OrganisationId.ShouldBe(99);
    }

    [Fact]
    public async Task GetUsers_ReturnsEmptyPage_WhenOrganisationHasNoUsers()
    {
        var emptyOrg = await AddEntity(
            _organisationFaker.Generate(),
            TestContext.Current.CancellationToken
        );

        GetUsersResult result = await Service.GetUsers(
            CreateGetUsersQuery() with
            {
                OrganisationId = emptyOrg.Id,
            },
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto> dto = result.ShouldBeSuccess();

        dto.Items.ShouldBeEmpty();
        dto.TotalCount.ShouldBe(0);
    }

    [Fact]
    public async Task GetUsers_WhenSortParametersNotSet_ShouldDefaultToSortingByLastActiveDescending()
    {
        GetUsersResult result = await Service.GetUsers(
            new GetUsersQueryDto(),
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto> dto = result.ShouldBeSuccess();
        var lastActiveValues = dto.Items.Select(x => x.LastActive).ToArray();
        lastActiveValues.ShouldBeInOrder(Shouldly.SortDirection.Descending);
    }

    [Fact]
    public async Task GetUsers_WhenSortingByLastActive_NoValueSetIsTreatedAsALowValue()
    {
        GetUsersResult result = await Service.GetUsers(
            _getAllUserQuery with
            {
                SortBy = GetUsersQuerySortValue.LastActive,
                SortDirection = SortDirection.Ascending,
                PageSize = 1000,
            },
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto> dto = result.ShouldBeSuccess();
        int greatestIndexOfTheUsersWhereLastActiveIsNull = dto
            .Items.Enumerate()
            .Where(x => !x.Value.LastActive.HasValue)
            .Max(x => x.Index);
        int minIndexOfTheUsersWhereLastActiveIsSet = dto
            .Items.Enumerate()
            .Where(x => x.Value.LastActive.HasValue)
            .Min(x => x.Index);
        greatestIndexOfTheUsersWhereLastActiveIsNull.ShouldBeLessThan(
            minIndexOfTheUsersWhereLastActiveIsSet
        );
    }

    [Fact]
    public async Task GetUsers_WhenThereAreTwoMembershipRequestsForTwoDifferenceOrganisations_ShouldShowBothMembershipRequests()
    {
        var email = "example@email.com";
        var userMembershipRequests = new UserRegistrationRequestFaker()
            .RuleFor(x => x.Organisation, _ => _organisationFaker.Generate())
            .RuleFor(x => x.WorkEmail, _ => email)
            .Generate(2);
        await AddEntities(userMembershipRequests, TestContext.Current.CancellationToken);

        foreach (var item in userMembershipRequests)
        {
            GetUsersResult result = await Service.GetUsers(
                new GetUsersQueryDto() { OrganisationId = item.OrganisationId },
                TestContext.Current.CancellationToken
            );
            PaginatedResponseDto<UserListItemDto> data = result.ShouldBeSuccess();
            data.Items.ShouldHaveSingleItem().RegistrationRequestId.ShouldBe(item.Id);
        }
    }

    [Fact]
    public async Task GetUsers_WhenLatestMembershipRequestIsRejected_ShouldReturnNoUsersRelatedToThatMembershipRequest()
    {
        var email = "example@email.com";
        var referenceDateTime = new DateTime(2023, 4, 4, 12, 45, 0, DateTimeKind.Utc);
        var organisation = _organisationFaker.Generate();
        var userMembershipRequestsFaker = new UserRegistrationRequestFaker()
            .RuleFor(x => x.WorkEmail, _ => email)
            .RuleFor(x => x.Organisation, _ => organisation);
        var membershipRequestA = userMembershipRequestsFaker
            .RuleFor(x => x.CreatedAt, referenceDateTime.AddHours(-2))
            .Generate();
        var membershipRequestB = userMembershipRequestsFaker
            .RuleFor(x => x.CreatedAt, referenceDateTime.AddHours(-1))
            .RuleFor(x => x.RejectedAt, _ => referenceDateTime.AddHours(-0.5))
            .RuleFor(x => x.RejectedByUser, _ => _userFaker.Generate())
            .Generate();
        await AddEntities(
            [membershipRequestA, membershipRequestB],
            TestContext.Current.CancellationToken
        );
        GetUsersResult result = await Service.GetUsers(
            new GetUsersQueryDto() { OrganisationId = organisation.Id },
            TestContext.Current.CancellationToken
        );
        result.ShouldBeSuccess().Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetUsers_WhenSortParametersSet_ShouldSortBySpecifiedField()
    {
        var getterLookup = new Dictionary<GetUsersQuerySortValue, Func<UserListItemDto, object?>>()
        {
            { GetUsersQuerySortValue.LastActive, x => x.LastActive },
            { GetUsersQuerySortValue.Email, x => x.EmailAddress },
            { GetUsersQuerySortValue.Role, x => _roleLabels[x.Role] },
            { GetUsersQuerySortValue.Status, x => _statusLabels[x.Status] },
        };

        foreach (var sortableValue in Enum.GetValues<GetUsersQuerySortValue>())
        {
            var getter = getterLookup.TryGetValue(sortableValue, out var g)
                ? g
                : throw new InvalidOperationException($"No getter defined for {sortableValue}");

            // The test database sorts text by byte value, so emails are compared ordinally.
            IComparer<object?>? comparer =
                sortableValue == GetUsersQuerySortValue.Email
                    ? Comparer<object?>.Create(
                        (a, b) => string.CompareOrdinal((string?)a, (string?)b)
                    )
                    : null;
            var baseQuery = _getAllUserQuery with { SortBy = sortableValue };

            GetUsersResult resultAsc = await Service.GetUsers(
                baseQuery with
                {
                    SortDirection = SortDirection.Ascending,
                },
                TestContext.Current.CancellationToken
            );
            var dataAsc = resultAsc.ShouldBeSuccess();
            dataAsc
                .Items.Select(getter)
                .ShouldBeInOrder(Shouldly.SortDirection.Ascending, comparer);

            GetUsersResult resultDesc = await Service.GetUsers(
                baseQuery with
                {
                    SortDirection = SortDirection.Descending,
                },
                TestContext.Current.CancellationToken
            );
            var dataDesc = resultDesc.ShouldBeSuccess();
            dataDesc
                .Items.Select(getter)
                .ShouldBeInOrder(Shouldly.SortDirection.Descending, comparer);
        }
    }

    [Fact]
    public async Task GetUsers_MapsUserMembershipFields_WhenUsersExist()
    {
        var userFaker = new UserFaker().RuleFor(
            x => x.UserOrgMemberships,
            (f, u) =>
            {
                return _userOrgMembershipFaker
                    .RuleFor(x => x.Organisation, _ => _organisationFaker.Generate())
                    .Generate(1)
                    .ToArray();
            }
        );
        var user = await AddEntity(userFaker.Generate(), TestContext.Current.CancellationToken);
        var userMembership = user.UserOrgMemberships!.Single();
        GetUsersResult result = await Service.GetUsers(
            _getAllUserQuery,
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto> dto = result.ShouldBeSuccess();

        dto.ShouldNotBeNull();
        UserListItemDto item = dto.Items.Single(x => x.UserId == userMembership.UserId);
        item.UserId.ShouldBe(userMembership.UserId);
        item.EmailAddress.ShouldBe(userMembership.User!.WorkEmail);
        item.Role.ShouldBe(userMembership.UserRole);
        item.Status.ShouldBe(userMembership.Status.ConvertToUserOrgStatus());

        if (userMembership.User.LastActive.HasValue)
        {
            item.LastActive.HasValue.ShouldBeTrue();
            item.LastActive.Value.ShouldBe(
                userMembership.User.LastActive.Value,
                TimeSpan.FromMicroseconds(1)
            );
        }
    }

    [Fact]
    public async Task GetUsers_FiltersByMultipleStatuses_WhenStatusesProvided()
    {
        UserOrgStatus[] filterStatuses = [UserOrgStatus.Active, UserOrgStatus.Inactive];
        GetUsersResult result = await Service.GetUsers(
            CreateGetUsersQuery(status: [UserOrgStatus.Active, UserOrgStatus.Inactive]),
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto>? dto = result.ShouldBeSuccess();
        var statuses = dto.Items.Select(i => i.Status);
        statuses.ShouldOnlyContain(filterStatuses);
        statuses.ShouldContainSet(filterStatuses);
    }

    [Fact]
    public async Task GetUsers_ExcludesRejectedUsers_ByDefault()
    {
        GetUsersResult result = await Service.GetUsers(
            _getAllUserQuery,
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto>? dto = result.ShouldBeSuccess();
        dto.Items.ShouldAllBe(i => i.Status != UserOrgStatus.Rejected);
    }

    [Fact]
    public async Task GetUsers_ExcludesRejectedUsers_EvenWhenExplicitlyRequested()
    {
        GetUsersResult result = await Service.GetUsers(
            _getAllUserQuery with
            {
                Status = [UserOrgStatus.Rejected],
            },
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto>? dto = result.ShouldBeSuccess();
        dto.Items.ShouldBeEmpty();
        dto.TotalCount.ShouldBe(0);
    }

    [Fact]
    public async Task GetUsers_FiltersByMultipleRoles_WhenRolesProvided()
    {
        UserRole[] roleFilter = [UserRole.Champion, UserRole.Super];
        GetUsersResult result = await Service.GetUsers(
            CreateGetUsersQuery(role: roleFilter),
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto>? dto = result.ShouldBeSuccess();
        var roles = dto.Items.Select(x => x.Role);
        roles.ShouldOnlyContain(roleFilter);
        roles.ShouldContainSet(roleFilter);
    }

    [Fact]
    public async Task GetUsers_FiltersByPartialEmail_WhenEmailProvided()
    {
        var sampleMembership = _faker.PickRandom(ViewableMemberships);
        var email = sampleMembership.User!.WorkEmail;
        var randomSubString = _faker.GetRandomSubString(email, minLength: 2);
        var randomlyCapitalised = _faker.GetRandomlyCapitalisedString(randomSubString);

        GetUsersResult result = await Service.GetUsers(
            new() { Email = randomlyCapitalised, PageSize = 1000 },
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto>? dto = result.ShouldBeSuccess();
        dto.Items.ShouldContain(x => x.UserId == sampleMembership.User.Id);
        dto.Items.ShouldAllBe(x =>
            x.EmailAddress.Contains(randomlyCapitalised, StringComparison.OrdinalIgnoreCase)
        );
    }

    [Fact]
    public async Task GetUsers_TreatsLikeWildcardsLiterally_WhenEmailContainsPercentOrUnderscore()
    {
        Organisation organisation = _organisationFaker.Generate();
        string[] emails = ["100%off@example.com", "jane_doe@example.com", "john.smith@example.com"];
        var data = emails.Select(e =>
        {
            var user = new UserFaker().RuleFor(x => x.WorkEmail, _ => e).Generate();
            var membership = _userOrgMembershipFaker.Generate();
            membership.User = user;
            membership.Organisation = organisation;
            return membership;
        });
        Context.UserOrgMemberships.AddRange(data);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        GetUsersResult result = await Service.GetUsers(
            CreateGetUsersQuery(organisationId: organisation.Id, email: "100%off"),
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto>? dto = result.ShouldBeSuccess();
        UserListItemDto item = dto.Items.ShouldHaveSingleItem();
        item.EmailAddress.ShouldBe("100%off@example.com");
    }

    [Fact]
    public async Task GetUsers_FiltersByLastActiveRange_WhenBothBoundsProvided()
    {
        var sampleUsers = _faker
            .PickRandom(ViewableUsers.Where(x => x.LastActive.HasValue), 3)
            .OrderBy(x => x.LastActive)
            .ToArray();
        var (beforeUser, inRangeUser, afterUser) = (sampleUsers[0], sampleUsers[1], sampleUsers[2]);
        GetUsersResult result = await Service.GetUsers(
            _getAllUserQuery with
            {
                LastActiveFrom = new DateTimeOffset(
                    beforeUser.LastActive!.Value.AddSeconds(1),
                    TimeSpan.Zero
                ),
                LastActiveTo = new DateTimeOffset(
                    afterUser.LastActive!.Value.AddSeconds(-1),
                    TimeSpan.Zero
                ),
            },
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto>? dto = result.ShouldBeSuccess();
        var ids = dto.Items.Select(x => x.UserId).ToHashSet();
        ids.ShouldNotContain(beforeUser.Id);
        ids.ShouldContain(inRangeUser.Id);
        ids.ShouldNotContain(afterUser.Id);
    }

    [Fact]
    public async Task GetUsers_FiltersByLastActiveFrom_WhenOnlyFromProvided()
    {
        var sampleUsers = _faker
            .PickRandom(ViewableUsers.Where(x => x.LastActive.HasValue), 2)
            .OrderBy(x => x.LastActive)
            .ToArray();
        var (beforeUser, inRangeUser) = (sampleUsers[0], sampleUsers[1]);
        GetUsersResult result = await Service.GetUsers(
            _getAllUserQuery with
            {
                LastActiveFrom = new DateTimeOffset(
                    beforeUser.LastActive!.Value.AddSeconds(1),
                    TimeSpan.Zero
                ),
            },
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto>? dto = result.ShouldBeSuccess();
        var ids = dto.Items.Select(x => x.UserId).ToHashSet();
        ids.ShouldNotContain(beforeUser.Id);
        ids.ShouldContain(inRangeUser.Id);
    }

    [Fact]
    public async Task GetUsers_FiltersByLastActiveTo_WhenOnlyToProvided()
    {
        var sampleUsers = _faker
            .PickRandom(ViewableUsers.Where(x => x.LastActive.HasValue), 2)
            .OrderBy(x => x.LastActive)
            .ToArray();
        var (inRangeUser, afterUser) = (sampleUsers[0], sampleUsers[1]);
        GetUsersResult result = await Service.GetUsers(
            _getAllUserQuery with
            {
                LastActiveTo = new DateTimeOffset(
                    afterUser.LastActive!.Value.AddSeconds(-1),
                    TimeSpan.Zero
                ),
            },
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto>? dto = result.ShouldBeSuccess();
        var ids = dto.Items.Select(x => x.UserId).ToHashSet();
        ids.ShouldContain(inRangeUser.Id);
        ids.ShouldNotContain(afterUser.Id);
    }

    [Fact]
    public async Task GetUsers_ExcludesNeverActiveUsers_WhenLastActiveFilterProvided()
    {
        _seededUsers.ShouldContain(
            x => x.LastActive.HasValue,
            "Data set should contain at least one user with LastActive value"
        );

        var sampleUser = _faker.PickRandom(ViewableUsers.Where(x => x.LastActive.HasValue));
        GetUsersResult result = await Service.GetUsers(
            CreateGetUsersQuery(
                lastActiveFrom: new DateTimeOffset(sampleUser.LastActive!.Value, TimeSpan.Zero)
            ),
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto>? dto = result.ShouldBeSuccess();
        dto.Items.ShouldAllBe(x => x.LastActive.HasValue);
    }

    [Fact]
    public async Task GetUsers_Paginates_WhenUsersExist()
    {
        GetUsersResult result = await Service.GetUsers(
            new() { Page = 2, PageSize = 1 },
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto> dto = result.ShouldBeSuccess();
        dto.TotalCount.ShouldBe(TotalExpectedValues);
        dto.Page.ShouldBe(2);
        dto.PageSize.ShouldBe(1);
    }

    [Fact]
    public async Task GetUsers_ReturnsUsersAcrossOrganisations_WhenOrganisationIdIsMissing()
    {
        GetUsersResult result = await Service.GetUsers(
            _getAllUserQuery with
            {
                OrganisationId = null,
            },
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto> dto = result.ShouldBeSuccess();
        dto.Items.SelectMany(i => GetOrganisationIdsFromUserEmails(i.EmailAddress))
            .Distinct()
            .Count()
            .ShouldBeGreaterThan(1);
    }

    [Fact]
    public async Task GetUsers_FiltersByStatus_WhenOrganisationIdIsMissing()
    {
        GetUsersResult withNoFilter = await Service.GetUsers(
            _getAllUserQuery,
            TestContext.Current.CancellationToken
        );
        withNoFilter
            .ShouldBeSuccess()
            .Items.Select(x => x.Status)
            .ShouldContainSet([UserOrgStatus.Inactive, UserOrgStatus.Active]);

        GetUsersResult resultWithFilter = await Service.GetUsers(
            _getAllUserQuery with
            {
                Status = [UserOrgStatus.Inactive],
            },
            TestContext.Current.CancellationToken
        );
        resultWithFilter
            .ShouldBeSuccess()
            .Items.Select(x => x.Status)
            .ShouldOnlyContain([UserOrgStatus.Inactive]);
    }

    [Fact]
    public async Task GetUsers_PageBeyondLastPage_ReturnsEmptyItemsWithCorrectTotalCount()
    {
        var pageSize = 5;
        var lastPage = (int)Math.Ceiling((double)TotalExpectedValues / pageSize) + 1;
        GetUsersResult result = await Service.GetUsers(
            new() { Page = lastPage, PageSize = pageSize },
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto>? dto = result.ShouldBeSuccess();
        dto.Items.ShouldBeEmpty();
        dto.TotalCount.ShouldBe(TotalExpectedValues);
        dto.Page.ShouldBe(lastPage);
    }

    [Fact]
    public async Task GetUsers_UserHasMembershipsInMultipleOrganisations_ReturnsOneRowPerMembership()
    {
        var usersWithMultipleMemberships = ViewableUsers.Where(x =>
            x.UserOrgMemberships!.Count > 1
        );
        var sampleUser = _faker.PickRandom(usersWithMultipleMemberships);

        GetUsersResult result = await Service.GetUsers(
            _getAllUserQuery,
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto> dto = result.ShouldBeSuccess();
        var relevantEntries = dto.Items.Where(x => x.UserId == sampleUser.Id);
        relevantEntries.Count().ShouldBe(sampleUser.UserOrgMemberships!.Count);
    }

    [Theory]
    [InlineData(UserRole.Super, false)]
    [InlineData(UserRole.Champion, true)]
    public async Task GetUsers_WhenChampionOrSuperUser_ReturnsUsersForTheirPermittedOrganisations(
        UserRole userRole,
        bool filtersByOrganisation
    )
    {
        var organisations = _organisationFaker.Generate(2);
        var users = _userFaker.Generate(3);
        var memberships = new List<UserOrgMembership>
        {
            _userOrgMembershipFaker
                .Generate()
                .Update(x =>
                {
                    x.User = users[0];
                    x.Organisation = organisations[0];
                }),
            _userOrgMembershipFaker
                .Generate()
                .Update(x =>
                {
                    x.User = users[1];
                    x.Organisation = organisations[1];
                }),
            _userOrgMembershipFaker
                .Generate()
                .Update(x =>
                {
                    x.User = users[2];
                    x.Organisation = organisations[0];
                }),
            // users[2] belongs to both organisations, so a row for organisations[1] must not
            // be returned to a champion of organisations[0].
            _userOrgMembershipFaker
                .Generate()
                .Update(x =>
                {
                    x.User = users[2];
                    x.Organisation = organisations[1];
                }),
        };
        await AddEntities(memberships, TestContext.Current.CancellationToken);
        var harness = new ServiceTestHarness<IUserService>(Context).UpdateCurrentUser(x =>
            x with
            {
                OrganisationId = organisations[0].Id,
                UserRole = userRole,
            }
        );

        var results = await harness.Service.GetUsers(
            _getAllUserQuery,
            TestContext.Current.CancellationToken
        );

        var dto = results.ShouldBeSuccess();
        if (filtersByOrganisation)
        {
            dto.TotalCount.ShouldBe(2);
            dto.Items.Select(i => i.UserId)
                .Order()
                .ToArray()
                .ShouldBe(
                    new int?[] { users[0].Id, users[2].Id }
                        .Order()
                        .ToArray()
                );
        }
        else
        {
            dto.TotalCount.ShouldBe(TotalExpectedValues + memberships.Count);
        }
    }

    [Theory]
    [InlineData(UserRole.Super, false, true)]
    [InlineData(UserRole.Champion, false, false)]
    [InlineData(UserRole.Champion, true, true)]
    [InlineData(UserRole.Standard, false, false)]
    [InlineData(UserRole.Standard, true, false)]
    public async Task GetUsers_ReturnsNotAllowed_WhenExplicitlyRequestingUsersForAnOrganisationIsNotAllowedToAccess(
        UserRole userRole,
        bool requestsOwnOrganisation,
        bool isAllowedToAccess
    )
    {
        int userOrganisation = 1;
        int otherOrganisation = 2;
        var harness = new ServiceTestHarness<IUserService>(Context).UpdateCurrentUser(x =>
            x with
            {
                UserRole = userRole,
                OrganisationId = userOrganisation,
            }
        );
        IUserService service = harness.Service;
        GetUsersResult result = await service.GetUsers(
            CreateGetUsersQuery(
                organisationId: requestsOwnOrganisation ? userOrganisation : otherOrganisation
            ),
            TestContext.Current.CancellationToken
        );

        if (isAllowedToAccess)
        {
            result.Error.ShouldNotBeOfType<GetUsersError.NotAllowed>();
        }
        else
        {
            result.Error.ShouldBeOfType<GetUsersError.NotAllowed>();
        }
    }

    [Fact]
    public async Task GetUsers_WhenStandardUser_ReturnsNotAllowed()
    {
        var harness = new ServiceTestHarness<IUserService>(Context).UpdateCurrentUser(x =>
            x with
            {
                UserRole = UserRole.Standard,
                OrganisationId = 1,
            }
        );
        var result = await harness.Service.GetUsers(
            new GetUsersQueryDto(),
            TestContext.Current.CancellationToken
        );
        result.ShouldBeError().ShouldBeOfType<GetUsersError.NotAllowed>();
    }

    [Fact]
    public async Task GetUsers_WhenSuperUser_ShouldReturnAllRolePermittedActions()
    {
        var harness = new ServiceTestHarness<IUserService>(Context).UpdateCurrentUser(x =>
            x with
            {
                UserRole = UserRole.Super,
                OrganisationId = 1,
            }
        );
        var allActions = Enum.GetValues<UserMembershipAction>().ToArray();
        var result = await harness.Service.GetUsers(
            _getAllUserQuery,
            TestContext.Current.CancellationToken
        );
        var users = result.ShouldBeSuccess().Items;
        var actions = users.SelectMany(x => x.Actions).Distinct();
        var intersection = allActions.Intersect(actions);
        intersection.Count().ShouldBe(allActions.Length);
    }

    [Fact]
    public async Task GetUsers_WhenChampionUser_ShouldReturnAllRolePermittedActionsExceptRemoveUserAndModifyDetails()
    {
        var harness = new ServiceTestHarness<IUserService>(Context).UpdateCurrentUser(x =>
            x with
            {
                UserRole = UserRole.Champion,
                OrganisationId = 1,
            }
        );
        var allActions = Enum.GetValues<UserMembershipAction>()
            .Except([UserMembershipAction.RemoveUser, UserMembershipAction.ManageUserDetails])
            .ToArray();
        var result = await harness.Service.GetUsers(
            _getAllUserQuery,
            TestContext.Current.CancellationToken
        );
        var users = result.ShouldBeSuccess().Items;
        var actions = users.SelectMany(x => x.Actions).Distinct();
        var intersection = allActions.Intersect(actions);
        intersection.Count().ShouldBe(allActions.Length);
    }

    [Theory]
    [InlineData(UserRole.Super, true)]
    [InlineData(UserRole.Champion, false)]
    public async Task GetUsers_OnlyAllowSuperUsersToManageDetails(
        UserRole callerRole,
        bool shouldOfferManageDetails
    )
    {
        (User target, UserOrgMembership membership) = await AddUserWithMembership(
            status: UserOrgMembershipStatus.Active
        );
        _harness.UpdateCurrentUser(x =>
            x with
            {
                UserRole = callerRole,
                OrganisationId = membership.OrganisationId,
            }
        );

        var result = await Service.GetUsers(
            CreateGetUsersQuery(organisationId: membership.OrganisationId, email: target.WorkEmail),
            TestContext.Current.CancellationToken
        );

        UserListItemDto user = result.ShouldBeSuccess().Items.Single();
        user.Actions.Contains(UserMembershipAction.ManageUserDetails)
            .ShouldBe(shouldOfferManageDetails);
    }

    [Theory]
    [InlineData(UserRole.Super, UserRole.Super, false)]
    [InlineData(UserRole.Super, UserRole.Champion, true)]
    [InlineData(UserRole.Super, UserRole.Standard, true)]
    [InlineData(UserRole.Champion, UserRole.Super, false)]
    [InlineData(UserRole.Champion, UserRole.Champion, true)]
    [InlineData(UserRole.Champion, UserRole.Standard, true)]
    public async Task GetUsers_ShouldNotOfferEditingSuperUserRoles(
        UserRole callerRole,
        UserRole targetRole,
        bool shouldOfferEditRole
    )
    {
        (User target, UserOrgMembership membership) = await AddUserWithMembership(
            status: UserOrgMembershipStatus.Active,
            role: targetRole
        );
        _harness.UpdateCurrentUser(x =>
            x with
            {
                UserRole = callerRole,
                OrganisationId = membership.OrganisationId,
            }
        );

        var result = await Service.GetUsers(
            CreateGetUsersQuery(organisationId: membership.OrganisationId, email: target.WorkEmail),
            TestContext.Current.CancellationToken
        );

        UserListItemDto user = result.ShouldBeSuccess().Items.Single();
        user.Actions.Contains(UserMembershipAction.EditUserRole).ShouldBe(shouldOfferEditRole);
    }

    [Theory]
    [InlineData(UserRole.Super, UserRole.Super, false)]
    [InlineData(UserRole.Super, UserRole.Champion, true)]
    [InlineData(UserRole.Super, UserRole.Standard, true)]
    [InlineData(UserRole.Champion, UserRole.Super, false)]
    [InlineData(UserRole.Champion, UserRole.Champion, true)]
    [InlineData(UserRole.Champion, UserRole.Standard, true)]
    public async Task GetUserDetailsWithinOrganisation_ShouldNotOfferEditingSuperUserRoles(
        UserRole callerRole,
        UserRole targetRole,
        bool shouldOfferEditRole
    )
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership(
            status: UserOrgMembershipStatus.Active,
            role: targetRole
        );
        _harness.UpdateCurrentUser(x =>
            x with
            {
                UserRole = callerRole,
                OrganisationId = membership.OrganisationId,
            }
        );

        GetUserInformationResult result = await Service.GetUserDetailsWithinOrganisation(
            user.Id,
            membership.OrganisationId,
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeSuccess()
            .Actions.Contains(UserMembershipAction.EditUserRole)
            .ShouldBe(shouldOfferEditRole);
    }

    [Theory]
    [InlineData(UserRole.Super, UserOrgStatus.AwaitingSetup, true)]
    [InlineData(UserRole.Super, UserOrgStatus.Active, true)]
    [InlineData(UserRole.Super, UserOrgStatus.Inactive, true)]
    [InlineData(UserRole.Super, UserOrgStatus.Deactivated, true)]
    [InlineData(UserRole.Super, UserOrgStatus.Removed, false)]
    [InlineData(UserRole.Champion, UserOrgStatus.AwaitingSetup, false)]
    [InlineData(UserRole.Champion, UserOrgStatus.Active, false)]
    [InlineData(UserRole.Champion, UserOrgStatus.Inactive, false)]
    [InlineData(UserRole.Champion, UserOrgStatus.Deactivated, false)]
    [InlineData(UserRole.Champion, UserOrgStatus.Removed, false)]
    public async Task GetUsers_ShouldOfferRemovalOnlyToSuperUsersInRemovableStates(
        UserRole callerRole,
        UserOrgStatus status,
        bool shouldOfferRemoval
    )
    {
        (User target, UserOrgMembership membership) = await AddUserWithMembership(
            status: (UserOrgMembershipStatus)status
        );
        _harness.UpdateCurrentUser(x =>
            x with
            {
                UserRole = callerRole,
                OrganisationId = membership.OrganisationId,
            }
        );

        var result = await Service.GetUsers(
            CreateGetUsersQuery(organisationId: membership.OrganisationId, email: target.WorkEmail),
            TestContext.Current.CancellationToken
        );

        UserListItemDto user = result.ShouldBeSuccess().Items.Single();
        user.Actions.Contains(UserMembershipAction.RemoveUser).ShouldBe(shouldOfferRemoval);
    }

    [Fact]
    public async Task GetUsers_OnlyManagingOwnDetailsIsPermittedForTheCurrentUser()
    {
        var membership = _faker.PickRandom(ViewableMemberships);
        var harness = new ServiceTestHarness<IUserService>(Context).UpdateCurrentUser(x =>
            x with
            {
                CognitoUsername = membership.User!.CognitoUsername,
            }
        );
        var result = await harness.Service.GetUsers(
            new GetUsersQueryDto() { Email = membership.User!.WorkEmail },
            TestContext.Current.CancellationToken
        );
        var users = result.ShouldBeSuccess().Items;
        var foundRows = users.Where(x => x.UserId == membership.UserId).ToArray();
        foundRows.ShouldNotBeEmpty();
        foundRows.ShouldAllBe(row =>
            row.Actions.SequenceEqual(
                row.Status == UserOrgStatus.Active || row.Status == UserOrgStatus.Inactive
                    ? new[] { UserMembershipAction.ManageUserDetails }
                    : Array.Empty<UserMembershipAction>()
            )
        );
    }

    [Theory]
    [InlineData(UserOrgStatus.Active, UserMembershipAction.EditUserRole, true)]
    [InlineData(UserOrgStatus.Inactive, UserMembershipAction.EditUserRole, true)]
    [InlineData(UserOrgStatus.Active, UserMembershipAction.DeactivateMembership, true)]
    [InlineData(UserOrgStatus.Active, UserMembershipAction.ReactivateMembership, false)]
    [InlineData(UserOrgStatus.Deactivated, UserMembershipAction.DeactivateMembership, false)]
    [InlineData(UserOrgStatus.RequestedAccess, UserMembershipAction.ApproveMembership, true)]
    [InlineData(UserOrgStatus.RequestedAccess, UserMembershipAction.RejectMembership, true)]
    [InlineData(UserOrgStatus.Deactivated, UserMembershipAction.ReactivateMembership, true)]
    [InlineData(UserOrgStatus.Active, UserMembershipAction.ManageUserDetails, true)]
    [InlineData(UserOrgStatus.Inactive, UserMembershipAction.ManageUserDetails, true)]
    public async Task GetUsers_UsersOfGivenState_MayHaveTheGivenAction(
        UserOrgStatus status,
        UserMembershipAction action,
        bool shouldContainAction
    )
    {
        var result = await _harness.Service.GetUsers(
            new() { Status = [status] },
            TestContext.Current.CancellationToken
        );
        var users = result
            .ShouldBeSuccess()
            .Items.Where(x =>
                !(action == UserMembershipAction.EditUserRole && x.Role == UserRole.Super)
            );
        users.ShouldAllBe(x => x.Actions.Contains(action) == shouldContainAction);
    }

    [Fact]
    public async Task UpdateUserDetails_ShouldUpdateUserDetails()
    {
        Bogus.Randomizer.Seed = new Random(0);

        foreach (var _ in Enumerable.Range(0, 10))
        {
            var currentUser = await CreateExistingCurrentUser();
            var command = _updateUserDetailsCommandFaker.Generate();
            await Service.UpdateUserDetails(
                currentUser.Id,
                command,
                TestContext.Current.CancellationToken
            );

            var databaseUser = await Context.Users.FindAsync(
                [currentUser.Id],
                TestContext.Current.CancellationToken
            );
            databaseUser.ShouldNotBeNull();
            switch (command.Property)
            {
                case EditableUserDetail.FullName:
                    databaseUser.FullName.ShouldBe(command.Value);
                    break;
                case EditableUserDetail.WorkPhone:
                    databaseUser.WorkTelephone.ShouldBe(command.Value);
                    break;
            }
        }
    }

    [Fact]
    public async Task UpdateUserDetails_ShouldUpdateUpdatedAtTime()
    {
        var currentUser = await CreateExistingCurrentUser();
        var command = _updateUserDetailsCommandFaker.Generate();
        _ = await Service.UpdateUserDetails(
            currentUser.Id,
            command,
            TestContext.Current.CancellationToken
        );

        var databaseUser = await Context.Users.FindAsync(
            [currentUser.Id],
            TestContext.Current.CancellationToken
        );
        databaseUser.ShouldNotBeNull();
        databaseUser.UpdatedAt.ShouldBe(_currentDateTime);
    }

    [Fact]
    public async Task UpdateUserDetails_ShouldReturnUpdatedUserDetails()
    {
        Randomizer.Seed = new Random(0);

        foreach (var _ in Enumerable.Range(0, 10))
        {
            User currentUser = await CreateExistingCurrentUser();
            UpdateUserDetailsCommand command = _updateUserDetailsCommandFaker.Generate();
            Result<UserDetailsDto, UpdateUserDetailsError> result = await Service.UpdateUserDetails(
                currentUser.Id,
                command,
                TestContext.Current.CancellationToken
            );

            UserDetailsDto value = result.ShouldBeSuccess();
            switch (command.Property)
            {
                case EditableUserDetail.FullName:
                    value.FullName.ShouldBe(command.Value);
                    break;
                case EditableUserDetail.WorkPhone:
                    value.WorkPhone.ShouldBe(command.Value);
                    break;
            }
        }
    }

    [Fact]
    public async Task UpdateUserDetails_WithInvalidPhoneNumber_ShouldReturnValidationError()
    {
        User currentUser = await CreateExistingCurrentUser();
        UpdateUserDetailsCommand command = _updateUserDetailsCommandFaker.Generate() with
        {
            Property = EditableUserDetail.WorkPhone,
            Value = "invalid-telephone-number",
        };
        Result<UserDetailsDto, UpdateUserDetailsError> result = await Service.UpdateUserDetails(
            currentUser.Id,
            command,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<UpdateUserDetailsError.ValidationError>();
    }

    [Fact]
    public async Task UpdateUserDetails_WhenUserDoesNotExist_ShouldReturnUserDoesNotExistError()
    {
        var result = await Service.UpdateUserDetails(
            999,
            _updateUserDetailsCommandFaker.Generate(),
            TestContext.Current.CancellationToken
        );
        result.ShouldBeError().ShouldBeOfType<UpdateUserDetailsError.UserDoesNotExist>();
    }

    [Fact]
    public async Task UpdateUserEmail_ShouldUpdateUserDtoSoTheyAreMarkedAsHavingAPendingEmail()
    {
        var newEmail = "my-new-email@email.com";
        User currentUser = await CreateExistingCurrentUser();
        Result<UpdateUserEmailError> result = await Service.UpdateUserEmail(
            currentUser.Id,
            new UpdateUserEmailCommand() { Value = newEmail },
            TestContext.Current.CancellationToken
        );
        result.ShouldBeSuccess();

        var userDto = await Service.GetCurrentUser(TestContext.Current.CancellationToken);

        userDto.WorkEmail.ShouldBe(currentUser.WorkEmail);
        userDto.PendingWorkEmail.ShouldNotBeNull();
        userDto.PendingWorkEmail.Value.ShouldBe(newEmail);
        userDto.PendingWorkEmail.VerifiedByEmail.ShouldBe(false);
    }

    [Fact]
    public async Task UpdateUserEmail_WhenRequestedEmailTheSameAsCurrentEmail_ShouldReturnError()
    {
        User currentUser = await CreateExistingCurrentUser();
        Result<UpdateUserEmailError> result = await Service.UpdateUserEmail(
            currentUser.Id,
            new UpdateUserEmailCommand() { Value = currentUser.WorkEmail },
            TestContext.Current.CancellationToken
        );
        result.ShouldBeError().ShouldBeOfType<UpdateUserEmailError.MatchesCurrentEmail>();
    }

    [Fact]
    public async Task UpdateUserEmail_WhenThereIsAnotherPendingEmailWithTheSameValue_ShouldReturnError()
    {
        var newEmail = "my-new-email@email.com";

        User userA = await CreateExistingCurrentUser();
        Result<UpdateUserEmailError> resultA = await Service.UpdateUserEmail(
            userA.Id,
            new UpdateUserEmailCommand() { Value = newEmail },
            TestContext.Current.CancellationToken
        );
        resultA.ShouldBeSuccess();

        User userB = await CreateExistingCurrentUser();
        Result<UpdateUserEmailError> resultB = await Service.UpdateUserEmail(
            userB.Id,
            new UpdateUserEmailCommand() { Value = newEmail },
            TestContext.Current.CancellationToken
        );
        resultB.ShouldBeError().ShouldBeOfType<UpdateUserEmailError.ConflictingEmail>();
    }

    [Fact]
    public async Task UpdateUserEmail_WhenThereIsAnotherExpiredPendingEmailWithTheSameValue_ShouldSucceed()
    {
        var newEmail = "my-new-email@email.com";

        User userA = await CreateExistingCurrentUser();
        Result<UpdateUserEmailError> resultA = await Service.UpdateUserEmail(
            userA.Id,
            new UpdateUserEmailCommand() { Value = newEmail },
            TestContext.Current.CancellationToken
        );
        resultA.ShouldBeSuccess();

        AdvanceTimeToPendingEmailTimeout();

        User userB = await CreateExistingCurrentUser();
        Result<UpdateUserEmailError> resultB = await Service.UpdateUserEmail(
            userB.Id,
            new UpdateUserEmailCommand() { Value = newEmail },
            TestContext.Current.CancellationToken
        );
        resultB.ShouldBeSuccess();
    }

    [Fact]
    public async Task UpdateUserEmail_WhenEmailConflictsWithExistingUser_ShouldReturnAnError()
    {
        var existingOtherUser = await AddEntity(
            _userFaker.Generate(),
            TestContext.Current.CancellationToken
        );

        User currentUser = await CreateExistingCurrentUser();
        Result<UpdateUserEmailError> result = await Service.UpdateUserEmail(
            currentUser.Id,
            new UpdateUserEmailCommand() { Value = existingOtherUser.WorkEmail },
            TestContext.Current.CancellationToken
        );
        result.ShouldBeError().ShouldBeOfType<UpdateUserEmailError.ConflictingEmail>();
    }

    [Fact]
    public async Task UpdateUserEmail_WhenValidRequest_ShouldSendVerificationEmail()
    {
        _mockEmailVerificationLinkCreator
            .GetVerificationLink(Arg.Any<string>())
            .Returns(callInfo => new Uri($"http://{callInfo.Arg<string>()}"));

        User currentUser = await CreateExistingCurrentUser();
        string testEmail = "testupdateuserdetails@email.com";
        var result = await Service.UpdateUserEmail(
            currentUser.Id,
            new UpdateUserEmailCommand() { Value = testEmail },
            TestContext.Current.CancellationToken
        );
        result.ShouldBeSuccess();
        var email = _harness
            .Emails.Sent.OfType<EmailChangeVerificationRequestEmail>()
            .ShouldHaveSingleItem();

        var user = await _harness
            .GetClearedContext()
            .Users.FindAsync([currentUser.Id], TestContext.Current.CancellationToken);

        var verificationResult = user.ShouldNotBeNull()
            .TryMarkPendingEmailAsVerified(
                email.EmailVerificationLink.Host,
                _currentDateTime.Add(TimeSpan.FromMinutes(5)),
                _pendingEmailTimeout
            );
        verificationResult.ShouldBeSuccess();
    }

    [Fact]
    public async Task UpdateUserEmail_WhenValidRequest_ShouldSendVerificationEmailWithConfiguredExpiry()
    {
        User currentUser = await CreateExistingCurrentUser();
        var result = await Service.UpdateUserEmail(
            currentUser.Id,
            new UpdateUserEmailCommand() { Value = "testupdateuserdetails@email.com" },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();
        var email = _harness
            .Emails.Sent.OfType<EmailChangeVerificationRequestEmail>()
            .ShouldHaveSingleItem();
        email.ExpiryTimespan.ShouldBe(_pendingEmailTimeout);
    }

    [Fact]
    public async Task UpdateUserEmail_ShouldNotUpdateEmailAttributeInCognito()
    {
        User currentUser = await CreateExistingCurrentUser();
        string testEmail = "testupdateuserdetails@email.com";
        _ = await Service.UpdateUserEmail(
            currentUser.Id,
            new UpdateUserEmailCommand() { Value = testEmail },
            TestContext.Current.CancellationToken
        );
        MockUser? user = _harness.Cognito.GetUserByEmail(testEmail);
        user.ShouldBeNull();
    }

    [Fact]
    public async Task ResendVerificationEmail_WhenThereIsAPendingEmail_ShouldResendVerificationEmail()
    {
        User currentUser = await CreateExistingCurrentUser();
        var token = await RequestEmailUpdate(currentUser);
        _harness.Emails.Clear();

        var result = await Service.ResendVerificationEmail(currentUser.Id, Ct);

        result.ShouldBeSuccess();
        var email = _harness
            .Emails.Sent.ShouldHaveSingleItem()
            .ShouldBeOfType<EmailChangeVerificationRequestEmail>();

        email.EmailVerificationLink.AbsoluteUri.ShouldNotContain(token);
    }

    [Fact]
    public async Task ResendVerificationEmail_WhenThereIsNoPendingEmail_ShouldNotResendVerificationEmailAndReturnANoPendingVerificationError()
    {
        User currentUser = await CreateExistingCurrentUser();

        _harness.Emails.Clear();

        var result = await Service.ResendVerificationEmail(currentUser.Id, Ct);

        result.ShouldBeError().ShouldBeOfType<ResendVerificationEmailError.NoPendingVerification>();
        _harness.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task ResendVerificationEmail_WhenTargetUserDoesNotExist_ShouldResendVerificationEmailAndReturnANotFoundError()
    {
        User currentUser = await CreateExistingCurrentUser();
        _ = await RequestEmailUpdate(currentUser);
        _harness.Emails.Clear();

        var result = await Service.ResendVerificationEmail(999, Ct);

        result.ShouldBeError().ShouldBeOfType<ResendVerificationEmailError.NotFound>();
        _harness.Emails.Sent.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(UserRole.Super, true)]
    [InlineData(UserRole.Champion, false)]
    [InlineData(UserRole.Standard, false)]
    public async Task ResendVerificationEmail_WhenResendingForAnotherUser_OnlySuperUsersAreAllowed(
        UserRole currentUserRole,
        bool isAllowed
    )
    {
        User targetUser = await CreateExistingCurrentUser();
        _ = await RequestEmailUpdate(targetUser);
        _harness.Emails.Clear();

        var result = await ServiceAsAnotherUser(currentUserRole)
            .ResendVerificationEmail(targetUser.Id, Ct);

        if (isAllowed)
        {
            result.ShouldBeSuccess();
            _harness
                .Emails.Sent.OfType<EmailChangeVerificationRequestEmail>()
                .ShouldHaveSingleItem();
        }
        else
        {
            result.ShouldBeError().ShouldBeOfType<ResendVerificationEmailError.Forbidden>();
            _harness.Emails.Sent.ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task ResendVerificationEmail_WhenTheEmailHasAlreadyBeenVerified_ShouldReturnAlreadyVerifiedError()
    {
        User currentUser = await CreateExistingCurrentUser();
        var token = await RequestEmailUpdate(currentUser);
        await Service.VerifyPendingEmailAddress(
            currentUser.Id,
            new VerifyPendingEmailAddressCommand() { VerificationToken = token },
            TestContext.Current.CancellationToken
        );

        _harness.Emails.Clear();

        var result = await Service.ResendVerificationEmail(currentUser.Id, Ct);

        result
            .ShouldBeError()
            .ShouldBeOfType<ResendVerificationEmailError.PendingEmailAlreadyVerified>();
        _harness.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task ResendVerificationEmail_WhenPendingEmailHasTimedOut_ShouldNotResendVerificationEmailAndReturnANoPendingVerificationError()
    {
        User currentUser = await CreateExistingCurrentUser();
        _ = await RequestEmailUpdate(currentUser);
        _harness.Emails.Clear();
        AdvanceTimeToPendingEmailTimeout();

        var result = await Service.ResendVerificationEmail(currentUser.Id, Ct);

        result.ShouldBeError().ShouldBeOfType<ResendVerificationEmailError.NoPendingVerification>();
        _harness.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task ResendVerificationEmail_WhenPendingEmailIsCloseToTimingOut_ShouldExtendThePendingEmailLifetime()
    {
        User currentUser = await CreateExistingCurrentUser();
        _ = await RequestEmailUpdate(currentUser);
        _harness.Emails.Clear();

        // Resend just before the original request would time out.
        var resentAt = _currentDateTime + _pendingEmailTimeout - TimeSpan.FromMinutes(1);
        _harness.UpdateCurrentTime(resentAt);
        var resendResult = await Service.ResendVerificationEmail(currentUser.Id, Ct);
        resendResult.ShouldBeSuccess();
        var newToken = _harness
            .Emails.Sent.OfType<EmailChangeVerificationRequestEmail>()
            .ShouldHaveSingleItem()
            .EmailVerificationLink.Host;

        // Past the original deadline, but well within the timeout measured from the resend.
        _harness.UpdateCurrentTime(
            _currentDateTime + _pendingEmailTimeout + TimeSpan.FromMinutes(1)
        );
        var verifyResult = await Service.VerifyPendingEmailAddress(
            currentUser.Id,
            new VerifyPendingEmailAddressCommand() { VerificationToken = newToken },
            Ct
        );

        verifyResult.ShouldBeSuccess();
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_ShouldMarkPendingEmailAsVerified()
    {
        User currentUser = await CreateExistingCurrentUser();
        var token = await RequestEmailUpdate(currentUser);
        var result = await Service.VerifyPendingEmailAddress(
            currentUser.Id,
            new VerifyPendingEmailAddressCommand() { VerificationToken = token },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();

        var updatedUser = await _harness
            .GetClearedContext()
            .Users.FindAsync([currentUser.Id], TestContext.Current.CancellationToken);

        updatedUser
            .ShouldNotBeNull()
            .PendingEmail.TryGetData(_currentDateTime, _pendingEmailTimeout)
            .TryGetSuccessValue(out var pendingEmail)
            .ShouldBeTrue();
        pendingEmail.Verified.ShouldBeTrue();
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_ShouldShowUserAsVerifiedInTheReturnedDto()
    {
        User currentUser = await CreateExistingCurrentUser();
        var token = await RequestEmailUpdate(currentUser);
        var result = await Service.VerifyPendingEmailAddress(
            currentUser.Id,
            new VerifyPendingEmailAddressCommand() { VerificationToken = token },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();

        var userInformation = await Service.GetCurrentUser(TestContext.Current.CancellationToken);
        userInformation.PendingWorkEmail.ShouldNotBeNull().VerifiedByEmail.ShouldBeTrue();
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_WhenUserDoesNotExist_ShouldReturnNotFoundError()
    {
        User currentUser = await CreateExistingCurrentUser();
        var token = await RequestEmailUpdate(currentUser);
        var result = await Service.VerifyPendingEmailAddress(
            999,
            new VerifyPendingEmailAddressCommand() { VerificationToken = token },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<VerifyPendingEmailAddressError.UserNotFound>();
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_WhenUserIsNotModifyingTheirOwnDetails_ShouldReturnUnauthorisedError()
    {
        User firstUser = await CreateExistingCurrentUser();
        var token = await RequestEmailUpdate(firstUser);

        _ = await CreateExistingCurrentUser(); // Sets a different user as current
        var result = await Service.VerifyPendingEmailAddress(
            firstUser.Id,
            new VerifyPendingEmailAddressCommand() { VerificationToken = token },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<VerifyPendingEmailAddressError.Unauthorised>();
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_WhenNoEmailChangeIsPending_ShouldReturnNoPendingEmailToVerifyError()
    {
        User currentUser = await CreateExistingCurrentUser();
        var result = await Service.VerifyPendingEmailAddress(
            currentUser.Id,
            new VerifyPendingEmailAddressCommand() { VerificationToken = "token" },
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeError()
            .ShouldBeOfType<VerifyPendingEmailAddressError.NoPendingEmailToVerify>();
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_WhenEmailIsAlreadyVerified_ShouldReturnEmailAlreadyVerifiedError()
    {
        User currentUser = await CreateExistingCurrentUser();
        var token = await RequestEmailUpdate(currentUser);
        var result = await Service.VerifyPendingEmailAddress(
            currentUser.Id,
            new VerifyPendingEmailAddressCommand() { VerificationToken = token },
            TestContext.Current.CancellationToken
        );
        result.ShouldBeSuccess();

        var result2 = await Service.VerifyPendingEmailAddress(
            currentUser.Id,
            new VerifyPendingEmailAddressCommand() { VerificationToken = token },
            TestContext.Current.CancellationToken
        );
        result2
            .ShouldBeError()
            .ShouldBeOfType<VerifyPendingEmailAddressError.EmailAlreadyVerified>();
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_WhenProvidedTokenIsInvalid_ShouldReturnInvalidTokenProvidedError()
    {
        User currentUser = await CreateExistingCurrentUser();
        _ = await RequestEmailUpdate(currentUser);
        var result = await Service.VerifyPendingEmailAddress(
            currentUser.Id,
            new VerifyPendingEmailAddressCommand() { VerificationToken = "invalid-token" },
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeError()
            .ShouldBeOfType<VerifyPendingEmailAddressError.InvalidTokenProvided>();
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_WhenJustBeforePendingEmailTimeout_ShouldMarkPendingEmailAsVerified()
    {
        User currentUser = await CreateExistingCurrentUser();
        var token = await RequestEmailUpdate(currentUser);
        _harness.UpdateCurrentTime(
            _currentDateTime + _pendingEmailTimeout - TimeSpan.FromSeconds(1)
        );

        var result = await Service.VerifyPendingEmailAddress(
            currentUser.Id,
            new VerifyPendingEmailAddressCommand() { VerificationToken = token },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();
    }

    [Fact]
    public async Task VerifyPendingEmailAddress_WhenPendingEmailHasTimedOut_ShouldReturnPendingEmailExpiredError()
    {
        User currentUser = await CreateExistingCurrentUser();
        var token = await RequestEmailUpdate(currentUser);
        AdvanceTimeToPendingEmailTimeout();

        var result = await Service.VerifyPendingEmailAddress(
            currentUser.Id,
            new VerifyPendingEmailAddressCommand() { VerificationToken = token },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<VerifyPendingEmailAddressError.PendingEmailExpired>();
    }

    [Fact]
    public async Task CancelPendingEmailChange_WhenUnverifiedPendingExists_ShouldClearPendingEmail()
    {
        User currentUser = await CreateExistingCurrentUser();
        _ = await RequestEmailUpdate(currentUser);

        var result = await Service.CancelPendingEmailChange(
            currentUser.Id,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();

        var userInformation = await Service.GetCurrentUser(TestContext.Current.CancellationToken);
        userInformation.WorkEmail.ShouldBe(currentUser.WorkEmail);
        userInformation.PendingWorkEmail.ShouldBeNull();

        User? databaseUser = await _harness
            .GetClearedContext()
            .Users.FindAsync([currentUser.Id], TestContext.Current.CancellationToken);
        databaseUser.ShouldNotBeNull();
        databaseUser
            .PendingEmail.TryGetData(_currentDateTime, _pendingEmailTimeout)
            .IsErr.ShouldBeTrue();
    }

    [Fact]
    public async Task CancelPendingEmailChange_WhenUserDoesNotExist_ShouldReturnUserDoesNotExistError()
    {
        _ = await CreateExistingCurrentUser();

        var result = await Service.CancelPendingEmailChange(
            999,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<CancelPendingEmailChangeError.UserDoesNotExist>();
    }

    [Theory]
    [InlineData(UserRole.Super, true)]
    [InlineData(UserRole.Champion, false)]
    [InlineData(UserRole.Standard, false)]
    public async Task CancelPendingEmailChange_WhenCancellingForAnotherUser_OnlySuperUsersAreAllowed(
        UserRole currentUserRole,
        bool isAllowed
    )
    {
        User targetUser = await CreateExistingCurrentUser();
        _ = await RequestEmailUpdate(targetUser);

        var result = await ServiceAsAnotherUser(currentUserRole)
            .CancelPendingEmailChange(targetUser.Id, Ct);

        // The main harness acts as the target user, so it can read back their details.
        UserInformationDto targetDetails = await Service.GetCurrentUser(Ct);
        if (isAllowed)
        {
            result.ShouldBeSuccess();
            targetDetails.PendingWorkEmail.ShouldBeNull();
        }
        else
        {
            result.ShouldBeError().ShouldBeOfType<CancelPendingEmailChangeError.Unauthorised>();
            targetDetails.PendingWorkEmail.ShouldNotBeNull();
        }
    }

    [Fact]
    public async Task CancelPendingEmailChange_WhenNoPendingEmailChange_ShouldReturnNoPendingEmailToCancelError()
    {
        User currentUser = await CreateExistingCurrentUser();

        var result = await Service.CancelPendingEmailChange(
            currentUser.Id,
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeError()
            .ShouldBeOfType<CancelPendingEmailChangeError.NoPendingEmailToCancel>();
    }

    [Fact]
    public async Task CancelPendingEmailChange_WhenPendingEmailHasTimedOut_ShouldReturnNoPendingEmailToCancelError()
    {
        User currentUser = await CreateExistingCurrentUser();
        _ = await RequestEmailUpdate(currentUser);
        AdvanceTimeToPendingEmailTimeout();

        var result = await Service.CancelPendingEmailChange(
            currentUser.Id,
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeError()
            .ShouldBeOfType<CancelPendingEmailChangeError.NoPendingEmailToCancel>();
    }

    [Fact]
    public async Task UpdateEmailToCompletePendingEmailChange_ShouldUpdateUserToHaveNewEmailAndClearPending()
    {
        const string updateEmail = "testupdate@email.com";
        User currentUser = await CreateExistingCurrentUser();
        await RequestAndVerifyEmailUpdate(currentUser, updateEmail);

        var result = await Service.UpdateEmailToCompletePendingEmailChange(
            currentUser.Id,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();

        var updatedUser = await _harness
            .GetClearedContext()
            .Users.GetByEmailOrDefault(updateEmail, TestContext.Current.CancellationToken);

        updatedUser.ShouldNotBeNull();
        updatedUser.WorkEmail.ShouldBe(updateEmail);
        updatedUser
            .PendingEmail.TryGetData(_currentDateTime, _pendingEmailTimeout)
            .IsErr.ShouldBeTrue();
    }

    [Fact]
    public async Task UpdateEmailToCompletePendingEmailChange_ShouldCallCognitoToUpdateEmail()
    {
        const string updateEmail = "testupdate@email.com";
        User currentUser = await CreateExistingCurrentUser();
        await RequestAndVerifyEmailUpdate(currentUser, updateEmail);

        var result = await Service.UpdateEmailToCompletePendingEmailChange(
            currentUser.Id,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();

        MockUser? user = _harness.Cognito.GetUserByEmail(updateEmail);
        user.ShouldNotBeNull().EmailVerified.ShouldBeTrue();
    }

    [Fact]
    public async Task UpdateEmailToCompletePendingEmailChange_ShouldNotifyOldEmailAddress()
    {
        const string updateEmail = "testupdate@email.com";
        User currentUser = await CreateExistingCurrentUser();
        await RequestAndVerifyEmailUpdate(currentUser, updateEmail);

        var result = await Service.UpdateEmailToCompletePendingEmailChange(
            currentUser.Id,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();

        var emailCommand = _harness
            .Emails.SentCommands.Where(x => x.Email is SecurityNotificationEmail)
            .ShouldHaveSingleItem();

        emailCommand.RecipientAddress.ShouldBe(currentUser.WorkEmail);
        (emailCommand.Email as SecurityNotificationEmail)!.ChangedValue.ShouldBe(
            ChangedUserData.Email
        );

        MockUser? user = _harness.Cognito.GetUserByEmail(updateEmail);
        user.ShouldNotBeNull().EmailVerified.ShouldBeTrue();
    }

    [Fact]
    public async Task UpdateEmailToCompletePendingEmailChange_WhenPendingChangeIsNotVerified_ShouldReturnNotVerifiedError()
    {
        User currentUser = await CreateExistingCurrentUser();
        _ = await RequestEmailUpdate(currentUser);

        var result = await Service.UpdateEmailToCompletePendingEmailChange(
            currentUser.Id,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<UpdateEmailToCompletePendingEmailError.NotVerified>();
    }

    [Fact]
    public async Task UpdateEmailToCompletePendingEmailChange_WhenUserDoesNotExist_ShouldReturnNotVerifiedError()
    {
        var result = await Service.UpdateEmailToCompletePendingEmailChange(
            999,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<UpdateEmailToCompletePendingEmailError.NotFound>();
    }

    [Fact]
    public async Task UpdateEmailToCompletePendingEmailChange_WhenVerifiedPendingEmailHasTimedOut_ShouldReturnPendingEmailExpiredErrorAndKeepExistingEmail()
    {
        const string updateEmail = "testupdate@email.com";
        User currentUser = await CreateExistingCurrentUser();
        await RequestAndVerifyEmailUpdate(currentUser, updateEmail);
        AdvanceTimeToPendingEmailTimeout();

        var result = await Service.UpdateEmailToCompletePendingEmailChange(
            currentUser.Id,
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeError()
            .ShouldBeOfType<UpdateEmailToCompletePendingEmailError.PendingEmailExpired>();
        var userInformation = await Service.GetCurrentUser(TestContext.Current.CancellationToken);
        userInformation.WorkEmail.ShouldBe(currentUser.WorkEmail);
        _harness.Cognito.GetUserByEmail(updateEmail).ShouldBeNull();
    }

    private void AdvanceTimeToPendingEmailTimeout()
    {
        _harness.UpdateCurrentTime(_currentDateTime + _pendingEmailTimeout);
    }

    private async Task RequestAndVerifyEmailUpdate(User currentUser, string? updateEmail = null)
    {
        var token = await RequestEmailUpdate(currentUser, updateEmail);
        var result = await Service.VerifyPendingEmailAddress(
            currentUser.Id,
            new VerifyPendingEmailAddressCommand() { VerificationToken = token },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();
    }

    private async Task<string> RequestEmailUpdate(User currentUser, string? updateEmail = null)
    {
        const string TestEmail = "testupdateuserdetails@email.com";
        _mockEmailVerificationLinkCreator
            .GetVerificationLink(Arg.Any<string>())
            .Returns(callInfo => new Uri($"http://{callInfo.Arg<string>()}"));

        var result = await Service.UpdateUserEmail(
            currentUser.Id,
            new UpdateUserEmailCommand { Value = updateEmail ?? TestEmail },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();

        var email = _harness
            .Emails.Sent.OfType<EmailChangeVerificationRequestEmail>()
            .ShouldHaveSingleItem();

        return email.EmailVerificationLink.Host;
    }

    [Theory]
    [InlineData(UserRole.Standard, EditableUserDetail.FullName)]
    [InlineData(UserRole.Standard, EditableUserDetail.WorkPhone)]
    [InlineData(UserRole.Champion, EditableUserDetail.FullName)]
    [InlineData(UserRole.Champion, EditableUserDetail.WorkPhone)]
    [InlineData(UserRole.Super, EditableUserDetail.FullName)]
    [InlineData(UserRole.Super, EditableUserDetail.WorkPhone)]
    public async Task UpdateUserDetails_WhenUserIsUpdatingTheirOwnDetails_ShouldSucceedRegardlessOfRole(
        UserRole currentUserRole,
        EditableUserDetail property
    )
    {
        User currentUser = await CreateExistingCurrentUser();
        _harness.UpdateCurrentUser(x => x with { UserRole = currentUserRole });
        UpdateUserDetailsCommand command = GenerateUpdateUserDetailsCommand(property, currentUser);

        Result<UserDetailsDto, UpdateUserDetailsError> result = await Service.UpdateUserDetails(
            currentUser.Id,
            command,
            Ct
        );

        result.ShouldBeSuccess();
        UserInformationDto updatedUser = await Service.GetCurrentUser(Ct);
        GetEditableUserDetail(updatedUser, property).ShouldBe(command.Value);
        UserAudit audit = (await GetFieldUpdatedAudits(currentUser.Id)).ShouldHaveSingleItem();
        audit.NewValue.ShouldBe(command.Value);
        audit.UpdatedBy.ShouldBe(currentUser.Id);
    }

    [Theory]
    [InlineData(UserRole.Super, EditableUserDetail.FullName, true)]
    [InlineData(UserRole.Super, EditableUserDetail.WorkPhone, true)]
    [InlineData(UserRole.Champion, EditableUserDetail.FullName, false)]
    [InlineData(UserRole.Champion, EditableUserDetail.WorkPhone, false)]
    [InlineData(UserRole.Standard, EditableUserDetail.FullName, false)]
    [InlineData(UserRole.Standard, EditableUserDetail.WorkPhone, false)]
    public async Task UpdateUserDetails_WhenUpdatingAnotherUsersDetails_OnlySuperUsersAreAllowed(
        UserRole currentUserRole,
        EditableUserDetail property,
        bool isAllowed
    )
    {
        User targetUser = await CreateExistingCurrentUser();
        User caller = await AddEntity(_userFaker.Generate(), Ct);
        // The main harness acts as the target user, so it can read back their details.
        string originalValue = GetEditableUserDetail(await Service.GetCurrentUser(Ct), property);
        UpdateUserDetailsCommand command = GenerateUpdateUserDetailsCommand(property, targetUser);

        Result<UserDetailsDto, UpdateUserDetailsError> result = await ServiceAsAnotherUser(
                currentUserRole,
                caller.CognitoUsername
            )
            .UpdateUserDetails(targetUser.Id, command, Ct);

        UserInformationDto updatedUser = await Service.GetCurrentUser(Ct);
        List<UserAudit> audits = await GetFieldUpdatedAudits(targetUser.Id);
        if (isAllowed)
        {
            result.ShouldBeSuccess();
            GetEditableUserDetail(updatedUser, property).ShouldBe(command.Value);
            UserAudit audit = audits.ShouldHaveSingleItem();
            audit.NewValue.ShouldBe(command.Value);
            audit.UpdatedBy.ShouldBe(caller.Id);
        }
        else
        {
            result.ShouldBeError().ShouldBeOfType<UpdateUserDetailsError.Unauthorised>();
            GetEditableUserDetail(updatedUser, property).ShouldBe(originalValue);
            audits.ShouldBeEmpty();
        }
    }

    [Theory]
    [InlineData(UserRole.Standard)]
    [InlineData(UserRole.Champion)]
    [InlineData(UserRole.Super)]
    public async Task UpdateUserEmail_WhenUserIsUpdatingTheirOwnEmail_ShouldSucceedRegardlessOfRole(
        UserRole currentUserRole
    )
    {
        const string newEmail = "my-new-email@email.com";
        User currentUser = await CreateExistingCurrentUser();
        _harness.UpdateCurrentUser(x => x with { UserRole = currentUserRole });

        Result<UpdateUserEmailError> result = await Service.UpdateUserEmail(
            currentUser.Id,
            new UpdateUserEmailCommand() { Value = newEmail },
            Ct
        );

        result.ShouldBeSuccess();
        UserInformationDto updatedUser = await Service.GetCurrentUser(Ct);
        updatedUser.PendingWorkEmail.ShouldNotBeNull().Value.ShouldBe(newEmail);
    }

    [Theory]
    [InlineData(UserRole.Super, true)]
    [InlineData(UserRole.Champion, false)]
    [InlineData(UserRole.Standard, false)]
    public async Task UpdateUserEmail_WhenUpdatingAnotherUsersEmail_OnlySuperUsersAreAllowed(
        UserRole currentUserRole,
        bool isAllowed
    )
    {
        const string newEmail = "my-new-email@email.com";
        _mockEmailVerificationLinkCreator
            .GetVerificationLink(Arg.Any<string>())
            .Returns(callInfo => new Uri($"http://{callInfo.Arg<string>()}"));
        User targetUser = await CreateExistingCurrentUser();

        Result<UpdateUserEmailError> result = await ServiceAsAnotherUser(currentUserRole)
            .UpdateUserEmail(targetUser.Id, new UpdateUserEmailCommand() { Value = newEmail }, Ct);

        // The main harness acts as the target user, so it can read back their details.
        UserInformationDto updatedUser = await Service.GetCurrentUser(Ct);
        if (isAllowed)
        {
            result.ShouldBeSuccess();
            updatedUser.PendingWorkEmail.ShouldNotBeNull().Value.ShouldBe(newEmail);
            _harness
                .Emails.Sent.OfType<EmailChangeVerificationRequestEmail>()
                .ShouldHaveSingleItem();
        }
        else
        {
            result.ShouldBeError().ShouldBeOfType<UpdateUserEmailError.Unauthorised>();
            updatedUser.PendingWorkEmail.ShouldBeNull();
            _harness.Emails.Sent.OfType<EmailChangeVerificationRequestEmail>().ShouldBeEmpty();
        }
    }

    [Theory]
    [InlineData((int)UserOrgMembershipStatus.AwaitingSetup, EditableUserDetail.FullName)]
    [InlineData((int)UserOrgMembershipStatus.AwaitingSetup, EditableUserDetail.WorkPhone)]
    [InlineData((int)UserOrgMembershipStatus.Deactivated, EditableUserDetail.FullName)]
    [InlineData((int)UserOrgMembershipStatus.Deactivated, EditableUserDetail.WorkPhone)]
    [InlineData((int)UserOrgMembershipStatus.Removed, EditableUserDetail.FullName)]
    [InlineData((int)UserOrgMembershipStatus.Removed, EditableUserDetail.WorkPhone)]
    public async Task UpdateUserDetails_WhenUserStatusDoesNotPermitChanges_ShouldReturnErrorWithoutChanges(
        int status,
        EditableUserDetail property
    )
    {
        await AddCallerUser();
        (User target, _) = await AddUserWithMembership(status: (UserOrgMembershipStatus)status);
        UpdateUserDetailsCommand command = GenerateUpdateUserDetailsCommand(property, target);

        Result<UserDetailsDto, UpdateUserDetailsError> result = await Service.UpdateUserDetails(
            target.Id,
            command,
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<UpdateUserDetailsError.InvalidUserState>();
        User databaseUser = (
            await _harness.GetClearedContext().Users.FindAsync([target.Id], Ct)
        ).ShouldNotBeNull();
        databaseUser.FullName.ShouldBe(target.FullName);
        databaseUser.WorkTelephone.ShouldBe(target.WorkTelephone);
        databaseUser.UpdatedAt.ShouldBe(ToStoredPrecision(target.UpdatedAt));
    }

    [Theory]
    [InlineData((int)UserOrgMembershipStatus.Active, EditableUserDetail.FullName)]
    [InlineData((int)UserOrgMembershipStatus.Active, EditableUserDetail.WorkPhone)]
    [InlineData((int)UserOrgMembershipStatus.Inactive, EditableUserDetail.FullName)]
    [InlineData((int)UserOrgMembershipStatus.Inactive, EditableUserDetail.WorkPhone)]
    public async Task UpdateUserDetails_WhenUserStatusPermitsChanges_ShouldSucceed(
        int status,
        EditableUserDetail property
    )
    {
        await AddCallerUser();
        (User target, _) = await AddUserWithMembership(status: (UserOrgMembershipStatus)status);
        UpdateUserDetailsCommand command = GenerateUpdateUserDetailsCommand(property, target);

        Result<UserDetailsDto, UpdateUserDetailsError> result = await Service.UpdateUserDetails(
            target.Id,
            command,
            Ct
        );

        result.ShouldBeSuccess();
    }

    [Theory]
    [InlineData((int)UserOrgMembershipStatus.AwaitingSetup)]
    [InlineData((int)UserOrgMembershipStatus.Deactivated)]
    [InlineData((int)UserOrgMembershipStatus.Removed)]
    public async Task UpdateUserEmail_WhenUserStatusDoesNotPermitChanges_ShouldReturnErrorWithoutChanges(
        int status
    )
    {
        await AddCallerUser();
        (User target, _) = await AddUserWithMembership(status: (UserOrgMembershipStatus)status);

        Result<UpdateUserEmailError> result = await Service.UpdateUserEmail(
            target.Id,
            new UpdateUserEmailCommand() { Value = "my-new-email@email.com" },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<UpdateUserEmailError.InvalidUserState>();
        User databaseUser = (
            await _harness.GetClearedContext().Users.FindAsync([target.Id], Ct)
        ).ShouldNotBeNull();
        databaseUser
            .PendingEmail.TryGetData(_currentDateTime, _pendingEmailTimeout)
            .TryGetSuccessValue(out _)
            .ShouldBeFalse();
        databaseUser.UpdatedAt.ShouldBe(ToStoredPrecision(target.UpdatedAt));
        _harness.Emails.Sent.OfType<EmailChangeVerificationRequestEmail>().ShouldBeEmpty();
    }

    [Theory]
    [InlineData((int)UserOrgMembershipStatus.Active)]
    [InlineData((int)UserOrgMembershipStatus.Inactive)]
    public async Task UpdateUserEmail_WhenUserStatusPermitsChanges_ShouldSucceed(int status)
    {
        _mockEmailVerificationLinkCreator
            .GetVerificationLink(Arg.Any<string>())
            .Returns(callInfo => new Uri($"http://{callInfo.Arg<string>()}"));
        await AddCallerUser();
        (User target, _) = await AddUserWithMembership(status: (UserOrgMembershipStatus)status);

        Result<UpdateUserEmailError> result = await Service.UpdateUserEmail(
            target.Id,
            new UpdateUserEmailCommand() { Value = "my-new-email@email.com" },
            Ct
        );

        result.ShouldBeSuccess();
    }

    private Task<List<UserAudit>> GetFieldUpdatedAudits(int userId) =>
        _harness
            .GetClearedContext()
            .UserAudits.Where(a => a.UserId == userId && a.EventType == IamEventType.FieldUpdated)
            .ToListAsync(Ct);

    /// <summary>
    /// Creates a service acting as a different user with the given role. The user does not exist
    /// in the database unless the username of one that does is given.
    /// </summary>
    private IUserService ServiceAsAnotherUser(
        UserRole role,
        CognitoUsername? cognitoUsername = null
    )
    {
        return new ServiceTestHarness<IUserService>(_harness)
            .UpdateCurrentTime(_currentDateTime)
            .ConfigureServices(services => services.AddSingleton(_mockEmailVerificationLinkCreator))
            .UpdateCurrentUser(x =>
                x with
                {
                    CognitoUsername = cognitoUsername ?? CognitoUsername.GenerateNew(),
                    Email = "otheruser@email.com",
                    UserRole = role,
                }
            )
            .Service;
    }

    private UpdateUserDetailsCommand GenerateUpdateUserDetailsCommand(
        EditableUserDetail property,
        User user
    )
    {
        string? currentValue = property switch
        {
            EditableUserDetail.FullName => user.FullName,
            EditableUserDetail.WorkPhone => user.WorkTelephone,
            _ => throw new UnreachableException(),
        };

        // The phone faker picks from a short list, so make sure the value actually changes.
        string value;
        do
        {
            value = property switch
            {
                EditableUserDetail.FullName => _faker.Name.FullName(),
                EditableUserDetail.WorkPhone => new TelephoneNumberFaker().Generate(),
                _ => throw new UnreachableException(),
            };
        } while (string.Equals(value, currentValue, StringComparison.Ordinal));

        return _updateUserDetailsCommandFaker.Generate() with
        {
            Property = property,
            Value = value,
        };
    }

    private static string GetEditableUserDetail(
        UserInformationDto user,
        EditableUserDetail property
    )
    {
        return property switch
        {
            EditableUserDetail.FullName => user.FullName,
            EditableUserDetail.WorkPhone => user.WorkTelephone,
            _ => throw new UnreachableException(),
        };
    }

    private IEnumerable<int> GetOrganisationIdsFromUserEmails(string emailAddress)
    {
        return (
            _seededUsers
                .FirstOrDefault(x =>
                    string.Equals(x.WorkEmail, emailAddress, StringComparison.OrdinalIgnoreCase)
                )
                ?.UserOrgMemberships!.Select(x => x.OrganisationId)
            ?? Enumerable.Empty<int>()
        )
            .Concat(
                _userRegistrationRequests
                    .Where(x =>
                        string.Equals(x.WorkEmail, emailAddress, StringComparison.OrdinalIgnoreCase)
                    )
                    .Select(x => x.OrganisationId)
            )
            .Distinct();
    }

    private async Task<User> CreateExistingCurrentUser()
    {
        Organisation org = await AddEntity(
            _organisationFaker.Generate(),
            TestContext.Current.CancellationToken
        );
        IUserAdministrationService userAdministrationService =
            new ServiceTestHarness<IUserAdministrationService>(_harness)
                .UpdateCurrentUser(x =>
                    x with
                    {
                        CognitoUsername = _seededUsers.First().CognitoUsername,
                    }
                )
                .Service;
        Faker<OnboardUserCommandDto> onboardingUserFaker = new OnboardUserCommandDtoFaker().RuleFor(
            x => x.OrganisationId,
            _ => org.Id
        );
        Result<int, OnboardUserError> result = await userAdministrationService.OnboardUser(
            onboardingUserFaker.Generate(),
            TestContext.Current.CancellationToken
        );
        int userId = result.Match(
            x => x,
            (e) => throw new InvalidOperationException("Failed to create an initial user")
        );
        User user =
            await Context
                .Users.Include(x => x.UserOrgMemberships)
                .FirstOrDefaultAsync(x => x.Id == userId, TestContext.Current.CancellationToken)
            ?? throw new InvalidOperationException("Could not find created user.");
        user.FinaliseSetup(_currentDateTime);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        _harness = _harness.UpdateCurrentUser(user);

        return user;
    }

    [Theory]
    [InlineData((int)UserOrgMembershipStatus.AwaitingSetup)]
    [InlineData((int)UserOrgMembershipStatus.Active)]
    [InlineData((int)UserOrgMembershipStatus.Inactive)]
    [InlineData((int)UserOrgMembershipStatus.Deactivated)]
    [InlineData((int)UserOrgMembershipStatus.Removed)]
    public async Task GetUserDetailsWithinOrganisation_MapsUserAndMembershipFields_WhenTheUserIsAMember(
        int status
    )
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership(
            status: (UserOrgMembershipStatus)status
        );

        GetUserInformationResult result = await Service.GetUserDetailsWithinOrganisation(
            user.Id,
            membership.OrganisationId,
            TestContext.Current.CancellationToken
        );

        UserInformationDto dto = result.ShouldBeSuccess();
        dto.ShouldBe(
            new UserInformationDto()
            {
                UserId = user.Id,
                FullName = user.FullName,
                WorkEmail = user.WorkEmail,
                WorkTelephone = user.WorkTelephone!,
                OrganisationMembershipId = membership.Id,
                OrganisationId = membership.OrganisationId,
                OrganisationName = membership.Organisation!.OrganisationName,
                OrganisationType = membership.Organisation.OrganisationType,
                UserRole = membership.UserRole,
                Status = (UserOrgStatus)membership.Status,
                AllowedPharmaceuticalEntity = membership.Organisation.AllowedPharmaceuticalEntity,
                Actions = dto.Actions, // ignored for this
            }
        );
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisation_ReturnsEmptyTelephone_WhenTheUserHasNone()
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership(configureUser: x =>
            x.RuleFor(u => u.WorkTelephone, _ => null)
        );

        GetUserInformationResult result = await Service.GetUserDetailsWithinOrganisation(
            user.Id,
            membership.OrganisationId,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().WorkTelephone.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisation_ReturnsTheRoleForTheRequestedOrganisation_WhenTheUserBelongsToSeveral()
    {
        User user = _userFaker.Generate();
        UserOrgMembership standardMembership = _userOrgMembershipFaker
            .Generate()
            .Update(x =>
            {
                x.User = user;
                x.Organisation = _organisationFaker.Generate();
                x.UserRole = UserRole.Standard;
            });
        UserOrgMembership championMembership = _userOrgMembershipFaker
            .Generate()
            .Update(x =>
            {
                x.User = user;
                x.Organisation = _organisationFaker.Generate();
                x.UserRole = UserRole.Champion;
            });
        await AddEntities(
            new[] { standardMembership, championMembership },
            TestContext.Current.CancellationToken
        );
        GetUserInformationResult standardResult = await Service.GetUserDetailsWithinOrganisation(
            user.Id,
            standardMembership.OrganisationId,
            TestContext.Current.CancellationToken
        );
        GetUserInformationResult championResult = await Service.GetUserDetailsWithinOrganisation(
            user.Id,
            championMembership.OrganisationId,
            TestContext.Current.CancellationToken
        );

        standardResult.ShouldBeSuccess().UserRole.ShouldBe(UserRole.Standard);
        championResult.ShouldBeSuccess().UserRole.ShouldBe(UserRole.Champion);
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisation_ReturnsOrganisationNotFoundError_WhenOrganisationDoesNotExist()
    {
        GetUserInformationResult result = await Service.GetUserDetailsWithinOrganisation(
            userId: 1,
            organisationId: 99,
            TestContext.Current.CancellationToken
        );

        GetUsersError.OrganisationNotFound notFound = result
            .ShouldBeError()
            .ShouldBeOfType<GetUsersError.OrganisationNotFound>();
        notFound.OrganisationId.ShouldBe(99);
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisation_ReturnsUserNotFoundError_WhenTheUserIsNotAMemberOfTheOrganisation()
    {
        (User user, _) = await AddUserWithMembership();
        Organisation otherOrganisation = await AddEntity(
            _organisationFaker.Generate(),
            TestContext.Current.CancellationToken
        );

        GetUserInformationResult result = await Service.GetUserDetailsWithinOrganisation(
            user.Id,
            otherOrganisation.Id,
            TestContext.Current.CancellationToken
        );

        GetUsersError.UserNotFound notFound = result
            .ShouldBeError()
            .ShouldBeOfType<GetUsersError.UserNotFound>();
        notFound.UserId.ShouldBe(user.Id);
        notFound.OrganisationId.ShouldBe(otherOrganisation.Id);
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisation_WhenOrganisationIsNotSelected_ThrowsMismatch()
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership();
        IUserService service = new ServiceTestHarness<IUserService>(Context)
            .UpdateCurrentUser(x => ChampionWithAnotherOrganisationSelected(x, membership))
            .Service;

        SelectedOrganisationMismatchException exception =
            await Should.ThrowAsync<SelectedOrganisationMismatchException>(() =>
                service.GetUserDetailsWithinOrganisation(
                    user.Id,
                    membership.OrganisationId,
                    TestContext.Current.CancellationToken
                )
            );

        exception.OrganisationId.ShouldBe(membership.OrganisationId);
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisation_WhenOrganisationIsNotSelectedAndUserIsNotInIt_ThrowsMismatch()
    {
        (_, UserOrgMembership membership) = await AddUserWithMembership();
        (User otherUser, _) = await AddUserWithMembership();
        IUserService service = new ServiceTestHarness<IUserService>(Context)
            .UpdateCurrentUser(x => ChampionWithAnotherOrganisationSelected(x, membership))
            .Service;

        await Should.ThrowAsync<SelectedOrganisationMismatchException>(() =>
            service.GetUserDetailsWithinOrganisation(
                otherUser.Id,
                membership.OrganisationId,
                TestContext.Current.CancellationToken
            )
        );
    }

    [Theory]
    [InlineData(UserRole.Super, true)]
    [InlineData(UserRole.Champion, false)]
    [InlineData(UserRole.Standard, false)]
    public async Task GetUserDetailsWithinOrganisation_ReturnsNotAllowedError_WhenTheOrganisationIsNotTheCallersOwn(
        UserRole callerRole,
        bool isAllowedToAccess
    )
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership();
        IUserService service = new ServiceTestHarness<IUserService>(Context)
            .UpdateCurrentUser(x =>
                x with
                {
                    UserRole = callerRole,
                    OrganisationId = membership.OrganisationId + 1,
                }
            )
            .Service;

        GetUserInformationResult result = await service.GetUserDetailsWithinOrganisation(
            user.Id,
            membership.OrganisationId,
            TestContext.Current.CancellationToken
        );

        if (isAllowedToAccess)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            result.ShouldBeError().ShouldBeOfType<GetUsersError.NotAllowed>();
        }
    }

    [Theory]
    [InlineData(UserRole.Super, true)]
    [InlineData(UserRole.Champion, true)]
    [InlineData(UserRole.Standard, false)]
    public async Task GetUserDetailsWithinOrganisation_OnlyAllowsChampionsAndSupers_WhenTheOrganisationIsTheCallersOwn(
        UserRole callerRole,
        bool isAllowedToAccess
    )
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership();
        IUserService service = new ServiceTestHarness<IUserService>(Context)
            .UpdateCurrentUser(x =>
                x with
                {
                    UserRole = callerRole,
                    OrganisationId = membership.OrganisationId,
                }
            )
            .Service;

        GetUserInformationResult result = await service.GetUserDetailsWithinOrganisation(
            user.Id,
            membership.OrganisationId,
            TestContext.Current.CancellationToken
        );

        if (isAllowedToAccess)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            result.ShouldBeError().ShouldBeOfType<GetUsersError.NotAllowed>();
        }
    }

    [Theory]
    [InlineData(UserRole.Super, (int)UserOrgMembershipStatus.AwaitingSetup)]
    [InlineData(UserRole.Super, (int)UserOrgMembershipStatus.Active)]
    [InlineData(UserRole.Super, (int)UserOrgMembershipStatus.Inactive)]
    [InlineData(UserRole.Super, (int)UserOrgMembershipStatus.Deactivated)]
    [InlineData(UserRole.Super, (int)UserOrgMembershipStatus.Removed)]
    [InlineData(UserRole.Champion, (int)UserOrgMembershipStatus.AwaitingSetup)]
    [InlineData(UserRole.Champion, (int)UserOrgMembershipStatus.Active)]
    [InlineData(UserRole.Champion, (int)UserOrgMembershipStatus.Inactive)]
    [InlineData(UserRole.Champion, (int)UserOrgMembershipStatus.Deactivated)]
    [InlineData(UserRole.Champion, (int)UserOrgMembershipStatus.Removed)]
    public async Task GetUserDetailsWithinOrganisation_ReturnsActionsPermittedForTheMembershipStatus(
        UserRole callerRole,
        int statusValue
    )
    {
        var status = (UserOrgMembershipStatus)statusValue;
        (User user, UserOrgMembership membership) = await AddUserWithMembership(status: status);
        _harness.UpdateCurrentUser(x =>
            x with
            {
                UserRole = callerRole,
                OrganisationId = membership.OrganisationId,
            }
        );
        UserMembershipAction[] superOnlyActions =
        [
            UserMembershipAction.RemoveUser,
            UserMembershipAction.ManageUserDetails,
        ];
        UserMembershipAction[] expected = UserOrgMembership
            .GetPermittedActions(status)
            .Where(action => callerRole == UserRole.Super || !superOnlyActions.Contains(action))
            .ToArray();

        GetUserInformationResult result = await Service.GetUserDetailsWithinOrganisation(
            user.Id,
            membership.OrganisationId,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Actions.ShouldBe(expected, ignoreOrder: true);
    }

    [Theory]
    [InlineData(UserRole.Super, true)]
    [InlineData(UserRole.Champion, false)]
    public async Task GetUserDetailsWithinOrganisation_OnlyAllowsSuperUsersToManageDetails(
        UserRole callerRole,
        bool shouldOfferManageDetails
    )
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership(
            status: UserOrgMembershipStatus.Active
        );
        _harness.UpdateCurrentUser(x =>
            x with
            {
                UserRole = callerRole,
                OrganisationId = membership.OrganisationId,
            }
        );

        GetUserInformationResult result = await Service.GetUserDetailsWithinOrganisation(
            user.Id,
            membership.OrganisationId,
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeSuccess()
            .Actions.Contains(UserMembershipAction.ManageUserDetails)
            .ShouldBe(shouldOfferManageDetails);
    }

    [Theory]
    [InlineData(UserRole.Super, UserOrgStatus.AwaitingSetup, true)]
    [InlineData(UserRole.Super, UserOrgStatus.Active, true)]
    [InlineData(UserRole.Super, UserOrgStatus.Inactive, true)]
    [InlineData(UserRole.Super, UserOrgStatus.Deactivated, true)]
    [InlineData(UserRole.Super, UserOrgStatus.Removed, false)]
    [InlineData(UserRole.Champion, UserOrgStatus.AwaitingSetup, false)]
    [InlineData(UserRole.Champion, UserOrgStatus.Active, false)]
    [InlineData(UserRole.Champion, UserOrgStatus.Inactive, false)]
    [InlineData(UserRole.Champion, UserOrgStatus.Deactivated, false)]
    [InlineData(UserRole.Champion, UserOrgStatus.Removed, false)]
    public async Task GetUserDetailsWithinOrganisation_ShouldOfferRemovalOnlyToSuperUsersInRemovableStates(
        UserRole callerRole,
        UserOrgStatus status,
        bool shouldOfferRemoval
    )
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership(
            status: (UserOrgMembershipStatus)status
        );
        _harness.UpdateCurrentUser(x =>
            x with
            {
                UserRole = callerRole,
                OrganisationId = membership.OrganisationId,
            }
        );

        GetUserInformationResult result = await Service.GetUserDetailsWithinOrganisation(
            user.Id,
            membership.OrganisationId,
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeSuccess()
            .Actions.Contains(UserMembershipAction.RemoveUser)
            .ShouldBe(shouldOfferRemoval);
    }

    [Theory]
    [InlineData(UserRole.Super, (int)UserOrgMembershipStatus.Active, true)]
    [InlineData(UserRole.Super, (int)UserOrgMembershipStatus.Inactive, true)]
    [InlineData(UserRole.Super, (int)UserOrgMembershipStatus.AwaitingSetup, false)]
    [InlineData(UserRole.Super, (int)UserOrgMembershipStatus.Deactivated, false)]
    [InlineData(UserRole.Super, (int)UserOrgMembershipStatus.Removed, false)]
    [InlineData(UserRole.Champion, (int)UserOrgMembershipStatus.Active, true)]
    public async Task GetUserDetailsWithinOrganisation_WhenViewingYourself_OnlyOffersManagingOwnDetails(
        UserRole callerRole,
        int statusValue,
        bool shouldOfferManageDetails
    )
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership(
            status: (UserOrgMembershipStatus)statusValue
        );
        _harness.UpdateCurrentUser(x =>
            x with
            {
                UserRole = callerRole,
                OrganisationId = membership.OrganisationId,
                CognitoUsername = user.CognitoUsername,
            }
        );
        UserMembershipAction[] expected = shouldOfferManageDetails
            ? [UserMembershipAction.ManageUserDetails]
            : [];

        GetUserInformationResult result = await Service.GetUserDetailsWithinOrganisation(
            user.Id,
            membership.OrganisationId,
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().Actions.ShouldBe(expected);
    }

    [Theory]
    [InlineData((int)UserOrgMembershipStatus.AwaitingSetup)]
    [InlineData((int)UserOrgMembershipStatus.Active)]
    [InlineData((int)UserOrgMembershipStatus.Inactive)]
    [InlineData((int)UserOrgMembershipStatus.Deactivated)]
    [InlineData((int)UserOrgMembershipStatus.Removed)]
    public async Task GetUserDetailsWithinOrganisationAdminView_MapsUserAndMembershipFields_WhenTheUserIsAMember(
        int status
    )
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership(
            status: (UserOrgMembershipStatus)status
        );

        GetUserInformationAdminViewResult result =
            await Service.GetUserDetailsWithinOrganisationAdminView(
                user.Id,
                membership.OrganisationId,
                TestContext.Current.CancellationToken
            );

        UserInformationAdminViewDto dto = result.ShouldBeSuccess();
        dto.ShouldBe(
            new UserInformationAdminViewDto(
                mfaInformation: MfaInformationDto.UnknownInformation(),
                hasMultipleOrganisations: false,
                new UserInformationDto()
                {
                    UserId = user.Id,
                    FullName = user.FullName,
                    WorkEmail = user.WorkEmail,
                    WorkTelephone = user.WorkTelephone!,
                    OrganisationMembershipId = membership.Id,
                    OrganisationId = membership.OrganisationId,
                    OrganisationName = membership.Organisation!.OrganisationName,
                    OrganisationType = membership.Organisation.OrganisationType,
                    UserRole = membership.UserRole,
                    Status = (UserOrgStatus)membership.Status,
                    AllowedPharmaceuticalEntity = membership
                        .Organisation
                        .AllowedPharmaceuticalEntity,
                    Actions = dto.Actions, // covered by the dedicated actions tests
                }
            )
        );
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisationAdminView_ReturnsEmptyTelephone_WhenTheUserHasNone()
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership(configureUser: x =>
            x.RuleFor(u => u.WorkTelephone, _ => null)
        );

        GetUserInformationAdminViewResult result =
            await Service.GetUserDetailsWithinOrganisationAdminView(
                user.Id,
                membership.OrganisationId,
                TestContext.Current.CancellationToken
            );

        result.ShouldBeSuccess().WorkTelephone.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisationAdminView_ReturnsUnknownMfa_WhenTheUserHasNotSetUpMfa()
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership();
        AddCognitoAccount(user);

        GetUserInformationAdminViewResult result =
            await Service.GetUserDetailsWithinOrganisationAdminView(
                user.Id,
                membership.OrganisationId,
                TestContext.Current.CancellationToken
            );

        result.ShouldBeSuccess().MfaInformation.ShouldBe(MfaInformationDto.UnknownInformation());
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisationAdminView_ReturnsAuthenticatorAppMfa_WhenTheUserHasSetUpASoftwareToken()
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership();
        _harness.Cognito.AddCurrentUser(
            _mockUserFaker.Generate() with
            {
                Username = user.CognitoUsername.Value,
                MfaSetup = true,
            }
        );

        GetUserInformationAdminViewResult result =
            await Service.GetUserDetailsWithinOrganisationAdminView(
                user.Id,
                membership.OrganisationId,
                TestContext.Current.CancellationToken
            );

        MfaInformationDto mfa = result.ShouldBeSuccess().MfaInformation;
        mfa.AuthApp.ShouldBeOfType<MfaInformationDto.AuthAppMfaInformationSet>();
        mfa.Sms.ShouldBeOfType<MfaInformationDto.SmsMfaInformationNotEnabled>();
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisationAdminView_ReturnsSmsMfaWithAnObfuscatedPhoneNumber_WhenTheUserHasSetUpSms()
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership();
        AddCognitoAccount(user);
        await _harness.Cognito.Mock.AdminUpdateUserAttributesAsync(
            new AdminUpdateUserAttributesRequest
            {
                Username = user.CognitoUsername.Value,
                UserAttributes = [new() { Name = "phone_number", Value = "+447700900123" }],
            },
            TestContext.Current.CancellationToken
        );

        GetUserInformationAdminViewResult result =
            await Service.GetUserDetailsWithinOrganisationAdminView(
                user.Id,
                membership.OrganisationId,
                TestContext.Current.CancellationToken
            );

        MfaInformationDto mfa = result.ShouldBeSuccess().MfaInformation;
        mfa.AuthApp.ShouldBeOfType<MfaInformationDto.AuthAppMfaInformationNotEnabled>();
        mfa.Sms.ShouldBeOfType<MfaInformationDto.SmsMfaInformationSet>()
            .PhoneNumber.ShouldBe("+44******0123");
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisationAdminView_ReturnsSmsMfaWithAnObfuscatedPhoneNumberShowingCountryCode_WhenTheUserHasANonUkNumber()
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership();
        AddCognitoAccount(user);
        await _harness.Cognito.Mock.AdminUpdateUserAttributesAsync(
            new AdminUpdateUserAttributesRequest
            {
                Username = user.CognitoUsername.Value,
                UserAttributes = [new() { Name = "phone_number", Value = "+12025550123" }],
            },
            TestContext.Current.CancellationToken
        );

        GetUserInformationAdminViewResult result =
            await Service.GetUserDetailsWithinOrganisationAdminView(
                user.Id,
                membership.OrganisationId,
                TestContext.Current.CancellationToken
            );

        MfaInformationDto mfa = result.ShouldBeSuccess().MfaInformation;
        mfa.AuthApp.ShouldBeOfType<MfaInformationDto.AuthAppMfaInformationNotEnabled>();
        mfa.Sms.ShouldBeOfType<MfaInformationDto.SmsMfaInformationSet>()
            .PhoneNumber.ShouldBe("+1******0123");
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisationAdminView_ReturnsNullPhoneNumber_WhenSmsIsEnabledWithoutAPhoneNumber()
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership();
        _harness
            .Cognito.Mock.AdminGetUserAsync(
                Arg.Is<AdminGetUserRequest>(r => r.Username == user.CognitoUsername.Value),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Task.FromResult(
                    new AdminGetUserResponse
                    {
                        Username = user.CognitoUsername.Value,
                        UserAttributes = [],
                        UserMFASettingList = ["SMS_MFA"],
                    }
                )
            );

        GetUserInformationAdminViewResult result =
            await Service.GetUserDetailsWithinOrganisationAdminView(
                user.Id,
                membership.OrganisationId,
                Ct
            );

        result
            .ShouldBeSuccess()
            .MfaInformation.Sms.ShouldBeOfType<MfaInformationDto.SmsMfaInformationSet>()
            .PhoneNumber.ShouldBeNull();
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisationAdminView_ReturnsNullUpdatedAt_WhenNoMfaUpdatedAuditExists()
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership();
        AddCognitoAccount(user, mfaSetup: true);

        GetUserInformationAdminViewResult result =
            await Service.GetUserDetailsWithinOrganisationAdminView(
                user.Id,
                membership.OrganisationId,
                Ct
            );

        result
            .ShouldBeSuccess()
            .MfaInformation.AuthApp.ShouldBeOfType<MfaInformationDto.AuthAppMfaInformationSet>()
            .UpdatedAt.ShouldBeNull();
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisationAdminView_ReturnsLatestMfaUpdatedAuditPerMethod()
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership();
        User otherUser = await AddEntity(_userFaker.Generate(), Ct);
        AddCognitoAccount(user, mfaSetup: true);
        await _harness.Cognito.Mock.AdminUpdateUserAttributesAsync(
            new AdminUpdateUserAttributesRequest
            {
                Username = user.CognitoUsername.Value,
                UserAttributes = [new() { Name = "phone_number", Value = "+447700900123" }],
            },
            Ct
        );
        DateTime latestAuthApp = new(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc);
        DateTime latestSms = new(2026, 2, 1, 9, 0, 0, DateTimeKind.Utc);
        Context.UserAudits.AddRange(
            MfaAudit(user.Id, MfaMethod.AuthenticatorApp, latestAuthApp.AddDays(-10)),
            MfaAudit(user.Id, MfaMethod.AuthenticatorApp, latestAuthApp),
            MfaAudit(user.Id, MfaMethod.Sms, latestSms),
            MfaAudit(otherUser.Id, MfaMethod.Sms, latestSms.AddDays(5)),
            new UserAudit
            {
                UserId = user.Id,
                EventType = IamEventType.FieldUpdated,
                UpdatedAt = latestAuthApp.AddDays(5),
                NewValue = nameof(MfaMethod.AuthenticatorApp),
            }
        );
        await Context.SaveChangesAsync(Ct);

        GetUserInformationAdminViewResult result =
            await Service.GetUserDetailsWithinOrganisationAdminView(
                user.Id,
                membership.OrganisationId,
                Ct
            );

        MfaInformationDto mfa = result.ShouldBeSuccess().MfaInformation;
        mfa.AuthApp.ShouldBeOfType<MfaInformationDto.AuthAppMfaInformationSet>()
            .UpdatedAt.ShouldBe(latestAuthApp);
        mfa.Sms.ShouldBeOfType<MfaInformationDto.SmsMfaInformationSet>()
            .UpdatedAt.ShouldBe(latestSms);
    }

    private static UserAudit MfaAudit(int userId, MfaMethod method, DateTime updatedAt) =>
        new()
        {
            UserId = userId,
            EventType = IamEventType.MfaUpdated,
            UpdatedBy = userId,
            UpdatedAt = updatedAt,
            NewValue = method.ToString(),
        };

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public async Task GetUserDetailsWithinOrganisationAdminView_ReturnsWhetherTheUserHasMultipleOrganisations(
        int numberOfMemberships,
        bool expected
    )
    {
        (User user, UserOrgMembership[] memberships) = await AddUserWithManyMemberships(
            numberOfMemberships,
            organisationStatus: UserOrgStatus.Active
        );

        GetUserInformationAdminViewResult result =
            await Service.GetUserDetailsWithinOrganisationAdminView(
                user.Id,
                memberships[0].OrganisationId,
                TestContext.Current.CancellationToken
            );

        result.ShouldBeSuccess().HasMultipleOrganisations.ShouldBe(expected);
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisationAdminView_DoesNotCountOrganisationsThatCannotBeSelected()
    {
        (User user, UserOrgMembership[] memberships) = await AddUserWithManyMemberships(
            2,
            organisationStatus: UserOrgStatus.Active
        );
        await Context
            .Organisations.Where(x => x.Id == memberships[1].OrganisationId)
            .ExecuteUpdateAsync(
                x => x.SetProperty(o => o.Status, UserOrgStatus.Inactive),
                TestContext.Current.CancellationToken
            );

        GetUserInformationAdminViewResult result =
            await Service.GetUserDetailsWithinOrganisationAdminView(
                user.Id,
                memberships[0].OrganisationId,
                TestContext.Current.CancellationToken
            );

        result.ShouldBeSuccess().HasMultipleOrganisations.ShouldBeFalse();
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisationAdminView_ReturnsTheRoleForTheRequestedOrganisation_WhenTheUserBelongsToSeveral()
    {
        User user = _userFaker.Generate();
        UserOrgMembership standardMembership = _userOrgMembershipFaker
            .Generate()
            .Update(x =>
            {
                x.User = user;
                x.Organisation = _organisationFaker.Generate();
                x.UserRole = UserRole.Standard;
            });
        UserOrgMembership championMembership = _userOrgMembershipFaker
            .Generate()
            .Update(x =>
            {
                x.User = user;
                x.Organisation = _organisationFaker.Generate();
                x.UserRole = UserRole.Champion;
            });
        await AddEntities(
            new[] { standardMembership, championMembership },
            TestContext.Current.CancellationToken
        );

        GetUserInformationAdminViewResult standardResult =
            await Service.GetUserDetailsWithinOrganisationAdminView(
                user.Id,
                standardMembership.OrganisationId,
                TestContext.Current.CancellationToken
            );
        GetUserInformationAdminViewResult championResult =
            await Service.GetUserDetailsWithinOrganisationAdminView(
                user.Id,
                championMembership.OrganisationId,
                TestContext.Current.CancellationToken
            );

        standardResult.ShouldBeSuccess().UserRole.ShouldBe(UserRole.Standard);
        championResult.ShouldBeSuccess().UserRole.ShouldBe(UserRole.Champion);
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisationAdminView_ReturnsOrganisationNotFoundError_WhenOrganisationDoesNotExist()
    {
        GetUserInformationAdminViewResult result =
            await Service.GetUserDetailsWithinOrganisationAdminView(
                userId: 1,
                organisationId: 99,
                TestContext.Current.CancellationToken
            );

        GetUsersError.OrganisationNotFound notFound = result
            .ShouldBeError()
            .ShouldBeOfType<GetUsersError.OrganisationNotFound>();
        notFound.OrganisationId.ShouldBe(99);
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisationAdminView_ReturnsUserNotFoundError_WhenTheUserIsNotAMemberOfTheOrganisation()
    {
        (User user, _) = await AddUserWithMembership();
        Organisation otherOrganisation = await AddEntity(
            _organisationFaker.Generate(),
            TestContext.Current.CancellationToken
        );

        GetUserInformationAdminViewResult result =
            await Service.GetUserDetailsWithinOrganisationAdminView(
                user.Id,
                otherOrganisation.Id,
                TestContext.Current.CancellationToken
            );

        GetUsersError.UserNotFound notFound = result
            .ShouldBeError()
            .ShouldBeOfType<GetUsersError.UserNotFound>();
        notFound.UserId.ShouldBe(user.Id);
        notFound.OrganisationId.ShouldBe(otherOrganisation.Id);
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisationAdminView_ReturnsUserNotFoundError_WhenTheUserDoesNotExist()
    {
        (_, UserOrgMembership membership) = await AddUserWithMembership();

        GetUserInformationAdminViewResult result =
            await Service.GetUserDetailsWithinOrganisationAdminView(
                userId: int.MaxValue,
                membership.OrganisationId,
                TestContext.Current.CancellationToken
            );

        GetUsersError.UserNotFound notFound = result
            .ShouldBeError()
            .ShouldBeOfType<GetUsersError.UserNotFound>();
        notFound.UserId.ShouldBe(int.MaxValue);
        notFound.OrganisationId.ShouldBe(membership.OrganisationId);
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisationAdminView_AllowsSuperUsers_WhenTheOrganisationIsNotTheCallersOwn()
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership();
        IUserService service = new ServiceTestHarness<IUserService>(Context)
            .UpdateCurrentUser(x =>
                x with
                {
                    UserRole = UserRole.Super,
                    OrganisationId = membership.OrganisationId + 1,
                }
            )
            .Service;

        GetUserInformationAdminViewResult result =
            await service.GetUserDetailsWithinOrganisationAdminView(
                user.Id,
                membership.OrganisationId,
                TestContext.Current.CancellationToken
            );

        result.ShouldBeSuccess().UserId.ShouldBe(user.Id);
    }

    [Theory]
    [InlineData(UserRole.Champion, true)]
    [InlineData(UserRole.Champion, false)]
    [InlineData(UserRole.Standard, true)]
    [InlineData(UserRole.Standard, false)]
    public async Task GetUserDetailsWithinOrganisationAdminView_ReturnsUserNotFoundError_WhenTheCallerIsNotASuperUser(
        UserRole callerRole,
        bool isCallersOwnOrganisation
    )
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership();
        IUserService service = new ServiceTestHarness<IUserService>(Context)
            .UpdateCurrentUser(x =>
                x with
                {
                    UserRole = callerRole,
                    OrganisationId = isCallersOwnOrganisation
                        ? membership.OrganisationId
                        : membership.OrganisationId + 1,
                }
            )
            .Service;

        GetUserInformationAdminViewResult result =
            await service.GetUserDetailsWithinOrganisationAdminView(
                user.Id,
                membership.OrganisationId,
                TestContext.Current.CancellationToken
            );

        GetUsersError.UserNotFound notFound = result
            .ShouldBeError()
            .ShouldBeOfType<GetUsersError.UserNotFound>();
        notFound.UserId.ShouldBe(user.Id);
        notFound.OrganisationId.ShouldBe(membership.OrganisationId);
    }

    [Fact]
    public async Task GetUserDetailsWithinOrganisationAdminView_ReturnsActionsForTheMembership()
    {
        (User user, UserOrgMembership membership) = await AddUserWithMembership(
            status: UserOrgMembershipStatus.Active
        );
        _harness.UpdateCurrentUser(x => x with { UserRole = UserRole.Super });

        GetUserInformationAdminViewResult result =
            await Service.GetUserDetailsWithinOrganisationAdminView(
                user.Id,
                membership.OrganisationId,
                TestContext.Current.CancellationToken
            );

        result
            .ShouldBeSuccess()
            .Actions.ShouldBe(
                UserOrgMembership.GetPermittedActions(UserOrgMembershipStatus.Active),
                ignoreOrder: true
            );
    }

    [Fact]
    public async Task UpdateCurrentOrganisation_ShouldUpdateCurrentOrganisationInTheDatabase()
    {
        (User user, UserOrgMembership[] memberships) = await AddUserWithManyMemberships(
            3,
            organisationStatus: UserOrgStatus.Active
        );
        _harness.UpdateCurrentUser(user);

        var selectedMembership = _faker.PickRandom(memberships);

        var result = await _harness.Service.UpdateCurrentOrganisation(
            new UpdateCurrentOrganisationCommand()
            {
                OrganisationId = selectedMembership.OrganisationId,
            },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();

        var updatedUser = await _harness
            .GetClearedContext()
            .Users.Include(x => x.UserOrgMemberships)
            .FirstOrDefaultAsync(x => x.Id == user.Id, TestContext.Current.CancellationToken);

        updatedUser
            ?.FindCurrentOrganisationId()
            .ShouldNotBeNull()
            .ShouldBe(selectedMembership.OrganisationId);
    }

    [Fact]
    public async Task UpdateCurrentOrganisation_WhenProvidingOrganisationThatIsNotOneThatBelongsToUser_ShouldReturnError()
    {
        var otherOrganisation = await AddEntity(
            _organisationFaker.Generate(),
            TestContext.Current.CancellationToken
        );
        (User user, _) = await AddUserWithManyMemberships(
            3,
            organisationStatus: UserOrgStatus.Active
        );
        _harness.UpdateCurrentUser(user);

        Result<UpdateCurrentOrganisationError> result =
            await _harness.Service.UpdateCurrentOrganisation(
                new UpdateCurrentOrganisationCommand() { OrganisationId = otherOrganisation.Id },
                TestContext.Current.CancellationToken
            );

        result
            .ShouldBeError()
            .ShouldBeOfType<UpdateCurrentOrganisationError.ProvidedOrganisationWasNotValid>();
    }

    [Fact]
    public async Task UpdateCurrentOrganisation_ShouldBeAbleToBeRunMultipleTimes()
    {
        (User user, UserOrgMembership[] memberships) = await AddUserWithManyMemberships(
            3,
            organisationStatus: UserOrgStatus.Active
        );
        _harness.UpdateCurrentUser(user);

        UserOrgMembership selectedMembership = null!;
        foreach (var _ in Enumerable.Range(0, 5))
        {
            selectedMembership = _faker.PickRandom(memberships);

            var result = await _harness.Service.UpdateCurrentOrganisation(
                new UpdateCurrentOrganisationCommand()
                {
                    OrganisationId = selectedMembership.OrganisationId,
                },
                TestContext.Current.CancellationToken
            );

            result.ShouldBeSuccess();
        }

        var updatedUser = await _harness
            .GetClearedContext()
            .Users.Include(x => x.UserOrgMemberships)
            .FirstOrDefaultAsync(x => x.Id == user.Id, TestContext.Current.CancellationToken);

        updatedUser
            ?.FindCurrentOrganisationId()
            .ShouldNotBeNull()
            .ShouldBe(selectedMembership.OrganisationId);
    }

    [Fact]
    public async Task UpdateCurrentOrganisation_WhenMembershipIsNotAuthorised_ShouldReturnErrorAndKeepPreviousSelection()
    {
        UserOrgMembershipStatus[] unauthorisedStatuses =
        [
            UserOrgMembershipStatus.AwaitingSetup,
            UserOrgMembershipStatus.Deactivated,
        ];

        foreach (UserOrgMembershipStatus unauthorisedStatus in unauthorisedStatuses)
        {
            (User user, UserOrgMembership[] memberships) = await AddUserWithManyMemberships(
                2,
                organisationStatus: UserOrgStatus.Active
            );
            UserOrgMembership unauthorisedMembership = new UserOrgMembershipFaker()
                .RuleFor(x => x.Status, _ => unauthorisedStatus)
                .Generate()
                .Update(x =>
                {
                    x.UserId = user.Id;
                    x.Organisation = _organisationFaker.Generate();
                });
            await AddEntity(unauthorisedMembership, TestContext.Current.CancellationToken);
            _harness.UpdateCurrentUser(user);

            UserOrgMembership previousSelection = memberships[0];
            (
                await _harness.Service.UpdateCurrentOrganisation(
                    new UpdateCurrentOrganisationCommand
                    {
                        OrganisationId = previousSelection.OrganisationId,
                    },
                    TestContext.Current.CancellationToken
                )
            ).ShouldBeSuccess();

            Result<UpdateCurrentOrganisationError> result =
                await _harness.Service.UpdateCurrentOrganisation(
                    new UpdateCurrentOrganisationCommand
                    {
                        OrganisationId = unauthorisedMembership.OrganisationId,
                    },
                    TestContext.Current.CancellationToken
                );

            result
                .ShouldBeError()
                .ShouldBeOfType<UpdateCurrentOrganisationError.ProvidedOrganisationWasNotValid>();

            var updatedUser = await _harness
                .GetClearedContext()
                .Users.Include(x => x.UserOrgMemberships)
                .SingleAsync(x => x.Id == user.Id, TestContext.Current.CancellationToken);

            updatedUser.FindCurrentOrganisationId().ShouldBe(previousSelection.OrganisationId);
        }
    }

    [Fact]
    public async Task UpdateCurrentOrganisation_WhenOrganisationIsNotActive_ShouldReturnErrorAndKeepPreviousSelection()
    {
        UserOrgStatus[] nonActiveStatuses = Enum.GetValues<UserOrgStatus>()
            .Except([UserOrgStatus.Active])
            .ToArray();

        foreach (UserOrgStatus nonActiveStatus in nonActiveStatuses)
        {
            (User user, UserOrgMembership[] memberships) = await AddUserWithManyMemberships(
                2,
                organisationStatus: UserOrgStatus.Active
            );
            UserOrgMembership inactiveOrganisationMembership = new UserOrgMembershipFaker()
                .RuleFor(x => x.Status, _ => UserOrgMembershipStatus.Active)
                .Generate()
                .Update(x =>
                {
                    x.UserId = user.Id;
                    x.Organisation = _organisationFaker
                        .Generate()
                        .Update(o => o.Status = nonActiveStatus);
                });
            await AddEntity(inactiveOrganisationMembership, TestContext.Current.CancellationToken);
            _harness.UpdateCurrentUser(user);

            UserOrgMembership previousSelection = memberships[0];
            (
                await _harness.Service.UpdateCurrentOrganisation(
                    new UpdateCurrentOrganisationCommand
                    {
                        OrganisationId = previousSelection.OrganisationId,
                    },
                    TestContext.Current.CancellationToken
                )
            ).ShouldBeSuccess();

            Result<UpdateCurrentOrganisationError> result =
                await _harness.Service.UpdateCurrentOrganisation(
                    new UpdateCurrentOrganisationCommand
                    {
                        OrganisationId = inactiveOrganisationMembership.OrganisationId,
                    },
                    TestContext.Current.CancellationToken
                );

            result
                .ShouldBeError()
                .ShouldBeOfType<UpdateCurrentOrganisationError.ProvidedOrganisationWasNotValid>();

            var updatedUser = await _harness
                .GetClearedContext()
                .Users.Include(x => x.UserOrgMemberships)
                .SingleAsync(x => x.Id == user.Id, TestContext.Current.CancellationToken);

            updatedUser.FindCurrentOrganisationId().ShouldBe(previousSelection.OrganisationId);
        }
    }

    [Fact]
    public async Task GetCurrentUserOrganisations_ShouldReturnOnlyTheOrganisationsOfTheCurrentUsersMemberships()
    {
        foreach (UserRole role in Enum.GetValues<UserRole>())
        {
            (User user, UserOrgMembership[] memberships) = await AddUserWithManyMemberships(
                3,
                organisationStatus: UserOrgStatus.Active
            );
            _harness.UpdateCurrentUser(user).UpdateCurrentUser(x => x with { UserRole = role });

            IReadOnlyCollection<OrganisationListDto> result =
                await _harness.Service.GetCurrentUserOrganisations(
                    TestContext.Current.CancellationToken
                );

            result
                .Select(x => x.Id)
                .ShouldBe(memberships.Select(x => x.OrganisationId), ignoreOrder: true);
            result
                .Select(x => x.OrganisationName)
                .ShouldBe(
                    memberships
                        .Select(x => x.Organisation!.OrganisationName)
                        .Order(StringComparer.OrdinalIgnoreCase)
                );
        }
    }

    [Fact]
    public async Task GetCurrentUserOrganisations_ShouldIncludeDeactivatedButExcludeRemovedMembershipsAndInactiveOrganisations()
    {
        (User user, UserOrgMembership[] validMemberships) = await AddUserWithManyMemberships(
            1,
            organisationStatus: UserOrgStatus.Active
        );
        UserOrgMembership deactivatedMembership = new UserOrgMembershipFaker()
            .RuleFor(x => x.Status, _ => UserOrgMembershipStatus.Deactivated)
            .Generate()
            .Update(x =>
            {
                x.UserId = user.Id;
                x.Organisation = _organisationFaker
                    .Generate()
                    .Update(o => o.Status = UserOrgStatus.Active);
            });
        UserOrgMembership inactiveOrganisationMembership = new UserOrgMembershipFaker()
            .RuleFor(x => x.Status, _ => UserOrgMembershipStatus.Active)
            .Generate()
            .Update(x =>
            {
                x.UserId = user.Id;
                x.Organisation = _organisationFaker
                    .Generate()
                    .Update(o => o.Status = UserOrgStatus.Deactivated);
            });
        UserOrgMembership removedMembership = new UserOrgMembershipFaker()
            .RuleFor(x => x.Status, _ => UserOrgMembershipStatus.Removed)
            .Generate()
            .Update(x =>
            {
                x.UserId = user.Id;
                x.Organisation = _organisationFaker
                    .Generate()
                    .Update(o => o.Status = UserOrgStatus.Active);
            });
        await AddEntities(
            [deactivatedMembership, inactiveOrganisationMembership, removedMembership],
            TestContext.Current.CancellationToken
        );
        _harness.UpdateCurrentUser(user);

        IReadOnlyCollection<OrganisationListDto> result =
            await _harness.Service.GetCurrentUserOrganisations(
                TestContext.Current.CancellationToken
            );

        result
            .Select(x => x.Id)
            .ShouldBe(
                [validMemberships.Single().OrganisationId, deactivatedMembership.OrganisationId],
                ignoreOrder: true
            );
    }

    private static CurrentUser ChampionWithAnotherOrganisationSelected(
        CurrentUser user,
        UserOrgMembership membership
    ) =>
        user with
        {
            UserRole = UserRole.Champion,
            OrganisationId = membership.OrganisationId + 1000,
            SelectableOrganisationIds =
            [
                membership.OrganisationId + 1000,
                membership.OrganisationId,
            ],
        };

    [Fact]
    public async Task GetCurrentOrganisationChampionEmails_ShouldReturnEnabledChampionEmailsSorted()
    {
        // Arrange
        (User caller, UserOrgMembership callerMembership) = await AddUserWithMembership();
        Organisation organisation = callerMembership.Organisation!;
        // Added out of order, and one Inactive, to show both sorting and that Inactive counts
        // as enabled
        await AddChampionContactTestMembership(organisation, "z.champion@example.com");
        await AddChampionContactTestMembership(organisation, "a.champion@example.com");
        await AddChampionContactTestMembership(
            organisation,
            "m.champion@example.com",
            UserOrgMembershipStatus.Inactive
        );
        _harness.UpdateCurrentUser(caller);

        // Act
        var result = await Service.GetCurrentOrganisationChampionEmails(
            TestContext.Current.CancellationToken
        );

        // Assert
        result
            .ShouldBeSuccess()
            .ShouldBe([
                "a.champion@example.com",
                "m.champion@example.com",
                "z.champion@example.com",
            ]);
    }

    [Theory]
    [InlineData(UserOrgStatus.Deactivated, UserRole.Champion)]
    [InlineData(UserOrgStatus.Active, UserRole.Standard)]
    public async Task GetCurrentOrganisationChampionEmails_WhenMembershipIsNotAnEnabledChampion_ShouldExcludeIt(
        UserOrgStatus status,
        UserRole role
    )
    {
        // Arrange
        (User caller, UserOrgMembership callerMembership) = await AddUserWithMembership();
        await AddChampionContactTestMembership(
            callerMembership.Organisation!,
            "excluded@example.com",
            (UserOrgMembershipStatus)status,
            role
        );
        _harness.UpdateCurrentUser(caller);

        // Act
        var result = await Service.GetCurrentOrganisationChampionEmails(
            TestContext.Current.CancellationToken
        );

        // Assert
        result.ShouldBeSuccess().ShouldBeEmpty();
    }

    [Fact]
    public async Task GetCurrentOrganisationChampionEmails_WhenChampionIsInAnotherOrganisation_ShouldExcludeThem()
    {
        // Arrange
        (User caller, _) = await AddUserWithMembership();
        await AddChampionContactTestMembership(
            _organisationFaker.Generate().Update(x => x.Status = UserOrgStatus.Active),
            "other-organisation@example.com"
        );
        _harness.UpdateCurrentUser(caller);

        // Act
        var result = await Service.GetCurrentOrganisationChampionEmails(
            TestContext.Current.CancellationToken
        );

        // Assert
        result.ShouldBeSuccess().ShouldBeEmpty();
    }

    [Fact]
    public async Task GetCurrentOrganisationChampionEmails_ShouldAllowActiveInactiveAndDeactivatedCallers()
    {
        UserOrgMembershipStatus[] allowedStatuses =
        [
            UserOrgMembershipStatus.Active,
            UserOrgMembershipStatus.Inactive,
            UserOrgMembershipStatus.Deactivated,
        ];
        foreach (UserOrgMembershipStatus status in allowedStatuses)
        {
            (User caller, UserOrgMembership membership) = await AddUserWithMembership(
                status: status
            );
            string email = $"champion-{status}@example.com";
            await AddChampionContactTestMembership(membership.Organisation!, email);
            _harness.UpdateCurrentUser(caller);

            var result = await Service.GetCurrentOrganisationChampionEmails(
                TestContext.Current.CancellationToken
            );

            result.ShouldBeSuccess().ShouldBe([email]);
        }
    }

    [Fact]
    public async Task GetCurrentOrganisationChampionEmails_ShouldReturnNotAllowed_WhenNoPersistedCurrentOrganisationExists()
    {
        (User caller, _) = await AddUserWithManyMemberships(
            2,
            organisationStatus: UserOrgStatus.Active
        );
        _harness.UpdateCurrentUser(caller);

        var result = await Service.GetCurrentOrganisationChampionEmails(
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<GetCurrentOrganisationChampionsError.NotAllowed>();
    }

    [Fact]
    public async Task GetCurrentOrganisationChampionEmails_ShouldReturnNotAllowed_WhenCallerMembershipIsNotEligible()
    {
        UserOrgMembershipStatus[] disallowedStatuses =
        [
            UserOrgMembershipStatus.Removed,
            UserOrgMembershipStatus.AwaitingSetup,
        ];
        foreach (UserOrgMembershipStatus status in disallowedStatuses)
        {
            (User caller, _) = await AddUserWithMembership(status: status);
            _harness.UpdateCurrentUser(caller);

            var result = await Service.GetCurrentOrganisationChampionEmails(
                TestContext.Current.CancellationToken
            );

            result
                .ShouldBeError()
                .ShouldBeOfType<GetCurrentOrganisationChampionsError.NotAllowed>();
        }
    }

    [Fact]
    public async Task GetCurrentOrganisationChampionEmails_ShouldUseExplicitlySelectedDeactivatedMembership()
    {
        (User caller, UserOrgMembership[] memberships) = await AddUserWithManyMemberships(
            2,
            organisationStatus: UserOrgStatus.Active
        );
        caller.TryUpdateCurrentOrganisation(memberships[1].OrganisationId).ShouldBeTrue();
        foreach (UserOrgMembership membership in memberships)
        {
            membership.Deactivate();
        }
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        await AddChampionContactTestMembership(
            memberships[0].Organisation!,
            "other-selected@example.com"
        );
        await AddChampionContactTestMembership(
            memberships[1].Organisation!,
            "selected-champion@example.com"
        );
        _harness.UpdateCurrentUser(caller);

        var result = await Service.GetCurrentOrganisationChampionEmails(
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess().ShouldBe(["selected-champion@example.com"]);
    }

    [Fact]
    public async Task GetCurrentOrganisationChampionEmails_ShouldAllowDeactivatedCaller_WhenOrganisationIsNotActive()
    {
        foreach (
            UserOrgStatus status in Enum.GetValues<UserOrgStatus>().Except([UserOrgStatus.Active])
        )
        {
            (User caller, UserOrgMembership[] memberships) = await AddUserWithManyMemberships(
                1,
                status: UserOrgMembershipStatus.Deactivated,
                organisationStatus: status
            );
            string email = $"champion-organisation-{status}@example.com";
            await AddChampionContactTestMembership(memberships.Single().Organisation!, email);
            _harness.UpdateCurrentUser(caller);

            var result = await Service.GetCurrentOrganisationChampionEmails(
                TestContext.Current.CancellationToken
            );

            result.ShouldBeSuccess().ShouldBe([email]);
        }
    }

    private async Task<UserOrgMembership> AddChampionContactTestMembership(
        Organisation organisation,
        string email,
        UserOrgMembershipStatus status = UserOrgMembershipStatus.Active,
        UserRole role = UserRole.Champion
    )
    {
        User user = new UserFaker().RuleFor(x => x.WorkEmail, _ => email).Generate();
        UserOrgMembership membership = new UserOrgMembershipFaker()
            .RuleFor(x => x.Status, _ => status)
            .RuleFor(x => x.UserRole, _ => role)
            .Generate()
            .Update(x =>
            {
                x.User = user;
                x.Organisation = organisation;
            });
        return await AddEntity(membership, TestContext.Current.CancellationToken);
    }

    private async Task<(User User, UserOrgMembership Membership)> AddUserWithMembership(
        Action<Faker<User>>? configureUser = null,
        UserOrgMembershipStatus status = UserOrgMembershipStatus.Active,
        UserRole role = UserRole.Standard
    )
    {
        (User user, UserOrgMembership[] memberships) = await AddUserWithManyMemberships(
            1,
            configureUser,
            status,
            role: role
        );
        return (user, memberships.Single());
    }

    private async Task<(User User, UserOrgMembership[] Memberships)> AddUserWithManyMemberships(
        int numberOfMemberships,
        Action<Faker<User>>? configureUser = null,
        UserOrgMembershipStatus status = UserOrgMembershipStatus.Active,
        UserOrgStatus? organisationStatus = null,
        UserRole role = UserRole.Standard
    )
    {
        Faker<User> userFaker = new UserFaker();
        configureUser?.Invoke(userFaker);
        User user = userFaker.Generate();
        UserOrgMembership[] memberships = new UserOrgMembershipFaker()
            .RuleFor(x => x.Status, _ => status)
            .RuleFor(x => x.UserRole, _ => role)
            .Generate(numberOfMemberships)
            .Select(x =>
                x.Update(x =>
                {
                    x.User = user;
                    x.Organisation = _organisationFaker.Generate();
                    if (organisationStatus is { } orgStatus)
                    {
                        x.Organisation.Status = orgStatus;
                    }
                })
            )
            .ToArray();

        await AddEntities(memberships, TestContext.Current.CancellationToken);
        return (user, memberships);
    }

    /// <summary>Postgres stores timestamps to the microsecond.</summary>
    private static DateTime? ToStoredPrecision(DateTime? value) =>
        value?.AddTicks(-(value.Value.Ticks % TimeSpan.TicksPerMicrosecond));

    private static GetUsersQueryDto CreateGetUsersQuery(
        int? organisationId = 1,
        int page = 1,
        int pageSize = 100,
        ICollection<UserOrgStatus>? status = null,
        ICollection<UserRole>? role = null,
        string? email = null,
        DateTimeOffset? lastActiveFrom = null,
        DateTimeOffset? lastActiveTo = null
    ) =>
        new()
        {
            OrganisationId = organisationId,
            Page = page,
            PageSize = pageSize,
            Status = status ?? [],
            Role = role ?? [],
            Email = email,
            LastActiveFrom = lastActiveFrom,
            LastActiveTo = lastActiveTo,
        };

    private async Task<User> AddCallerUser()
    {
        User caller = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        _harness = _harness.UpdateCurrentUser(x =>
            x with
            {
                CognitoUsername = caller.CognitoUsername,
                Email = caller.WorkEmail,
                UserRole = UserRole.Super,
            }
        );
        return caller;
    }

    [Fact]
    public async Task RemoveUser_ShouldAnonymiseTheUsersPersonalDetails()
    {
        await AddCallerUser();
        DateTime lastActive = _currentDateTime.AddDays(-1);
        User target = new UserFaker().RuleFor(x => x.LastActive, _ => lastActive).Generate();
        await AddEntity(target, TestContext.Current.CancellationToken);

        _ = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        User? databaseUser = await Context.Users.FindAsync(
            [target.Id],
            TestContext.Current.CancellationToken
        );
        databaseUser.ShouldNotBeNull();
        databaseUser.Title.ShouldBe("REMOVED");
        databaseUser.FullName.ShouldBe($"User-{target.Id}");
        databaseUser.JobTitle.ShouldBe("REMOVED");
        databaseUser.WorkTelephone.ShouldBe("REMOVED");
        databaseUser.WorkEmail.ShouldBe($"removed-user-{target.Id}@removed.invalid");
        databaseUser.LastActive.ShouldBe(lastActive);
        databaseUser.UpdatedAt.ShouldBe(_currentDateTime);
    }

    [Fact]
    public async Task RemoveUser_ShouldAnonymiseAllLinkedApprovedRegistrationRequests()
    {
        User caller = await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        User other = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        UserRegistrationRequest[] requests =
        [
            await AddApprovedRegistrationRequest(target, caller),
            await AddApprovedRegistrationRequest(target, caller),
        ];
        UserRegistrationRequest otherRequest = await AddApprovedRegistrationRequest(other, caller);
        string otherName = otherRequest.FullName;
        string otherEmail = otherRequest.WorkEmail;
        string otherPhone = otherRequest.PhoneNumber;

        var result = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        result.ShouldBeSuccess();
        foreach (UserRegistrationRequest request in requests)
        {
            UserRegistrationRequest databaseRequest = await Context
                .UserRegistrationRequests.AsNoTracking()
                .SingleAsync(x => x.Id == request.Id, TestContext.Current.CancellationToken);
            databaseRequest.FullName.ShouldBe($"User-{target.Id}");
            databaseRequest.WorkEmail.ShouldBe($"removed-user-{target.Id}@removed.invalid");
            databaseRequest.PhoneNumber.ShouldBe("REMOVED");
            databaseRequest.Id.ShouldBe(request.Id);
            databaseRequest.OrganisationId.ShouldBe(request.OrganisationId);
            databaseRequest.ResultingUserId.ShouldBe(target.Id);
            databaseRequest.CreatedAt.ShouldBe(request.CreatedAt);
            databaseRequest.ApprovedByUserId.ShouldBe(caller.Id);
            databaseRequest.ApprovedAt.ShouldBe(request.ApprovedAt);
            databaseRequest.RejectedByUserId.ShouldBeNull();
            databaseRequest.RejectedAt.ShouldBeNull();
            databaseRequest.GetState().ShouldBe(UserRegistrationRequest.State.Approved);
        }

        UserRegistrationRequest unchangedRequest = await Context
            .UserRegistrationRequests.AsNoTracking()
            .SingleAsync(x => x.Id == otherRequest.Id, TestContext.Current.CancellationToken);
        unchangedRequest.FullName.ShouldBe(otherName);
        unchangedRequest.WorkEmail.ShouldBe(otherEmail);
        unchangedRequest.PhoneNumber.ShouldBe(otherPhone);
    }

    [Fact]
    public async Task RemoveUser_ShouldPreserveOnboardingCreatorReferencesAndMetadata()
    {
        User caller = await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        UserOnboardingRecord pendingRecord = await AddOnboardingRecordCreatedBy(target.Id);
        UserOnboardingRecord consumedRecord = await AddOnboardingRecordCreatedBy(
            target.Id,
            consumed: true
        );
        UserOnboardingRecord unrelatedRecord = await AddOnboardingRecordCreatedBy(caller.Id);

        var result = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        result.ShouldBeSuccess();
        foreach (UserOnboardingRecord originalRecord in new[] { pendingRecord, consumedRecord })
        {
            UserOnboardingRecord databaseRecord = await Context
                .UserOnboardingRecords.AsNoTracking()
                .Include(x => x.CreatedByUser)
                .SingleAsync(
                    x => x.SetupToken == originalRecord.SetupToken,
                    TestContext.Current.CancellationToken
                );
            databaseRecord.CreatedByUserId.ShouldBe(target.Id);
            databaseRecord
                .CreatedByUser.ShouldNotBeNull()
                .WorkEmail.ShouldBe($"removed-user-{target.Id}@removed.invalid");
            databaseRecord.ResultingUserId.ShouldBe(originalRecord.ResultingUserId);
            databaseRecord.ResultingUserId.ShouldNotBe(target.Id);
            databaseRecord.CorrelationId.ShouldBe(originalRecord.CorrelationId);
            databaseRecord.CreatedAt.ShouldBe(originalRecord.CreatedAt);
            databaseRecord.ConsumedAt.ShouldBe(originalRecord.ConsumedAt);
            databaseRecord.ResendCount.ShouldBe(originalRecord.ResendCount);
        }

        UserOnboardingRecord unchangedRecord = await Context
            .UserOnboardingRecords.AsNoTracking()
            .SingleAsync(
                x => x.SetupToken == unrelatedRecord.SetupToken,
                TestContext.Current.CancellationToken
            );
        unchangedRecord.CreatedByUserId.ShouldBe(caller.Id);
    }

    [Theory]
    [InlineData(UserOrgStatus.AwaitingSetup, false)]
    [InlineData(UserOrgStatus.Active, true)]
    public async Task RemoveUser_ShouldDeleteTheTargetsOnboardingRecord(
        UserOrgStatus status,
        bool consumed
    )
    {
        User caller = await AddCallerUser();
        (User target, _) = await AddUserWithMembership(status: (UserOrgMembershipStatus)status);
        UserOnboardingRecord onboardingRecord = await AddOnboardingRecordCreatedBy(
            caller.Id,
            consumed,
            target.Id
        );

        var result = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        result.ShouldBeSuccess();
        (
            await Context.UserOnboardingRecords.AnyAsync(
                x => x.SetupToken == onboardingRecord.SetupToken,
                TestContext.Current.CancellationToken
            )
        ).ShouldBeFalse();
    }

    private async Task<UserOnboardingRecord> AddOnboardingRecordCreatedBy(
        int createdByUserId,
        bool consumed = false,
        int? resultingUserId = null
    )
    {
        int ownerId =
            resultingUserId
            ?? (await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken)).Id;
        var record = new UserOnboardingRecord
        {
            OnboardingFlow = OnboardingFlow.Invite,
            SetupToken = Guid.NewGuid(),
            CorrelationId = Guid.NewGuid(),
            CreatedAt = _currentDateTime.AddDays(-1),
            CreatedByUserId = createdByUserId,
            ResendCount = 2,
            ResultingUserId = ownerId,
        };
        if (consumed)
        {
            record.MarkAsConsumed(_currentDateTime);
        }

        return await AddEntity(record, TestContext.Current.CancellationToken);
    }

    private async Task<UserRegistrationRequest> AddApprovedRegistrationRequest(
        User user,
        User approver
    )
    {
        var organisation = await AddEntity(
            _organisationFaker.Generate(),
            TestContext.Current.CancellationToken
        );
        UserRegistrationRequest request = new UserRegistrationRequestFaker()
            .RuleFor(x => x.OrganisationId, _ => organisation.Id)
            .RuleFor(x => x.ResultingUserId, _ => user.Id)
            .RuleFor(x => x.CreatedAt, _ => _currentDateTime.AddDays(-1))
            .Generate();
        request.Approve(approver, _currentDateTime);
        return await AddEntity(request, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RemoveUser_ShouldReturnTheAnonymisedDisplayName()
    {
        await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);

        var result = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        RemovedUserDto dto = result.ShouldBeSuccess();
        dto.DisplayName.ShouldBe($"User-{target.Id}");
    }

    [Fact]
    public async Task RemoveUser_ShouldRecordTheRemovalInTheAuditTrail()
    {
        User caller = await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);

        _ = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        UserAudit audit = await Context.UserAudits.SingleAsync(
            a => a.UserId == target.Id,
            TestContext.Current.CancellationToken
        );
        audit.EventType.ShouldBe(IamEventType.Deleted);
        audit.UpdatedBy.ShouldBe(caller.Id);
        audit.UpdatedAt.ShouldBe(_currentDateTime);
    }

    [Theory]
    [InlineData(UserAuditFieldPaths.Title)]
    [InlineData(UserAuditFieldPaths.FullName)]
    [InlineData(UserAuditFieldPaths.JobTitle)]
    [InlineData(UserAuditFieldPaths.WorkTelephone)]
    [InlineData(UserAuditFieldPaths.WorkEmail)]
    public async Task RemoveUser_ShouldClearOnlyTheRemovedUsersPersonalAuditValues(string fieldPath)
    {
        await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        User other = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        UserAudit targetAudit = new()
        {
            UserId = target.Id,
            FieldPath = fieldPath,
            OldValue = "old personal value",
            NewValue = "new personal value",
            EventType = IamEventType.FieldUpdated,
            UpdatedAt = _currentDateTime,
        };
        UserAudit otherAudit = new()
        {
            UserId = other.Id,
            FieldPath = fieldPath,
            OldValue = "old personal value",
            NewValue = "new personal value",
            EventType = IamEventType.FieldUpdated,
            UpdatedAt = _currentDateTime,
        };
        UserAudit nonPersonalAudit = new()
        {
            UserId = target.Id,
            FieldPath = nameof(User.UserType),
            OldValue = "old type",
            NewValue = "new type",
            EventType = IamEventType.FieldUpdated,
            UpdatedAt = _currentDateTime,
        };
        await AddEntities(
            [targetAudit, otherAudit, nonPersonalAudit],
            TestContext.Current.CancellationToken
        );

        var result = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        result.ShouldBeSuccess();
        UserAudit updatedTargetAudit = await Context
            .UserAudits.AsNoTracking()
            .SingleAsync(a => a.Id == targetAudit.Id, TestContext.Current.CancellationToken);
        UserAudit unchangedOtherAudit = await Context
            .UserAudits.AsNoTracking()
            .SingleAsync(a => a.Id == otherAudit.Id, TestContext.Current.CancellationToken);
        UserAudit unchangedNonPersonalAudit = await Context
            .UserAudits.AsNoTracking()
            .SingleAsync(a => a.Id == nonPersonalAudit.Id, TestContext.Current.CancellationToken);

        updatedTargetAudit.OldValue.ShouldBeNull();
        updatedTargetAudit.NewValue.ShouldBeNull();
        unchangedOtherAudit.OldValue.ShouldBe("old personal value");
        unchangedOtherAudit.NewValue.ShouldBe("new personal value");
        unchangedNonPersonalAudit.OldValue.ShouldBe("old type");
        unchangedNonPersonalAudit.NewValue.ShouldBe("new type");
    }

    [Fact]
    public async Task RemoveUser_WhenUserDoesNotExist_ShouldReturnUserNotFoundError()
    {
        var result = await Service.RemoveUser(999, TestContext.Current.CancellationToken);

        result.ShouldBeError().ShouldBeOfType<RemoveUserError.UserNotFound>();
    }

    [Fact]
    public async Task RemoveUser_WhenCallerAttemptsToRemoveThemselves_ShouldReturnCannotRemoveSelfError()
    {
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        _harness = _harness.UpdateCurrentUser(x =>
            x with
            {
                CognitoUsername = target.CognitoUsername,
            }
        );

        var result = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        result.ShouldBeError().ShouldBeOfType<RemoveUserError.CannotRemoveSelf>();

        User? databaseUser = await Context.Users.FindAsync(
            [target.Id],
            TestContext.Current.CancellationToken
        );
        databaseUser.ShouldNotBeNull();
        databaseUser.FullName.ShouldBe(target.FullName);
    }

    [Theory]
    [InlineData(UserRole.Standard)]
    [InlineData(UserRole.Champion)]
    public async Task RemoveUser_WhenCallerIsNotSuper_ShouldReturnNotAllowedError(
        UserRole callerRole
    )
    {
        _harness = _harness.UpdateCurrentUser(x => x with { UserRole = callerRole });

        var result = await Service.RemoveUser(1, TestContext.Current.CancellationToken);

        result.ShouldBeError().ShouldBeOfType<RemoveUserError.NotAllowed>();
    }

    [Fact]
    public async Task RemoveUser_ShouldDeleteTheUsersCognitoAccount()
    {
        await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        AddCognitoAccount(target);

        var result = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        result.ShouldBeSuccess();
        _harness.Cognito.GetUser(target.CognitoUsername).ShouldBeNull();
    }

    [Fact]
    public async Task RemoveUser_WhenUserHasNoCognitoAccount_ShouldStillRemoveTheUser()
    {
        await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);

        var result = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        result.ShouldBeSuccess().DisplayName.ShouldBe($"User-{target.Id}");
    }

    [Fact]
    public async Task RemoveUser_ShouldTransitionTheUsersMembershipsToRemoved()
    {
        await AddCallerUser();
        (User target, UserOrgMembership membership) = await AddUserWithMembership();

        _ = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        UserOrgMembership? databaseMembership = await Context.UserOrgMemberships.FindAsync(
            [membership.Id],
            TestContext.Current.CancellationToken
        );
        databaseMembership.ShouldNotBeNull();
        databaseMembership.Status.ShouldBe(UserOrgMembershipStatus.Removed);
    }

    [Fact]
    public async Task RemoveUser_ShouldRemoveMembershipsAcrossAllOrganisations()
    {
        await AddCallerUser();
        (User target, UserOrgMembership[] memberships) = await AddUserWithManyMemberships(3);
        AddCognitoAccount(target);

        var result = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        result.ShouldBeSuccess();
        List<UserOrgMembership> databaseMemberships = await Context
            .UserOrgMemberships.AsNoTracking()
            .Where(m => m.UserId == target.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        databaseMemberships.Count.ShouldBe(memberships.Length);
        databaseMemberships.ShouldAllBe(m => m.Status == UserOrgMembershipStatus.Removed);
        _harness.Cognito.GetUser(target.CognitoUsername).ShouldBeNull();
    }

    [Theory]
    [InlineData(UserOrgStatus.Deactivated, UserRole.Champion)]
    [InlineData(UserOrgStatus.Removed, UserRole.Champion)]
    [InlineData(UserOrgStatus.AwaitingSetup, UserRole.Champion)]
    [InlineData(UserOrgStatus.Active, UserRole.Standard)]
    [InlineData(UserOrgStatus.Active, UserRole.Super)]
    public async Task RemoveUser_WhenOtherMembershipIsNotEnabledChampion_ShouldRejectWithoutChanges(
        UserOrgStatus otherStatus,
        UserRole otherRole
    )
    {
        // Arrange
        var otherMembershipStatus = (UserOrgMembershipStatus)otherStatus;
        await AddCallerUser();
        (User target, UserOrgMembership membership) = await AddUserWithMembership();
        membership.UserRole = UserRole.Champion;
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var otherMembership = await AddChampionContactTestMembership(
            membership.Organisation!,
            "other@example.com",
            otherMembershipStatus,
            otherRole
        );
        AddCognitoAccount(target);

        // Act
        var result = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        // Assert
        result
            .ShouldBeError()
            .ShouldBeOfType<RemoveUserError.LastRemainingChampion>()
            .UserId.ShouldBe(target.Id);

        await using AppDbContext verifyContext = Fixture.CreateContext();
        var savedMembership = await verifyContext.UserOrgMemberships.SingleAsync(
            x => x.Id == membership.Id,
            TestContext.Current.CancellationToken
        );
        var savedOtherMembership = await verifyContext.UserOrgMemberships.SingleAsync(
            x => x.Id == otherMembership.Id,
            TestContext.Current.CancellationToken
        );

        savedMembership.Status.ShouldBe(UserOrgMembershipStatus.Active);
        savedMembership.UserRole.ShouldBe(UserRole.Champion);
        savedOtherMembership.Status.ShouldBe(otherMembershipStatus);
        savedOtherMembership.UserRole.ShouldBe(otherRole);
        _harness.Cognito.GetUser(target.CognitoUsername).ShouldNotBeNull();
    }

    [Theory]
    [InlineData(UserOrgStatus.Active, UserOrgStatus.Active)]
    [InlineData(UserOrgStatus.Active, UserOrgStatus.Inactive)]
    [InlineData(UserOrgStatus.Inactive, UserOrgStatus.Active)]
    [InlineData(UserOrgStatus.Inactive, UserOrgStatus.Inactive)]
    public async Task RemoveUser_WhenAnotherEnabledChampionExists_ShouldSucceed(
        UserOrgStatus targetStatus,
        UserOrgStatus otherStatus
    )
    {
        // Arrange
        var otherMembershipStatus = (UserOrgMembershipStatus)otherStatus;
        await AddCallerUser();
        (User target, UserOrgMembership membership) = await AddUserWithMembership(
            status: (UserOrgMembershipStatus)targetStatus
        );
        membership.UserRole = UserRole.Champion;
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var otherMembership = await AddChampionContactTestMembership(
            membership.Organisation!,
            "other@example.com",
            otherMembershipStatus
        );
        AddCognitoAccount(target);

        // Act
        var result = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBeSuccess();

        await using AppDbContext verifyContext = Fixture.CreateContext();
        var savedMembership = await verifyContext.UserOrgMemberships.SingleAsync(
            x => x.Id == membership.Id,
            TestContext.Current.CancellationToken
        );
        var savedOtherMembership = await verifyContext.UserOrgMemberships.SingleAsync(
            x => x.Id == otherMembership.Id,
            TestContext.Current.CancellationToken
        );

        savedMembership.Status.ShouldBe(UserOrgMembershipStatus.Removed);
        savedMembership.UserRole.ShouldBe(UserRole.Champion);
        savedOtherMembership.Status.ShouldBe(otherMembershipStatus);
        savedOtherMembership.UserRole.ShouldBe(UserRole.Champion);
        _harness.Cognito.GetUser(target.CognitoUsername).ShouldBeNull();
    }

    [Fact]
    public async Task RemoveUser_WhenAnyOrganisationWouldLoseItsLastChampion_ShouldLeaveEverythingUnchanged()
    {
        // Arrange
        var user = _userFaker.Generate();
        Organisation blockedOrganisation = _organisationFaker
            .RuleFor(
                x => x.UserOrgMemberships,
                _ =>
                    _userOrgMembershipFaker
                        .RuleFor(x => x.User, _ => user)
                        .RuleFor(x => x.Status, _ => UserOrgMembershipStatus.Active)
                        .RuleFor(x => x.UserRole, _ => UserRole.Champion)
                        .Generate(1)
                        .ToList()
            )
            .Generate();

        await AddEntity(blockedOrganisation, TestContext.Current.CancellationToken);

        var safeOrganisation = await AddEntity(
            new OrganisationFaker().Generate(),
            TestContext.Current.CancellationToken
        );

        // Same user, different organisation, enabled champion membership, would be safe to
        // remove in this organisation
        await AddEntity(
            new UserOrgMembershipFaker()
                .RuleFor(x => x.Status, _ => UserOrgMembershipStatus.Active)
                .RuleFor(x => x.UserRole, _ => UserRole.Champion)
                .Generate()
                .Update(x =>
                {
                    x.User = user;
                    x.Organisation = safeOrganisation;
                }),
            TestContext.Current.CancellationToken
        );

        // A second enabled champion
        await AddChampionContactTestMembership(safeOrganisation, "safe.other@example.com");

        var blockedBeforeResult = await Service.GetUserDetailsWithinOrganisation(
            user.Id,
            blockedOrganisation.Id,
            TestContext.Current.CancellationToken
        );
        var blockedBefore = blockedBeforeResult.ShouldBeSuccess();

        var safeBeforeResult = await Service.GetUserDetailsWithinOrganisation(
            user.Id,
            safeOrganisation.Id,
            TestContext.Current.CancellationToken
        );
        var safeBefore = safeBeforeResult.ShouldBeSuccess();

        // Act
        var result = await Service.RemoveUser(user.Id, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBeError().ShouldBeOfType<RemoveUserError.LastRemainingChampion>();

        var blockedAfterResult = await Service.GetUserDetailsWithinOrganisation(
            user.Id,
            blockedOrganisation.Id,
            TestContext.Current.CancellationToken
        );
        var blockedAfter = blockedAfterResult.ShouldBeSuccess();

        var safeAfterResult = await Service.GetUserDetailsWithinOrganisation(
            user.Id,
            safeOrganisation.Id,
            TestContext.Current.CancellationToken
        );
        var safeAfter = safeAfterResult.ShouldBeSuccess();

        blockedAfter.ShouldBeEquivalentTo(blockedBefore);
        safeAfter.ShouldBeEquivalentTo(safeBefore);
    }

    [Fact]
    public async Task RemoveUser_WhenEveryAffectedOrganisationHasAnotherChampion_ShouldSucceed()
    {
        // Arrange
        await AddCallerUser();
        (User target, UserOrgMembership[] memberships) = await AddUserWithManyMemberships(2);

        memberships[0].UserRole = UserRole.Champion;
        memberships[1].UserRole = UserRole.Champion;

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var otherChampionInFirstOrg = await AddChampionContactTestMembership(
            memberships[0].Organisation!,
            "first.champion@example.com"
        );
        var otherChampionInSecondOrg = await AddChampionContactTestMembership(
            memberships[1].Organisation!,
            "second.champion@example.com"
        );
        AddCognitoAccount(target);

        // Act
        var result = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBeSuccess();
        await using AppDbContext verifyContext = Fixture.CreateContext();
        var saved = await verifyContext
            .UserOrgMemberships.Where(x => x.UserId == target.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        saved.Count.ShouldBe(memberships.Length);
        saved.ShouldAllBe(x => x.Status == UserOrgMembershipStatus.Removed);

        var savedOtherChampions = await verifyContext
            .UserOrgMemberships.Where(x =>
                x.Id == otherChampionInFirstOrg.Id || x.Id == otherChampionInSecondOrg.Id
            )
            .ToListAsync(TestContext.Current.CancellationToken);
        savedOtherChampions.Count.ShouldBe(2);
        savedOtherChampions.ShouldAllBe(x =>
            x.Status == UserOrgMembershipStatus.Active && x.UserRole == UserRole.Champion
        );
        _harness.Cognito.GetUser(target.CognitoUsername).ShouldBeNull();
    }

    [Theory]
    [InlineData(UserOrgStatus.Deactivated)]
    [InlineData(UserOrgStatus.AwaitingSetup)]
    public async Task RemoveUser_WhenTargetChampionIsNotEnabled_ShouldSucceed(UserOrgStatus status)
    {
        // Arrange
        // A champion by role whose status means they are not enabled, so the last-champion rule
        // does not apply
        await AddCallerUser();
        (User target, UserOrgMembership membership) = await AddUserWithMembership(
            status: (UserOrgMembershipStatus)status
        );
        membership.UserRole = UserRole.Champion;
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBeSuccess();

        await using AppDbContext verifyContext = Fixture.CreateContext();
        var savedMembership = await verifyContext.UserOrgMemberships.SingleAsync(
            x => x.Id == membership.Id,
            TestContext.Current.CancellationToken
        );
        savedMembership.Status.ShouldBe(UserOrgMembershipStatus.Removed);
        savedMembership.UserRole.ShouldBe(UserRole.Champion);
    }

    [Fact]
    public async Task RemoveUser_WhenCalledAgainAfterASuccessfulRemoval_ShouldReturnNotAllowedInCurrentStateError()
    {
        await AddCallerUser();
        (User target, _) = await AddUserWithMembership();
        AddCognitoAccount(target);

        _ = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);
        var result = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        var error = result
            .ShouldBeError()
            .ShouldBeOfType<RemoveUserError.NotAllowedInCurrentState>();
        error.TransitionResult.CurrentState.ShouldBe(UserOrgStatus.Removed);
    }

    [Fact]
    public async Task RemoveUser_WhenCognitoDeleteFails_ShouldRollBackTheAnonymisation()
    {
        User caller = await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        UserRegistrationRequest request = await AddApprovedRegistrationRequest(target, caller);
        string originalName = request.FullName;
        string originalEmail = request.WorkEmail;
        string originalPhone = request.PhoneNumber;
        UserOnboardingRecord onboardingRecord = await AddOnboardingRecordCreatedBy(
            caller.Id,
            resultingUserId: target.Id
        );
        _harness
            .Cognito.Mock.WhenForAnyArgs(x => x.AdminDeleteUserAsync(default!, default!))
            .Throws(new TooManyRequestsException("Rate exceeded"));

        await Should.ThrowAsync<TooManyRequestsException>(() =>
            Service.RemoveUser(target.Id, TestContext.Current.CancellationToken)
        );

        User databaseUser = await Context
            .Users.AsNoTracking()
            .SingleAsync(u => u.Id == target.Id, TestContext.Current.CancellationToken);
        databaseUser.FullName.ShouldBe(target.FullName);
        databaseUser.WorkEmail.ShouldBe(target.WorkEmail);

        UserRegistrationRequest databaseRequest = await Context
            .UserRegistrationRequests.AsNoTracking()
            .SingleAsync(x => x.Id == request.Id, TestContext.Current.CancellationToken);
        databaseRequest.FullName.ShouldBe(originalName);
        databaseRequest.WorkEmail.ShouldBe(originalEmail);
        databaseRequest.PhoneNumber.ShouldBe(originalPhone);

        UserOnboardingRecord databaseOnboardingRecord = await Context
            .UserOnboardingRecords.AsNoTracking()
            .SingleAsync(
                x => x.SetupToken == onboardingRecord.SetupToken,
                TestContext.Current.CancellationToken
            );
        databaseOnboardingRecord.CreatedByUserId.ShouldBe(onboardingRecord.CreatedByUserId);

        bool hasRemovalAudit = await Context.UserAudits.AnyAsync(
            a => a.UserId == target.Id && a.EventType == IamEventType.Deleted,
            TestContext.Current.CancellationToken
        );
        hasRemovalAudit.ShouldBeFalse();
    }

    [Fact]
    public async Task RemoveUser_WhenCommitFailsAfterCognitoDeletion_ShouldRollBackAndAllowRetry()
    {
        User caller = await AddCallerUser();
        (User target, UserOrgMembership membership) = await AddUserWithMembership();
        UserRegistrationRequest request = await AddApprovedRegistrationRequest(target, caller);
        UserOnboardingRecord onboardingRecord = await AddOnboardingRecordCreatedBy(target.Id);
        UserAudit personalAudit = await AddEntity(
            new UserAudit
            {
                UserId = target.Id,
                FieldPath = UserAuditFieldPaths.FullName,
                OldValue = "old personal value",
                NewValue = target.FullName,
                EventType = IamEventType.FieldUpdated,
                UpdatedAt = _currentDateTime,
            },
            TestContext.Current.CancellationToken
        );

        var interceptor = new FailFirstCommitInterceptor();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(
                Context.Database.GetConnectionString(),
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "ukps")
            )
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(interceptor)
            .Options;
        await using var failureContext = new AppDbContext(options);
        _harness = new ServiceTestHarness<IUserService>(failureContext)
            .UpdateCurrentTime(_currentDateTime)
            .UpdateCurrentUser(x =>
                x with
                {
                    CognitoUsername = caller.CognitoUsername,
                    Email = caller.WorkEmail,
                    UserRole = UserRole.Super,
                }
            );
        AddCognitoAccount(target);

        await Should.ThrowAsync<InvalidOperationException>(() =>
            Service.RemoveUser(target.Id, TestContext.Current.CancellationToken)
        );

        _harness.Cognito.GetUser(target.CognitoUsername).ShouldBeNull();
        User unchangedUser = await Context
            .Users.AsNoTracking()
            .SingleAsync(u => u.Id == target.Id, TestContext.Current.CancellationToken);
        unchangedUser.FullName.ShouldBe(target.FullName);
        unchangedUser.WorkEmail.ShouldBe(target.WorkEmail);
        UserRegistrationRequest unchangedRequest = await Context
            .UserRegistrationRequests.AsNoTracking()
            .SingleAsync(x => x.Id == request.Id, TestContext.Current.CancellationToken);
        unchangedRequest.FullName.ShouldBe(request.FullName);
        unchangedRequest.WorkEmail.ShouldBe(request.WorkEmail);
        unchangedRequest.PhoneNumber.ShouldBe(request.PhoneNumber);
        UserOnboardingRecord unchangedOnboardingRecord = await Context
            .UserOnboardingRecords.AsNoTracking()
            .SingleAsync(
                x => x.SetupToken == onboardingRecord.SetupToken,
                TestContext.Current.CancellationToken
            );
        unchangedOnboardingRecord.CreatedByUserId.ShouldBe(onboardingRecord.CreatedByUserId);
        var unchangedMembership = await Context
            .UserOrgMemberships.AsNoTracking()
            .SingleAsync(m => m.Id == membership.Id, TestContext.Current.CancellationToken);
        unchangedMembership.Status.ShouldBe(UserOrgMembershipStatus.Active);
        var unchangedAudit = await Context
            .UserAudits.AsNoTracking()
            .SingleAsync(a => a.Id == personalAudit.Id, TestContext.Current.CancellationToken);
        unchangedAudit.OldValue.ShouldBe("old personal value");
        unchangedAudit.NewValue.ShouldBe(target.FullName);
        (
            await Context.UserAudits.AnyAsync(
                a => a.UserId == target.Id && a.EventType == IamEventType.Deleted,
                TestContext.Current.CancellationToken
            )
        ).ShouldBeFalse();

        var result = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        result.ShouldBeSuccess().DisplayName.ShouldBe($"User-{target.Id}");
        interceptor.CommitAttempts.ShouldBe(2);
        var removedUser = await Context
            .Users.AsNoTracking()
            .SingleAsync(u => u.Id == target.Id, TestContext.Current.CancellationToken);
        removedUser.WorkEmail.ShouldBe($"removed-user-{target.Id}@removed.invalid");
        UserRegistrationRequest anonymisedRequest = await Context
            .UserRegistrationRequests.AsNoTracking()
            .SingleAsync(x => x.Id == request.Id, TestContext.Current.CancellationToken);
        anonymisedRequest.FullName.ShouldBe($"User-{target.Id}");
        anonymisedRequest.WorkEmail.ShouldBe($"removed-user-{target.Id}@removed.invalid");
        anonymisedRequest.PhoneNumber.ShouldBe("REMOVED");
        UserOnboardingRecord anonymisedOnboardingRecord = await Context
            .UserOnboardingRecords.AsNoTracking()
            .SingleAsync(
                x => x.SetupToken == onboardingRecord.SetupToken,
                TestContext.Current.CancellationToken
            );
        anonymisedOnboardingRecord.CreatedByUserId.ShouldBe(target.Id);
        var removedMembership = await Context
            .UserOrgMemberships.AsNoTracking()
            .SingleAsync(m => m.Id == membership.Id, TestContext.Current.CancellationToken);
        removedMembership.Status.ShouldBe(UserOrgMembershipStatus.Removed);
        var clearedAudit = await Context
            .UserAudits.AsNoTracking()
            .SingleAsync(a => a.Id == personalAudit.Id, TestContext.Current.CancellationToken);
        clearedAudit.OldValue.ShouldBeNull();
        clearedAudit.NewValue.ShouldBeNull();
        (
            await Context.UserAudits.CountAsync(
                a => a.UserId == target.Id && a.EventType == IamEventType.Deleted,
                TestContext.Current.CancellationToken
            )
        ).ShouldBe(1);
    }

    private sealed class FailFirstCommitInterceptor : DbTransactionInterceptor
    {
        public int CommitAttempts { get; private set; }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        )
        {
            CommitAttempts++;
            if (CommitAttempts == 1)
            {
                throw new InvalidOperationException("Simulated database commit failure.");
            }

            return ValueTask.FromResult(result);
        }
    }

    [Fact]
    public async Task RemoveUser_WhenCallerAttemptsToRemoveThemselves_ShouldNotDeleteTheirCognitoAccount()
    {
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        AddCognitoAccount(target);
        _harness = _harness.UpdateCurrentUser(x =>
            x with
            {
                CognitoUsername = target.CognitoUsername,
            }
        );

        _ = await Service.RemoveUser(target.Id, TestContext.Current.CancellationToken);

        _harness.Cognito.GetUser(target.CognitoUsername).ShouldNotBeNull();
    }

    [Fact]
    public async Task ResetUserMfa_WhenUserUsesAnAuthenticatorApp_ShouldRequireMfaSetupAndSignThemOut()
    {
        await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        AddCognitoAccount(target, mfaSetup: true);

        var result = await Service.ResetUserMfa(target.Id, StepUpToken, Ct);

        result.ShouldBeSuccess();
        (await SignInChallenge(target)).ShouldBe(ChallengeNameType.MFA_SETUP);
        _harness.Cognito.GloballySignedOutUsers.ShouldContain(target.CognitoUsername.Value);
    }

    [Fact]
    public async Task ResetUserMfa_WhenSuccessful_ShouldRevokeAccessTokensAlreadyIssued()
    {
        await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        AddCognitoAccount(target, mfaSetup: true);
        _harness.UpdateCurrentTime(_currentDateTime.AddMilliseconds(750));

        var result = await Service.ResetUserMfa(target.Id, StepUpToken, Ct);

        result.ShouldBeSuccess();
        User databaseUser = await Context
            .Users.AsNoTracking()
            .SingleAsync(u => u.Id == target.Id, TestContext.Current.CancellationToken);
        // Truncated to whole seconds to match the precision of a JWT's iat claim.
        databaseUser.TokensValidAfter.ShouldBe(_currentDateTime);
    }

    [Fact]
    public async Task ResetUserMfa_WhenSuccessful_ShouldDeleteTheUsersStepUpToken()
    {
        await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        AddCognitoAccount(target, mfaSetup: true);
        await Context.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO ukps.user_step_up_token (user_id, token_hash, expires_at, issued_at) VALUES ({target.Id}, 'hash', {_currentDateTime.AddMinutes(5)}, {_currentDateTime})",
            TestContext.Current.CancellationToken
        );

        var result = await Service.ResetUserMfa(target.Id, StepUpToken, Ct);

        result.ShouldBeSuccess();
        (
            await Context
                .UserStepUpTokens.AsNoTracking()
                .AnyAsync(x => x.UserId == target.Id, TestContext.Current.CancellationToken)
        ).ShouldBeFalse();
    }

    [Fact]
    public async Task ResetUserMfa_WhenSuccessful_ShouldSendAnMfaRecoveryEmailToTheUser()
    {
        var signInLink = new Uri("https://example.com/auth/sign-in");
        _mockSignInLinkCreator.GetSignInLink().Returns(signInLink);
        await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        AddCognitoAccount(target, mfaSetup: true);

        var result = await Service.ResetUserMfa(target.Id, StepUpToken, Ct);

        result.ShouldBeSuccess();
        var command = _harness.Emails.SentCommands.ShouldHaveSingleItem();
        command.RecipientAddress.ShouldBe(target.WorkEmail);
        command.PersonIdentifier.ShouldBe(target.CognitoUsername);
        command.Email.ShouldBeOfType<MfaRecoveryEmail>().SignInLink.ShouldBe(signInLink);
    }

    [Fact]
    public async Task ResetUserMfa_WhenTheEmailCannotBeSent_ShouldReturnRecoveryEmailNotSent()
    {
        await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        AddCognitoAccount(target, mfaSetup: true);
        _harness
            .Emails.Mock.SendEmail(Arg.Any<SendEmailCommand>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Email service unavailable"));

        var result = await Service.ResetUserMfa(target.Id, StepUpToken, Ct);

        result.ShouldBeError().ShouldBeOfType<ResetUserMfaError.RecoveryEmailNotSent>();
    }

    [Fact]
    public async Task ResetUserMfa_WhenTheEmailCannotBeSent_ShouldStillResetTheUsersMfa()
    {
        await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        AddCognitoAccount(target, mfaSetup: true);
        _harness
            .Emails.Mock.SendEmail(Arg.Any<SendEmailCommand>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Email service unavailable"));

        var result = await Service.ResetUserMfa(target.Id, StepUpToken, Ct);

        result.ShouldBeError();
        (await SignInChallenge(target)).ShouldBe(ChallengeNameType.MFA_SETUP);
        _harness.Cognito.GloballySignedOutUsers.ShouldContain(target.CognitoUsername.Value);
    }

    [Fact]
    public async Task ResetUserMfa_WhenUserOnlyUsesSms_ShouldRemoveTheirMfaPhoneNumberAndSignThemOut()
    {
        await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        AddCognitoAccount(target, mfaSetup: false);
        _harness.Cognito.SetPhoneNumber(target.CognitoUsername, "+447700900123");

        var result = await Service.ResetUserMfa(target.Id, StepUpToken, Ct);

        result.ShouldBeSuccess();
        _harness.Cognito.HasPhoneNumber(target.CognitoUsername).ShouldBeFalse();
        (await SignInChallenge(target)).ShouldBe(ChallengeNameType.MFA_SETUP);
        _harness.Cognito.GloballySignedOutUsers.ShouldContain(target.CognitoUsername.Value);
    }

    [Fact]
    public async Task ResetUserMfa_ShouldNotChangeTheUsersWorkTelephone()
    {
        await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        AddCognitoAccount(target, mfaSetup: true);

        _ = await Service.ResetUserMfa(target.Id, StepUpToken, Ct);

        User databaseUser = await Context
            .Users.AsNoTracking()
            .SingleAsync(u => u.Id == target.Id, TestContext.Current.CancellationToken);
        databaseUser.WorkTelephone.ShouldBe(target.WorkTelephone);
    }

    [Fact]
    public async Task ResetUserMfa_WhenUserDoesNotExist_ShouldReturnUserNotFoundError()
    {
        await AddCallerUser();

        var result = await Service.ResetUserMfa(999, StepUpToken, Ct);

        result.ShouldBeError().ShouldBeOfType<ResetUserMfaError.UserNotFound>();
        _harness.Emails.Sent.ShouldBeEmpty();
        await ShouldNotHaveConsumedStepUpToken();
    }

    [Fact]
    public async Task ResetUserMfa_WhenUserHasNoCognitoAccount_ShouldReturnUserNotFoundAndKeepTheStepUpTokenUsed()
    {
        await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);

        var result = await Service.ResetUserMfa(target.Id, StepUpToken, Ct);

        result.ShouldBeError().ShouldBeOfType<ResetUserMfaError.UserNotFound>();
        _harness.Emails.Sent.ShouldBeEmpty();
        await ShouldHaveConsumedStepUpTokenWithoutRestoring();
    }

    [Fact]
    public async Task ResetUserMfa_WhenSuperUserTargetsThemselves_ShouldReturnCannotResetSelfAndLeaveMfaIntact()
    {
        User caller = await AddCallerUser();
        AddCognitoAccount(caller, mfaSetup: true);

        var result = await Service.ResetUserMfa(caller.Id, StepUpToken, Ct);

        result.ShouldBeError().ShouldBeOfType<ResetUserMfaError.CannotResetSelf>();
        _harness.Cognito.GetUser(caller.CognitoUsername).ShouldNotBeNull().MfaSetup.ShouldBeTrue();
        _harness.Cognito.GloballySignedOutUsers.ShouldBeEmpty();
        _harness.Emails.Sent.ShouldBeEmpty();
        await ShouldNotHaveConsumedStepUpToken();
        User databaseUser = await Context
            .Users.AsNoTracking()
            .SingleAsync(u => u.Id == caller.Id, TestContext.Current.CancellationToken);
        databaseUser.TokensValidAfter.ShouldBeNull();
    }

    [Theory]
    [InlineData(UserRole.Standard)]
    [InlineData(UserRole.Champion)]
    public async Task ResetUserMfa_WhenCallerIsNotSuper_ShouldReturnNotAllowedAndLeaveMfaIntact(
        UserRole callerRole
    )
    {
        await AddCallerUser();
        _harness = _harness.UpdateCurrentUser(x => x with { UserRole = callerRole });
        User target = await AddEntity(_userFaker.Generate(), TestContext.Current.CancellationToken);
        AddCognitoAccount(target, mfaSetup: true);

        var result = await Service.ResetUserMfa(target.Id, StepUpToken, Ct);

        result.ShouldBeError().ShouldBeOfType<ResetUserMfaError.NotAllowed>();
        _harness.Cognito.GetUser(target.CognitoUsername).ShouldNotBeNull().MfaSetup.ShouldBeTrue();
        _harness.Cognito.GloballySignedOutUsers.ShouldBeEmpty();
        _harness.Emails.Sent.ShouldBeEmpty();
        await ShouldNotHaveConsumedStepUpToken();
        User databaseUser = await Context
            .Users.AsNoTracking()
            .SingleAsync(u => u.Id == target.Id, TestContext.Current.CancellationToken);
        databaseUser.TokensValidAfter.ShouldBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-token")]
    public async Task ResetUserMfa_WhenStepUpTokenIsNotAccepted_ShouldRequireReauthenticationAndChangeNothing(
        string? stepUpToken
    )
    {
        await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), Ct);
        AddCognitoAccount(target, mfaSetup: true);

        var result = await Service.ResetUserMfa(target.Id, stepUpToken, Ct);

        result.ShouldBeError().ShouldBeOfType<ResetUserMfaError.ReauthenticationRequired>();
        _harness.Cognito.GetUser(target.CognitoUsername).ShouldNotBeNull().MfaSetup.ShouldBeTrue();
        _harness.Cognito.GloballySignedOutUsers.ShouldBeEmpty();
        _harness.Emails.Sent.ShouldBeEmpty();
        User databaseUser = await Context
            .Users.AsNoTracking()
            .SingleAsync(u => u.Id == target.Id, Ct);
        databaseUser.TokensValidAfter.ShouldBeNull();
    }

    [Fact]
    public async Task ResetUserMfa_WhenCognitoFails_ShouldThrowAndKeepTheStepUpTokenUsed()
    {
        await AddCallerUser();
        User target = await AddEntity(_userFaker.Generate(), Ct);
        AddCognitoAccount(target, mfaSetup: true);
        _harness
            .Cognito.Mock.AdminDeleteSoftwareTokenAsync(
                Arg.Any<AdminDeleteSoftwareTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new TooManyRequestsException("Slow down"));

        await Should.ThrowAsync<TooManyRequestsException>(() =>
            Service.ResetUserMfa(target.Id, StepUpToken, Ct)
        );

        await ShouldHaveConsumedStepUpTokenWithoutRestoring();
    }

    private async Task ShouldNotHaveConsumedStepUpToken() =>
        await _mockReauthenticationService
            .DidNotReceive()
            .TryConsumeStepUpToken(Arg.Any<string?>(), Arg.Any<CancellationToken>());

    private async Task ShouldHaveConsumedStepUpTokenWithoutRestoring()
    {
        await _mockReauthenticationService
            .Received(1)
            .TryConsumeStepUpToken(StepUpToken, Arg.Any<CancellationToken>());
        await _mockReauthenticationService
            .DidNotReceive()
            .RestoreStepUpToken(Arg.Any<ConsumedStepUpToken>());
    }

    private async Task<ChallengeNameType?> SignInChallenge(User user)
    {
        AdminInitiateAuthResponse login = await _harness.Cognito.Mock.AdminInitiateAuthAsync(
            new AdminInitiateAuthRequest
            {
                AuthParameters = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["USERNAME"] = user.CognitoUsername.Value,
                },
            },
            TestContext.Current.CancellationToken
        );
        return login.ChallengeName;
    }

    private void AddCognitoAccount(User user, bool mfaSetup)
    {
        _harness.Cognito.AddCurrentUser(
            _mockUserFaker.Generate() with
            {
                Username = user.CognitoUsername.Value,
                MfaSetup = mfaSetup,
            }
        );
    }

    private void AddCognitoAccount(User user)
    {
        _harness.Cognito.AddCurrentUser(
            _mockUserFaker.Generate() with
            {
                Username = user.CognitoUsername.Value,
            }
        );
    }
}
