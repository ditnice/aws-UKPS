using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.WebApi.CustomResponses;
using SetupSmsMfaResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.SmsMultiFactorAuthenticationSetupDto,
    UKPS.Api.Application.Authentication.Errors.SetupSmsMfaError
>;
using SetupUserResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.MultiFactorAuthenticationSetupDto,
    UKPS.Api.Application.Authentication.Errors.UserSetupError
>;
using VerifyMultiFactorAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.Authentication.Errors.VerifyMultiFactorAuthenticationError
>;
using VerifySmsMultiFactorAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.Authentication.Errors.VerifyMultiFactorAuthenticationError
>;

namespace UKPS.Api.WebApi.Controllers;

/// <summary>
/// Provides API endpoints for authenticating users.
/// </summary>
/// <remarks>
/// This controller handles user login requests and issues authentication
/// credentials when valid credentials are provided.
/// </remarks>
[ApiController]
[Route("auth")]
public class AuthenticationController : ControllerBase
{
    private const string CsrfHeaderName = "X-CSRF-Token";

    private const string RootCookiePath = AuthenticationCookies.RootCookiePath;
    private const string AuthCookiePath = AuthenticationCookies.AuthCookiePath;

    private readonly TimeSpan _accessTokenValidity = TimeSpan.FromMinutes(15);
    private readonly TimeSpan _accessTokenRefreshThreshold = TimeSpan.FromMinutes(5);
    private readonly TimeSpan _refreshTokenValidity = TimeSpan.FromHours(8);

    private readonly ILoginService _loginService;
    private readonly IIdentityAdministrationService _authorisationAdministrationService;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ProblemDetails _setupTokenExpiredDetails = new ProblemDetails
    {
        Title = "Setup token has expired.",
        Detail =
            "The setup token has expired and can no longer be used. Request a new setup token and try again.",
        Status = StatusCodes.Status410Gone,
    };
    private readonly ProblemDetails _setupTokenNotFound = new ProblemDetails
    {
        Title = "Setup token not found.",
        Detail = "The supplied setup token does not exist.",
        Status = StatusCodes.Status404NotFound,
    };
    private readonly ProblemDetails _setupTokenConsumed = new ProblemDetails
    {
        Title = "Setup token has already been used.",
        Detail = "The setup token has already been consumed and cannot be used again.",
        Status = StatusCodes.Status409Conflict,
    };
    private readonly ProblemDetails _setupTokenResendLimitReached = new ProblemDetails
    {
        Title = "Setup link resend limit reached.",
        Detail =
            "You have requested too many new setup links for this account. Contact UKPS support for help.",
        Status = StatusCodes.Status403Forbidden,
    };
    private readonly ProblemDetails _resendSetupTokenInvalidRequest = new ProblemDetails
    {
        Title = "Invalid resend request.",
        Detail = "Exactly one of setupToken or correlationId must be supplied.",
        Status = StatusCodes.Status400BadRequest,
    };
    private readonly ProblemDetails _csrfValidationFailed = new ProblemDetails
    {
        Title = "CSRF validation failed",
        Detail =
            "The request could not be authenticated because the CSRF token was missing or invalid.",
        Status = StatusCodes.Status401Unauthorized,
    };
    private readonly ProblemDetails _phoneNumberAlreadyVerified = new ProblemDetails
    {
        Type = "phone-number-already-verified",
        Title = "Phone number already verified.",
        Detail = "The user already has a verified phone number.",
        Status = StatusCodes.Status409Conflict,
    };
    private readonly ProblemDetails _mfaSetupAlreadyCompleted = new ProblemDetails
    {
        Type = "mfa-setup-already-completed",
        Title = "Setup already completed.",
        Detail = "The user has already completed setup.",
        Status = StatusCodes.Status409Conflict,
    };
    private readonly ProblemDetails _invalidMfaSetupCode = new ProblemDetails
    {
        Title = "Invalid multi-factor authentication code.",
        Detail = "The supplied authentication code is invalid or has expired.",
        Status = StatusCodes.Status400BadRequest,
    };

