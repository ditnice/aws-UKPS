using System.Globalization;
using Bogus;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Data.Seeding.Onboarding;
using UKPS.Api.Persistence.Data.Seeding.SyntheticData;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Entities.MedicinesRevisionContent;
using UKPS.Api.Persistence.Entities.RecordWorkflow;
using UKPS.Api.Persistence.Entities.SharedRevisionContent;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.WebApi.InternalServices.Authentication;

namespace UKPS.Api.Persistence.Data.Seeding;

internal sealed class SeedingDataPayloadFaker : Faker<SeedingDataPayload>
{
    internal const int UsersPerOrganisation = 16;
    private const float DiscardedRecordsPerOrganisation = 2;

    // The internal organisation is seeded first so that it gets ID 1, which the default
    // development user's claims refer to.
    private static readonly OrganisationType[] _organisationOrder =
    [
        OrganisationType.Internal,
        OrganisationType.PharmaCompany,
        OrganisationType.HorizonScanning,
        OrganisationType.Strategic,
    ];

    private static readonly Dictionary<OrganisationType, UserType> _userTypes = new Dictionary<
        OrganisationType,
        UserType
    >
    {
        [OrganisationType.Internal] = UserType.QaUser,
        [OrganisationType.PharmaCompany] = UserType.PharmaUser,
        [OrganisationType.HorizonScanning] = UserType.HorizonScanner,
        [OrganisationType.Strategic] = UserType.StrategicUser,
    };

    // Removed is excluded: seeded users are never anonymised, so seeding one as Removed
    // would leave fake PII on a membership that should have none (BR-16).
    private readonly UserOrgMembershipStatus[] _statuses = Enum.GetValues<UserOrgMembershipStatus>()
        .Where(x => x != UserOrgMembershipStatus.Removed)
        .ToArray();
    private readonly SyntheticDataSet _dataSet;
    private readonly SeedReferenceData _referenceData;

    // Registered but not active yet, so they have no generated members or records.
    private readonly Organisation[] _newRegistrations = OnboardingSeeder.CreateNewRegistrations();

    public SeedingDataPayloadFaker()
        : this(SyntheticDataLoader.DataSet) { }

    public SeedingDataPayloadFaker(SyntheticDataSet dataSet)
    {
        _dataSet = dataSet;
        _referenceData = SeedReferenceData.Create(dataSet.ReferenceData);

        RuleFor(x => x.ReferenceData, _ => _referenceData);
        RuleFor(x => x.Organisations, _ => CreateOrganisations());
        RuleFor(x => x.Users, (f, o) => FakeUsers(f, MemberOrganisations(o)));
        RuleFor(x => x.Memberships, (f, o) => FakeMemberships(f, o));
        RuleFor(
            x => x.RegistrationRequests,
            (_, o) =>
            {
                Organisation organisation = o.Organisations.ElementAt(
                    E2eSubjectUsers.OrganisationId - 1
                );
                return
                [
                    new UserRegistrationRequest
                    {
                        OrganisationId = E2eSubjectUsers.OrganisationId,
                        Organisation = organisation,
                        FullName = "E2E Read-only Request",
                        WorkEmail = E2eSubjectUsers.RegistrationRequestEmail,
                        PhoneNumber = "07123456789",
                        CreatedAt = organisation.CreatedAt,
                    },
                ];
            }
        );
        RuleFor(x => x.Onboarding, (_, o) => CreateOnboarding(o));
        RuleFor(x => x.SeededRecords, (f, o) => CreateRecords(f, o));
    }

    private Organisation[] CreateOrganisations() =>
        [
            .. _dataSet
                .Organisations.OrderBy(o => Array.IndexOf(_organisationOrder, o.OrganisationType))
                .Select(o => new Organisation
                {
                    OrganisationName = o.OrganisationName,
                    OrganisationType = o.OrganisationType,
                    AllowedPharmaceuticalEntity = o.AllowedPharmaceuticalEntity,
                    CountryOrRegion = o.CountryOrRegion,
                    HeadOfficeAddress = o.HeadOfficeAddress,
                    HeadOfficeTelephone = o.HeadOfficeTelephone,
                    HeadOfficeEmail = o.HeadOfficeEmail,
                    Status = o.Status,
                    CreatedAt = ToUtc(o.CreatedAt),
                    LastActive = o.LastActive is { } lastActive ? ToUtc(lastActive) : null,
                }),
            // Added last so the synthetic organisations keep their ids.
            ApprovalBodyOrganisation(
                "National Institute for Health and Care Excellence",
                OrganisationType.HorizonScanning,
                PharmaceuticalEntity.Medicines,
                ApprovalBody.Nice,
                "nice.example"
            ),
            ApprovalBodyOrganisation(
                "Joint Committee on Vaccination and Immunisation",
                OrganisationType.HorizonScanning,
                PharmaceuticalEntity.Vaccines,
                ApprovalBody.Jcvi,
                "jcvi.example"
            ),
            ApprovalBodyOrganisation(
                "Association of the British Pharmaceutical Industry",
                OrganisationType.Strategic,
                PharmaceuticalEntity.Medicines,
                ApprovalBody.Abpi,
                "abpi.example"
            ),
            .. _newRegistrations,
        ];

