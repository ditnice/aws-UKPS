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

    // Set when the agreement is sent for signing, which happens once the registration is reviewed.
    public DateTime? LinkExpiresAt { get; set; }
    public TermsAcceptanceStatus Status { get; set; }
    public DateTime? SignedAt { get; set; }
    public string? IpAddress { get; set; }

    // Who registered the organisation; they are invited as its champion once the agreement is signed.
    public string? RequestedChampionEmail { get; set; }
    public DateTime CreatedAt { get; set; }

    // Navigation
    public Organisation? Organisation { get; set; }
}
