using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Application.Records.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Enums;
using QaWorklistResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Common.PaginatedResponseDto<UKPS.Api.Application.Records.Dtos.QaWorklistItemDto>,
    UKPS.Api.Application.Records.Errors.GetQaWorklistError
>;

namespace UKPS.Api.Application.Records;

internal sealed class QaWorklistService(
    AppDbContext dbContext,
    ICurrentUserInfoService currentUserInfoService
) : IQaWorklistService
{
    public async Task<QaWorklistResult> GetQaWorklist(
        GetQaWorklistQueryDto query,
        CancellationToken cancellationToken
    )
    {
        CurrentUser currentUser = currentUserInfoService.GetCurrentUserInfo();
        if (currentUser.UserRole != UserRole.Super)
        {
            return QaWorklistResult.Err(new GetQaWorklistError.NotAllowed());
        }

        IQueryable<WorklistRow> rows = ApplyFilters(GetWorklistRows(), query);

        int totalCount = await rows.CountAsync(cancellationToken);

        IQueryable<WorklistRow> sortedRows = Sort(rows, query.SortBy, query.SortDirection);

        List<WorklistRow> page = await sortedRows
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        ILookup<int, string> namesByDetail = await GetGenericNamesByProductDetail(
            page.Select(row => row.RecordProductDetailId),
            cancellationToken
        );

        QaWorklistItemDto[] items =
        [
            .. page.Select(row => new QaWorklistItemDto
            {
                Id = row.Id,
                OrganisationName = row.OrganisationName,
                GenericNames = [.. namesByDetail[row.RecordProductDetailId]],
                SubmittedToQaAt = row.SubmittedToQaAt,
                QaRecordType = row.QaRecordType,
            }),
        ];

        return QaWorklistResult.Ok(
            new PaginatedResponseDto<QaWorklistItemDto>
            {
                Items = items,
                TotalCount = totalCount,
                Page = query.Page,
                PageSize = query.PageSize,
            }
        );
    }

    private sealed record WorklistRow
    {
        public int Id { get; init; }
        public required string OrganisationName { get; init; }
        public int RecordProductDetailId { get; init; }
        public QaRecordType QaRecordType { get; init; }
        public DateTime SubmittedToQaAt { get; init; }
        public string? FirstGenericName { get; init; } // sort only
    }

    private IQueryable<WorklistRow> GetWorklistRows() =>
        dbContext
            .Records.Where(r => r.RecordType == RecordType.Medicine)
            .SelectLatestRevision()
            .Where(x => x.DisplayStatus == RecordDisplayStatus.QAReview)
            .Join(
                dbContext.RecordProductDetails,
                x => x.LatestRevisionId,
                d => d.RevisionId,
                (x, d) => new { x, d }
            )
            .Select(y => new WorklistRow
            {
                Id = y.x.Record.Id,
                OrganisationName = y.x.Record.Organisation!.OrganisationName,
                RecordProductDetailId = y.d.Id,
                QaRecordType =
                    y.x.Record.RecordStatus == RecordStatus.Published
                        ? QaRecordType.Updated
                        : QaRecordType.New,
                SubmittedToQaAt = dbContext
                    .RecordEvents.Where(e =>
                        e.RecordId == y.x.Record.Id
                        && e.RevisionId == y.x.LatestRevisionId
                        && e.EventType == RecordEventType.SubmittedToQa
                    )
                    .OrderByDescending(e => e.PerformedAt)
                    .Select(e => e.PerformedAt)
                    .FirstOrDefault(),
                FirstGenericName = y
                    .d.NamesAndIdentifiers.Where(n =>
                        n.NameType == NameAndIdentifierType.GenericName
                    )
                    .OrderBy(n => n.DisplayOrder ?? int.MaxValue)
                    .ThenBy(n => n.Id)
                    .Select(n => n.Name)
                    .FirstOrDefault(),
            });

    private static IQueryable<WorklistRow> Sort(
        IQueryable<WorklistRow> rows,
        GetQaWorklistSortValue sortBy,
        SortDirection sortDirection
    )
    {
        Expression<Func<WorklistRow, object?>> sortExpression = sortBy switch
        {
            GetQaWorklistSortValue.Id => r => r.Id,
            GetQaWorklistSortValue.Organisation => r => r.OrganisationName,
            GetQaWorklistSortValue.GenericNames => r => r.FirstGenericName,
            GetQaWorklistSortValue.SubmittedToQa => r => r.SubmittedToQaAt,
            GetQaWorklistSortValue.QaRecordType => r => r.QaRecordType,
            _ => throw new ArgumentOutOfRangeException(
                nameof(sortBy),
                $"Unexpected value: {sortBy}"
            ),
        };

        IOrderedQueryable<WorklistRow> ordered = sortDirection switch
        {
            SortDirection.Ascending => rows.OrderBy(sortExpression),
            SortDirection.Descending => rows.OrderByDescending(sortExpression),
            _ => throw new ArgumentOutOfRangeException(
                nameof(sortDirection),
                $"Unexpected value: {sortDirection}"
            ),
        };

        if (sortBy == GetQaWorklistSortValue.QaRecordType)
        {
            ordered = ordered.ThenByDescending(r => r.SubmittedToQaAt); // newest first within each type
        }

        return sortDirection == SortDirection.Ascending
            ? ordered.ThenBy(r => r.Id)
            : ordered.ThenByDescending(r => r.Id);
    }

    private IQueryable<WorklistRow> ApplyFilters(
        IQueryable<WorklistRow> rows,
        GetQaWorklistQueryDto query
    )
    {
        if (query.QaRecordType.Count > 0)
        {
            rows = rows.Where(r => query.QaRecordType.Contains(r.QaRecordType));
        }

        string? search = query.Search;

        if (!string.IsNullOrWhiteSpace(search))
        {
            string pattern = $"%{Helpers.EscapeLikePattern(search.Trim())}%";

            rows = rows.Where(r =>
                EF.Functions.ILike(r.OrganisationName, pattern, "\\")
                || dbContext.RecordNamesAndIdentifiers.Any(n =>
                    n.RecordProductDetailId == r.RecordProductDetailId
                    && n.NameType == NameAndIdentifierType.GenericName
                    && EF.Functions.ILike(n.Name, pattern, "\\")
                )
#pragma warning disable CA1305, MA0011 // Translated to SQL, so locale does not apply
                || EF.Functions.ILike(r.Id.ToString(), pattern, "\\")
#pragma warning restore CA1305, MA0011
            );
        }

        return rows;
    }

    private async Task<ILookup<int, string>> GetGenericNamesByProductDetail(
        IEnumerable<int> productDetailIds,
        CancellationToken cancellationToken
    )
    {
        int[] ids = [.. productDetailIds];

        var names = await dbContext
            .RecordNamesAndIdentifiers.Where(n =>
                ids.Contains(n.RecordProductDetailId)
                && n.NameType == NameAndIdentifierType.GenericName
            )
            .OrderBy(n => n.DisplayOrder ?? int.MaxValue)
            .ThenBy(n => n.Id)
            .Select(n => new { n.RecordProductDetailId, n.Name })
            .ToListAsync(cancellationToken);

        return names.ToLookup(n => n.RecordProductDetailId, n => n.Name);
    }
}
