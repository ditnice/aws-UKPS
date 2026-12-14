namespace UKPS.Api.Application.Organisations.Dtos;

/// <summary>
/// A registration request, and what an approval body may do with it.
/// </summary>
public sealed record OrganisationRegistrationReviewDto
{
    /// <summary>
    /// Gets the organisation's name.
    /// </summary>
    public required string OrganisationName { get; init; }

    /// <summary>
    /// Gets the registration type, as in <see cref="OrganisationRegistrationListItemDto.Scope"/>.
    /// </summary>
    public required OrganisationRegistrationType Scope { get; init; }

    /// <summary>
    /// Gets what the body may do with the request. Empty when it can only view it.
    /// </summary>
    public required IReadOnlyCollection<OrganisationRegistrationAction> PermittedActions { get; init; }

    /// <summary>
    /// Gets the scopes the body may change the organisation to. Empty unless
    /// <see cref="PermittedActions"/> includes <see cref="OrganisationRegistrationAction.ChangeScope"/>.
    /// </summary>
    public required IReadOnlyCollection<OrganisationRegistrationType> ScopeChangeOptions { get; init; }
}
