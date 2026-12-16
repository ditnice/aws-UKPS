namespace UKPS.Api.Application.Records.Dtos;

/// <summary>
/// A record as shown in a row of the all records list.
/// </summary>
public sealed record AllRecordsItemDto
{
    /// <summary>
    /// Gets the record identifier.
    /// </summary>
    public required int Id { get; init; }

    /// <summary>
    /// Gets the name of the organisation that owns the record.
    /// </summary>
    public required string OrganisationName { get; init; }

    /// <summary>
    /// Gets the indication the medicine is seeking a licence for, if one has been entered.
    /// </summary>
    public required string? Indication { get; init; }

    /// <summary>
    /// Gets the generic names of the medicine.
    /// </summary>
    public required IReadOnlyCollection<string> GenericNames { get; init; }

    /// <summary>
    /// Gets the UK licence date as the record form answer format: <c>yyyy-Qn</c> for an estimated
    /// quarter, <c>yyyy-MM</c> for a month and <c>yyyy-MM-dd</c> for an exact day. Null when no
    /// licence date has been entered.
    /// </summary>
    public required string? UkLicenceDate { get; init; }

    /// <summary>
    /// Gets when the record was last updated.
    /// </summary>
    public required DateTime LastUpdatedAt { get; init; }

    /// <summary>
    /// Gets the status of the record: published, on hold or archived.
    /// </summary>
    public required RecordDisplayStatus DisplayStatus { get; init; }

    /// <summary>
    /// Gets a value indicating whether the record is on the current user's watchlist.
    /// </summary>
    public required bool IsOnWatchlist { get; init; }

    /// <summary>
    /// Gets the email address to contact about the record: the user who last updated it for the
    /// organisation, or the organisation's most recently active champion when that user is no
    /// longer enabled. Null when neither exists.
    /// </summary>
    public required string? ContactEmail { get; init; }
}
