namespace UKPS.Api.Persistence.Entities.Email;

/// <summary>
/// An agreed email template. Content is rendered in code; this is the catalogue that audits link to.
/// </summary>
internal sealed class EmailTemplate
{
    public int Id { get; set; }

    /// <summary>The <see cref="Enums.EmailTemplateType"/> name, e.g. RecordApproved.</summary>
    public required string Title { get; set; }

    public string? Description { get; set; }

    /// <summary>True when the template is no longer sent. Kept so earlier audits still resolve.</summary>
    public bool IsArchived { get; set; }

    // Navigation
    public ICollection<EmailAudit> EmailAudits { get; set; } = [];
}
