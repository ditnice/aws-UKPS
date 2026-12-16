namespace UKPS.Api.Application.Records.Errors;

/// <summary>
/// Represents the base class for errors that can occur when reviewing a record in QA.
/// </summary>
public abstract record QaReviewError
{
    /// <summary>
    /// Initialises a new instance of the <see cref="QaReviewError"/> class.
    /// </summary>
    private protected QaReviewError() { }

    /// <summary>
    /// The caller is not a super user.
    /// </summary>
    internal sealed record NotAllowed() : QaReviewError;

    /// <summary>
    /// The record does not exist, or is not a medicine record.
    /// </summary>
    internal sealed record NotFound() : QaReviewError;

    /// <summary>
    /// The record's latest revision is not waiting for QA review, for example because another
    /// reviewer has already decided it.
    /// </summary>
    internal sealed record NotInQaReview() : QaReviewError;

    /// <summary>
    /// No decision was given.
    /// </summary>
    internal sealed record InvalidDecision() : QaReviewError;

    /// <summary>
    /// The decision needs the requested changes given as details, and none were given.
    /// </summary>
    internal sealed record DetailsRequired() : QaReviewError;

    /// <summary>
    /// The record was updated by another operation while the decision was being saved.
    /// </summary>
    internal sealed record ConcurrencyError() : QaReviewError;
}
