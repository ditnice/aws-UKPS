using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Persistence.Entities.Identity;

/// <summary>
/// An organisation's scope: the organisation type and pharmaceutical entities it is stored as,
/// and the name its scope audit rows record.
/// </summary>
/// <param name="Name">The name recorded in audit rows.</param>
/// <param name="OrganisationType">The organisation type the scope is stored as.</param>
/// <param name="AllowedPharmaceuticalEntity">The pharmaceutical entities the scope allows.</param>
internal readonly record struct OrganisationScope(
    string Name,
    OrganisationType OrganisationType,
    PharmaceuticalEntity AllowedPharmaceuticalEntity
);
