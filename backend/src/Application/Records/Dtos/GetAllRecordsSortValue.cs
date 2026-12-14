namespace UKPS.Api.Application.Records.Dtos;

/// <summary>
/// Specifies the fields by which the all records list can be sorted.
/// </summary>
public enum GetAllRecordsSortValue
{
    /// <summary>
    /// Sorts records by when they were last updated, so the newest are first when descending.
    /// </summary>
    LastUpdated = 0,

    /// <summary>
    /// Sorts records by their identifier.
    /// </summary>
    Id = 1,

    /// <summary>
    /// Sorts records alphabetically by the name of the organisation that owns them.
    /// </summary>
    Company = 2,

    /// <summary>
    /// Sorts records alphabetically by their indication.
    /// </summary>
    Indication = 3,

    /// <summary>
    /// Sorts records alphabetically by their first generic name.
    /// </summary>
    GenericNames = 4,

    /// <summary>
    /// Sorts records by their estimated UK licensing date, soonest first when ascending.
    /// </summary>
    UkLicenceDate = 5,

    /// <summary>
    /// Sorts records by their status in the order archived, on hold, published when ascending.
    /// </summary>
    Status = 6,
}
