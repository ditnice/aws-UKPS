using UKPS.Api.Application.RecordForms.Dtos;

namespace UKPS.Api.Application.Records.Dtos;

/// <summary>
/// A question whose answer differs between the published revision of a record and the revision
/// submitted for QA review.
/// </summary>
public sealed record QaReviewChangeDto
{
    /// <summary>
    /// Gets the identifier of the task the question belongs to.
    /// </summary>
    public required string TaskId { get; init; }

    /// <summary>
    /// Gets the title of the task the question belongs to, which groups the changes on the page.
    /// </summary>
    public required string TaskTitle { get; init; }

    /// <summary>
    /// Gets the question and answer on the published revision; null when the question did not
    /// apply there, such as a conditional question newly asked in the submitted revision.
    /// </summary>
    public required RecordAnswersQuestionDto? Previous { get; init; }

    /// <summary>
    /// Gets the question and answer on the submitted revision; null when the question no longer
    /// applies there, such as a conditional question hidden by a changed answer.
    /// </summary>
    public required RecordAnswersQuestionDto? Updated { get; init; }
}
