using Bogus;
using Shouldly;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.Users;
using UKPS.Api.Application.Users.Dtos;
using UKPS.Api.Application.Users.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Application.Common;
using UKPS.Api.Tests.Utilities.AssertionHelpers;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;
using GetUsersResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Common.PaginatedResponseDto<UKPS.Api.Application.Users.Dtos.UserListItemDto>,
    UKPS.Api.Application.Users.Errors.GetUsersError
>;
using SortDirection = UKPS.Api.Application.Common.SortDirection;

namespace UKPS.Api.Tests.Application.Users;

[Collection(DatabaseCollection.Name)]
public sealed class UserServiceGetUsersTests
    : IClassFixture<UserServiceGetUsersSeed>,
        IAsyncDisposable
{
    private readonly UserServiceGetUsersSeed _seed;
    private readonly AppDbContext _context;
    private readonly IServiceTestHarness<IUserService> _harness;
    private IUserService Service => _harness.Service;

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
    private readonly Faker _faker = new Faker() { Random = new Randomizer(342) };

    private IEnumerable<User> ViewableUsers => _seed.SeededUsers;
    private IEnumerable<UserOrgMembership> ViewableMemberships =>
        _seed.SeededUsers.SelectMany(x => x.UserOrgMemberships!);
    private UserRegistrationRequest LatestOfMultipleRequests =>
        _seed.MultipleRequestsForOneEmail.OrderBy(x => x.CreatedAt).Last();
    private IEnumerable<UserOrgMembership> AllSeededMemberships =>
        ViewableMemberships
            .Append(_seed.SingleMembership)
            .Concat(_seed.WildcardEmailMemberships)
            .Concat(_seed.PermissionMemberships)
            .Concat(_seed.TargetMemberships.Values.Select(x => x.Membership));
    private IEnumerable<UserRegistrationRequest> VisibleRegistrationRequests =>
        _seed
            .UserRegistrationRequests.Where(x => x.RejectedAt is null)
            .Append(LatestOfMultipleRequests)
            .Concat(_seed.SameEmailRequestsInDifferentOrganisations);
    private int TotalExpectedValues =>
        AllSeededMemberships.Count() + VisibleRegistrationRequests.Count();

    public UserServiceGetUsersTests(PostgresFixture fixture, UserServiceGetUsersSeed seed)
    {
        ArgumentNullException.ThrowIfNull(fixture);
        _seed = seed;
        _context = fixture.CreateContext();
        _harness = new ServiceTestHarness<IUserService>(_context).UpdateCurrentTime(
            new DateTime(2003, 4, 12, 12, 12, 44, DateTimeKind.Utc)
        );
    }

    public ValueTask DisposeAsync() => _context.DisposeAsync();

    [Fact]
    public async Task GetUsers_WhenThereAreMultipleMembershipRequests_ShouldGetTheLatestOne()
    {
        var latestRequest = LatestOfMultipleRequests;
        GetUsersResult result = await Service.GetUsers(
            new GetUsersQueryDto() { OrganisationId = latestRequest.OrganisationId },
            TestContext.Current.CancellationToken
        );
        var data = result.ShouldBeSuccess();
        data.Items.ShouldHaveSingleItem().RegistrationRequestId.ShouldBe(latestRequest.Id);
    }

    [Fact]
    public async Task GetUsers_WhenThereIsARejectedMembershipRequest_ShouldNotShowThatRequestAsAUser()
    {
        GetUsersResult result = await Service.GetUsers(
            new GetUsersQueryDto() { OrganisationId = _seed.RejectedRequest.OrganisationId },
            TestContext.Current.CancellationToken
        );
        var data = result.ShouldBeSuccess();
        data.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetUsers_WhenThereIsAnApprovedMembershipRequest_ShouldNotShowThatRequestAsAUser()
    {
        GetUsersResult result = await Service.GetUsers(
            new GetUsersQueryDto() { OrganisationId = _seed.ApprovedRequest.OrganisationId },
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
        GetUsersResult result = await Service.GetUsers(
            CreateGetUsersQuery() with
            {
                OrganisationId = _seed.EmptyOrganisation.Id,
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
        foreach (var item in _seed.SameEmailRequestsInDifferentOrganisations)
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
        GetUsersResult result = await Service.GetUsers(
            new GetUsersQueryDto()
            {
                OrganisationId = _seed.LatestRequestRejectedRequests.First().OrganisationId,
            },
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
        var user = _seed.SingleMembershipUser;
        var userMembership = _seed.SingleMembership;
        GetUsersResult result = await Service.GetUsers(
            _getAllUserQuery,
            TestContext.Current.CancellationToken
        );

        PaginatedResponseDto<UserListItemDto> dto = result.ShouldBeSuccess();

        dto.ShouldNotBeNull();
        UserListItemDto item = dto.Items.Single(x => x.UserId == userMembership.UserId);
        item.UserId.ShouldBe(userMembership.UserId);
        item.EmailAddress.ShouldBe(user.WorkEmail);
        item.Role.ShouldBe(userMembership.UserRole);
        item.Status.ShouldBe(userMembership.Status.ConvertToUserOrgStatus());

        if (user.LastActive.HasValue)
        {
            item.LastActive.HasValue.ShouldBeTrue();
            item.LastActive.Value.ShouldBe(user.LastActive.Value, TimeSpan.FromMicroseconds(1));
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
        GetUsersResult result = await Service.GetUsers(
            CreateGetUsersQuery(
                organisationId: _seed.WildcardEmailOrganisation.Id,
                email: "100%off"
            ),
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
        _seed.SeededUsers.ShouldContain(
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
        var organisations = _seed.PermissionOrganisations;
        var users = _seed.PermissionUsers;
        var harness = new ServiceTestHarness<IUserService>(_context).UpdateCurrentUser(x =>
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
            dto.TotalCount.ShouldBe(TotalExpectedValues);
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
        var harness = new ServiceTestHarness<IUserService>(_context).UpdateCurrentUser(x =>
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
        var harness = new ServiceTestHarness<IUserService>(_context).UpdateCurrentUser(x =>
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
        var harness = new ServiceTestHarness<IUserService>(_context).UpdateCurrentUser(x =>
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
        var harness = new ServiceTestHarness<IUserService>(_context).UpdateCurrentUser(x =>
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
        (User target, UserOrgMembership membership) = _seed.TargetMemberships[
            (UserOrgMembershipStatus.Active, UserRole.Standard)
        ];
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
        (User target, UserOrgMembership membership) = _seed.TargetMemberships[
            (UserOrgMembershipStatus.Active, targetRole)
        ];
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
        (User target, UserOrgMembership membership) = _seed.TargetMemberships[
            ((UserOrgMembershipStatus)status, UserRole.Standard)
        ];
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

    [Theory]
    [InlineData(UserRole.Super, UserOrgStatus.AwaitingSetup, true)]
    [InlineData(UserRole.Super, UserOrgStatus.Active, false)]
    [InlineData(UserRole.Super, UserOrgStatus.Inactive, false)]
    [InlineData(UserRole.Super, UserOrgStatus.Deactivated, false)]
    [InlineData(UserRole.Super, UserOrgStatus.Removed, false)]
    [InlineData(UserRole.Champion, UserOrgStatus.AwaitingSetup, true)]
    [InlineData(UserRole.Champion, UserOrgStatus.Active, false)]
    [InlineData(UserRole.Champion, UserOrgStatus.Inactive, false)]
    [InlineData(UserRole.Champion, UserOrgStatus.Deactivated, false)]
    [InlineData(UserRole.Champion, UserOrgStatus.Removed, false)]
    public async Task GetUsers_ShouldOfferResendingInvitationOnlyForPendingUsers(
        UserRole callerRole,
        UserOrgStatus status,
        bool shouldOfferResend
    )
    {
        (User target, UserOrgMembership membership) = _seed.TargetMemberships[
            ((UserOrgMembershipStatus)status, UserRole.Standard)
        ];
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
        user.Actions.Contains(UserMembershipAction.ResendInvitation).ShouldBe(shouldOfferResend);
    }

    [Fact]
    public async Task GetUsers_OnlyManagingOwnDetailsIsPermittedForTheCurrentUser()
    {
        var membership = _faker.PickRandom(ViewableMemberships);
        var harness = new ServiceTestHarness<IUserService>(_context).UpdateCurrentUser(x =>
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
    [InlineData(UserOrgStatus.RequestedAccess, UserMembershipAction.ResendInvitation, false)]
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

    private IEnumerable<int> GetOrganisationIdsFromUserEmails(string emailAddress)
    {
        return (
            _seed
                .SeededUsers.FirstOrDefault(x =>
                    string.Equals(x.WorkEmail, emailAddress, StringComparison.OrdinalIgnoreCase)
                )
                ?.UserOrgMemberships!.Select(x => x.OrganisationId)
            ?? Enumerable.Empty<int>()
        )
            .Concat(
                _seed
                    .UserRegistrationRequests.Where(x =>
                        string.Equals(x.WorkEmail, emailAddress, StringComparison.OrdinalIgnoreCase)
                    )
                    .Select(x => x.OrganisationId)
            )
            .Distinct();
    }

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
}
