using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.Common;
using UKPS.Api.WebApi.InternalServices.Authentication;

namespace UKPS.Api.WebApi.Controllers;

/// <summary>
/// Provides endpoints that allow an authenticated user to update their
/// multi-factor authentication (MFA) settings, including initiating the update
/// and verifying the resulting authentication code.
/// </summary>
/// <remarks>
/// All actions on this controller require the caller to be authenticated.
/// </remarks>
[ApiController]
[Route("mfa")]
[Authorize]
public class MultiFactorAuthenticationController : ControllerBase
{
    private readonly IIdentityAdministrationService _authorisationAdministrationService;
    private readonly IAccessTokenProvider _accessTokenProvider;

    private readonly ProblemDetails _invalidMfaSetupCode = new ProblemDetails
    {
        Title = "Invalid multi-factor authentication code.",
        Detail = "The supplied authentication code is invalid or has expired.",
        Status = StatusCodes.Status400BadRequest,
    };

    /// <summary>
    /// Initialises a new instance of the <see cref="MultiFactorAuthenticationController"/> class.
    /// </summary>
    /// <param name="authorisationAdministrationService">
    /// The service responsible for managing authorisation administration operations,
    /// such as user onboarding, setup token validation, and password management.
    /// </param>
    /// <param name="accessTokenProvider">
    /// The provider responsible for generating and issuing access tokens
    /// for authenticated users.
    /// </param>
    public MultiFactorAuthenticationController(
        IIdentityAdministrationService authorisationAdministrationService,
        IAccessTokenProvider accessTokenProvider
    )
    {
        _authorisationAdministrationService = authorisationAdministrationService;
        _accessTokenProvider = accessTokenProvider;
    }

