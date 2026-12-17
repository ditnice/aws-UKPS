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
    [HttpGet(Name = nameof(GetAllRecords))]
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

    /// <summary>
    /// Adds a record to the current user's watchlist. Adding a record already on it succeeds.
    /// </summary>
    /// <param name="recordId">The identifier of the record to add.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <response code="204">The record is on the watchlist.</response>
    /// <response code="403">The caller is not a horizon scanner.</response>
    /// <response code="404">The record was not found or is not visible to horizon scanners.</response>
    [HttpPut("{recordId:int}/watchlist", Name = nameof(AddToWatchlist))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> AddToWatchlist(
        int recordId,
        CancellationToken cancellationToken
    ) => ToWatchlistResponse(await allRecordsService.AddToWatchlist(recordId, cancellationToken));

    /// <summary>
    /// Removes a record from the current user's watchlist. Removing a record not on it succeeds.
    /// </summary>
    /// <param name="recordId">The identifier of the record to remove.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <response code="204">The record is not on the watchlist.</response>
    /// <response code="403">The caller is not a horizon scanner.</response>
    /// <response code="404">The record was not found or is not visible to horizon scanners.</response>
    [HttpDelete("{recordId:int}/watchlist", Name = nameof(RemoveFromWatchlist))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> RemoveFromWatchlist(
        int recordId,
        CancellationToken cancellationToken
    ) =>
        ToWatchlistResponse(
            await allRecordsService.RemoveFromWatchlist(recordId, cancellationToken)
        );

    private ActionResult ToWatchlistResponse(Result<UpdateWatchlistError> result)
    {
        if (result.IsOk)
        {
            return NoContent();
        }

        // NotAllowed is a capability failure (the caller is not a horizon scanner), decided before
        // the record is looked up, so its 403 reveals nothing about which record ids exist
        // (ADR-004, points 3 and 4). Only RecordNotFound is a 404.
        return result.Error switch
        {
            UpdateWatchlistError.NotAllowed => Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Forbidden",
                detail: "You are not authorised to manage a watchlist."
            ),
            UpdateWatchlistError.RecordNotFound => Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Record not found."
            ),
            _ => throw new UnreachableException("Unhandled UpdateWatchlistError variant."),
        };
    }
}
