using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.Users;
using UKPS.Api.Application.Users.Dtos;
using UKPS.Api.Application.Users.Errors;
using UKPS.Api.WebApi.CustomResponses;

namespace UKPS.Api.WebApi.Controllers;

/// <summary>
/// Provides endpoints for creating new user accounts and managing the user
/// onboarding process.
/// </summary>
[ApiController]
[Authorize]
[Route("users")]
public class UserCreationController(IUserAdministrationService userAdministrationService)
    : ControllerBase
{
    /// <summary>
    /// Creates a new user account and initiates the onboarding process.
    /// </summary>
    /// <param name="command">
    /// The details of the user to onboard.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can be used to cancel the operation.
    /// </param>
    /// <returns>
    /// An <see cref="ActionResult"/> indicating the outcome of the operation.
    /// Returns <see cref="CreatedResult"/> containing the new user's identifier
    /// if the user was successfully onboarded, or a forbidden response if the
    /// current user is not permitted to onboard users.
    /// </returns>
    /// <response code="201">
    /// The user was successfully onboarded. The response contains the
    /// identifier of the newly created user.
    /// </response>
    /// <response code="400">
    /// The request was invalid.
    /// </response>
    /// <response code="403">
    /// The current user does not have permission to onboard users.
    /// </response>
    /// <response code="409">
    /// A user with the supplied username already exists, or the email address
    /// already belongs to a user in the specified organisation.
    /// </response>
    [HttpPost("onboard")]
    [ProducesResponseType<OnboardedUserDto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OnboardedUserDto>> OnboardUser(
        [FromBody] OnboardUserCommandDto command,
        CancellationToken cancellationToken
    )
    {
        Result<int, OnboardUserError> result = await userAdministrationService.OnboardUser(
            command,
            cancellationToken
        );
        return result.Match(
            userId =>
                Created(
                    new Uri($"/users/{userId}/organisations/{command.OrganisationId}"),
                    new OnboardedUserDto { UserId = userId }
                ),
            err =>
                err.Match<ActionResult<OnboardedUserDto>>(
                    usernameAlreadyExists: _ =>
                        Conflict("A user with the specified username already exists."),
                    invalidOrganisation: _ =>
                        BadRequest("The specified organisation does not exist."),
                    notAllowed: _ =>
                        Problem(
                            title: "Forbidden",
                            detail: "You do not have permission to perform this action.",
                            statusCode: StatusCodes.Status403Forbidden
                        ),
                    userAlreadyInOrganisation: _ =>
                        Problem(
                            title: "User already in organisation",
                            detail: "This email address already belongs to a user in your organisation.",
                            statusCode: StatusCodes.Status409Conflict
                        )
                )
        );
    }

    /// <summary>
    /// Resends the onboarding email to a user who has not yet set up their account. A new setup
    /// link is issued, so any previously sent link stops working.
    /// </summary>
    /// <param name="userId">The unique identifier of the user to resend the email to.</param>
    /// <param name="organisationId">The organisation the resend is being made on behalf of.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>An empty 200 response when the onboarding email has been resent.</returns>
    /// <response code="200">The onboarding email was resent.</response>
    /// <response code="404">The user does not exist in this organisation or is not accessible to the caller (ADR-004).</response>
    /// <response code="409">
    /// The user's account setup is not pending (code <c>SetupNotPending</c>), or the organisation
    /// is not the caller's selected organisation (code <c>SelectedOrganisationMismatch</c>).
    /// </response>
    /// <response code="503">
    /// The email was not sent. The previous setup link no longer works, so the request should be retried.
    /// </response>
    [HttpPost(
        "{userId:int}/organisations/{organisationId:int}/onboarding-email/resend",
        Name = nameof(ResendOnboardingEmail)
    )]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult> ResendOnboardingEmail(
        [FromRoute] int userId,
        [FromRoute] int organisationId,
        CancellationToken cancellationToken
    )
    {
        Result<ResendOnboardingEmailError> result =
            await userAdministrationService.ResendOnboardingEmail(
                new ResendOnboardingEmailCommandDto
                {
                    UserId = userId,
                    OrganisationId = organisationId,
                },
                cancellationToken
            );

        return result.Match<ActionResult>(
            Ok,
            err =>
                err.Match<ActionResult>(
                    // Conceal inaccessible users using the same response as missing users (ADR-004).
                    notAllowed: _ => UserNotFound(),
                    userNotFound: _ => UserNotFound(),
                    setupNotPending: _ =>
                        this.ConflictProblem(
                            "SetupNotPending",
                            "This user's account setup is not pending.",
                            title: "Setup not pending"
                        ),
                    emailNotSent: _ =>
                        Problem(
                            title: "Email not sent",
                            detail: "The onboarding email could not be sent. Please try again.",
                            statusCode: StatusCodes.Status503ServiceUnavailable
                        )
                )
        );
    }

    private ObjectResult UserNotFound() =>
        this.NotFoundProblem("The specified user could not be found.");
}
