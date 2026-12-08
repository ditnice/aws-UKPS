using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Persistence.Entities.Identity;

internal sealed class Organisation
{
    public int Id { get; set; }
    public required string OrganisationName { get; set; }
    public OrganisationType OrganisationType { get; set; }
    public PharmaceuticalEntity AllowedPharmaceuticalEntity { get; set; }
    public string? CountryOrRegion { get; set; }
    public required string HeadOfficeAddress { get; set; }
    public required string HeadOfficeTelephone { get; set; }
    public required string HeadOfficeEmail { get; set; }
    public UserOrgStatus Status { get; set; }
    public DateTime? LastActive { get; set; }
    public DateTime CreatedAt { get; set; }

    // Navigation
    public ICollection<OrganisationRegistrationRequest> RegistrationRequests { get; set; } = [];
    public ICollection<TermsAcceptance> TermsAcceptances { get; set; } = [];
    public ICollection<OrganisationAudit> OrganisationAudits { get; set; } = [];
    public ICollection<UserOrgMembership> UserOrgMemberships { get; set; } = [];
}