    /// <summary>
    /// Initiates the process of updating the authenticated user's multi-factor authentication settings.
    /// The caller must have just re-authenticated: send the step-up token from
    /// <c>POST /reauthenticate/verify</c> in the <c>X-Step-Up-Token</c> header.
    /// </summary>
    /// <param name="stepUpToken">The step-up token from re-authentication.</param>
    /// <param name="cancellationToken">
    /// A token to monitor for cancellation requests.
    /// </param>
    /// <returns>
    /// An <see cref="ActionResult"/> containing a <see cref="MultiFactorAuthenticationUpdateDto"/>
    /// with the details required to configure multi-factor authentication.
    /// </returns>
    /// <response code="403">
    /// The step-up token is missing, wrong, expired or already used.
    /// </response>
    /// <response code="422">
    /// The authenticator app could not be set up. The step-up token was kept, so retry with it.
    /// </response>
    [HttpPost("update", Name = nameof(InitiateUpdateMultiFactorAuthentication))]
    [ProducesResponseType<MultiFactorAuthenticationUpdateDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult> InitiateUpdateMultiFactorAuthentication(
        [FromHeader(Name = ReauthenticationController.StepUpTokenHeader)] string? stepUpToken,
        CancellationToken cancellationToken
    )
    {
        string accessToken = await _accessTokenProvider.GetAccessTokenAsync();
        InitiateUpdateMultiFactorAuthenticationResult result =
            await _authorisationAdministrationService.InitiateUpdateMultiFactorAuthentication(
                accessToken,
                stepUpToken,
                cancellationToken
            );

        return result.Match<ActionResult>(
            Ok,
            err =>
                err.Match(
                    reauthenticationRequired: _ => ReauthenticationRequired(),
                    setupRejected: _ =>
                        Problem(
                            type: ReauthenticationController.StepUpTokenRetainedProblemType,
                            title: "Authenticator app setup failed.",
                            detail: "The step-up token was kept, so try again.",
                            statusCode: StatusCodes.Status422UnprocessableEntity
                        )
                )
        );
    }

    /// <summary>
    /// Verifies the multi-factor authentication code provided by the authenticated user
    /// to complete the update of their multi-factor authentication settings.
    /// </summary>
    /// <param name="command">
    /// The command containing the multi-factor authentication verification code.
    /// </param>
    /// <param name="cancellationToken">
    /// A token to monitor for cancellation requests.
    /// </param>
    /// <returns>
    /// An <see cref="ActionResult"/> indicating whether the multi-factor authentication
    /// update was successful. Returns <see cref="StatusCodes.Status400BadRequest"/>
    /// if the verification code is invalid, or <see cref="StatusCodes.Status404NotFound"/>
    /// if the requested resource cannot be found.
    /// </returns>
    [HttpPost("verify", Name = nameof(VerifyMultiFactorAuthenticationUpdate))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> VerifyMultiFactorAuthenticationUpdate(
        [FromBody] VerifyMultiFactorAuthenticationUpdateCommand command,
        CancellationToken cancellationToken
    )
    {
        string accessToken = await _accessTokenProvider.GetAccessTokenAsync();
        VerifyMultiFactorAuthenticationUpdateResult result =
            await _authorisationAdministrationService.VerifyMultiFactorAuthenticationUpdate(
                accessToken,
                command,
                cancellationToken
            );

        return result.Match(
            Ok,
            err => err.Match<ActionResult>(invalidCode: _ => BadRequest(_invalidMfaSetupCode))
        );
    }

    /// <summary>
    /// Initiates an update of the phone number used for SMS multi-factor authentication.
    /// The caller must have just re-authenticated: send the step-up token from
    /// <c>POST /reauthenticate/verify</c> in the <c>X-Step-Up-Token</c> header. The token is kept,
    /// so a code can be sent to another number with it, and used up by <c>POST /mfa/sms/verify</c>.
    /// </summary>
    /// <param name="stepUpToken">The step-up token from re-authentication.</param>
    /// <param name="command">The new phone number.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <response code="400">The phone number is invalid. The step-up token was not used.</response>
    /// <response code="403">
    /// The step-up token is missing, wrong, expired or already used.
    /// </response>
    /// <response code="422">
    /// The code could not be sent. The step-up token was kept, so retry with it.
    /// </response>
    /// <response code="429">
    /// Too many codes have been requested. The step-up token was kept.
    /// </response>
    [HttpPost("sms/update", Name = nameof(InitiateUpdateSmsMultiFactorAuthentication))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult> InitiateUpdateSmsMultiFactorAuthentication(
        [FromHeader(Name = ReauthenticationController.StepUpTokenHeader)] string? stepUpToken,
        [FromBody] UpdateSmsMultiFactorAuthenticationCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!PhoneNumberValidator.IsValidSmsNumber(command.PhoneNumber, out string? e164Number))
        {
            return BadRequest("The supplied phone number is invalid.");
        }

        string accessToken = await _accessTokenProvider.GetAccessTokenAsync();
        InitiateSmsMfaUpdateResult result =
            await _authorisationAdministrationService.InitiateUpdateSmsMultiFactorAuthentication(
                accessToken,
                e164Number!,
                stepUpToken,
                cancellationToken
            );

        return result.Match(
            () => (ActionResult)Ok(),
            err =>
                err.Match<ActionResult>(
                    reauthenticationRequired: _ => ReauthenticationRequired(),
                    codeDeliveryFailed: _ =>
                        Problem(
                            type: ReauthenticationController.StepUpTokenRetainedProblemType,
                            title: "We could not request a new security code.",
                            detail: "The step-up token was kept, so try again.",
                            statusCode: StatusCodes.Status422UnprocessableEntity
                        ),
                    tooManyRequests: _ =>
                        Problem(
                            type: ReauthenticationController.StepUpTokenRetainedProblemType,
                            title: "Too many requests.",
                            detail: "Too many security codes have been requested. Try again later.",
                            statusCode: StatusCodes.Status429TooManyRequests
                        )
                )
        );
    }

    /// <summary>
    /// Sends a new verification code to the phone number awaiting confirmation.
    /// </summary>
    [HttpPost("sms/verify/resend", Name = nameof(ResendUpdateSmsMultiFactorAuthenticationCode))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult> ResendUpdateSmsMultiFactorAuthenticationCode(
        CancellationToken cancellationToken
    )
    {
        string accessToken = await _accessTokenProvider.GetAccessTokenAsync();
        var result =
            await _authorisationAdministrationService.ResendSmsMultiFactorAuthenticationCode(
                accessToken,
                cancellationToken
            );

        return result.Match(
            () => (ActionResult)Ok(),
            err =>
                err.Match<ActionResult>(
                    _ => BadRequest("We could not request a new security code."),
                    _ => StatusCode(StatusCodes.Status429TooManyRequests)
                )
        );
    }

    /// <summary>
    /// Verifies an update of the phone number used for SMS multi-factor authentication.
    /// Send the step-up token used to start the update in the <c>X-Step-Up-Token</c> header.
    /// </summary>
    /// <param name="stepUpToken">The step-up token from re-authentication.</param>
    /// <param name="command">The code sent to the new phone number.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <response code="400">
    /// The code is invalid or has expired. The step-up token was kept, so retry with it.
    /// </response>
    /// <response code="403">
    /// The step-up token is missing, wrong, expired or already used.
    /// </response>
    /// <response code="429">
    /// Too many attempts. The step-up token was kept.
    /// </response>
    [HttpPost("sms/verify", Name = nameof(VerifyUpdateSmsMultiFactorAuthentication))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult> VerifyUpdateSmsMultiFactorAuthentication(
        [FromHeader(Name = ReauthenticationController.StepUpTokenHeader)] string? stepUpToken,
        [FromBody] VerifySmsMultiFactorAuthenticationUpdateCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        string accessToken = await _accessTokenProvider.GetAccessTokenAsync();
        VerifySmsMfaUpdateResult result =
            await _authorisationAdministrationService.VerifyUpdateSmsMultiFactorAuthentication(
                accessToken,
                command.Code,
                stepUpToken,
                cancellationToken
            );

        return result.Match(
            () => (ActionResult)Ok(),
            err =>
                err.Match<ActionResult>(
                    reauthenticationRequired: _ => ReauthenticationRequired(),
                    invalidCode: _ =>
                        Problem(
                            type: ReauthenticationController.StepUpTokenRetainedProblemType,
                            title: _invalidMfaSetupCode.Title,
                            detail: _invalidMfaSetupCode.Detail,
                            statusCode: StatusCodes.Status400BadRequest
                        ),
                    tooManyRequests: _ =>
                        Problem(
                            type: ReauthenticationController.StepUpTokenRetainedProblemType,
                            title: "Too many requests.",
                            detail: "Too many attempts. Try again later.",
                            statusCode: StatusCodes.Status429TooManyRequests
                        )
                )
        );
    }

    private ObjectResult ReauthenticationRequired() =>
        Problem(
            type: ReauthenticationController.ReauthenticationRequiredProblemType,
            title: "Re-authentication required.",
            detail: "Confirm your password and authentication code, then try again.",
            statusCode: StatusCodes.Status403Forbidden
        );
}
