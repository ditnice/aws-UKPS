namespace UKPS.Api.Persistence.Entities.Identity;

/// <summary>
/// Canonical property-name paths for organisation audit fields.
/// </summary>
internal static class OrganisationAuditFieldPaths
{
    public const string OrganisationName = nameof(Organisation.OrganisationName);
    public const string OrganisationType = nameof(Organisation.OrganisationType);
    public const string AllowedPharmaceuticalEntity = nameof(
        Organisation.AllowedPharmaceuticalEntity
    );
    public const string HeadOfficeAddress = nameof(Organisation.HeadOfficeAddress);
    public const string HeadOfficeEmail = nameof(Organisation.HeadOfficeEmail);
    public const string HeadOfficeTelephone = nameof(Organisation.HeadOfficeTelephone);
    public const string Status = nameof(Organisation.Status);

    // Not a property: the registration type that OrganisationType and
    // AllowedPharmaceuticalEntity map to together, written by ScopeChanged rows.
    public const string Scope = "Scope";
}
