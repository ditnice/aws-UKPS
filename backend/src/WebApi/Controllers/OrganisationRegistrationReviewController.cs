using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;
using UKPS.Api.WebApi.CustomResponses;

namespace UKPS.Api.WebApi.Controllers;

/// <summary>
/// Lets approval bodies see the registration requests they review, what they may do with each,
/// and do it.
/// </summary>
/// <param name="registrationReviewService">Service used to retrieve the requests.</param>
/// <param name="registrationActionService">Service used to act on the requests.</param>
[Authorize]
[ApiController]
[Route("organisations/registrations")]
public class OrganisationRegistrationReviewController(
    IOrganisationRegistrationReviewService registrationReviewService,
    IOrganisationRegistrationActionService registrationActionService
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

    /// <summary>
    /// Approves a requested registration. The organisation moves to approved, pending signature.
    /// </summary>
    /// <param name="id">The registration request identifier.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>An <see cref="ActionResult"/> indicating whether the request was approved.</returns>
    /// <response code="200">The request was approved.</response>
    /// <response code="403">The caller isn't acting for an approval body.</response>
    /// <response code="404">The request doesn't exist, or the body can't see it.</response>
    /// <response code="409">
    /// The body can't approve the request as it now stands, or another organisation holds the
    /// name. The <c>code</c> member says which.
    /// </response>
    [HttpPatch("{id:int}/approve", Name = nameof(ApproveOrganisationRegistration))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ApproveOrganisationRegistration(
        int id,
        CancellationToken cancellationToken
    ) => ToActionResult(id, await registrationActionService.Approve(id, cancellationToken));

    /// <summary>
    /// Rejects a requested registration. The organisation moves to rejected.
    /// </summary>
    /// <param name="id">The registration request identifier.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>An <see cref="ActionResult"/> indicating whether the request was rejected.</returns>
    /// <response code="200">The request was rejected.</response>
    /// <response code="403">The caller isn't acting for an approval body.</response>
    /// <response code="404">The request doesn't exist, or the body can't see it.</response>
    /// <response code="409">The body can't reject the request as it now stands.</response>
    [HttpPatch("{id:int}/reject", Name = nameof(RejectOrganisationRegistration))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RejectOrganisationRegistration(
        int id,
        CancellationToken cancellationToken
    ) => ToActionResult(id, await registrationActionService.Reject(id, cancellationToken));

    /// <summary>
    /// Approves a rejected registration. Only NICE can do this. The organisation moves to
    /// approved, pending signature.
    /// </summary>
    /// <param name="id">The registration request identifier.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>An <see cref="ActionResult"/> indicating whether the rejection was overturned.</returns>
    /// <response code="200">The rejection was overturned.</response>
    /// <response code="403">The caller isn't acting for an approval body.</response>
    /// <response code="404">The request doesn't exist, or the body can't see it.</response>
    /// <response code="409">
    /// The body can't overturn the rejection as it now stands, or another organisation holds
    /// the name. The <c>code</c> member says which.
    /// </response>
    [HttpPatch(
        "{id:int}/overturn-rejection",
        Name = nameof(OverturnOrganisationRegistrationRejection)
    )]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult> OverturnOrganisationRegistrationRejection(
        int id,
        CancellationToken cancellationToken
    ) =>
        ToActionResult(
            id,
            await registrationActionService.OverturnRejection(id, cancellationToken)
        );

    /// <summary>
    /// Changes the organisation's scope to one of the request's scope change options. On a
    /// requested registration this moves it to the body that manages the new scope; on a
    /// rejected one it approves it.
    /// </summary>
    /// <param name="id">The registration request identifier.</param>
    /// <param name="command">The new scope.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>An <see cref="ActionResult"/> indicating whether the scope was changed.</returns>
    /// <response code="200">The scope was changed.</response>
    /// <response code="400">The scope is missing or not a registration type.</response>
    /// <response code="403">The caller isn't acting for an approval body.</response>
    /// <response code="404">The request doesn't exist, or the body can't see it.</response>
    /// <response code="409">
    /// The body can't change the scope to this one as the request now stands, or, when this
    /// approves it, another organisation holds the name. The <c>code</c> member says which.
    /// </response>
    [HttpPatch("{id:int}/scope", Name = nameof(ChangeOrganisationRegistrationScope))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ChangeOrganisationRegistrationScope(
        int id,
        ChangeOrganisationRegistrationScopeCommand command,
        CancellationToken cancellationToken
    ) =>
        ToActionResult(
            id,
            await registrationActionService.ChangeScope(id, command, cancellationToken)
        );

    private ActionResult ToActionResult(
        int id,
        Result<OrganisationRegistrationActionError> result
    ) =>
        result.Match<ActionResult>(
            Ok,
            error =>
                error switch
                {
                    OrganisationRegistrationActionError.NotAllowed => NotAnApprovalBody(),
                    OrganisationRegistrationActionError.NotFound => this.NotFoundProblem(
                        $"Could not find a registration request with ID = {id}."
                    ),
                    OrganisationRegistrationActionError.NotPermitted => this.ConflictProblem(
                        "action_not_permitted",
                        "This can't be done with the registration request as it now stands."
                    ),
                    OrganisationRegistrationActionError.OrganisationNameConflict =>
                        this.ConflictProblem(
                            "organisation_name_held",
                            "Another organisation already holds this organisation's name."
                        ),
                    _ => throw new UnreachableException(
                        "Unhandled OrganisationRegistrationActionError variant."
                    ),
                }
        );

    private ObjectResult NotAnApprovalBody() =>
        Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "Forbidden",
            detail: "Only approval bodies can review registration requests."
        );
}
