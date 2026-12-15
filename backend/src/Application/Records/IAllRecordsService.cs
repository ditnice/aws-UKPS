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
}
