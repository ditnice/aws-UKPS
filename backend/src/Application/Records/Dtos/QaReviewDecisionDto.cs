using System.ComponentModel.DataAnnotations;

namespace UKPS.Api.Application.Records.Dtos;

/// <summary>
/// Contains QA's decision on a record waiting for review.
/// </summary>
public record QaReviewDecisionDto
{
    /// <summary>
    /// Gets the decision.
    /// </summary>
    [Required]
    public QaDecision? Decision { get; init; }

    /// <summary>
    /// Gets the changes QA is requesting or requiring. Required when the decision is
    /// <see cref="QaDecision.ApproveWithChanges"/> or <see cref="QaDecision.Reject"/>.
    /// </summary>
    public string? Details { get; init; }
}
