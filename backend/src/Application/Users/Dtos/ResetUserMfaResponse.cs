namespace UKPS.Api.Application.Users.Dtos;

/// <summary>
/// Represents the outcome of a successful reset of a user's multi-factor authentication.
/// </summary>
public record ResetUserMfaResponse
{
    /// <summary>
    /// Gets a value indicating whether the recovery email was sent to the user. When false, the
    /// reset has still happened, so the user can sign in and set up a new authenticator.
    /// </summary>
    public required bool RecoveryEmailSent { get; init; }
}