    /// <summary>
    /// Initialises a new instance of the <see cref="AuthenticationController"/> class.
    /// </summary>
    /// <param name="loginService">
    /// The service responsible for handling login and associated requests.
    /// </param>
    /// <param name="authorisationAdministrationService">
    /// The service responsible for managing authorisation administration operations,
    /// such as user onboarding, setup token validation, and password management.
    /// </param>
    /// <param name="dateTimeProvider">
    /// The provider used to obtain the current date and time, allowing time-dependent
    /// logic (such as token expiry) to be abstracted and tested.
    /// </param>
    public AuthenticationController(
        ILoginService loginService,
        IIdentityAdministrationService authorisationAdministrationService,
        IDateTimeProvider dateTimeProvider
    )
    {
        _loginService = loginService;
        _authorisationAdministrationService = authorisationAdministrationService;
        _dateTimeProvider = dateTimeProvider;
    }

    /// <summary>
    /// Authenticates a user and creates an authentication session.
    /// </summary>
    /// <param name="request">
    /// The login credentials supplied by the user.
    /// </param>
    /// <param name="cancellationToken">
    /// A token to monitor for cancellation requests.
    /// </param>
    /// <returns>
    /// An <see cref="OkResult"/> when authentication succeeds, or an
    /// <see cref="UnauthorizedResult"/> when the supplied credentials are invalid.
    /// </returns>
    /// <response code="200">
    /// The user was successfully authenticated and an authentication cookie was created.
    /// </response>
    /// <response code="400">
    /// The supplied request was invalid.
    /// </response>
    /// <response code="401">
    /// The supplied credentials were invalid.
    /// </response>
    [HttpPost("login", Name = nameof(Login))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<AuthenticationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<AuthenticationProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken
    )
    {
        return (await _loginService.Login(request, cancellationToken)).Match(
            HandleLoginSuccess,
            HandleLoginError
        );
    }

