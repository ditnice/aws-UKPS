using Shouldly;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Tests.Application.Organisations;

public class OrganisationRegistrationTypeMappingTests
{
    public static TheoryData<OrganisationRegistrationType> RegistrationTypes() =>
        new(Enum.GetValues<OrganisationRegistrationType>());

    [Theory]
    [MemberData(nameof(RegistrationTypes))]
    public void FromOrganisation_OfMappedType_ReturnsTheSameType(OrganisationRegistrationType type)
    {
        (OrganisationType organisationType, PharmaceuticalEntity entity) =
            OrganisationRegistrationTypeMapping.ToOrganisation(type);

        OrganisationRegistrationTypeMapping
            .FromOrganisation(organisationType, entity)
            .ShouldBe(type);
    }

    [Theory]
    [InlineData(
        OrganisationType.HorizonScanning,
        PharmaceuticalEntity.Vaccines,
        OrganisationRegistrationType.HorizonScanning
    )]
    [InlineData(
        OrganisationType.HorizonScanning,
        PharmaceuticalEntity.Both,
        OrganisationRegistrationType.HorizonScanning
    )]
    [InlineData(
        OrganisationType.Strategic,
        PharmaceuticalEntity.Both,
        OrganisationRegistrationType.StrategicReporting
    )]
    public void FromOrganisation_NonPharma_IgnoresEntities(
        OrganisationType organisationType,
        PharmaceuticalEntity entity,
        OrganisationRegistrationType expected
    )
    {
        OrganisationRegistrationTypeMapping
            .FromOrganisation(organisationType, entity)
            .ShouldBe(expected);
    }

    [Fact]
    public void FromOrganisation_Internal_ReturnsNull()
    {
        OrganisationRegistrationTypeMapping
            .FromOrganisation(OrganisationType.Internal, PharmaceuticalEntity.Both)
            .ShouldBeNull();
    }
}
