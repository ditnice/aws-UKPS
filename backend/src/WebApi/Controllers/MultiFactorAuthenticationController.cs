using Amazon.CognitoIdentityProvider;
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
    private readonly IReauthenticationService _reauthenticationService;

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
    /// <param name="reauthenticationService">
    /// The service that checks the step-up token sent with a change of MFA method.
    /// </param>
    public MultiFactorAuthenticationController(
        IIdentityAdministrationService authorisationAdministrationService,
        IAccessTokenProvider accessTokenProvider,
        IReauthenticationService reauthenticationService
    )
    {
        _authorisationAdministrationService = authorisationAdministrationService;
        _accessTokenProvider = accessTokenProvider;
        _reauthenticationService = reauthenticationService;
    }

    /// <summary>
    /// Initiates the process of updating the authenticated user's multi-factor authentication settings.
    /// The user must have just re-authenticated: send the step-up token from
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
    /// <response code="200">The details required to configure the authenticator app.</response>
    /// <response code="403">The step-up token is missing, wrong, expired or already used.</response>
    /// <response code="500">Cognito failed. The step-up token is not used up.</response>
    [HttpPost("update", Name = nameof(InitiateUpdateMultiFactorAuthentication))]
    [ProducesResponseType<MultiFactorAuthenticationUpdateDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult> InitiateUpdateMultiFactorAuthentication(
        [FromHeader(Name = ReauthenticationController.StepUpTokenHeader)] string? stepUpToken,
        CancellationToken cancellationToken
    )
    {
        if (
            await _reauthenticationService.TryConsumeStepUpToken(stepUpToken, cancellationToken)
            is not { } consumed
        )
        {
            return ReauthenticationRequired();
        }

        string accessToken = await _accessTokenProvider.GetAccessTokenAsync();
        InitiateUpdateMultiFactorAuthenticationResult result;
        try
        {
            result =
                await _authorisationAdministrationService.InitiateUpdateMultiFactorAuthentication(
                    accessToken,
                    cancellationToken
                );
        }
        catch
        {
            // Nothing was changed, so the user may retry without re-authenticating.
            await _reauthenticationService.RestoreStepUpToken(consumed);
            throw;
        }

        return Ok(result);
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
    /// The user must have just re-authenticated: send the step-up token from
    /// <c>POST /reauthenticate/verify</c> in the <c>X-Step-Up-Token</c> header.
    /// </summary>
    /// <remarks>
    /// The new number only replaces the old one once it is verified through
    /// <c>POST /mfa/sms/verify</c>, so the step-up token stays usable until then: the user can
    /// correct a mistyped number without re-authenticating.
    /// </remarks>
    /// <response code="200">A verification code was sent to the new phone number.</response>
    /// <response code="400">The phone number is invalid, or Cognito refused it.</response>
    /// <response code="403">The step-up token is missing, wrong, expired or already used.</response>
    /// <response code="429">Too many requests were made.</response>
    [HttpPost("sms/update", Name = nameof(InitiateUpdateSmsMultiFactorAuthentication))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult> InitiateUpdateSmsMultiFactorAuthentication(
        [FromHeader(Name = ReauthenticationController.StepUpTokenHeader)] string? stepUpToken,
        [FromBody] UpdateSmsMultiFactorAuthenticationCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        // Checked before the step-up token, so a mistyped number does not use it up.
        if (!PhoneNumberValidator.IsValidSmsNumber(command.PhoneNumber, out string? e164Number))
        {
            return BadRequest("The supplied phone number is invalid.");
        }

        if (
            await _reauthenticationService.TryConsumeStepUpToken(stepUpToken, cancellationToken)
            is not { } consumed
        )
        {
            return ReauthenticationRequired();
        }

        SendSmsVerificationCodeResult result;
        try
        {
            string accessToken = await _accessTokenProvider.GetAccessTokenAsync();
            result =
                await _authorisationAdministrationService.InitiateUpdateSmsMultiFactorAuthentication(
                    accessToken,
                    e164Number!,
                    cancellationToken
                );
        }
        finally
        {
            // Restored whatever the outcome: the pool keeps the old number until the new one is
            // verified, so this only leaves a change pending. Verifying uses the token up.
            await _reauthenticationService.RestoreStepUpToken(consumed);
        }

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
    /// On success the step-up token that authorised the change is used up.
    /// </summary>
    [HttpPost("sms/verify", Name = nameof(VerifyUpdateSmsMultiFactorAuthentication))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> VerifyUpdateSmsMultiFactorAuthentication(
        [FromBody] VerifySmsMultiFactorAuthenticationUpdateCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        string accessToken = await _accessTokenProvider.GetAccessTokenAsync();
        try
        {
            await _authorisationAdministrationService.VerifyUpdateSmsMultiFactorAuthentication(
                accessToken,
                command.Code,
                cancellationToken
            );
        }
        catch (AmazonCognitoIdentityProviderException)
        {
            return BadRequest(_invalidMfaSetupCode);
        }

        await _reauthenticationService.ClearStepUpToken();
        return Ok();
    }

    private ObjectResult ReauthenticationRequired() =>
        Problem(
            type: ReauthenticationController.ReauthenticationRequiredProblemType,
            title: "Re-authentication required.",
            detail: "Confirm your password and authentication code, then try again.",
            statusCode: StatusCodes.Status403Forbidden
        );
}
