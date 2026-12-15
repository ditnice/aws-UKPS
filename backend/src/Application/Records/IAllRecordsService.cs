using UKPS.Api.Application.Common;
using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Application.Records.Errors;

namespace UKPS.Api.Application.Records;

/// <summary>
/// Defines the contract for the list of all published, on hold and archived records, for horizon
/// scanners.
/// </summary>
public interface IAllRecordsService
{
    /// <summary>
    /// Retrieves a paginated list of published, on hold and archived medicine records across all
    /// organisations, showing the content of each record's latest published revision.
    /// </summary>
    /// <param name="query">The query parameters used to search, filter, sort and paginate.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result contains a
    /// <see cref="Result{TSuccess, TError}"/> object with a paginated response of records or a
    /// <see cref="GetAllRecordsError"/> when the caller is not a horizon scanner.
    /// </returns>
    Task<Result<PaginatedResponseDto<AllRecordsItemDto>, GetAllRecordsError>> GetAllRecords(
        GetAllRecordsQueryDto query,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Adds a published, on hold or archived record to the current user's watchlist. Adding a
    /// record that is already on the watchlist succeeds without changing anything.
    /// </summary>
    /// <param name="recordId">The identifier of the record to add.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>
    /// A task whose result is success, or an <see cref="UpdateWatchlistError"/> when the caller is
    /// not a horizon scanner or the record is not visible to them.
    /// </returns>
    Task<Result<UpdateWatchlistError>> AddToWatchlist(
        int recordId,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Removes a published, on hold or archived record from the current user's watchlist.
    /// Removing a record that is already not on the watchlist succeeds without changing
    /// anything.
    /// </summary>
    /// <param name="recordId">The identifier of the record to remove.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>
    /// A task whose result is success, or an <see cref="UpdateWatchlistError"/> when the caller is
    /// not a horizon scanner or the record is not visible to them.
    /// </returns>
    Task<Result<UpdateWatchlistError>> RemoveFromWatchlist(
        int recordId,
        CancellationToken cancellationToken
    );
}
