using UKPS.Api.Application.Common;
using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Application.Records.Errors;

namespace UKPS.Api.Application.Records;

/// <summary>
/// Defines the contract for the QA worklist of records waiting for review.
/// </summary>
public interface IQaWorklistService
{
    /// <summary>
    /// Retrieves a paginated list of medicine records whose latest revision is waiting for QA
    /// review, across all organisations.
    /// </summary>
    /// <param name="query">The query parameters used to search, filter, sort and paginate.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result contains a
    /// <see cref="Result{TSuccess, TError}"/> object with a paginated response of worklist items
    /// or a <see cref="GetQaWorklistError"/> when the caller is not a super user.
    /// </returns>
    Task<Result<PaginatedResponseDto<QaWorklistItemDto>, GetQaWorklistError>> GetQaWorklist(
        GetQaWorklistQueryDto query,
        CancellationToken cancellationToken
    );
}
