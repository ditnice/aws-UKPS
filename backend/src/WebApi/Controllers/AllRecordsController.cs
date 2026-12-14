using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.Records;
using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Application.Records.Errors;

namespace UKPS.Api.WebApi.Controllers;

/// <summary>
/// Provides the endpoint for horizon scanners to view all published, on hold and archived records.
/// </summary>
/// <param name="allRecordsService">Service used to retrieve the records.</param>
[Authorize]
[ApiController]
[Route("records")]
public class AllRecordsController(IAllRecordsService allRecordsService) : ControllerBase
{
    /// <summary>
    /// Retrieves a paginated list of published, on hold and archived medicine records.
    /// </summary>
    /// <param name="query">The search, filter, pagination and sort parameters.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A paginated list of records.</returns>
    [HttpGet("all", Name = nameof(GetAllRecords))]
    [ProducesResponseType<PaginatedResponseDto<AllRecordsItemDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PaginatedResponseDto<AllRecordsItemDto>>> GetAllRecords(
        [FromQuery] GetAllRecordsQueryDto? query,
        CancellationToken cancellationToken
    )
    {
        if (query is null)
        {
            return BadRequest();
        }

        var result = await allRecordsService.GetAllRecords(query, cancellationToken);

        return result.Match<ActionResult<PaginatedResponseDto<AllRecordsItemDto>>>(
            items => Ok(items),
            error =>
                error switch
                {
                    GetAllRecordsError.NotAllowed => Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: "Forbidden",
                        detail: "You are not authorised to view all records."
                    ),
                    _ => throw new UnreachableException("Unhandled GetAllRecordsError variant."),
                }
        );
    }
}
