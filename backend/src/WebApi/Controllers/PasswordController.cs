using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.WebApi.InternalServices.Authentication;

namespace UKPS.Api.WebApi.Controllers;

/// <summary>
/// Provides endpoints that allow an authenticated user to manage their password.
/// </summary>
/// <remarks>
/// All actions on this controller require the caller to be authenticated.
/// </remarks>
[ApiController]
[Route("password")]
[Authorize]
public class PasswordController : ControllerBase
{
    private readonly IIdentityAdministrationService _identityAdministrationService;
    private readonly IAccessTokenProvider _accessTokenProvider;

    /// <summary>
    /// Initialises a new instance of the <see cref="PasswordController"/> class.
    /// </summary>
    /// <param name="identityAdministrationService">
    /// The service responsible for identity administration operations, such as password management.
    /// </param>
    /// <param name="accessTokenProvider">
    /// The provider that supplies the authenticated user's access token.
    /// </param>
    public PasswordController(
        IIdentityAdministrationService identityAdministrationService,
        IAccessTokenProvider accessTokenProvider
    )
    {
        _identityAdministrationService = identityAdministrationService;
        _accessTokenProvider = accessTokenProvider;
    }

    /// <summary>
    /// Changes the authenticated user's password.
    /// </summary>
    /// <param name="command">The user's current password and the new password.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>
    /// An empty <c>200 OK</c> response when the password has been changed successfully.
    /// Otherwise, a problem details response describing why the request failed.
    /// </returns>
    /// <response code="200">The password was changed successfully.</response>
    /// <response code="400">
    /// The request failed validation. This occurs when the current password is incorrect,
    /// or when the new password does not meet the password requirements.
    /// The response body is a <see cref="ValidationProblemDetails"/> identifying the invalid field.
    /// </response>
    /// <response code="429">
    /// Too many requests were made. The response body is a <see cref="ProblemDetails"/>.
    /// The client should wait before retrying.
    /// </response>
    [HttpPost("change", Name = nameof(ChangePassword))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult> ChangePassword(
        [FromBody] ChangePasswordCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        string accessToken = await _accessTokenProvider.GetAccessTokenAsync();
        ChangePasswordResult result = await _identityAdministrationService.ChangePassword(
            accessToken,
            command,
            cancellationToken
        );

        return result.Match(
            () => (ActionResult)Ok(),
            err =>
                err.Match(
                    incorrectCurrentPassword: _ =>
                        CreateValidationProblem(
                            "Incorrect password",
                            nameof(command.CurrentPassword),
                            "The current password is incorrect"
                        ),
                    invalidPassword: _ =>
                        CreateValidationProblem(
                            "Invalid password",
                            nameof(command.NewPassword),
                            "The new password does not meet the password requirements"
                        ),
                    historyPolicyViolation: _ =>
                        CreateValidationProblem(
                            "Invalid password",
                            nameof(command.NewPassword),
                            "Your new password cannot be the same as a previous password"
                        ),
                    tooManyRequests: _ =>
                        Problem(
                            title: "Too many requests",
                            detail: "Too many password change requests have been made. Please try again later.",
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
}
