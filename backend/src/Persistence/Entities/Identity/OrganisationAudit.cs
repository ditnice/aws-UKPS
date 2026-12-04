using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Persistence.Entities.Identity;

internal sealed class OrganisationAudit
{
    public int Id { get; set; }
    public int OrganisationId { get; set; }

    // The registration attempt an organisation event came from, if any.
    public int? RegistrationRequestId { get; set; }

    // The agreement a terms event, or the status change it caused, is about.
    public int? TermsAcceptanceId { get; set; }

    public IamEventType EventType { get; set; }
    public int? UpdatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string? FieldPath { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string? Reason { get; set; }
    public string? Notes { get; set; }

    // Navigation
    public Organisation? Organisation { get; set; }
    public OrganisationRegistrationRequest? RegistrationRequest { get; set; }
    public TermsAcceptance? TermsAcceptance { get; set; }
    public User? UpdatedByUser { get; set; }
}
