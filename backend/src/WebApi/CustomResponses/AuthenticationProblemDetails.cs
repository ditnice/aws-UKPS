using Microsoft.AspNetCore.Mvc;
using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Application.InternalServices.Identity;

namespace UKPS.Api.WebApi.CustomResponses;

/// <summary>
/// Represents problem details returned when authentication fails or
/// additional authentication is required.
/// </summary>
public sealed class AuthenticationProblemDetails : ProblemDetails
{
    /// <summary>
    /// Gets or sets the code identifying the reason authentication or authorisation failed.
    /// </summary>
    public AuthenticationFailCode? Code { get; init; }

    /// <summary>
    /// Gets the organisation the request was for, when it is not the user's selected organisation.
    /// </summary>
    public int? OrganisationId { get; init; }

    /// <summary>
    /// Gets the type of authentication challenge required to complete authentication.
    /// </summary>
    public UkpsChallengeType? ChallengeType { get; init; }

    /// <summary>
    /// Gets the other MFA methods the user can switch to instead of the current challenge.
    /// </summary>
    public IReadOnlyCollection<AuthenticationAction>? AlternativeMfaMethods { get; init; }

    /// <summary>
    /// Gets the session identifier associated with the authentication challenge.
    /// </summary>
    public string? AuthenticationSession { get; init; }

    /// <summary>
    /// Gets the OTP auth URI to configure an authenticator app with, when multi-factor
    /// authentication must be set up before authentication can continue.
    /// </summary>
    public Uri? OtpAuthUri { get; init; }

    /// <summary>
    /// Creates an authentication problem details response indicating that
    /// authentication was unsuccessful.
    /// </summary>
    /// <returns>
    /// An <see cref="AuthenticationProblemDetails"/> representing an unauthorised response.
    /// </returns>
    public static AuthenticationProblemDetails Unauthorised() =>
        new()
        {
            Title = "Unauthorised",
            Detail = "Invalid credentials or insufficient permissions.",
        };

    /// <summary>
    /// Creates an authentication problem details response indicating that
    /// an additional authentication challenge is required.
    /// </summary>
    /// <param name="challengeType">
    /// The type of authentication challenge that must be completed.
    /// </param>
    /// <param name="authenticationSession">
    /// The session identifier required to continue the authentication flow.
    /// </param>
    /// <param name="alternativeMfaMethods">
    /// The other MFA methods the user can switch to.
    /// </param>
    /// <param name="otpAuthUri">
    /// The OTP auth URI to set up an authenticator app with, when multi-factor
    /// authentication must be set up.
    /// </param>
    /// <returns>
    /// An <see cref="AuthenticationProblemDetails"/> containing the required
    /// authentication challenge information.
    /// </returns>
    public static AuthenticationProblemDetails Challenge(
        UkpsChallengeType challengeType,
        string authenticationSession,
        IReadOnlyCollection<AuthenticationAction>? alternativeMfaMethods,
        Uri? otpAuthUri = null
    ) =>
        new()
        {
            Title = "Unauthorised",
            Detail = "Additional authentication required.",
            ChallengeType = challengeType,
            AuthenticationSession = authenticationSession,
            AlternativeMfaMethods = alternativeMfaMethods,
            OtpAuthUri = otpAuthUri,
        };
}
