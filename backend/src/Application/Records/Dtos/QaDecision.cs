namespace UKPS.Api.Application.Records.Dtos;

/// <summary>
/// Identifies the decision QA makes on a record waiting for review.
/// </summary>
public enum QaDecision
{
    /// <summary>
    /// Approves and publishes the record without requesting changes.
    /// </summary>
    Approve = 0,

    /// <summary>
    /// Approves and publishes the record, and records the changes QA wants made.
    /// </summary>
    ApproveWithChanges = 1,

    /// <summary>
    /// Rejects the record, which is not published, and records the changes QA requires.
    /// </summary>
    Reject = 2,
}
