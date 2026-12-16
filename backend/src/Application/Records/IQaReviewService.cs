using UKPS.Api.Application.Common;
using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Application.Records.Errors;

namespace UKPS.Api.Application.Records;

/// <summary>
/// Defines the contract for QA reviewing a record that is waiting for review.
/// </summary>
public interface IQaReviewService
{
    /// <summary>
    /// Retrieves a medicine record waiting for QA review with every answer that applies on its
    /// latest revision, whichever organisation owns it.
    /// </summary>
    /// <param name="recordId">The record to review.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>
    /// The record, or a <see cref="QaReviewError"/> when the caller is not a super user, the
    /// record does not exist or it is not waiting for review.
    /// </returns>
    Task<Result<QaReviewDto, QaReviewError>> GetReview(
        int recordId,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Approves, approves with requested changes or rejects a record waiting for QA review, and
    /// emails the user who submitted it and the organisation's champions.
    /// </summary>
    /// <param name="recordId">The record to decide.</param>
    /// <param name="decision">QA's decision and the changes requested.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>
    /// A successful <see cref="Result{TError}"/>, or a <see cref="QaReviewError"/> describing why
    /// the decision could not be recorded.
    /// </returns>
    Task<Result<QaReviewError>> Decide(
        int recordId,
        QaReviewDecisionDto decision,
        CancellationToken cancellationToken
    );
}
