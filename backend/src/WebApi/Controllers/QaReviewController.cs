using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.Records;
using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Application.Records.Errors;
using UKPS.Api.WebApi.CustomResponses;

namespace UKPS.Api.WebApi.Controllers;

/// <summary>
/// Provides the endpoints for QA reviewing a record that is waiting for review.
/// </summary>
/// <param name="qaReviewService">Service used to review records.</param>
[Authorize]
[ApiController]
[Route("records")]
public class QaReviewController(IQaReviewService qaReviewService) : ControllerBase
{
    /// <summary>
    /// Retrieves a record waiting for QA review with its answers.
    /// </summary>
    /// <param name="recordId">The identifier of the record to review.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>The record and every answer that applies on its latest revision.</returns>
    /// <response code="200">Returns the record.</response>
    /// <response code="404">
    /// The record was not found, or the caller is not a super user.
    /// </response>
    /// <response code="409">The record is not waiting for QA review.</response>
    [HttpGet("{recordId:int}/qa-review", Name = nameof(GetQaReview))]
    [ProducesResponseType<QaReviewDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<QaReviewDto>> GetQaReview(
        int recordId,
        CancellationToken cancellationToken
    )
    {
        var result = await qaReviewService.GetReview(recordId, cancellationToken);

        return result.Match<ActionResult<QaReviewDto>>(dto => Ok(dto), error => MapError(error));
    }

    /// <summary>
    /// Approves, approves with requested changes or rejects a record waiting for QA review.
    /// </summary>
    /// <param name="recordId">The identifier of the record to decide.</param>
    /// <param name="decision">QA's decision and the changes requested.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>An <see cref="ActionResult"/> indicating whether the decision was recorded.</returns>
    /// <response code="204">The decision was recorded.</response>
    /// <response code="400">
    /// No decision was given, or the decision needs the requested changes and none were given.
    /// </response>
    /// <response code="404">
    /// The record was not found, or the caller is not a super user.
    /// </response>
    /// <response code="409">
    /// The record is not waiting for QA review, or another reviewer decided it first. The
    /// <c>code</c> member says which.
    /// </response>
    [HttpPatch("{recordId:int}/qa-review", Name = nameof(DecideQaReview))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult> DecideQaReview(
        int recordId,
        QaReviewDecisionDto decision,
        CancellationToken cancellationToken
    )
    {
        Result<QaReviewError> result = await qaReviewService.Decide(
            recordId,
            decision,
            cancellationToken
        );

        return result.IsOk ? NoContent() : MapError(result.Error!);
    }

    private ActionResult MapError(QaReviewError error) =>
        error switch
        {
            // ADR-004: not found and not allowed are indistinguishable.
            QaReviewError.NotFound or QaReviewError.NotAllowed => Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Record not found."
            ),
            QaReviewError.InvalidDecision => InvalidDecision(
                nameof(QaReviewDecisionDto.Decision),
                "Select a decision."
            ),
            QaReviewError.DetailsRequired => InvalidDecision(
                nameof(QaReviewDecisionDto.Details),
                "Give details of the changes."
            ),
            QaReviewError.NotInQaReview => this.ConflictProblem(
                "not_in_qa_review",
                "This record is not waiting for QA review."
            ),
            QaReviewError.ConcurrencyError => this.ConflictProblem(
                "record_changed",
                "This record was updated by someone else while the decision was being saved."
            ),
            _ => throw new UnreachableException("Unhandled QaReviewError variant."),
        };

    private ActionResult InvalidDecision(string field, string message)
    {
        ModelState.AddModelError(field, message);
        return ValidationProblem(ModelState);
    }
}
