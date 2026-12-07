using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;

namespace UKPS.Api.WebApi.Controllers;

/// <summary>
/// Lets organisations register to use UK PharmaScan, without signing in.
/// </summary>
/// <param name="organisationRegistrationService">
/// The service that records the registration.
/// </param>
[AllowAnonymous]
[ApiController]
[Route("organisations/registrations")]
public class OrganisationRegistrationController(
    IOrganisationRegistrationService organisationRegistrationService
) : ControllerBase
{
    /// <summary>
    /// Registers an organisation. It is created awaiting review, and its user agreement is sent to
    /// its signing authority once the registration is approved. A rejected organisation with the
    /// same name requests access again.
    /// </summary>
    /// <param name="command">The organisation, signing authority and champion details.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <response code="204">The registration was received.</response>
    /// <response code="400">Some of the details are missing or invalid.</response>
    /// <response code="409">An approved organisation already has this name.</response>
    [HttpPost(Name = nameof(RegisterOrganisation))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RegisterOrganisation(
        [FromBody] RegisterOrganisationCommandDto command,
        CancellationToken cancellationToken
    )
    {
        Result<RegisterOrganisationError> result =
            await organisationRegistrationService.RegisterOrganisation(command, cancellationToken);

        if (result.IsOk)
        {
            return NoContent();
        }

        return result.Error switch
        {
            RegisterOrganisationError.OrganisationNameConflict => Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Organisation already registered",
                detail: "An organisation with this name is already registered."
            ),
            _ => throw new UnreachableException("Unhandled RegisterOrganisationError variant."),
        };
    }
}
