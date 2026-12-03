using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.Records;
using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Application.Records.Errors;

namespace UKPS.Api.WebApi.Controllers;

/// <summary>
/// Provides the endpoint for the QA worklist of records waiting for review.
/// </summary>
/// <param name="qaWorklistService">Service used to retrieve the QA worklist.</param>
[Authorize]
[ApiController]
[Route("records")]
public class QaWorklistController(IQaWorklistService qaWorklistService) : ControllerBase
{
    /// <summary>
    /// Retrieves a paginated list of medicine records waiting for QA review.
    /// </summary>
    /// <param name="query">The search, filter, pagination and sort parameters.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A paginated list of worklist items.</returns>
    /// <response code="200">Returns the matching records.</response>
    /// <response code="400">The query parameters are invalid.</response>
    /// <response code="403">The caller is not a super user.</response>
    [HttpGet("qa-worklist", Name = nameof(GetQaWorklist))]
    [ProducesResponseType<PaginatedResponseDto<QaWorklistItemDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PaginatedResponseDto<QaWorklistItemDto>>> GetQaWorklist(
        [FromQuery] GetQaWorklistQueryDto? query,
        CancellationToken cancellationToken
    )
    {
        if (query is null)
        {
            return BadRequest();
        }

        var result = await qaWorklistService.GetQaWorklist(query, cancellationToken);

        return result.Match<ActionResult<PaginatedResponseDto<QaWorklistItemDto>>>(
            items => Ok(items),
            error =>
                error switch
                {
                    GetQaWorklistError.NotAllowed => Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: "Forbidden",
                        detail: "You are not authorised to view the QA worklist."
                    ),
                    _ => throw new UnreachableException("Unhandled GetQaWorklistError variant."),
                }
        );
    }
}
