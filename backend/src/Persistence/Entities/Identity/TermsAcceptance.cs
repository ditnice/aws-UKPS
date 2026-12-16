using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Persistence.Entities.Identity;

internal sealed class TermsAcceptance
{
    public int Id { get; set; }
    public int OrganisationId { get; set; }
    public PharmaceuticalEntity RelevantPharmaceuticalEntity { get; set; }
    public required string SignatoryName { get; set; }
    public required string SignatoryEmail { get; set; }
    public string? SignatoryJobTitle { get; set; }

    // The registration request this agreement was sent for, if any.
    public int? RegistrationRequestId { get; set; }
    public DateTime LinkExpiresAt { get; set; }
    public TermsAcceptanceStatus Status { get; set; }
    public DateTime? SignedAt { get; set; }

    // The name the signing authority typed when signing, which may differ from SignatoryName.
    public string? SignedName { get; set; }
    public string? IpAddress { get; set; }
    public DateTime CreatedAt { get; set; }

    // Navigation
    public Organisation? Organisation { get; set; }
    public OrganisationRegistrationRequest? RegistrationRequest { get; set; }
}
