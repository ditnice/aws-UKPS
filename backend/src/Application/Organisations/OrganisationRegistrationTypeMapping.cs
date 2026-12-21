using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Organisations;

/// <summary>
/// Maps between the type chosen when registering and the organisation type and pharmaceutical
/// entities it is stored as.
/// </summary>
internal static class OrganisationRegistrationTypeMapping
{
    // Horizon scanning and strategic organisations can only view medicines for now.
    public static (OrganisationType, PharmaceuticalEntity) ToOrganisation(
        OrganisationRegistrationType type
    ) =>
        type switch
        {
            OrganisationRegistrationType.TreatmentMedicines => (
                OrganisationType.PharmaCompany,
                PharmaceuticalEntity.Medicines
            ),
            OrganisationRegistrationType.PreventativeVaccines => (
                OrganisationType.PharmaCompany,
                PharmaceuticalEntity.Vaccines
            ),
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines => (
                OrganisationType.PharmaCompany,
                PharmaceuticalEntity.Both
            ),
            OrganisationRegistrationType.HorizonScanning => (
                OrganisationType.HorizonScanning,
                PharmaceuticalEntity.Medicines
            ),
            OrganisationRegistrationType.StrategicReporting => (
                OrganisationType.Strategic,
                PharmaceuticalEntity.Medicines
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
        };

    /// <summary>
    /// The scope an organisation is given for a registration type, named by the type.
    /// </summary>
    public static OrganisationScope ToScope(OrganisationRegistrationType type)
    {
        (OrganisationType organisationType, PharmaceuticalEntity entity) = ToOrganisation(type);
        return new OrganisationScope(type.ToString(), organisationType, entity);
    }

    /// <summary>
    /// The registration type an organisation is stored as. Horizon scanning and strategic
    /// organisations map whatever their entities, so JCVI is a horizon scanning organisation.
    /// Internal organisations never register, so they have none.
    /// </summary>
    public static OrganisationRegistrationType? FromOrganisation(
        OrganisationType organisationType,
        PharmaceuticalEntity pharmaceuticalEntity
    ) =>
        (organisationType, pharmaceuticalEntity) switch
        {
            (OrganisationType.PharmaCompany, PharmaceuticalEntity.Medicines) =>
                OrganisationRegistrationType.TreatmentMedicines,
            (OrganisationType.PharmaCompany, PharmaceuticalEntity.Vaccines) =>
                OrganisationRegistrationType.PreventativeVaccines,
            (OrganisationType.PharmaCompany, PharmaceuticalEntity.Both) =>
                OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines,
            (OrganisationType.HorizonScanning, _) => OrganisationRegistrationType.HorizonScanning,
            (OrganisationType.Strategic, _) => OrganisationRegistrationType.StrategicReporting,
            _ => null,
        };
}