    private Organisation ApprovalBodyOrganisation(
        string name,
        OrganisationType organisationType,
        PharmaceuticalEntity pharmaceuticalEntity,
        ApprovalBody approvalBody,
        string domain
    ) =>
        new()
        {
            OrganisationName = name,
            OrganisationType = organisationType,
            AllowedPharmaceuticalEntity = pharmaceuticalEntity,
            ApprovalBody = approvalBody,
            HeadOfficeAddress = "1 Example Street\nLondon\nSW1A 1AA",
            HeadOfficeTelephone = "020 7946 0000",
            HeadOfficeEmail = $"office@{domain}",
            Status = UserOrgStatus.Active,
            // Before any synthetic organisation registered, so its members can review them.
            CreatedAt = ToUtc(_dataSet.AsOf).AddYears(-4),
        };

    private Organisation[] MemberOrganisations(SeedingDataPayload payload) =>
        [.. payload.Organisations.Except(_newRegistrations)];

    // Synthetic organisations are neither internal nor approval bodies.
    private static bool IsSynthetic(Organisation organisation) =>
        organisation.OrganisationType != OrganisationType.Internal
        && organisation.ApprovalBody is null;

    /// <summary>Creates users of each organisation's type, with email addresses at its domain.</summary>
    /// <remarks>
    /// A synthetic organisation's first user is its champion, created as its agreement was signed:
    /// before the organisation's creation date, which the other users join after.
    /// </remarks>
    private static User[] FakeUsers(Faker faker, Organisation[] organisations)
    {
        HashSet<string> emails = new(StringComparer.OrdinalIgnoreCase);
        return
        [
            .. organisations.SelectMany(organisation =>
            {
                string domain = organisation.HeadOfficeEmail.Split('@')[1];
                int userIndex = 0;
                return new UserFaker()
                    .RuleFor(x => x.UserType, _ => _userTypes[organisation.OrganisationType])
                    .RuleFor(
                        x => x.WorkEmail,
                        (_, user) => UniqueEmail(faker, user.FullName, domain, emails)
                    )
                    // Users join soon after their organisation, before they edit any records.
                    .RuleFor(
                        x => x.CreatedAt,
                        _ =>
                        {
                            // Drawn for the champion too, so the other users' dates don't shift.
                            DateTime joined = organisation.CreatedAt.AddDays(
                                faker.Random.Int(0, 3)
                            );
                            return userIndex++ == 0 && IsSynthetic(organisation)
                                ? organisation.CreatedAt
                                    - OnboardingSeeder.ChampionSignedBeforeCreation
                                : joined;
                        }
                    )
                    .RuleFor(
                        x => x.UpdatedAt,
                        (_, user) =>
                            faker.Random.Bool(0.5f)
                                ? faker.Date.Between(user.CreatedAt, DateTime.UtcNow)
                                : null
                    )
                    .RuleFor(
                        x => x.LastActive,
                        (_, user) =>
                            faker.Random.Bool(0.8f)
                                ? faker.Date.Between(user.CreatedAt, DateTime.UtcNow)
                                : null
                    )
                    .Generate(UsersPerOrganisation);
            }),
        ];
    }

    private static string UniqueEmail(
        Faker faker,
        string fullName,
        string domain,
        HashSet<string> emails
    )
    {
        string[] names = fullName.Split(' ');
        string email = faker.Internet.Email(names[0], names[^1], domain);
        int suffix = 1;
        while (!emails.Add(email))
        {
            suffix++;
            email = faker.Internet.Email(
                names[0],
                names[^1],
                domain,
                suffix.ToString(CultureInfo.InvariantCulture)
            );
        }
        return email;
    }

