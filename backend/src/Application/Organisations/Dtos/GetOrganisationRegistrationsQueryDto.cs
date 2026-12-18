using System.ComponentModel.DataAnnotations;
using UKPS.Api.Application.Common;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Organisations.Dtos;

/// <summary>
/// The search, filter, pagination and sort parameters for an approval body's list of
/// registration requests.
/// </summary>
public sealed record GetOrganisationRegistrationsQueryDto
{
    /// <summary>
    /// Gets or initialises the search term, matched against the organisation name and the
    /// champion's name.
    /// </summary>
    public string? Search { get; init; }

    /// <summary>
    /// Gets or initialises the statuses to include. When empty, all are returned.
    /// </summary>
    public ICollection<UserOrgStatus> Status { get; init; } = [];

    /// <summary>
    /// Gets or initialises the registration types to include. When empty, all the body can see
    /// are returned.
    /// </summary>
    public ICollection<OrganisationRegistrationType> Scope { get; init; } = [];

    /// <summary>
    /// Gets or initialises the 1-based page number.
    /// </summary>
    [Range(1, int.MaxValue, ErrorMessage = "Page cannot be less than 1.")]
    public int Page { get; init; } = 1;

    /// <summary>
    /// Gets or initialises the number of requests per page.
    /// </summary>
    [Range(1, 100, ErrorMessage = "PageSize must be between 1 and 100.")]
    public int PageSize { get; init; } = 20;

    /// <summary>
    /// Gets or initialises the field to sort by. Defaults to when the request was made.
    /// </summary>
    public GetOrganisationRegistrationsSortValue SortBy { get; init; } =
        GetOrganisationRegistrationsSortValue.SubmittedAt;

    /// <summary>
    /// Gets or initialises the sort direction. Defaults to descending, newest first.
    /// </summary>
    public SortDirection SortDirection { get; init; } = SortDirection.Descending;
}
