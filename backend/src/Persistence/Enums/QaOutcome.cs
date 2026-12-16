namespace UKPS.Api.Persistence.Enums;

/// <summary>
/// Represents the possible outcomes of a QA (Quality Assurance) process.
/// </summary>
public enum QaOutcome
{
    /// <summary>
    /// Indicates that the QA process has been rejected.
    /// </summary>
    Rejected = 0,

    /// <summary>
    /// Indicates that the QA process has been approved.
    /// </summary>
    Approved = 1,

    /// <summary>
    /// Indicates that the QA process has been approved and QA has requested changes. The record
    /// is still published; the requested changes are held in <c>QaReview.Note</c>.
    /// </summary>
    ApprovedWithChanges = 2,
}