    private UserOrgMembership[] FakeMemberships(Faker faker, SeedingDataPayload payload)
    {
        Organisation[] organisations = MemberOrganisations(payload);
        User[] users = [.. payload.Users];
        List<UserOrgMembership> memberships = [];
        for (int orgIndex = 0; orgIndex < organisations.Length; orgIndex++)
        {
            Organisation organisation = organisations[orgIndex];
            for (int userIndex = 0; userIndex < UsersPerOrganisation; userIndex++)
            {
                User user = users[(orgIndex * UsersPerOrganisation) + userIndex];
                memberships.Add(
                    new UserOrgMembership
                    {
                        User = user,
                        Organisation = organisation,
                        // Cycle through every non-Removed status per organisation for variety.
                        Status = _statuses[userIndex % _statuses.Length],
                        UserRole = RoleFor(faker, organisation, userIndex),
                        CreatedAt = user.CreatedAt,
                    }
                );
            }
        }

        memberships.AddRange(DevUserMemberships(organisations));
        memberships.AddRange(E2eSubjectMemberships(organisations));
        return [.. memberships];
    }

    /// <summary>
    /// A user for each role that dev authentication can act as, in that role's organisation: the
    /// configured role's user by default, or the role named by its role cookie.
    /// </summary>
    private static IEnumerable<UserOrgMembership> DevUserMemberships(Organisation[] organisations)
    {
        foreach (
            (UserRole role, DevAuthenticationUser devUser) in DevAuthenticationClaims.RoleUsers
        )
        {
            Organisation organisation = SeededOrganisation(organisations, devUser.OrganisationId);
            UserType userType =
                role == UserRole.Super
                    ? UserType.ItAdmin
                    : _userTypes[organisation.OrganisationType];
            User user = new UserFaker()
                .RuleFor(x => x.CognitoUsername, _ => devUser.CognitoUsername)
                .RuleFor(x => x.WorkEmail, _ => devUser.Email)
                .RuleFor(x => x.UserType, _ => userType)
                .Generate();
            yield return FixedMembership(user, organisation, role, UserOrgMembershipStatus.Active);
        }
    }

    /// <summary>The users the E2E tests running as a Champion act on.</summary>
    private static IEnumerable<UserOrgMembership> E2eSubjectMemberships(
        Organisation[] organisations
    )
    {
        Organisation organisation = SeededOrganisation(
            organisations,
            E2eSubjectUsers.OrganisationId
        );
        foreach (E2eSubjectUsers.Subject subject in E2eSubjectUsers.All)
        {
            User user = new UserFaker()
                .RuleFor(x => x.WorkEmail, _ => subject.Email)
                .RuleFor(x => x.UserType, _ => _userTypes[organisation.OrganisationType])
                .Generate();
            yield return FixedMembership(user, organisation, subject.Role, subject.Status);
        }

        Organisation foreignOrganisation = SeededOrganisation(
            organisations,
            DevAuthenticationClaims.DefaultOrganisationId
        );
        User foreignUser = new UserFaker()
            .RuleFor(x => x.WorkEmail, _ => E2eSubjectUsers.ForeignUserEmail)
            .RuleFor(x => x.UserType, _ => _userTypes[foreignOrganisation.OrganisationType])
            .Generate();
        yield return FixedMembership(
            foreignUser,
            foreignOrganisation,
            UserRole.Standard,
            UserOrgMembershipStatus.Active
        );
    }

    /// <summary>
    /// Plays each synthetic organisation's onboarding forward, with its first champion as the one
    /// who registered it, and the new registrations'.
    /// </summary>
    private OnboardingSeed CreateOnboarding(SeedingDataPayload payload)
    {
        ILookup<ApprovalBody, User> approvalBodyMembers = payload
            .Memberships.Where(m =>
                m.Organisation!.ApprovalBody is not null
                && m.Status == UserOrgMembershipStatus.Active
            )
            .ToLookup(m => m.Organisation!.ApprovalBody!.Value, m => m.User!);
        return OnboardingSeeder.Build(
            [
                .. MemberOrganisations(payload)
                    .Where(IsSynthetic)
                    .Select(o =>
                        (
                            o,
                            payload.Memberships.First(m =>
                                m.Organisation == o && m.UserRole == UserRole.Champion
                            )
                        )
                    ),
            ],
            _newRegistrations,
            approvalBodyMembers,
            ToUtc(_dataSet.AsOf)
        );
    }

    /// <summary>Seeded organisation ids follow the seeding order, starting at 1.</summary>
    private static Organisation SeededOrganisation(Organisation[] organisations, int id) =>
        organisations[id - 1];

