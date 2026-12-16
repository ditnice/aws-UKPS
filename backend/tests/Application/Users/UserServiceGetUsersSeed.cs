using Bogus;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.Data;
using UKPS.Api.Tests.Utilities.Fixtures;

namespace UKPS.Api.Tests.Application.Users;

/// <summary>
/// Seeded once per test class; tests using it must not write to the database.
/// </summary>
public sealed class UserServiceGetUsersSeed : IAsyncLifetime
{
    private static readonly string[] _wildcardEmails =
    [
        "100%off@example.com",
        "jane_doe@example.com",
        "john.smith@example.com",
    ];

    private readonly PostgresFixture _fixture;

    internal IReadOnlyCollection<UserRegistrationRequest> UserRegistrationRequests { get; }
    internal IReadOnlyCollection<User> SeededUsers { get; }

    // Scenario data, each isolated in its own organisation(s).
    internal IReadOnlyCollection<UserRegistrationRequest> MultipleRequestsForOneEmail { get; }
    internal UserRegistrationRequest RejectedRequest { get; }
    internal UserRegistrationRequest ApprovedRequest { get; }
    internal Organisation EmptyOrganisation { get; }
    internal IReadOnlyCollection<UserRegistrationRequest> SameEmailRequestsInDifferentOrganisations { get; }
    internal IReadOnlyCollection<UserRegistrationRequest> LatestRequestRejectedRequests { get; }
    internal User SingleMembershipUser { get; }
    internal UserOrgMembership SingleMembership { get; }
    internal Organisation WildcardEmailOrganisation { get; }
    internal IReadOnlyCollection<UserOrgMembership> WildcardEmailMemberships { get; }
    internal IReadOnlyList<Organisation> PermissionOrganisations { get; }
    internal IReadOnlyList<User> PermissionUsers { get; }
    internal IReadOnlyCollection<UserOrgMembership> PermissionMemberships { get; }
    internal IReadOnlyDictionary<
        (UserOrgMembershipStatus Status, UserRole Role),
        (User User, UserOrgMembership Membership)
    > TargetMemberships { get; }

