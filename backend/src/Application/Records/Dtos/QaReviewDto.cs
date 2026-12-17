using UKPS.Api.Application.RecordForms.Dtos;

namespace UKPS.Api.Application.Records.Dtos;

/// <summary>
/// A record waiting for QA review, with every answer that applies on its latest revision and, for
/// a change to a published record, the answers that differ from the published revision.
/// </summary>
public sealed record QaReviewDto
{
    /// <summary>
    /// Gets the record identifier.
    /// </summary>
    public required int RecordId { get; init; }

    /// <summary>
    /// Gets the name of the organisation that owns the record.
    /// </summary>
    public required string OrganisationName { get; init; }

    /// <summary>
    /// Gets the record's company code, which the design shows in the page heading.
    /// </summary>
    public string? CompanyCode { get; init; }

    /// <summary>
    /// Gets whether this is a first submission or a change to a published record.
    /// </summary>
    public required QaRecordType QaRecordType { get; init; }

    /// <summary>
    /// Gets the sections with a question that applies, in form order.
    /// </summary>
    public required IReadOnlyList<RecordAnswersSectionDto> Sections { get; init; }

    /// <summary>
    /// Gets the questions whose answers differ from the published revision: those in the submitted
    /// revision in form order, then any that no longer apply. Empty for a first submission.
    /// <see cref="Sections"/> still holds the whole record.
    /// </summary>
    public required IReadOnlyList<QaReviewChangeDto> Changes { get; init; }
}
