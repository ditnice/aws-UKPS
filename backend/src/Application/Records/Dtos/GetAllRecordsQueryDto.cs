using System.ComponentModel.DataAnnotations;
using UKPS.Api.Application.Common;

namespace UKPS.Api.Application.Records.Dtos;

/// <summary>
/// Specifies the search, filter, pagination, and sort parameters for the all records list.
/// </summary>
public sealed record GetAllRecordsQueryDto
{
    /// <summary>
    /// Gets or initialises the multi-field search term, matched against the record ID, organisation
    /// name, indication and generic names.
    /// </summary>
    public string? Search { get; init; }

    /// <summary>
    /// Gets or initialises the display statuses to include. Only published, on hold and archived
    /// records are ever returned. When empty, all three are returned.
    /// </summary>
    public ICollection<RecordDisplayStatus> DisplayStatus { get; init; } = [];

    /// <summary>
    /// Gets or initialises how recently the records were last updated. When several values are
    /// set, records matching any of them are returned. When empty, no restriction applies.
    /// </summary>
    public ICollection<LastUpdatedPeriod> LastUpdated { get; init; } = [];

    /// <summary>
    /// Gets or initialises whether to include records that are on the current user's watchlist,
    /// records that are not, or both. When empty, no restriction applies.
    /// </summary>
    public ICollection<WatchlistFilter> Watchlist { get; init; } = [];

    /// <summary>
    /// Gets or initialises the 1-based page number.
    /// </summary>
    [Range(1, int.MaxValue, ErrorMessage = "Page cannot be less than 1.")]
    public int Page { get; init; } = 1;

    /// <summary>
    /// Gets or initialises the number of records per page.
    /// </summary>
    [Range(1, 100, ErrorMessage = "PageSize must be between 1 and 100.")]
    public int PageSize { get; init; } = 20;

    /// <summary>
    /// Gets or initialises the field by which records are sorted. Defaults to the time of the last
    /// update, which with the default direction lists the newest records first.
    /// </summary>
    public GetAllRecordsSortValue SortBy { get; init; } = GetAllRecordsSortValue.LastUpdated;

    /// <summary>
    /// Gets or initialises the sort direction. Defaults to descending, so the newest records are
    /// first.
    /// </summary>
    public SortDirection SortDirection { get; init; } = SortDirection.Descending;
}
