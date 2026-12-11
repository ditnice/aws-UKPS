using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;

namespace UKPS.Api.WebApi.Controllers;

/// <summary>
/// Provides endpoints for retrieving and managing organisations and their memberships.
/// </summary>
/// <param name="organisationService">
/// Service used to retrieve and update organisation data and manage organisation memberships.
/// </param>
[Authorize]
[ApiController]
[Route("organisations")]
public class OrganisationController(IOrganisationService organisationService) : ControllerBase
{
    /// <summary>
    /// Retrieves an organisation by its unique identifier.
    /// </summary>
    /// <param name="id">The identifier of the organisation to retrieve.</param>
    /// <param name="cancellationToken">
    /// A token that can be used to cancel the operation.
    /// </param>
    /// <returns>
    /// An <see cref="OrganisationDetailsDto"/> containing the organisation details if found.
    /// </returns>
    /// <response code="200">
    /// The organisation was found and its details were returned.
    /// </response>
    /// <response code="403">
    /// The caller is not authorised to view the organisation.
    /// </response>
    /// <response code="404">
    /// No organisation exists with the specified identifier.
    /// </response>
    [HttpGet("{id:int}", Name = nameof(GetOrganisationById))]
    [ProducesResponseType<OrganisationDetailsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OrganisationDetailsDto>> GetOrganisationById(
        int id,
        CancellationToken cancellationToken
    )
    {
        var result = await organisationService.GetOrganisationById(id, cancellationToken);

        return result.Match<ActionResult<OrganisationDetailsDto>>(
            organisation => Ok(organisation),
            error =>
                error switch
                {
                    GetOrganisationByIdError.NotFound => NotFound(),
                    GetOrganisationByIdError.NotAllowed => Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: "Forbidden",
                        detail: "You are not authorised to view this organisation."
                    ),
                    _ => throw new UnreachableException(
                        "Unhandled GetOrganisationByIdError variant."
                    ),
                }
        );
    }

