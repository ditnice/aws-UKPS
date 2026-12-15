namespace UKPS.Api.Application.Records.Dtos;

/// <summary>
/// How recently a record was last updated, used to filter the all records list.
/// </summary>
public enum LastUpdatedPeriod
{
    /// <summary>
    /// The record was last updated within the last month.
    /// </summary>
    LastMonth = 0,

    /// <summary>
    /// The record was last updated within the last six months.
    /// </summary>
    LastSixMonths = 1,

    /// <summary>
    /// The record was last updated within the last year.
    /// </summary>
    LastYear = 2,
}
