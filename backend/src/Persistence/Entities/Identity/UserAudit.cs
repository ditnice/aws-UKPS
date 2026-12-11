using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Persistence.Entities.Identity;

internal sealed class UserAudit
{
    public int Id { get; set; }
    public int UserId { get; set; }

    // The organisation a membership event happened in. Null for user-level events.
    public int? OrganisationId { get; set; }
    public IamEventType EventType { get; set; }
    public int? UpdatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }

    // Field-level user changes use the canonical property names in UserAuditFieldPaths.
    public string? FieldPath { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string? Reason { get; set; }
    public string? Notes { get; set; }

    // Navigation
    public User? User { get; set; }
    public Organisation? Organisation { get; set; }
    public User? UpdatedByUser { get; set; }
}
