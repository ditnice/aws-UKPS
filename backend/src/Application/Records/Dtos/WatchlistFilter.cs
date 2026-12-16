namespace UKPS.Api.Application.Records.Dtos;

/// <summary>
/// Whether a record is on the current user's watchlist, used to filter the all records list.
/// </summary>
public enum WatchlistFilter
{
    /// <summary>
    /// The record is not on the current user's watchlist.
    /// </summary>
    NotOnWatchlist = 0,

    /// <summary>
    /// The record is on the current user's watchlist.
    /// </summary>
    OnWatchlist = 1,
}
