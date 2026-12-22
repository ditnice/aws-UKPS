using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Records.Dtos;

/// <summary>
/// A record's status, permitted actions and identifying details, from its latest revision,
/// whatever its workflow status.
/// </summary>
public sealed record RecordOverviewDto
{
    /// <summary>Gets the record identifier.</summary>
    public required int RecordId { get; init; }

    /// <summary>Gets the identifier of the organisation that owns the record.</summary>
    public required int OrganisationId { get; init; }

    /// <summary>Gets the record type.</summary>
    public required RecordType RecordType { get; init; }

    /// <summary>Gets the record status.</summary>
    public required RecordStatus RecordStatus { get; init; }

    /// <summary>Gets the status shown to users for the record.</summary>
    public required RecordDisplayStatus DisplayStatus { get; init; }

    /// <summary>Gets the date the record was last reviewed, when available.</summary>
    public required DateTime? ReviewedAt { get; init; }

    /// <summary>
    /// Gets whether the record type has a content form and the caller can edit it. When true,
    /// Update record links to the record's task list, which edits the latest revision.
    /// </summary>
    public required bool CanEditContent { get; init; }

    /// <summary>
    /// Gets the actions the user can take on the record, given its status and the workflow status
    /// of its latest revision.
    /// </summary>
    public required IReadOnlyCollection<RecordAction> Actions { get; init; }

    /// <summary>Gets the date of when the next update is due.</summary>
    public required DateTime? NextUpdateDue { get; init; }

    /// <summary>Gets the latest revision's company code; null when it has no product details.</summary>
    public required string? CompanyCode { get; init; }

    /// <summary>Gets the latest revision's record title; null when it has no product details.</summary>
    public required string? RecordTitle { get; init; }

    /// <summary>
    /// Gets the requested changes of the latest QA review if approved with changes;
    /// null if no requested changes.
    /// </summary>
    public required string? RequestedChanges { get; init; }
}
