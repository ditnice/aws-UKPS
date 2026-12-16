using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Organisations.Dtos;

/// <summary>
/// A registration request, as an approval body sees it in its list.
/// </summary>
public sealed record OrganisationRegistrationListItemDto
{
    /// <summary>
    /// Gets the registration request identifier.
    /// </summary>
    public required int Id { get; init; }

    /// <summary>
    /// Gets the full name of the person who asked to become the organisation's champion.
    /// </summary>
    public required string ChampionFullName { get; init; }

    /// <summary>
    /// Gets the champion's email address.
    /// </summary>
    public required string ChampionEmail { get; init; }

    /// <summary>
    /// Gets the organisation's name.
    /// </summary>
    public required string OrganisationName { get; init; }

    /// <summary>
    /// Gets the registration type: the organisation's current one for its latest request, or the
    /// one an earlier request was rejected under.
    /// </summary>
    public required OrganisationRegistrationType Scope { get; init; }

    /// <summary>
    /// Gets the status: the organisation's for its latest request, or rejected for an earlier
    /// one, because an organisation only registers again after a rejection.
    /// </summary>
    public required UserOrgStatus Status { get; init; }

    /// <summary>
    /// Gets when the request was made.
    /// </summary>
    public required DateTime SubmittedAt { get; init; }

    /// <summary>
    /// Gets whether the body may do anything beyond viewing the request. Only an organisation's
    /// latest request can be acted on.
    /// </summary>
    public required bool CanManage { get; init; }
}