    private static UserOrgMembership FixedMembership(
        User user,
        Organisation organisation,
        UserRole role,
        UserOrgMembershipStatus status
    ) =>
        new()
        {
            User = user,
            Organisation = organisation,
            UserRole = role,
            Status = status,
            CreatedAt = organisation.CreatedAt,
        };

    /// <summary>Internal QA organisations have one super user; other organisations have a champion.</summary>
    private static UserRole RoleFor(Faker faker, Organisation organisation, int userIndex)
    {
        if (userIndex == 0)
        {
            return organisation.OrganisationType == OrganisationType.Internal
                ? UserRole.Super
                : UserRole.Champion;
        }
        return faker.Random.Bool(0.25f) ? UserRole.Champion : UserRole.Standard;
    }

    /// <summary>
    /// Creates a record from each synthetic record, mixing in records that were discarded soon
    /// after being started: about <see cref="DiscardedRecordsPerOrganisation"/> per organisation,
    /// whatever its size.
    /// </summary>
    private SeededRecord[] CreateRecords(Faker faker, SeedingDataPayload payload)
    {
        Dictionary<string, Organisation> organisations = payload.Organisations.ToDictionary(
            o => o.OrganisationName,
            StringComparer.Ordinal
        );
        ILookup<Organisation, User> activeMembers = payload
            .Memberships.Where(m => m.Status == UserOrgMembershipStatus.Active)
            .ToLookup(m => m.Organisation!, m => m.User!);
        User[] reviewers =
        [
            .. payload
                .Organisations.Where(o => o.OrganisationType == OrganisationType.Internal)
                .SelectMany(o => activeMembers[o])
                .Where(u => u.UserType == UserType.QaUser),
        ];

        Dictionary<string, float> discardChances = _dataSet
            .Records.CountBy(r => r.OrganisationName, StringComparer.Ordinal)
            .ToDictionary(
                x => x.Key,
                x => DiscardedRecordsPerOrganisation / x.Value,
                StringComparer.Ordinal
            );

        RecordHistoryFactory factory = new(new RecordContentFactory(_referenceData), _dataSet.AsOf);
        List<SeededRecord> records = [];
        foreach (SyntheticRecord record in _dataSet.Records)
        {
            Organisation organisation = organisations[record.OrganisationName];
            User[] authors = [.. activeMembers[organisation]];
            if (faker.Random.Bool(discardChances[record.OrganisationName]))
            {
                records.Add(CreateDiscardedRecord(faker, organisation, faker.PickRandom(authors)));
            }
            records.Add(factory.Create(record, organisation, authors, reviewers));
        }
        return [.. records];
    }

    private SeededRecord CreateDiscardedRecord(Faker faker, Organisation organisation, User author)
    {
        DateTime today = ToUtc(_dataSet.AsOf);
        DateTime createdAt = faker.Date.Between(today.AddYears(-1), today.AddDays(-1));

        Record record = new()
        {
            Organisation = organisation,
            RecordType = RecordType.Medicine,
            CreatedAt = createdAt,
            CreatedByUser = author,
        };
        RecordRevision revision = new()
        {
            Record = record,
            WorkflowStatus = WorkflowStatus.Draft,
            CreatedAt = createdAt,
            CreatedByUser = author,
        };
        record.Revisions.Add(revision);
        record.StatusHistory.Add(
            new RecordStatusHistory
            {
                Record = record,
                ToStatus = RecordStatus.Unpublished,
                UpdatedAt = createdAt,
                UpdatedByUser = author,
            }
        );
        record.Events.Add(
            new RecordEvent
            {
                Record = record,
                Revision = revision,
                EventType = RecordEventType.RecordCreated,
                PerformedAt = createdAt,
                PerformedByUser = author,
            }
        );

        DiscardedDraft draft = new(faker, revision, author);
        RecordProductDetail productDetail = draft.SaveProductDetail();
        MedicinesIndicationDetail indicationDetail = draft.SaveIndicationAnswers();
        bool isDiscarded = record.TryDiscard(
            revision,
            hasSingleRevision: true,
            faker.Date.Between(draft.LastSavedAt, today),
            author,
            RecordStatusChangeReason.ManuallyDiscarded
        );
        if (!isDiscarded)
        {
            throw new InvalidOperationException("The seeded draft record could not be discarded.");
        }

        return new SeededRecord(record, [productDetail, indicationDetail], draft.Audits);
    }

    private static DateTime ToUtc(DateOnly date) =>
        date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
}
