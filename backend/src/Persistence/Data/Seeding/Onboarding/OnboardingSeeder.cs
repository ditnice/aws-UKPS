using Bogus;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Persistence.Data.Seeding.Onboarding;

/// <summary>
/// Seeds how each organisation was onboarded. Every synthetic organisation was approved and is
/// active (or, for one, removed), most simply and some by a longer route. New registrations are
/// added at each stage short of active.
/// </summary>
internal static class OnboardingSeeder
{
    private const int Seed = 1;

    private static readonly string[] _signatoryRoles =
    [
        "Chief Executive",
        "Managing Director",
        "Head of Legal",
        "Company Secretary",
        "Director of Operations",
    ];

    // Synthetic organisations onboarded by a longer route than register, approve, sign and set up.
    // Each ends with the scope the organisation is seeded with.
    private static readonly Dictionary<
        string,
        Action<OnboardingHistory, UserOrgMembership>
    > _routes = new(StringComparer.Ordinal)
    {
        ["Morris and Sons Biosciences"] = (h, champion) =>
            h.At(-30)
                .Register(OrganisationRegistrationType.TreatmentMedicines)
                .At(-26, 2)
                .Reject()
                .At(-8, 5)
                .OverturnRejection()
                .At(0)
                .Sign(champion)
                .At(0, 2)
                .SetUp(),
        ["Rogers Goddard and Collins Biosciences"] = (h, champion) =>
            h.At(-60)
                .Register(OrganisationRegistrationType.PreventativeVaccines)
                .At(-55, 3)
                .Reject()
                .At(-20, 1)
                .RegisterAgain(
                    OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines
                )
                .At(-9, 4)
                .Approve()
                .At(0)
                .Sign(champion)
                .At(0, 2)
                .SetUp(),
        ["Brady and Sons Pharmaceuticals"] = (h, champion) =>
            h.At(-40)
                .Register(OrganisationRegistrationType.PreventativeVaccines)
                .At(-34, 2)
                .Reject()
                .At(-6, 6)
                .ChangeScope(OrganisationRegistrationType.TreatmentMedicines)
                .At(0)
                .Sign(champion)
                .At(0, 2)
                .SetUp(),
        ["Page Inc Pharmaceuticals"] = (h, champion) =>
            h.At(-25)
                .Register(OrganisationRegistrationType.PreventativeVaccines)
                .At(-21, 4)
                .ChangeScope(OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines)
                .At(-7, 1)
                .Approve()
                .At(0)
                .Sign(champion)
                .At(0, 2)
                .SetUp(),
        ["Howard Griffiths and Foster Oncology"] = (h, champion) =>
            h.At(-90)
                .Register(OrganisationRegistrationType.TreatmentMedicines)
                .At(-84, 3)
                .Reject()
                .At(-50)
                .RegisterAgain(OrganisationRegistrationType.TreatmentMedicines)
                .At(-45, 2)
                .Reject()
                .At(-15)
                .RegisterAgain(OrganisationRegistrationType.TreatmentMedicines)
                .At(-10, 4)
                .Approve()
                .At(0)
                .Sign(champion)
                .At(0, 2)
                .SetUp(),
        ["Brown Inc BioTech"] = (h, champion) =>
            h.At(-40)
                .Register(OrganisationRegistrationType.TreatmentMedicines)
                .At(-35, 3)
                .Approve()
                .At(-10, 1)
                .Resend()
                .At(0)
                .Sign(champion)
                .At(0, 2)
                .SetUp(),
        ["Williams Inc Pharmaceuticals"] = (h, champion) =>
            Simple(h, champion, OrganisationRegistrationType.TreatmentMedicines)
                .At(30, 5)
                .RevokeAccess()
                .At(45, 3)
                .RestoreAccess(),
        ["Clarke LLC Therapeutics"] = (h, champion) =>
            Simple(h, champion, OrganisationRegistrationType.TreatmentMedicines)
                .At(120, 4)
                .ChangeScope(
                    OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines
                ),
        ["South West Innovation Observatory"] = (h, champion) =>
            Simple(h, champion, OrganisationRegistrationType.StrategicReporting)
                .At(200, 2)
                .ChangeScope(OrganisationRegistrationType.HorizonScanning),
        ["Integrated Care Pharmacy Network"] = (h, champion) =>
            h.At(-20)
                .Register(OrganisationRegistrationType.HorizonScanning)
                .At(-16, 3)
                .ChangeScope(OrganisationRegistrationType.StrategicReporting)
                .At(-11, 1)
                .Approve()
                .At(0)
                .Sign(champion)
                .At(0, 2)
                .SetUp(),
        ["National Specialised Commissioning Intelligence Team"] = (h, champion) =>
            Simple(h, champion, OrganisationRegistrationType.HorizonScanning)
                .At(300, 6)
                .RevokeAccess(),
    };

