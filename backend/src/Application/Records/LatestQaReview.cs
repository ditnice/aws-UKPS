using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Records;

/// <summary>
/// A record's newest QA review, for use in database queries.
/// </summary>
internal sealed record LatestQaReview
{
    /// <summary>
    /// Gets the Qa outcome if present.
    /// </summary>
    public QaOutcome? Outcome { get; init; }

    /// <summary>
    /// Gets the attached requested changes if present.
    /// </summary>
    public string? Note { get; init; }

    /// <summary>
    /// Gets the time of review if a review is present.
    /// </summary>
    public DateTime? ReviewedAt { get; init; }
}
