namespace UKPS.Api.Application.Records.Errors;

/// <summary>
/// Represents the base class for errors that can occur when updating a users Watchlist.
/// </summary>
public abstract record UpdateWatchlistError
{
    private protected UpdateWatchlistError() { }

    /// <summary>
    /// Represents an error that occurs when the record does not exist or has been discarded.
    /// </summary>
    internal sealed record RecordNotFound() : UpdateWatchlistError;

    /// <summary>
    /// Represents an error that occurs when the caller cannot read the record.
    /// </summary>
    internal sealed record NotAllowed() : UpdateWatchlistError;
}