    /// <summary>
    /// Updates the details of an existing organisation.
    /// </summary>
    /// <param name="id">The identifier of the organisation to update.</param>
    /// <param name="organisationDetails">
    /// The updated organisation details.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can be used to cancel the operation.
    /// </param>
    /// <returns>
    /// The updated <see cref="OrganisationDetailsDto"/>.
    /// </returns>
    /// <response code="200">
    /// The organisation was successfully updated.
    /// </response>
    /// <response code="400">
    /// The supplied organisation details failed validation.
    /// </response>
    /// <response code="403">
    /// The caller is not authorised to update the organisation.
    /// </response>
    /// <response code="404">
    /// No organisation exists with the specified identifier.
    /// </response>
    /// <response code="409">
    /// Another approved organisation already has this name, or the organisation is not the
    /// caller's selected organisation.
    /// </response>
    [HttpPut("{id:int}", Name = nameof(UpdateOrganisationDetails))]
    [ProducesResponseType<OrganisationDetailsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrganisationDetailsDto>> UpdateOrganisationDetails(
        int id,
        UpdateOrganisationDetailsDto organisationDetails,
        CancellationToken cancellationToken
    )
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var result = await organisationService.UpdateOrganisationDetails(
            id,
            organisationDetails,
            cancellationToken
        );

        return result.Match<ActionResult<OrganisationDetailsDto>>(
            organisation => Ok(organisation),
            error =>
                error switch
                {
                    UpdateOrganisationDetailsError.NotFound => NotFound(),
                    UpdateOrganisationDetailsError.NotAllowed => Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: "Forbidden",
                        detail: "You are not authorised to update this organisation."
                    ),
                    UpdateOrganisationDetailsError.OrganisationNameConflict => Problem(
                        statusCode: StatusCodes.Status409Conflict,
                        title: "Organisation name already in use",
                        detail: "An organisation with this name already exists."
                    ),
                    _ => throw new UnreachableException(
                        "Unhandled UpdateOrganisationDetailsError variant."
                    ),
                }
        );
    }

    /// <summary>
    /// Deactivates an organisation membership.
    /// </summary>
    /// <param name="organisationId">
    /// The identifier of the organisation that owns the membership.
    /// </param>
    /// <param name="membershipId">
    /// The identifier of the membership to deactivate.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can be used to cancel the operation.
    /// </param>
    /// <returns>
    /// The updated <see cref="OrganisationMembershipDto"/> representing the deactivated membership.
    /// </returns>
    /// <response code="200">
    /// The membership was successfully deactivated.
    /// </response>
    /// <response code="400">
    /// The membership is in an invalid state, or deactivation would leave no eligible champion.
    /// </response>
    /// <response code="403">
    /// The caller is not authorised to deactivate the membership, or the membership is their own.
    /// </response>
    /// <response code="404">
    /// The specified organisation membership could not be found.
    /// </response>
    [HttpPatch(
        "{organisationId:int}/memberships/{membershipId:int}/deactivate",
        Name = nameof(DeactivateMembership)
    )]
    [ProducesResponseType<OrganisationMembershipDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OrganisationMembershipDto>> DeactivateMembership(
        int organisationId,
        int membershipId,
        CancellationToken cancellationToken
    )
    {
        var result = await organisationService.Memberships.DeactivateMembership(
            organisationId,
            membershipId,
            cancellationToken
        );

        return result.Match(
            x => Ok(x),
            x =>
                x.Match<ActionResult<OrganisationMembershipDto>>(
                    notAllowed: _ =>
                        Problem(
                            title: "Not authorised",
                            statusCode: StatusCodes.Status403Forbidden,
                            detail: "The user is not authorised to perform this action."
                        ),
                    notFound: () =>
                        Problem(
                            title: "Membership not found",
                            statusCode: StatusCodes.Status404NotFound,
                            detail: $"Could not find a membership with organisation ID = {organisationId} and membership ID = {membershipId}."
                        ),
                    notAllowedInCurrentState: x =>
                        Problem(
                            title: "Invalid membership state",
                            statusCode: StatusCodes.Status400BadRequest,
                            detail: $"The organisation membership is not in a state that allows this action. Current state [{x.TransitionResult.CurrentState}]"
                        ),
                    cannotDeactivateSelf: _ =>
                        Problem(
                            title: "Not authorised",
                            statusCode: StatusCodes.Status403Forbidden,
                            detail: "You cannot deactivate yourself."
                        ),
                    lastRemainingChampion: _ =>
                        Problem(
                            title: "Last remaining champion",
                            statusCode: StatusCodes.Status400BadRequest,
                            detail: "This action would leave an organisation without a champion user."
                        )
                )
        );
    }

    /// <summary>
    /// Reactivates an organisation membership.
    /// </summary>
    /// <param name="organisationId">
    /// The identifier of the organisation that owns the membership.
    /// </param>
    /// <param name="membershipId">
    /// The identifier of the membership to reactivate.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can be used to cancel the operation.
    /// </param>
    /// <returns>
    /// The updated <see cref="OrganisationMembershipDto"/> representing the reactivated membership.
    /// </returns>
    /// <response code="200">
    /// The membership was successfully reactivated.
    /// </response>
    /// <response code="403">
    /// The caller is not authorised to reactivate the membership.
    /// </response>
    /// <response code="404">
    /// The specified organisation membership could not be found.
    /// </response>
    [HttpPatch(
        "{organisationId:int}/memberships/{membershipId:int}/reactivate",
        Name = nameof(ReactivateMembership)
    )]
    [ProducesResponseType<OrganisationMembershipDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OrganisationMembershipDto>> ReactivateMembership(
        int organisationId,
        int membershipId,
        CancellationToken cancellationToken
    )
    {
        var result = await organisationService.Memberships.ReactivateMembership(
            organisationId,
            membershipId,
            cancellationToken
        );

        return result.Match(
            x => Ok(x),
            x =>
                x.Match<ActionResult<OrganisationMembershipDto>>(
                    notAllowed: _ =>
                        Problem(
                            title: "Not authorised",
                            statusCode: StatusCodes.Status403Forbidden,
                            detail: "The user is not authorised to perform this action."
                        ),
                    notFound: () =>
                        Problem(
                            title: "Membership not found",
                            statusCode: StatusCodes.Status404NotFound,
                            detail: $"Could not find a membership with organisation ID = {organisationId} and membership ID = {membershipId}."
                        ),
                    notAllowedInCurrentState: x =>
                        Problem(
                            title: "Invalid membership state",
                            statusCode: StatusCodes.Status400BadRequest,
                            detail: $"The organisation membership is not in a state that allows this action. Current state [{x.TransitionResult.CurrentState}]"
                        )
                )
        );
    }

    /// <summary>
    /// Updates the role assigned to a user within an organisation membership.
    /// </summary>
    /// <param name="organisationId">
    /// The identifier of the organisation that owns the membership.
    /// </param>
    /// <param name="membershipId">
    /// The identifier of the membership to update.
    /// </param>
    /// <param name="command">
    /// The request containing the new role assignment details.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can be used to cancel the operation.
    /// </param>
    /// <returns>
    /// The updated <see cref="OrganisationMembershipDto"/>.
    /// </returns>
    /// <response code="200">
    /// The membership role was successfully updated.
    /// </response>
    /// <response code="400">
    /// The supplied role is invalid, or the change would leave no eligible champion.
    /// </response>
    /// <response code="403">
    /// The caller is not authorised to update the membership, or the membership is their own.
    /// </response>
    /// <response code="404">
    /// The specified organisation membership could not be found.
    /// </response>
    [HttpPatch(
        "{organisationId:int}/memberships/{membershipId:int}/update-role",
        Name = nameof(UpdateUserRole)
    )]
    [ProducesResponseType<OrganisationMembershipDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OrganisationMembershipDto>> UpdateUserRole(
        int organisationId,
        int membershipId,
        UpdateOrgMembershipUserRoleCommandDto command,
        CancellationToken cancellationToken
    )
    {
        var result = await organisationService.Memberships.UpdateUserRole(
            organisationId,
            membershipId,
            command,
            cancellationToken
        );

        return result.Match<ActionResult<OrganisationMembershipDto>>(
            x => Ok(x),
            x =>
                x switch
                {
                    OrganisationMembershipUpdateUserRoleError.NotFound notFound => NotFound(
                        $"Could not find a membership with organisation ID = {notFound.OrganisationId} and membership ID = {notFound.MembershipId}."
                    ),
                    OrganisationMembershipUpdateUserRoleError.NotAllowed => Problem(
                        title: "Not authorised",
                        statusCode: StatusCodes.Status403Forbidden,
                        detail: "The user is not authorised to perform this action."
                    ),
                    OrganisationMembershipUpdateUserRoleError.CannotChangeOwnRole => Problem(
                        title: "Not authorised",
                        statusCode: StatusCodes.Status403Forbidden,
                        detail: "You cannot change your own role."
                    ),
                    OrganisationMembershipUpdateUserRoleError.CannotManageSuperRole => Problem(
                        title: "Not authorised",
                        statusCode: StatusCodes.Status403Forbidden,
                        detail: "The user is not authorised to perform this action."
                    ),
                    OrganisationMembershipUpdateUserRoleError.LastRemainingChampion => Problem(
                        title: "Last remaining champion",
                        statusCode: StatusCodes.Status400BadRequest,
                        detail: "This action would leave an organisation without a champion user."
                    ),
                    _ => throw new UnreachableException(),
                }
        );
    }

    /// <summary>
    /// Creates a new organisation.
    /// </summary>
    /// <param name="organisation">
    /// The details required to create the organisation.
    /// </param>
    /// <param name="cancellationToken"></param>
    /// <returns>
    /// An <see cref="ActionResult{TValue}"/> containing the created organisation's details if the
    /// operation is successful, or an appropriate HTTP error response if the request fails.
    /// </returns>
    [HttpPost]
    [ProducesResponseType<OrganisationMembershipDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrganisationDetailsDto>> CreateOrganisation(
        CreateOrganisationDto organisation,
        CancellationToken cancellationToken
    )
    {
        var result = await organisationService.CreateOrganisation(organisation, cancellationToken);
        return result.Match<ActionResult<OrganisationDetailsDto>>(
            x => Ok(x),
            x =>
                x switch
                {
                    CreateOrganisationError.OrganisationNameConflict => Conflict(
                        "An organisation with this name already exists."
                    ),
                    CreateOrganisationError.MissingFields => BadRequest(
                        "Some of the data required is missing."
                    ),
                    _ => throw new UnreachableException(),
                }
        );
    }
}