    // Organisations that have registered but aren't active yet, at each stage, counted back from
    // the data set's date.
    private static readonly NewRegistration[] _newRegistrations =
    [
        new(
            "Thornbury Therapeutics",
            "thornbury-therapeutics.example.com",
            OrganisationRegistrationType.TreatmentMedicines,
            h => h.At(-3, 10).Register(OrganisationRegistrationType.TreatmentMedicines)
        ),
        new(
            "Elmstead Vaccines",
            "elmstead-vaccines.example.com",
            OrganisationRegistrationType.PreventativeVaccines,
            h => h.At(-5, 14).Register(OrganisationRegistrationType.PreventativeVaccines)
        ),
        new(
            "Kestrel Biopharma",
            "kestrel-biopharma.example.com",
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines,
            h =>
                h.At(-1, 9)
                    .Register(
                        OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines
                    )
        ),
        new(
            "Coastal Horizon Scanning Network",
            "coastal-horizon-scanning-network.example.com",
            OrganisationRegistrationType.HorizonScanning,
            h => h.At(-8, 11).Register(OrganisationRegistrationType.HorizonScanning)
        ),
        new(
            "Pennine Medicines Planning Forum",
            "pennine-medicines-planning-forum.example.com",
            OrganisationRegistrationType.StrategicReporting,
            h => h.At(-2, 16).Register(OrganisationRegistrationType.StrategicReporting)
        ),
        new(
            "Ashdown Biologics",
            "ashdown-biologics.example.com",
            OrganisationRegistrationType.PreventativeVaccines,
            h =>
                h.At(-20, 10)
                    .Register(OrganisationRegistrationType.PreventativeVaccines)
                    .At(-15, 12)
                    .Reject()
        ),
        new(
            "Fenwick Pharma",
            "fenwick-pharma.example.com",
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines,
            h =>
                h.At(-40, 9)
                    .Register(OrganisationRegistrationType.TreatmentMedicines)
                    .At(-33, 15)
                    .Reject()
                    .At(-6, 10)
                    .RegisterAgain(
                        OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines
                    )
        ),
        new(
            "Brightwater Pharma",
            "brightwater-pharma.example.com",
            OrganisationRegistrationType.TreatmentMedicines,
            h =>
                h.At(-9, 13)
                    .Register(OrganisationRegistrationType.PreventativeVaccines)
                    .At(-4, 11)
                    .ChangeScope(OrganisationRegistrationType.TreatmentMedicines)
        ),
        new(
            "Marlow Oncology",
            "marlow-oncology.example.com",
            OrganisationRegistrationType.TreatmentMedicines,
            h =>
                h.At(-18, 10)
                    .Register(OrganisationRegistrationType.TreatmentMedicines)
                    .At(-7, 14)
                    .Approve()
        ),
        new(
            "Highgate Immunotherapies",
            "highgate-immunotherapies.example.com",
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines,
            h =>
                h.At(-45, 9)
                    .Register(
                        OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines
                    )
                    .At(-38, 11)
                    .Approve()
                    .At(-5, 10)
                    .Resend()
        ),
        new(
            "Redfern Health Intelligence",
            "redfern-health-intelligence.example.com",
            OrganisationRegistrationType.HorizonScanning,
            h =>
                h.At(-25, 10)
                    .Register(OrganisationRegistrationType.HorizonScanning)
                    .At(-10, 15)
                    .Approve()
        ),
        new(
            "Severn Biosciences",
            "severn-biosciences.example.com",
            OrganisationRegistrationType.TreatmentMedicines,
            h =>
                h.At(-30, 9)
                    .Register(OrganisationRegistrationType.TreatmentMedicines)
                    .At(-21, 12)
                    .Approve()
                    .At(-12, 16)
                    .Sign()
        ),
        new(
            "Lumen Vaccines",
            "lumen-vaccines.example.com",
            OrganisationRegistrationType.PreventativeVaccines,
            h =>
                h.At(-26, 10)
                    .Register(OrganisationRegistrationType.PreventativeVaccines)
                    .At(-22, 14)
                    .Reject()
                    .At(-19, 9)
                    .OverturnRejection()
                    .At(-10, 13)
                    .Sign()
        ),
        new(
            "Oakridge Strategic Insights",
            "oakridge-strategic-insights.example.com",
            OrganisationRegistrationType.StrategicReporting,
            h =>
                h.At(-15, 11)
                    .Register(OrganisationRegistrationType.StrategicReporting)
                    .At(-11, 10)
                    .Approve()
                    .At(-4, 15)
                    .Sign()
        ),
    ];

