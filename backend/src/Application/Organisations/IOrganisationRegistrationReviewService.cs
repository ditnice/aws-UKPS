using UKPS.Api.Application.Common;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;

namespace UKPS.Api.Application.Organisations;

/// <summary>
/// Lets an approval body see the registration requests it reviews, and what it may do with each.
/// </summary>
public interface IOrganisationRegistrationReviewService
{
    /// <summary>
    /// Lists the registration requests the caller's approval body can see, whatever their
    /// organisation's status.
    /// </summary>
    /// <param name="query">The search, filter, pagination and sort parameters.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>
    /// A page of requests, or <see cref="GetOrganisationRegistrationsError.NotAllowed"/> when the
    /// caller isn't acting for an approval body.
    /// </returns>
    Task<
        Result<
            PaginatedResponseDto<OrganisationRegistrationListItemDto>,
            GetOrganisationRegistrationsError
        >
    > GetOrganisationRegistrations(
        GetOrganisationRegistrationsQueryDto query,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Gets the registration types the caller's approval body can see, so its list can be
    /// filtered by them.
    /// </summary>
    /// <returns>
    /// The types, in the order they're declared, or
    /// <see cref="GetOrganisationRegistrationsError.NotAllowed"/> when the caller isn't acting
    /// for an approval body.
    /// </returns>
    Result<
        IReadOnlyCollection<OrganisationRegistrationType>,
        GetOrganisationRegistrationsError
    > GetVisibleScopes();

    /// <summary>
    /// Gets a registration request and what the caller's approval body may do with it.
    /// </summary>
    /// <param name="id">The registration request identifier.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>
    /// The request, or <see cref="GetOrganisationRegistrationError.NotAllowed"/> when the caller
    /// isn't acting for an approval body, or <see cref="GetOrganisationRegistrationError.NotFound"/>
    /// when the request doesn't exist or the body can't see it.
    /// </returns>
    Task<
        Result<OrganisationRegistrationReviewDto, GetOrganisationRegistrationError>
    > GetOrganisationRegistration(int id, CancellationToken cancellationToken);
}
