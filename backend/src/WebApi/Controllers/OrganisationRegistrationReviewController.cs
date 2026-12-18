using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;

namespace UKPS.Api.WebApi.Controllers;

/// <summary>
/// Lets approval bodies see the registration requests they review, and what they may do with
/// each.
/// </summary>
/// <param name="registrationReviewService">Service used to retrieve the requests.</param>
[Authorize]
[ApiController]
[Route("organisations/registrations")]
public class OrganisationRegistrationReviewController(
    IOrganisationRegistrationReviewService registrationReviewService
) : ControllerBase
{
    /// <summary>
    /// Lists the registration requests the caller's approval body can see, whatever their
    /// organisation's status, with whether it can manage each.
    /// </summary>
    /// <param name="query">The search, filter, pagination and sort parameters.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A page of registration requests.</returns>
    /// <response code="200">Returns the matching requests.</response>
    /// <response code="400">The query parameters are invalid.</response>
    /// <response code="403">The caller isn't acting for an approval body.</response>
    [HttpGet(Name = nameof(GetOrganisationRegistrations))]
    [ProducesResponseType<PaginatedResponseDto<OrganisationRegistrationListItemDto>>(
        StatusCodes.Status200OK
    )]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<
        ActionResult<PaginatedResponseDto<OrganisationRegistrationListItemDto>>
    > GetOrganisationRegistrations(
        [FromQuery] GetOrganisationRegistrationsQueryDto? query,
        CancellationToken cancellationToken
    )
    {
        if (query is null)
        {
            return BadRequest();
        }

        var result = await registrationReviewService.GetOrganisationRegistrations(
            query,
            cancellationToken
        );

        return result.Match<
            ActionResult<PaginatedResponseDto<OrganisationRegistrationListItemDto>>
        >(
            page => Ok(page),
            error =>
                error switch
                {
                    GetOrganisationRegistrationsError.NotAllowed => NotAnApprovalBody(),
                    _ => throw new UnreachableException(
                        "Unhandled GetOrganisationRegistrationsError variant."
                    ),
                }
        );
    }

    /// <summary>
    /// Gets the registration types the caller's approval body can see, which its list of
    /// requests can be filtered by.
    /// </summary>
    /// <returns>The registration types.</returns>
    /// <response code="200">Returns the types.</response>
    /// <response code="403">The caller isn't acting for an approval body.</response>
    [HttpGet("scopes", Name = nameof(GetOrganisationRegistrationScopes))]
    [ProducesResponseType<IReadOnlyCollection<OrganisationRegistrationType>>(
        StatusCodes.Status200OK
    )]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public ActionResult<
        IReadOnlyCollection<OrganisationRegistrationType>
    > GetOrganisationRegistrationScopes() =>
        registrationReviewService
            .GetVisibleScopes()
            .Match<ActionResult<IReadOnlyCollection<OrganisationRegistrationType>>>(
                scopes => Ok(scopes),
                error =>
                    error switch
                    {
                        GetOrganisationRegistrationsError.NotAllowed => NotAnApprovalBody(),
                        _ => throw new UnreachableException(
                            "Unhandled GetOrganisationRegistrationsError variant."
                        ),
                    }
            );

    /// <summary>
    /// Gets a registration request and what the caller's approval body may do with it.
    /// </summary>
    /// <param name="id">The registration request identifier.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>The registration request.</returns>
    /// <response code="200">Returns the request.</response>
    /// <response code="403">The caller isn't acting for an approval body.</response>
    /// <response code="404">The request doesn't exist, or the body can't see it.</response>
    [HttpGet("{id:int}", Name = nameof(GetOrganisationRegistration))]
    [ProducesResponseType<OrganisationRegistrationReviewDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OrganisationRegistrationReviewDto>> GetOrganisationRegistration(
        int id,
        CancellationToken cancellationToken
    )
    {
        var result = await registrationReviewService.GetOrganisationRegistration(
            id,
            cancellationToken
        );

        return result.Match<ActionResult<OrganisationRegistrationReviewDto>>(
            registration => Ok(registration),
            error =>
                error switch
                {
                    GetOrganisationRegistrationError.NotAllowed => NotAnApprovalBody(),
                    GetOrganisationRegistrationError.NotFound => Problem(
                        statusCode: StatusCodes.Status404NotFound,
                        title: "Registration request not found",
                        detail: $"Could not find a registration request with ID = {id}."
                    ),
                    _ => throw new UnreachableException(
                        "Unhandled GetOrganisationRegistrationError variant."
                    ),
                }
        );
    }

    private ObjectResult NotAnApprovalBody() =>
        Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "Forbidden",
            detail: "Only approval bodies can review registration requests."
        );
}