    public UserServiceGetUsersSeed(PostgresFixture fixture)
    {
        _fixture = fixture;
        Randomizer.Seed = new Random(342);

        var organisationFaker = new OrganisationFaker();
        var userFaker = new UserFaker();
        var userOrgMembershipFaker = new UserOrgMembershipFaker();

        var organisations = organisationFaker.Generate(3);
        var seededUserFaker = new UserFaker().RuleFor(
            x => x.UserOrgMemberships,
            (f, u) =>
            {
                return f.PickRandom(
                        organisations,
                        f.Random.Int(min: 1, max: Math.Min(3, organisations.Count))
                    )
                    .Select(o =>
                        userOrgMembershipFaker.RuleFor(x => x.Organisation, _ => o).Generate()
                    )
                    .ToArray();
            }
        );
        UserRegistrationRequests = new UserRegistrationRequestFaker()
            .RuleFor(x => x.Organisation, f => f.PickRandom(organisations))
            .Generate(20);
        SeededUsers = seededUserFaker.Generate(50);

        var multipleRequestsOrganisation = organisationFaker.Generate();
        MultipleRequestsForOneEmail = new UserRegistrationRequestFaker()
            .RuleFor(x => x.Organisation, _ => multipleRequestsOrganisation)
            .RuleFor(x => x.WorkEmail, _ => "example563@email.com")
            .Generate(5);

        RejectedRequest = new UserRegistrationRequestFaker()
            .RuleFor(x => x.Organisation, _ => organisationFaker.Generate())
            .FinishWith(
                (f, x) =>
                    x.Reject(
                        userFaker.Generate(),
                        DateTime.SpecifyKind(f.Date.Past(), DateTimeKind.Utc)
                    )
            )
            .Generate();

        ApprovedRequest = new UserRegistrationRequestFaker()
            .RuleFor(x => x.Organisation, _ => organisationFaker.Generate())
            .FinishWith(
                (f, x) =>
                    x.Approve(
                        userFaker.Generate(),
                        DateTime.SpecifyKind(f.Date.Past(), DateTimeKind.Utc)
                    )
            )
            .Generate();

        EmptyOrganisation = organisationFaker.Generate();

        SameEmailRequestsInDifferentOrganisations = new UserRegistrationRequestFaker()
            .RuleFor(x => x.Organisation, _ => organisationFaker.Generate())
            .RuleFor(x => x.WorkEmail, _ => "example@email.com")
            .Generate(2);

        var referenceDateTime = new DateTime(2023, 4, 4, 12, 45, 0, DateTimeKind.Utc);
        var latestRequestRejectedOrganisation = organisationFaker.Generate();
        var latestRequestRejectedFaker = new UserRegistrationRequestFaker()
            .RuleFor(x => x.WorkEmail, _ => "example@email.com")
            .RuleFor(x => x.Organisation, _ => latestRequestRejectedOrganisation);
        LatestRequestRejectedRequests =
        [
            latestRequestRejectedFaker
                .RuleFor(x => x.CreatedAt, referenceDateTime.AddHours(-2))
                .Generate(),
            latestRequestRejectedFaker
                .RuleFor(x => x.CreatedAt, referenceDateTime.AddHours(-1))
                .RuleFor(x => x.RejectedAt, _ => referenceDateTime.AddHours(-0.5))
                .RuleFor(x => x.RejectedByUser, _ => userFaker.Generate())
                .Generate(),
        ];

        SingleMembershipUser = userFaker.Generate();
        SingleMembership = new UserOrgMembershipFaker()
            .Generate()
            .Update(x =>
            {
                x.User = SingleMembershipUser;
                x.Organisation = organisationFaker.Generate();
            });

        var wildcardEmailOrganisation = organisationFaker.Generate();
        WildcardEmailOrganisation = wildcardEmailOrganisation;
        WildcardEmailMemberships = _wildcardEmails
            .Select(email =>
                new UserOrgMembershipFaker()
                    .Generate()
                    .Update(x =>
                    {
                        x.User = new UserFaker().RuleFor(u => u.WorkEmail, _ => email).Generate();
                        x.Organisation = wildcardEmailOrganisation;
                    })
            )
            .ToArray();

        var permissionOrganisations = organisationFaker.Generate(2);
        var permissionUsers = userFaker.Generate(3);
        PermissionOrganisations = permissionOrganisations;
        PermissionUsers = permissionUsers;
        // users[2] belongs to both organisations, so a row for organisations[1] must not
        // be returned to a champion of organisations[0].
        PermissionMemberships = new (int UserIndex, int OrganisationIndex)[]
        {
            (0, 0),
            (1, 1),
            (2, 0),
            (2, 1),
        }
            .Select(p =>
                new UserOrgMembershipFaker()
                    .Generate()
                    .Update(x =>
                    {
                        x.User = permissionUsers[p.UserIndex];
                        x.Organisation = permissionOrganisations[p.OrganisationIndex];
                    })
            )
            .ToArray();

        TargetMemberships = Enum.GetValues<UserOrgMembershipStatus>()
            .SelectMany(status => Enum.GetValues<UserRole>().Select(role => (status, role)))
            .ToDictionary(
                key => key,
                key =>
                {
                    User user = userFaker.Generate();
                    UserOrgMembership membership = new UserOrgMembershipFaker()
                        .RuleFor(x => x.Status, _ => key.status)
                        .RuleFor(x => x.UserRole, _ => key.role)
                        .Generate()
                        .Update(x =>
                        {
                            x.User = user;
                            x.Organisation = organisationFaker.Generate();
                        });
                    return (user, membership);
                }
            );
    }

    public async ValueTask InitializeAsync()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await _fixture.ResetDatabaseAsync();
        await using AppDbContext context = _fixture.CreateContext();

        // Base data is saved first so its organisations get ids 1-3, which some tests rely on.
        context.AddRange(SeededUsers);
        await context.SaveChangesAsync(cancellationToken);
        context.AddRange(UserRegistrationRequests);
        await context.SaveChangesAsync(cancellationToken);

        object[] scenarioEntities =
        [
            .. MultipleRequestsForOneEmail,
            RejectedRequest,
            ApprovedRequest,
            EmptyOrganisation,
            .. SameEmailRequestsInDifferentOrganisations,
            .. LatestRequestRejectedRequests,
            SingleMembership,
            .. WildcardEmailMemberships,
            .. PermissionMemberships,
            .. TargetMemberships.Values.Select(x => x.Membership),
        ];
        context.AddRange(scenarioEntities);
        await context.SaveChangesAsync(cancellationToken);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
