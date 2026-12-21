using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Persistence.Entities.Email;

/// <summary>
/// One row per email accepted by SES. The body is not stored, as it can contain live links, and the
/// recipient is held by identifier rather than email address, to keep email addresses out of the
/// audit. The identifier is still pseudonymous personal data.
/// </summary>
internal sealed class EmailAudit
{
    public int Id { get; set; }
    public int TemplateId { get; set; }
    public DateTime SentAt { get; set; }

    /// <summary>The recipient's <c>PersonIdentifier</c>: a Cognito username or registration request reference.</summary>
    public required string RecipientIdentifier { get; set; }

    public string? SesMessageId { get; set; }

    /// <summary>
    /// Soft reference — e.g. record, organisation.
    /// No FK constraint: a single table cannot FK to multiple entity tables simultaneously.
    /// </summary>
    public EmailRelatedEntityType? RelatedEntityType { get; set; }

    /// <summary>Soft reference: PK of the related entity.</summary>
    public int? RelatedEntityId { get; set; }

    // Navigation
    public EmailTemplate? Template { get; set; }
}
