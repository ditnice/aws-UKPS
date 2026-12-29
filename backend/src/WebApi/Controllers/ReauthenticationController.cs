using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.Authentication.Dtos;

namespace UKPS.Api.WebApi.Controllers;

/// <summary>
/// Lets the signed-in user prove both factors again (password, then a code from their current
/// MFA method) before a sensitive change. Success returns a short-lived, single-use step-up token
/// to send in the <c>X-Step-Up-Token</c> header of the protected request.
/// </summary>
/// <remarks>
/// All actions on this controller require the caller to be authenticated. Re-authenticating does
/// not change the caller's session.
/// </remarks>
[ApiController]
[Route("reauthenticate")]
[Authorize]
public class ReauthenticationController : ControllerBase
{
    /// <summary>
    /// The request header in which protected endpoints expect the step-up token.
    /// </summary>
    public const string StepUpTokenHeader = "X-Step-Up-Token";

    /// <summary>
    /// The <c>ProblemDetails.Type</c> of the 403 a protected endpoint returns when the
    /// step-up token is missing, wrong, expired or already used. The frontend tells this
    /// apart from any other 403 by it.
    /// </summary>
    public const string ReauthenticationRequiredProblemType =
        "urn:ukps:problem:reauthentication-required";

    /// <summary>
    /// The <c>ProblemDetails.Type</c> a protected endpoint returns when it failed but restored
    /// the step-up token, so the frontend keeps it and the user can retry without re-authenticating.
    /// </summary>
    public const string StepUpTokenRetainedProblemType = "urn:ukps:problem:step-up-token-retained";

    private readonly IReauthenticationService _reauthenticationService;

    /// <summary>
    /// Initialises a new instance of the <see cref="ReauthenticationController"/> class.
    /// </summary>
    /// <param name="reauthenticationService">The service that performs re-authentication.</param>
    public ReauthenticationController(IReauthenticationService reauthenticationService)
    {
        _reauthenticationService = reauthenticationService;
    }

    /// <summary>
    /// Checks the signed-in user's password and starts a challenge against their current MFA
    /// method. For SMS users, this sends the code.
    /// </summary>
    /// <response code="200">
    /// The password was correct. The body names the MFA challenge and the session to answer it with.
    /// </response>
    /// <response code="400">The password is incorrect.</response>
    /// <response code="403">The user has no MFA method, so cannot re-authenticate.</response>
    /// <response code="429">Too many requests were made.</response>
    [HttpPost(Name = nameof(StartReauthentication))]
    [ProducesResponseType<ReauthenticationChallengeDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult> StartReauthentication(
        [FromBody] StartReauthenticationCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        StartReauthenticationResult result = await _reauthenticationService.Start(
            command,
            cancellationToken
        );

        return result.Match(
            Ok,
            err =>
                err.Match(
                    incorrectPassword: _ =>
                        ValidationProblem(
                            new ValidationProblemDetails(
                                new Dictionary<string, string[]>(StringComparer.Ordinal)
                                {
                                    [nameof(command.Password)] = ["The password is incorrect"],
                                }
                            )
                            {
                                Title = "Incorrect password",
                                Status = StatusCodes.Status400BadRequest,
                            }
                        ),
                    multiFactorAuthenticationNotConfigured: _ =>
                        Problem(
                            title: "Multi-factor authentication not configured.",
                            detail: "Re-authentication needs a multi-factor authentication method, and none is set up.",
                            statusCode: StatusCodes.Status403Forbidden
                        ),
                    tooManyRequests: _ => TooManyRequests()
                )
        );
    }

    /// <summary>
    /// Answers the MFA challenge started by <see cref="StartReauthentication"/>.
    /// </summary>
    /// <response code="200">The code was right. The body holds the step-up token.</response>
    /// <response code="400">
    /// The code is wrong, or the session has expired or run out of attempts. After repeated
    /// failures, start again from the password.
    /// </response>
    /// <response code="429">Too many requests were made.</response>
    [HttpPost("verify", Name = nameof(CompleteReauthentication))]
    [ProducesResponseType<StepUpTokenDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult> CompleteReauthentication(
        [FromBody] CompleteReauthenticationCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        CompleteReauthenticationResult result = await _reauthenticationService.Complete(
            command,
            cancellationToken
        );

        return result.Match(
            Ok,
            err =>
                err.Match(
                    invalidCode: _ =>
                        ValidationProblem(
                            new ValidationProblemDetails(
                                new Dictionary<string, string[]>(StringComparer.Ordinal)
                                {
                                    [nameof(command.Code)] =
                                    [
                                        "The supplied authentication code is invalid or has expired",
                                    ],
                                }
                            )
                            {
                                Title = "Invalid multi-factor authentication code.",
                                Status = StatusCodes.Status400BadRequest,
                            }
                        ),
                    tooManyRequests: _ => TooManyRequests()
                )
        );
    }

    /// <summary>
    /// Checks the caller's step-up token without using it up, so a protected page can be refused
    /// before it is shown. The protected request must still send the token.
    /// </summary>
    /// <response code="204">The step-up token is valid.</response>
    /// <response code="403">
    /// The step-up token is missing, wrong, expired, revoked or already used.
    /// </response>
    [HttpGet("step-up-token", Name = nameof(ValidateStepUpToken))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult> ValidateStepUpToken(
        [FromHeader(Name = StepUpTokenHeader)] string? stepUpToken,
        CancellationToken cancellationToken
    ) =>
        await _reauthenticationService.IsStepUpTokenValid(stepUpToken, cancellationToken)
            ? NoContent()
            : Problem(
                type: ReauthenticationRequiredProblemType,
                title: "Re-authentication required.",
                detail: "Confirm your password and authentication code, then try again.",
                statusCode: StatusCodes.Status403Forbidden
            );

    private ObjectResult TooManyRequests() =>
        Problem(
            title: "Too many requests",
            detail: "Too many re-authentication attempts have been made. Please try again later.",
            statusCode: StatusCodes.Status429TooManyRequests
        );
}
