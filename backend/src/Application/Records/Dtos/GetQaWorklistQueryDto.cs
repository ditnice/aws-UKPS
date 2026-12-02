using System.ComponentModel.DataAnnotations;
using UKPS.Api.Application.Common;

namespace UKPS.Api.Application.Records.Dtos;

/// <summary>
/// Specifies the search, filter, pagination, and sort parameters for the QA worklist.
/// </summary>
public sealed record GetQaWorklistQueryDto
{
    /// <summary>
    /// Gets or initialises the multi-field search term, matched against the record ID, organisation name and generic names.
    /// </summary>
    public string? Search { get; init; }

    /// <summary>
    /// Gets or initialises the record types to include. When empty, all types are returned.
    /// </summary>
    public ICollection<QaRecordType> QaRecordType { get; init; } = [];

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
    /// Gets or initialises the field by which records are sorted. Defaults to the record type,
    /// which lists new records before updated ones. Sorting by record type always orders
    /// records of the same type by the time submitted to QA, newest first.
    /// </summary>
    public GetQaWorklistSortValue SortBy { get; init; } = GetQaWorklistSortValue.QaRecordType;

    /// <summary>
    /// Gets or initialises the sort direction. Defaults to ascending.
    /// </summary>
    public SortDirection SortDirection { get; init; } = SortDirection.Ascending;
}