    /// <summary>
    /// Refreshes the authentication tokens using the supplied refresh token.
    /// </summary>
    /// <remarks>
    /// The CSRF token must be supplied in the <c> X-CSRF-Token </c> request header.
    /// The value of this header must match the <c> csrf_token </c> cookie sent with the request.
    /// A refused refresh returns a <c> code </c> saying why. Only <c> RefreshCredentialsRejected </c>
    /// means the session has ended; a 503 or any other response means it may still be valid.
    /// </remarks>
    /// <param name="cancellationToken">A token used to cancel the asynchronous operation.</param>
    /// <returns>
    /// An <see cref="ActionResult"/> containing one of the following responses:
    /// <list type="bullet">
    /// <item>
    /// <description>
    /// <see cref="StatusCodes.Status200OK"/> when the refresh token is valid and new authentication
    /// credentials have been successfully issued.
    /// </description>
    /// </item>
    /// <item>
    /// <description>
    /// <see cref="StatusCodes.Status401Unauthorized"/> with code
    /// <see cref="RefreshFailCode.CsrfValidationFailed"/> when the CSRF token is missing or invalid,
    /// or <see cref="RefreshFailCode.RefreshCredentialsRejected"/> when the refresh token is
    /// missing, expired, revoked or reused.
    /// </description>
    /// </item>
    /// <item>
    /// <description>
    /// <see cref="StatusCodes.Status503ServiceUnavailable"/> when the refresh could not be
    /// completed for another reason, such as an identity provider outage.
    /// </description>
    /// </item>
    /// </list>
    /// </returns>
    /// <response code="200">The refresh token was successfully exchanged for new authentication credentials.</response>
    /// <response code="401">The CSRF check failed, or the refresh credentials were rejected; see the code.</response>
    /// <response code="503">The refresh could not be completed. The session may still be valid.</response>
    [HttpPost("refresh", Name = nameof(RefreshToken))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<RefreshProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<RefreshProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult> RefreshToken(CancellationToken cancellationToken)
    {
        if (!PassesCsrfValidation())
        {
            return Unauthorized(RefreshProblemDetails.CsrfValidationFailed());
        }
        var command = new RefreshAuthenticationTokenCommand
        {
            RefreshToken = Request.Cookies[AuthenticationCookies.RefreshCookieName] ?? string.Empty,
        };
        return (await _loginService.RefreshAuthenticationToken(command, cancellationToken)).Match(
            HandleLoginSuccess,
            error =>
                error.Match<ActionResult>(
                    credentialsRejected: () =>
                        Unauthorized(RefreshProblemDetails.RefreshCredentialsRejected()),
                    unavailable: () =>
                        StatusCode(
                            StatusCodes.Status503ServiceUnavailable,
                            RefreshProblemDetails.Unavailable()
                        )
                )
        );
    }

    /// <summary>
    /// Ends the current authentication session and clears authentication cookies.
    /// </summary>
    /// <param name="cancellationToken">A token used to cancel the asynchronous operation.</param>
    /// <returns>
    /// An <see cref="OkResult"/> when sign-out completes, or an unauthorized response when CSRF validation fails.
    /// </returns>
    /// <response code="200">The user was signed out and authentication cookies were cleared.</response>
    /// <response code="401">The CSRF token was missing or invalid.</response>
    [HttpPost("sign-out", Name = nameof(SignOut))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult> SignOut(CancellationToken cancellationToken)
    {
        if (!PassesCsrfValidation())
        {
            return Unauthorized(_csrfValidationFailed);
        }

        ClearAuthenticationCookies();
        await _loginService.SignOut(
            Request.Cookies[AuthenticationCookies.RefreshCookieName] ?? string.Empty,
            cancellationToken
        );

        return Ok();
    }

    /// <summary>
    /// Completes a multi-factor authentication challenge for an existing authentication session.
    /// </summary>
    /// <param name="command">
    /// The authentication session identifier and multi-factor authentication code
    /// required to complete the authentication challenge.
    /// </param>
    /// <param name="cancellationToken">
    /// A token to monitor for cancellation requests.
    /// </param>
    /// <returns>
    /// An <see cref="OkResult"/> when the multi-factor authentication challenge is
    /// successfully completed, or an <see cref="UnauthorizedResult"/> when the
    /// authentication session or verification code is invalid.
    /// </returns>
    /// <response code="200">
    /// The multi-factor authentication challenge was successfully completed and an
    /// authentication cookie was created.
    /// </response>
    /// <response code="400">
    /// The supplied request was invalid.
    /// </response>
    /// <response code="401">
    /// The authentication session or verification code was invalid.
    /// </response>
    [HttpPost("mfa", Name = nameof(RespondToMultiFactorAuthenticationChallenge))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<AuthenticationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<AuthenticationProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult> RespondToMultiFactorAuthenticationChallenge(
        [FromBody] RespondToMultiFactorAuthenticationChallengeCommand command,
        CancellationToken cancellationToken
    )
    {
        return (
            await _loginService.RespondToMultiFactorAuthenticationChallenge(
                command,
                cancellationToken
            )
        ).Match(HandleLoginSuccess, HandleLoginError);
    }

    /// <summary>
    /// Completes authenticator app setup for a user who was asked to set up multi-factor
    /// authentication when signing in.
    /// </summary>
    /// <param name="command">
    /// The authentication session returned with the setup challenge and the code from the
    /// user's authenticator app.
    /// </param>
    /// <param name="cancellationToken">
    /// A token to monitor for cancellation requests.
    /// </param>
    /// <returns>
    /// An <see cref="OkResult"/> when setup is completed, or an
    /// <see cref="UnauthorizedResult"/> when the authentication session or code is invalid.
    /// </returns>
    /// <response code="200">
    /// Multi-factor authentication was set up and an authentication cookie was created.
    /// </response>
    /// <response code="400">
    /// The supplied request was invalid.
    /// </response>
    /// <response code="401">
    /// The code was invalid, or the authentication session has expired, in which case the
    /// response code is <see cref="AuthenticationFailCode.AuthenticationSessionExpired"/>.
    /// </response>
    [HttpPost("mfa-setup", Name = nameof(RespondToMultiFactorAuthenticationSetupChallenge))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<AuthenticationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<AuthenticationProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult> RespondToMultiFactorAuthenticationSetupChallenge(
        [FromBody] RespondToMultiFactorAuthenticationSetupChallengeCommand command,
        CancellationToken cancellationToken
    )
    {
        return (
            await _loginService.RespondToMultiFactorAuthenticationSetupChallenge(
                command,
                cancellationToken
            )
        ).Match(HandleLoginSuccess, HandleLoginError);
    }

    /// <summary>
    /// Sets up SMS multi-factor authentication for a user.
    /// </summary>
    /// <param name="command"></param>
    /// <param name="cancellationToken"></param>
    /// <returns>
    ///
    /// </returns>
    [HttpPost("setup-sms-mfa", Name = nameof(SetupSmsMfa))]
    [ProducesResponseType(typeof(SmsMultiFactorAuthenticationSetupDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status410Gone)]
    public async Task<ActionResult<SmsMultiFactorAuthenticationSetupDto>> SetupSmsMfa(
        [FromBody] SetupSmsMfaCommand command,
        CancellationToken cancellationToken
    )
    {
        SetupSmsMfaResult result = await _authorisationAdministrationService.SetupSmsMfa(
            command,
            cancellationToken
        );

        return result.Match(
            dto => Ok(dto),
            err =>
                err.Match<ActionResult>(
                    invalidPhoneNumber: () => BadRequest("The supplied phone number is invalid."),
                    doesNotExist: () => NotFound(),
                    expired: () => StatusCode(StatusCodes.Status410Gone, _setupTokenExpiredDetails),
                    unauthorised: () => Unauthorized(),
                    alreadyCompleted: () => Conflict(_mfaSetupAlreadyCompleted),
                    tooManyAttempts: () => StatusCode(StatusCodes.Status429TooManyRequests),
                    tooSoon: () => StatusCode(StatusCodes.Status429TooManyRequests),
                    concurrentRequest: () => Conflict(),
                    phoneNumberAlreadyVerified: () => Conflict(_phoneNumberAlreadyVerified)
                )
        );
    }

    /// <summary>
    /// Verifies the user's SMS multi-factor authentication setup by validating the provided authentication code.
    /// </summary>
    /// <param name="command"></param>
    /// <param name="cancellationToken"></param>
    /// <returns>
    ///
    /// </returns>
    [HttpPost("verify-sms-mfa", Name = nameof(VerifySmsMultiFactorAuthentication))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> VerifySmsMultiFactorAuthentication(
        [FromBody] VerifySmsMultiFactorAuthenticationCommand command,
        CancellationToken cancellationToken
    )
    {
        VerifySmsMultiFactorAuthenticationResult result =
            await _authorisationAdministrationService.VerifySmsMultiFactorAuthentication(
                command,
                cancellationToken
            );

        return result.Match(
            HandleLoginSuccess,
            err =>
                err.Match<ActionResult>(
                    invalidCode: _ =>
                        BadRequest(
                            new ProblemDetails
                            {
                                Title = "Invalid multi-factor authentication code.",
                                Detail =
                                    "The supplied authentication code is invalid or has expired.",
                                Status = StatusCodes.Status400BadRequest,
                            }
                        ),
                    doesNotExist: _ => NotFound(),
                    alreadyCompleted: _ => Conflict(),
                    expired: _ => StatusCode(StatusCodes.Status410Gone, _setupTokenExpiredDetails),
                    sessionExpired: _ => Unauthorized(),
                    rateLimited: _ => StatusCode(StatusCodes.Status429TooManyRequests)
                )
        );
    }

    /// <summary>
    /// Validates whether a user setup token is valid and can be used to complete the user setup process.
    /// </summary>
    /// <param name="setupToken">
    /// The unique identifier of the setup token to validate.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can be used to cancel the asynchronous operation.
    /// </param>
    /// <returns>
    /// <see cref="OkResult"/> if the setup token is valid.
    /// Returns an <see cref="ObjectResult"/> with status 410 if the setup token has expired.
    /// Returns an <see cref="ObjectResult"/> with status 409 if the setup token has already been consumed.
    /// Returns <see cref="NotFoundObjectResult"/> if the specified setup token does not exist.
    /// </returns>
    /// <response code="200">
    /// The setup token is valid and can be used.
    /// </response>
    /// <response code="400">
    /// The <paramref name="setupToken"/> query parameter was missing or was not a valid GUID.
    /// </response>
    /// <response code="404">
    /// The specified setup token does not exist.
    /// </response>
    /// <response code="409">
    /// The setup token has already been consumed.
    /// </response>
    /// <response code="410">
    /// The setup token has expired.
    /// </response>
    [HttpGet("validate-setup-token", Name = nameof(ValidateSetupToken))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status410Gone)]
    public async Task<ActionResult> ValidateSetupToken(
        [Required] Guid setupToken,
        CancellationToken cancellationToken
    )
    {
        Result<SetupTokenValidationError> result =
            await _authorisationAdministrationService.Validate(setupToken, cancellationToken);

        return result.Match(
            Ok,
            err =>
                err.Match<ActionResult>(
                    expired: _ => StatusCode(StatusCodes.Status410Gone, _setupTokenExpiredDetails),
                    doesNotExist: _ => NotFound(_setupTokenNotFound),
                    consumed: _ => Conflict(_setupTokenConsumed)
                )
        );
    }

    /// <summary>
    /// Reissues an expired setup token and emails a new setup link to the user's
    /// registered email address.
    /// </summary>
    /// <param name="command">
    /// The command containing the expired setup token to reissue.
    /// </param>
    /// <param name="cancellationToken">
    /// A token to monitor for cancellation requests.
    /// </param>
    /// <returns>
    /// An <see cref="ActionResult"/> indicating whether a new setup link was sent.
    /// </returns>
    /// <response code="200">
    /// A new setup link was generated and emailed to the user's registered email address.
    /// The response body contains the correlation id for the new setup token.
    /// </response>
    /// <response code="400">
    /// The request body was missing or malformed, or did not supply exactly one of
    /// a setup token or a correlation id.
    /// </response>
    /// <response code="403">
    /// The setup token has already been resent the maximum number of times.
    /// </response>
    /// <response code="404">
    /// The specified setup token or correlation id does not exist.
    /// </response>
    /// <response code="409">
    /// The setup token has already been consumed.
    /// </response>
    [HttpPost("resend-setup-token", Name = nameof(ResendSetupToken))]
    [ProducesResponseType(typeof(ResendSetupTokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ResendSetupToken(
        [FromBody] ResendSetupTokenCommand command,
        CancellationToken cancellationToken
    )
    {
        Result<Guid, ResendSetupTokenError> result =
            await _authorisationAdministrationService.ResendSetupToken(command, cancellationToken);

        return result.Match<ActionResult>(
            correlationId => Ok(new ResendSetupTokenResponse { CorrelationId = correlationId }),
            err =>
                err.Match<ActionResult>(
                    doesNotExist: _ => NotFound(_setupTokenNotFound),
                    consumed: _ => Conflict(_setupTokenConsumed),
                    tooManyAttempts: _ =>
                        StatusCode(StatusCodes.Status403Forbidden, _setupTokenResendLimitReached),
                    invalidTokenCombination: _ => BadRequest(_resendSetupTokenInvalidRequest)
                )
        );
    }

    /// <summary>
    /// Completes the setup process for a user account using a valid setup token.
    /// </summary>
    /// <param name="setupUserCommand">
    /// The command containing the setup token and user details required to initialise the account.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can be used to cancel the asynchronous operation.
    /// </param>
    /// <returns>
    /// An <see cref="ActionResult"/> indicating whether the user setup was completed successfully.
    /// Returns <see cref="StatusCodes.Status200OK"/> when setup completes successfully.
    /// Returns <see cref="StatusCodes.Status400BadRequest"/> when the request body was missing or
    /// malformed, or the supplied password does not meet the required standards.
    /// Returns <see cref="StatusCodes.Status401Unauthorized"/> when the underlying identity
    /// provider rejects the request.
    /// Returns <see cref="StatusCodes.Status404NotFound"/> when the setup token cannot be found.
    /// Returns <see cref="StatusCodes.Status409Conflict"/> when the setup token has already been
    /// consumed.
    /// Returns <see cref="StatusCodes.Status410Gone"/> when the setup token has expired.
    /// </returns>
    [HttpPost("setup-user", Name = nameof(SetupUser))]
    [ProducesResponseType<MultiFactorAuthenticationSetupDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status410Gone)]
    public async Task<ActionResult> SetupUser(
        [FromBody] SetupUserCommand setupUserCommand,
        CancellationToken cancellationToken
    )
    {
        SetupUserResult result = await _authorisationAdministrationService.SetupUser(
            setupUserCommand,
            cancellationToken
        );

        return result.Match(
            Ok,
            err =>
            {
                return err.Match<ActionResult>(
                    consumed: () => Conflict(_setupTokenConsumed),
                    invalidPassword: () =>
                        BadRequest("The password does not meet the expected standards."),
                    expired: () => StatusCode(StatusCodes.Status410Gone, _setupTokenExpiredDetails),
                    doesNotExist: () => NotFound(_setupTokenNotFound),
                    unauthorised: () => Unauthorized()
                );
            }
        );
    }

    /// <summary>
    /// Verifies the user's multi-factor authentication setup by validating the
    /// provided authentication code.
    /// </summary>
    /// <param name="command">
    /// The command containing the setup token, authentication code, and authentication
    /// session required to complete multi-factor authentication verification.
    /// </param>
    /// <param name="cancellationToken">
    /// The token used to cancel the operation.
    /// </param>
    /// <returns>
    /// A task representing the asynchronous verification operation.
    /// </returns>
    /// <response code="200">
    /// The multi-factor authentication setup was successfully verified.
    /// </response>
    /// <response code="400">
    /// The request contained invalid data or the multi-factor authentication
    /// verification could not be completed.
    /// </response>
    /// <response code="404">
    /// The multi-factor authentication onboarding record was not found.
    /// </response>
    [HttpPost("verify-mfa", Name = nameof(VerifyMultiFactorAuthentication))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> VerifyMultiFactorAuthentication(
        [FromBody] VerifyMultiFactorAuthenticationCommand command,
        CancellationToken cancellationToken
    )
    {
        VerifyMultiFactorAuthenticationResult result =
            await _authorisationAdministrationService.VerifyMultiFactorAuthentication(
                command,
                cancellationToken
            );

        return result.Match(
            HandleLoginSuccess,
            err =>
                err.Match<ActionResult>(
                    invalidCode: _ => BadRequest(_invalidMfaSetupCode),
                    doesNotExist: _ => NotFound(),
                    alreadyCompleted: _ => Conflict(),
                    expired: _ => StatusCode(StatusCodes.Status410Gone, _setupTokenExpiredDetails),
                    sessionExpired: _ => Unauthorized(),
                    rateLimited: _ => StatusCode(StatusCodes.Status429TooManyRequests)
                )
        );
    }

    /// <summary>
    /// Initiates the forgotten password procedure for a user.
    /// </summary>
    /// <remarks>
    /// Starts the password recovery flow for the account identified in the command.
    /// The number of attempts is limited; once the permitted limit has been exceeded,
    /// further requests are rejected.
    /// </remarks>
    /// <param name="command">
    /// The command containing the details required to initiate the forgotten password procedure.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can be used to cancel the operation.
    /// </param>
    /// <returns>
    /// An <see cref="ActionResult"/> indicating the outcome of the request.
    /// </returns>
    /// <response code="200">The forgotten password procedure was initiated successfully.</response>
    /// <response code="429">The number of permitted attempts has been exceeded.</response>
    [HttpPost("initiate-forgotten-password", Name = nameof(InitiateForgottenPasswordProcedure))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult> InitiateForgottenPasswordProcedure(
        InitiateForgottenPasswordProcedureCommand command,
        CancellationToken cancellationToken
    )
    {
        InitiateForgottenPasswordProcedureResult result =
            await _loginService.InitiateForgottenPasswordProcedure(command, cancellationToken);

        return result.Match(
            Ok,
            err =>
                err.Match<ActionResult>(numberOfAttemptsExceeded: _ =>
                    Problem(
                        title: "Requests exceeded.",
                        detail: "The number of permitted attempts has been exceeded.",
                        statusCode: StatusCodes.Status429TooManyRequests
                    )
                )
        );
    }

    /// <summary>
    /// Confirms a password reset by validating the confirmation code and setting a new password.
    /// </summary>
    /// <param name="value">
    /// The command containing the confirmation code, the new password, and the details identifying the user.
    /// </param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>
    /// An empty <c>200 OK</c> response when the password has been changed successfully.
    /// Otherwise, a problem details response describing why the request failed.
    /// </returns>
    /// <response code="200">The password was changed successfully.</response>
    /// <response code="400">
    /// The request failed validation. This occurs when the confirmation code is incorrect or has expired,
    /// or when the new password does not meet the password requirements.
    /// The response body is a <see cref="ValidationProblemDetails"/> identifying the invalid field.
    /// </response>
    /// <response code="429">
    /// Too many requests were made, or too many failed attempts have occurred.
    /// The response body is a <see cref="ProblemDetails"/>. The client should wait before retrying.
    /// </response>
    [HttpPost("confirm-new-password", Name = nameof(ConfirmNewPassword))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult> ConfirmNewPassword(
        ConfirmNewPasswordCommand value,
        CancellationToken ct
    )
    {
        ConfirmNewPasswordResult result = await _loginService.ConfirmNewPassword(value, ct);

        return result.Match(
            Ok,
            err =>
                err.Match(
                    codeMismatch: _ =>
                        CreateValidationProblem(
                            "Incorrect confirmation code",
                            nameof(value.ConfirmationCode),
                            "The confirmation code is incorrect"
                        ),
                    codeExpired: _ =>
                        CreateValidationProblem(
                            "Expired confirmation code",
                            nameof(value.ConfirmationCode),
                            "The confirmation code has expired"
                        ),
                    invalidPassword: _ =>
                        CreateValidationProblem(
                            "Invalid password",
                            nameof(value.NewPassword),
                            "The new password does not meet the password requirements"
                        ),
                    historyPolicyViolation: _ =>
                        CreateValidationProblem(
                            "Invalid password",
                            nameof(value.NewPassword),
                            "Your new password cannot be the same as your old password"
                        ),
                    tooManyRequests: _ =>
                        Problem(
                            title: "Too many requests",
                            detail: "Too many password reset requests have been made. Please try again later.",
                            statusCode: StatusCodes.Status429TooManyRequests
                        ),
                    tooManyFailedAttempts: _ =>
                        Problem(
                            title: "Too many failed attempts",
                            detail: "Too many failed attempts have been made. Please wait before trying again.",
                            statusCode: StatusCodes.Status429TooManyRequests
                        )
                )
        );
    }

    private ActionResult CreateValidationProblem(string title, string key, string error)
    {
        return ValidationProblem(
            new ValidationProblemDetails(
                new Dictionary<string, string[]>(StringComparer.Ordinal) { [key] = [error] }
            )
            {
                Title = title,
                Status = StatusCodes.Status400BadRequest,
            }
        );
    }

    private bool PassesCsrfValidation()
    {
        string? csrfCookie = Request.Cookies[AuthenticationCookies.CsrfCookieName];
        StringValues csrfHeader = Request.Headers[CsrfHeaderName];

        return !string.IsNullOrWhiteSpace(csrfCookie)
            && csrfHeader.Any(v => string.Equals(v, csrfCookie, StringComparison.Ordinal));
    }

    private ActionResult HandleLoginSuccess(AuthenticationCredentialsDto dto)
    {
        TimeSpan accessTokenLifetime = _accessTokenValidity + _accessTokenRefreshThreshold;
        Response.Cookies.Append(
            AuthenticationCookies.AccessCookieName,
            dto.AccessToken,
            new CookieOptions
            {
                Path = RootCookiePath,
                HttpOnly = true,
                Secure = true, // HTTPS only
                SameSite = SameSiteMode.Strict,
                Expires = _dateTimeProvider.GetOffsetUtcNow() + accessTokenLifetime,
            }
        );

        Response.Cookies.Append(
            AuthenticationCookies.RefreshCookieName,
            dto.RefreshToken,
            new CookieOptions
            {
                Path = AuthCookiePath,
                HttpOnly = true,
                Secure = true, // HTTPS only
                SameSite = SameSiteMode.Strict,
                Expires = _dateTimeProvider.GetOffsetUtcNow() + _refreshTokenValidity,
            }
        );

        var csrfToken = Guid.NewGuid().ToString("N");
        Response.Cookies.Append(
            AuthenticationCookies.CsrfCookieName,
            csrfToken,
            new CookieOptions
            {
                Path = RootCookiePath,
                HttpOnly = false,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Expires = _dateTimeProvider.GetOffsetUtcNow() + _refreshTokenValidity,
            }
        );

        return Ok();
    }

    private void ClearAuthenticationCookies() =>
        AuthenticationCookies.ClearCookies(Response, _dateTimeProvider.GetOffsetUtcNow());

    private ActionResult HandleLoginError(InitiateAuthenticationError error)
    {
        return error.Match<ActionResult>(
            unauthorised: () => Unauthorized(AuthenticationProblemDetails.Unauthorised()),
            verificationRequired: () =>
                BadRequest(
                    new AuthenticationProblemDetails()
                    {
                        Title = "Email Requires Verification",
                        Detail = "The email for the account provided requires verification",
                        Status = StatusCodes.Status400BadRequest,
                        Code = AuthenticationFailCode.PendingEmailRequiredVerification,
                    }
                ),
            challenge: c =>
                Unauthorized(
                    AuthenticationProblemDetails.Challenge(
                        c.ChallengeType,
                        c.AuthenticationSession,
                        c.AlternativeMfaMethods,
                        c.OtpAuthUri
                    )
                ),
            pendingEmailExpired: () =>
                BadRequest(
                    new AuthenticationProblemDetails()
                    {
                        Title = "Pending Email Expired",
                        Detail = "The pending email change for the account provided has expired",
                        Status = StatusCodes.Status400BadRequest,
                        Code = AuthenticationFailCode.PendingEmailExpired,
                    }
                ),
            sessionExpired: () =>
                Unauthorized(
                    new AuthenticationProblemDetails()
                    {
                        Title = "Authentication Session Expired",
                        Detail =
                            "The authentication session has expired. Sign in again to continue.",
                        Status = StatusCodes.Status401Unauthorized,
                        Code = AuthenticationFailCode.AuthenticationSessionExpired,
                    }
                )
        );
    }
}
