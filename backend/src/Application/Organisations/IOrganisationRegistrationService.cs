using UKPS.Api.Application.Common;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;

namespace UKPS.Api.Application.Organisations;

/// <summary>
/// Handles organisations registering themselves to use UK PharmaScan.
/// </summary>
public interface IOrganisationRegistrationService
{
    /// <summary>
    /// Creates the organisation, awaiting review, with its pending user agreement.
    /// </summary>
    Task<Result<RegisterOrganisationError>> RegisterOrganisation(
        RegisterOrganisationCommandDto command,
        CancellationToken cancellationToken
    );
}
