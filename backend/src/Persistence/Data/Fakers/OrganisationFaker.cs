using Bogus;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Persistence.Data.Fakers;

internal sealed class OrganisationFaker : Faker<Organisation>
{
    public OrganisationFaker()
    {
        // Organisation names are unique in the database, so each generated name gets a unique suffix.
        RuleFor(x => x.OrganisationName, f => $"{f.Company.CompanyName()} {f.UniqueIndex}");
        RuleFor(x => x.OrganisationType, f => f.PickRandom<OrganisationType>());
        RuleFor(x => x.AllowedPharmaceuticalEntity, f => f.PickRandom<PharmaceuticalEntity>());
        RuleFor(x => x.CountryOrRegion, f => f.Address.Country());
        RuleFor(x => x.HeadOfficeAddress, f => f.Address.FullAddress());
        RuleFor(x => x.HeadOfficeTelephone, _ => new TelephoneNumberFaker().Generate());
        RuleFor(
            x => x.HeadOfficeEmail,
            (f, o) =>
                f.Internet.Email(
                    o.OrganisationName.Replace(" ", ".", StringComparison.CurrentCulture)
                )
        );
        RuleFor(x => x.Status, f => f.PickRandom<UserOrgStatus>());
        RuleFor(x => x.CreatedAt, f => f.Date.Past(5).ToUniversalTime());
        RuleFor(
            x => x.LastActive,
            (f, o) =>
                f.Random.Bool(0.8f)
                    ? f.Date.Between(o.CreatedAt, DateTime.UtcNow).ToUniversalTime()
                    : null
        );
    }
}
