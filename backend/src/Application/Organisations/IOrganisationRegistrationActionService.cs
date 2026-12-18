using UKPS.Api.Application.Common;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;

namespace UKPS.Api.Application.Organisations;

/// <summary>
/// Lets approval bodies act on the registration requests they review.
/// </summary>
public interface IOrganisationRegistrationActionService
{
    /// <summary>
    /// Approves a requested registration.
    /// </summary>
    Task<Result<OrganisationRegistrationActionError>> Approve(
        int id,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Rejects a requested registration.
    /// </summary>
    Task<Result<OrganisationRegistrationActionError>> Reject(
        int id,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Approves a rejected registration.
    /// </summary>
    Task<Result<OrganisationRegistrationActionError>> OverturnRejection(
        int id,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Changes the organisation's scope. On a rejected registration this also approves it.
    /// </summary>
    Task<Result<OrganisationRegistrationActionError>> ChangeScope(
        int id,
        ChangeOrganisationRegistrationScopeCommand command,
        CancellationToken cancellationToken
    );
}
