using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Application.InternalServices.Identity;

namespace UKPS.Api.Application.Authentication.Dtos;

/// <summary>
/// The MFA challenge the user must answer to finish re-authenticating.
/// </summary>
public sealed record ReauthenticationChallengeDto
{
    /// <summary>
    /// Gets which MFA method the code must come from: the authenticator app or a text message.
    /// </summary>
    public required UkpsChallengeType ChallengeType { get; init; }

    /// <summary>
    /// Gets the session to send back with the code.
    /// </summary>
    public required string AuthenticationSession { get; init; }

    /// <summary>
    /// Gets the user's other MFA methods, to restart with as <c>Preference</c> if this one is unavailable.
    /// </summary>
    public required IReadOnlyList<AuthenticationAction> AlternativeMfaMethods { get; init; }
}