    /// <summary>
    /// How long before a synthetic organisation's creation date its champion signed up, as
    /// stage 6 creates them. The organisation is active before its other members join.
    /// </summary>
    public static TimeSpan ChampionSignedBeforeCreation { get; } = TimeSpan.FromHours(15);

    /// <summary>The organisations that have registered but aren't active, in seeding order.</summary>
    public static Organisation[] CreateNewRegistrations() =>
        [
            .. _newRegistrations.Select(r =>
            {
                (OrganisationType type, PharmaceuticalEntity entity) =
                    OrganisationRegistrationTypeMapping.ToOrganisation(r.Scope);
                return new Organisation
                {
                    OrganisationName = r.Name,
                    OrganisationType = type,
                    AllowedPharmaceuticalEntity = entity,
                    HeadOfficeAddress = $"{r.Name.Length} High Street, Leeds, LS1 4AP",
                    HeadOfficeTelephone = "0113 496 0000",
                    HeadOfficeEmail = $"enquiries@{r.Domain}",
                };
            }),
        ];

    /// <summary>
    /// Plays each organisation's onboarding forward. Synthetic organisations keep their seeded
    /// champion, who is created as the agreement is signed.
    /// </summary>
    /// <param name="onboarded">The synthetic organisations, each with its champion's membership.</param>
    /// <param name="newRegistrations">The organisations from <see cref="CreateNewRegistrations"/>.</param>
    /// <param name="approvalBodyMembers">The active members of each approval body.</param>
    /// <param name="asOf">The data set's date.</param>
    public static OnboardingSeed Build(
        IEnumerable<(Organisation Organisation, UserOrgMembership Champion)> onboarded,
        IReadOnlyList<Organisation> newRegistrations,
        ILookup<ApprovalBody, User> approvalBodyMembers,
        DateTime asOf
    )
    {
        Faker faker = new() { Random = new Randomizer(Seed) };
        // A member who had joined by then.
        User Reviewer(ApprovalBody body, DateTime at) =>
            faker.PickRandom(approvalBodyMembers[body].Where(u => u.CreatedAt <= at).ToArray());
        List<OnboardingHistory> histories = [];

        foreach ((Organisation organisation, UserOrgMembership champion) in onboarded)
        {
            User user = champion.User!;
            OnboardingHistory history = new(
                organisation,
                user.CreatedAt,
                faker,
                Reviewer,
                new OnboardingPerson(
                    user.FullName,
                    user.WorkEmail,
                    user.WorkTelephone ?? "07700 900000",
                    user.JobTitle ?? faker.PickRandom(_signatoryRoles)
                ),
                Person(faker, organisation)
            );
            if (_routes.TryGetValue(organisation.OrganisationName, out var route))
            {
                route(history, champion);
            }
            else
            {
                Simple(history, champion, history.FinalScope, faker);
            }
            histories.Add(history.Finish());
        }

        foreach (
            (Organisation organisation, NewRegistration registration) in newRegistrations.Zip(
                _newRegistrations
            )
        )
        {
            OnboardingHistory history = new(
                organisation,
                asOf,
                faker,
                Reviewer,
                Person(faker, organisation),
                Person(faker, organisation)
            );
            registration.Route(history);
            histories.Add(history.Finish());
        }

        return new OnboardingSeed(
            [.. histories.SelectMany(h => h.Requests)],
            [.. histories.SelectMany(h => h.Agreements)],
            [.. histories.SelectMany(h => h.Audits)],
            [.. histories.SelectMany(h => h.Users)],
            [.. histories.SelectMany(h => h.Memberships)]
        );
    }

    // Registers, is approved by the managing body, signs and sets up.
    private static OnboardingHistory Simple(
        OnboardingHistory history,
        UserOrgMembership champion,
        OrganisationRegistrationType scope,
        Faker? faker = null
    ) =>
        history
            .At(-(faker?.Random.Int(8, 30) ?? 14), faker?.Random.Int(0, 8) ?? 0)
            .Register(scope)
            .At(-(faker?.Random.Int(1, 6) ?? 5), faker?.Random.Int(0, 8) ?? 2)
            .Approve()
            .At(0)
            .Sign(champion)
            .At(0, 2)
            .SetUp();

    private static OnboardingPerson Person(Faker faker, Organisation organisation)
    {
        string first = faker.Name.FirstName();
        string last = faker.Name.LastName();
        return new OnboardingPerson(
            $"{first} {last}",
            faker.Internet.Email(first, last, organisation.HeadOfficeEmail.Split('@')[1]),
            faker.Phone.PhoneNumber("07700 9#####"),
            faker.PickRandom(_signatoryRoles)
        );
    }

    private sealed record NewRegistration(
        string Name,
        string Domain,
        OrganisationRegistrationType Scope,
        Action<OnboardingHistory> Route
    );
}
