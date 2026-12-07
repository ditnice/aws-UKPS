using System.ComponentModel.DataAnnotations;
using UKPS.Api.Application.RecordForms.Scanning;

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
    /// <remarks>
    /// The limit is <see cref="ControlRules.TextareaMaxLength"/>, the same as a multi-line record answer.
    /// </remarks>
    [MaxLength(
        ControlRules.TextareaMaxLength,
        ErrorMessage = "Details must be {1} characters or fewer."
    )]
    public string? Details { get; init; }
}
