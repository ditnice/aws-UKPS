using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Application.RecordForms.Model;
using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Application.Records.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Configurations;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Entities.UserFeatures;
using UKPS.Api.Persistence.Enums;
using AllRecordsResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Common.PaginatedResponseDto<UKPS.Api.Application.Records.Dtos.AllRecordsItemDto>,
    UKPS.Api.Application.Records.Errors.GetAllRecordsError
>;

namespace UKPS.Api.Application.Records;

internal sealed class AllRecordsService(
    AppDbContext dbContext,
    IOrganisationAuthoriser organisationAuthoriser,
    IDateTimeProvider timeProvider,
    CurrentDbUserEntityService currentDbUserEntityService
) : IAllRecordsService
{
    public async Task<AllRecordsResult> GetAllRecords(
        GetAllRecordsQueryDto query,
        CancellationToken cancellationToken
    )
    {
        if (organisationAuthoriser.GetAuthorisedOrganisations(Operation.ViewAllRecords).IsNone)
        {
            return AllRecordsResult.Err(new GetAllRecordsError.NotAllowed());
        }

        User currentUser = await currentDbUserEntityService.GetCurrentUser(cancellationToken);

        IQueryable<AllRecordsRow> rows = ApplyFilters(GetRows(currentUser.Id), query);

        int totalCount = await rows.CountAsync(cancellationToken);

        IQueryable<AllRecordsRow> sortedRows = Sort(rows, query.SortBy, query.SortDirection);

        List<AllRecordsRow> page = await sortedRows
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        ILookup<int, string> namesByDetail = await GetGenericNamesByProductDetail(
            page.Select(row => row.RecordProductDetailId),
            cancellationToken
        );

        Dictionary<int, string?> contactEmails = await GetContactEmails(page, cancellationToken);

        AllRecordsItemDto[] items =
        [
            .. page.Select(row => new AllRecordsItemDto
            {
                Id = row.Id,
                OrganisationName = row.OrganisationName,
                Indication = row.Indication,
                GenericNames = [.. namesByDetail[row.RecordProductDetailId]],
                UkLicenceDate =
                    row.UkLicenceDatePrecision is { } precision
                    && row.UkLicenceDateValue is { } value
                        ? DateAnswer.Format(precision, value)
                        : null,
                LastUpdatedAt = row.LastUpdatedAt,
                DisplayStatus = row.DisplayStatus,
                IsOnWatchlist = row.IsOnWatchlist,
                ContactEmail = contactEmails[row.Id],
            }),
        ];

        return AllRecordsResult.Ok(
            new PaginatedResponseDto<AllRecordsItemDto>
            {
                Items = items,
                TotalCount = totalCount,
                Page = query.Page,
                PageSize = query.PageSize,
            }
        );
    }

    public async Task<Result<UpdateWatchlistError>> AddToWatchlist(
        int recordId,
        CancellationToken cancellationToken
    )
    {
        if (organisationAuthoriser.GetAuthorisedOrganisations(Operation.ManageWatchlist).IsNone)
        {
            return Result<UpdateWatchlistError>.Err(new UpdateWatchlistError.NotAllowed());
        }

        bool isVisible = await GetPublishedRecords()
            .AnyAsync(r => r.Id == recordId, cancellationToken);

        if (!isVisible)
        {
            return Result<UpdateWatchlistError>.Err(new UpdateWatchlistError.RecordNotFound());
        }

        User currentUser = await currentDbUserEntityService.GetCurrentUser(cancellationToken);

        bool alreadyOnWatchlist = await dbContext.RecordWatchlists.AnyAsync(
            w => w.UserId == currentUser.Id && w.RecordId == recordId,
            cancellationToken
        );

        if (!alreadyOnWatchlist)
        {
            dbContext.RecordWatchlists.Add(
                new RecordWatchlist { UserId = currentUser.Id, RecordId = recordId }
            );

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException updateException)
                when (ConstraintExceptions.IsDuplicateWatchlistEntryException(updateException))
            {
                // A concurrent request added the same entry first, which is the outcome asked for.
            }
        }

        return Result<UpdateWatchlistError>.Ok();
    }

    public async Task<Result<UpdateWatchlistError>> RemoveFromWatchlist(
        int recordId,
        CancellationToken cancellationToken
    )
    {
        if (organisationAuthoriser.GetAuthorisedOrganisations(Operation.ManageWatchlist).IsNone)
        {
            return Result<UpdateWatchlistError>.Err(new UpdateWatchlistError.NotAllowed());
        }

        bool isVisible = await GetPublishedRecords()
            .AnyAsync(r => r.Id == recordId, cancellationToken);

        if (!isVisible)
        {
            return Result<UpdateWatchlistError>.Err(new UpdateWatchlistError.RecordNotFound());
        }

        User currentUser = await currentDbUserEntityService.GetCurrentUser(cancellationToken);
        RecordWatchlist? entry = await dbContext.RecordWatchlists.FirstOrDefaultAsync(
            w => w.UserId == currentUser.Id && w.RecordId == recordId,
            cancellationToken
        );

        if (entry is not null)
        {
            dbContext.RecordWatchlists.Remove(entry);

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // A concurrent request removed the same entry first, which is the outcome asked for.
            }
        }

        return Result<UpdateWatchlistError>.Ok();
    }

    private sealed record AllRecordsRow
    {
        public int Id { get; init; }
        public required string OrganisationName { get; init; }
        public int OrganisationId { get; init; }
        public int RecordProductDetailId { get; init; }
        public string? Indication { get; init; }
        public RecordDisplayStatus DisplayStatus { get; init; }
        public DateTime LastUpdatedAt { get; init; }
        public DateOnly? UkLicenceDateValue { get; init; }
        public DatePrecision? UkLicenceDatePrecision { get; init; }
        public string? FirstGenericName { get; init; } // sort only
        public bool IsOnWatchlist { get; init; }
    }

    private sealed record PublishedRecord
    {
        public int Id { get; init; }
        public required string OrganisationName { get; init; }
        public int OrganisationId { get; init; }
        public RecordStatus RecordStatus { get; init; }
        public int? PublishedRevisionId { get; init; }
    }

    // The status comes from the record, not the latest revision, and the content from the latest
    // published revision. A published record with an update in draft or QA review therefore stays
    // visible, showing its published content and never the unpublished changes. Records that were
    // never published, and discarded records, are left out.
    private IQueryable<PublishedRecord> GetPublishedRecords() =>
        dbContext
            .Records.Where(r =>
                r.RecordType == RecordType.Medicine
                && (
                    r.RecordStatus == RecordStatus.Published
                    || r.RecordStatus == RecordStatus.OnHold
                    || r.RecordStatus == RecordStatus.Archived
                )
            )
            .Select(r => new PublishedRecord
            {
                Id = r.Id,
                OrganisationName = r.Organisation!.OrganisationName,
                OrganisationId = r.OrganisationId,
                RecordStatus = r.RecordStatus,
                PublishedRevisionId = r
                    .Revisions.Where(rev => rev.WorkflowStatus == WorkflowStatus.Published)
                    .OrderByDescending(rev => rev.CreatedAt)
                    .ThenByDescending(rev => rev.Id)
                    .Select(rev => (int?)rev.Id)
                    .FirstOrDefault(),
            })
            .Where(x => x.PublishedRevisionId != null);

    private IQueryable<AllRecordsRow> GetRows(int userId) =>
        GetPublishedRecords()
            .Join(
                dbContext.RecordProductDetails,
                x => x.PublishedRevisionId,
                d => d.RevisionId,
                (x, d) => new { x, d }
            )
            .Select(y => new AllRecordsRow
            {
                Id = y.x.Id,
                OrganisationName = y.x.OrganisationName,
                OrganisationId = y.x.OrganisationId,
                RecordProductDetailId = y.d.Id,
                Indication = dbContext
                    .MedicinesIndicationDetails.Where(i => i.RevisionId == y.x.PublishedRevisionId)
                    .Select(i => i.Indication)
                    .FirstOrDefault(),
                DisplayStatus =
                    y.x.RecordStatus == RecordStatus.OnHold ? RecordDisplayStatus.OnHold
                    : y.x.RecordStatus == RecordStatus.Archived ? RecordDisplayStatus.Archived
                    : RecordDisplayStatus.Published,
                LastUpdatedAt = dbContext
                    .RecordEvents.Where(e =>
                        e.RecordId == y.x.Id && e.EventType == RecordEventType.RecordPublished
                    )
                    .OrderByDescending(e => e.PerformedAt)
                    .Select(e => e.PerformedAt)
                    .FirstOrDefault(),
                UkLicenceDateValue = dbContext
                    .RecordMhraDates.Where(m => m.RevisionId == y.x.PublishedRevisionId)
                    .Select(m =>
                        m.UkLicenceDate == null ? null : (DateOnly?)m.UkLicenceDate.DateValue
                    )
                    .FirstOrDefault(),
                UkLicenceDatePrecision = dbContext
                    .RecordMhraDates.Where(m => m.RevisionId == y.x.PublishedRevisionId)
                    .Select(m =>
                        m.UkLicenceDate == null
                            ? null
                            : (DatePrecision?)m.UkLicenceDate.DatePrecision
                    )
                    .FirstOrDefault(),
                FirstGenericName = y
                    .d.NamesAndIdentifiers.Where(n =>
                        n.NameType == NameAndIdentifierType.GenericName
                    )
                    .OrderBy(n => n.DisplayOrder ?? int.MaxValue)
                    .ThenBy(n => n.Id)
                    .Select(n => n.Name)
                    .FirstOrDefault(),
                IsOnWatchlist = dbContext.RecordWatchlists.Any(w =>
                    w.RecordId == y.x.Id && w.UserId == userId
                ),
            });

    private IQueryable<AllRecordsRow> ApplyFilters(
        IQueryable<AllRecordsRow> rows,
        GetAllRecordsQueryDto query
    )
    {
        if (query.DisplayStatus.Count > 0)
        {
            rows = rows.Where(r => query.DisplayStatus.Contains(r.DisplayStatus));
        }

        if (query.LastUpdated is { } period)
        {
            DateTime updatedSince = GetEarliestUpdate(timeProvider.GetUtcNow(), period);
            rows = rows.Where(r => r.LastUpdatedAt >= updatedSince);
        }

        if (query.Watchlist.Distinct().Count() == 1)
        {
            bool onWatchlist = query.Watchlist.Contains(WatchlistFilter.OnWatchlist);
            rows = rows.Where(r => r.IsOnWatchlist == onWatchlist);
        }

        string? search = query.Search;

        if (!string.IsNullOrWhiteSpace(search))
        {
            string pattern = $"%{Helpers.EscapeLikePattern(search.Trim())}%";

            rows = rows.Where(r =>
                EF.Functions.ILike(r.OrganisationName, pattern, "\\")
                || (r.Indication != null && EF.Functions.ILike(r.Indication, pattern, "\\"))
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

    private async Task<Dictionary<int, string?>> GetContactEmails(
        IReadOnlyCollection<AllRecordsRow> page,
        CancellationToken cancellationToken
    )
    {
        int[] recordIds = [.. page.Select(row => row.Id)];
        int[] organisationIds = [.. page.Select(row => row.OrganisationId).Distinct()];

        Dictionary<int, string?> lastUpdaterEmails = await GetLastUpdaterEmails(
            recordIds,
            cancellationToken
        );
        Dictionary<int, string> championEmails = await GetChampionEmails(
            organisationIds,
            cancellationToken
        );

        return page.ToDictionary(
            row => row.Id,
            row =>
                lastUpdaterEmails.GetValueOrDefault(row.Id)
                ?? championEmails.GetValueOrDefault(row.OrganisationId)
        );
    }

    // The newest event on each record made by someone who is an enabled member of the record's
    // own organisation. This leaves out QA reviewers and system events.
    private async Task<Dictionary<int, string?>> GetLastUpdaterEmails(
        int[] recordIds,
        CancellationToken cancellationToken
    )
    {
        var events = await dbContext
            .RecordEvents.Where(e =>
                recordIds.Contains(e.RecordId)
                && e.PerformedBy != null
                && dbContext.UserOrgMemberships.Any(m =>
                    m.UserId == e.PerformedBy && m.OrganisationId == e.Record!.OrganisationId
                )
            )
            .Select(e => new
            {
                e.RecordId,
                e.PerformedAt,
                e.Id,
                Email = e.PerformedByUser!.WorkEmail,
                IsEnabled = dbContext.UserOrgMemberships.Any(m =>
                    m.UserId == e.PerformedBy
                    && m.OrganisationId == e.Record!.OrganisationId
                    && UserOrgMembership.EnabledStatuses.Contains(m.Status)
                ),
            })
            .ToListAsync(cancellationToken);

        return events
            .GroupBy(e => e.RecordId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var newest = g.OrderByDescending(e => e.PerformedAt)
                        .ThenByDescending(e => e.Id)
                        .First();
                    return newest.IsEnabled ? newest.Email : null;
                }
            );
    }

    // The most recently active enabled champion of each organisation. A champion who has never
    // signed in comes last.
    private async Task<Dictionary<int, string>> GetChampionEmails(
        int[] organisationIds,
        CancellationToken cancellationToken
    )
    {
        var champions = await dbContext
            .UserOrgMemberships.Where(m =>
                organisationIds.Contains(m.OrganisationId)
                && m.UserRole == UserRole.Champion
                && UserOrgMembership.EnabledStatuses.Contains(m.Status)
            )
            .Select(m => new
            {
                m.OrganisationId,
                m.Id,
                m.User!.LastActive,
                m.User.WorkEmail,
            })
            .ToListAsync(cancellationToken);

        return champions
            .GroupBy(c => c.OrganisationId)
            .ToDictionary(
                g => g.Key,
                g =>
                    g.OrderBy(c => c.LastActive == null)
                        .ThenByDescending(c => c.LastActive)
                        .ThenBy(c => c.Id)
                        .First()
                        .WorkEmail
            );
    }

    private static DateTime GetEarliestUpdate(DateTime now, LastUpdatedPeriod period) =>
        period switch
        {
            LastUpdatedPeriod.LastMonth => now.AddMonths(-1),
            LastUpdatedPeriod.LastSixMonths => now.AddMonths(-6),
            LastUpdatedPeriod.LastYear => now.AddYears(-1),
            _ => throw new ArgumentOutOfRangeException(
                nameof(period),
                $"Unexpected value: {period}"
            ),
        };

    private static IQueryable<AllRecordsRow> Sort(
        IQueryable<AllRecordsRow> rows,
        GetAllRecordsSortValue sortBy,
        SortDirection sortDirection
    )
    {
        Expression<Func<AllRecordsRow, object?>> sortExpression = sortBy switch
        {
            GetAllRecordsSortValue.LastUpdated => r => r.LastUpdatedAt,
            GetAllRecordsSortValue.Id => r => r.Id,
            GetAllRecordsSortValue.Company => r => r.OrganisationName,
            GetAllRecordsSortValue.Indication => r => r.Indication,
            GetAllRecordsSortValue.GenericNames => r => r.FirstGenericName,
            // Records without a licence date last when ascending, so the soonest comes first.
            GetAllRecordsSortValue.UkLicenceDate => r => r.UkLicenceDateValue ?? DateOnly.MaxValue,
            // Archived, on hold, published when ascending: the reverse of the enum order.
            GetAllRecordsSortValue.Status => r => -(int)r.DisplayStatus,
            _ => throw new ArgumentOutOfRangeException(
                nameof(sortBy),
                $"Unexpected value: {sortBy}"
            ),
        };

        return sortDirection switch
        {
            SortDirection.Ascending => rows.OrderBy(sortExpression).ThenBy(r => r.Id),
            SortDirection.Descending => rows.OrderByDescending(sortExpression)
                .ThenByDescending(r => r.Id),
            _ => throw new ArgumentOutOfRangeException(
                nameof(sortDirection),
                $"Unexpected value: {sortDirection}"
            ),
        };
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
