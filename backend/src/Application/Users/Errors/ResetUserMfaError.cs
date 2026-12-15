using System.Diagnostics;

namespace UKPS.Api.Application.Users.Errors;

/// <summary>
/// Represents an error that can occur when resetting a user's multi-factor authentication devices.
/// </summary>
public abstract record ResetUserMfaError
{
    /// <summary>
    /// Indicates that the current user is not authorised to reset the specified user's MFA.
    /// </summary>
    /// <param name="UserId">The identifier of the user whose MFA the caller attempted to reset.</param>
    internal sealed record NotAllowed(int UserId) : ResetUserMfaError;

    /// <summary>
    /// Indicates that the user does not exist.
    /// </summary>
    /// <param name="UserId">The identifier of the user that was not found.</param>
    public sealed record UserNotFound(int UserId) : ResetUserMfaError;

    /// <summary>
    /// Indicates that the current user attempted to reset their own MFA devices.
    /// </summary>
    /// <param name="UserId">The identifier of the caller's own user.</param>
    public sealed record CannotResetSelf(int UserId) : ResetUserMfaError;

    /// <summary>
    /// Indicates that the step-up token is missing, wrong, expired or already used, so the caller
    /// must re-authenticate. Nothing was changed.
    /// </summary>
    /// <param name="UserId">The identifier of the user whose MFA the caller attempted to reset.</param>
    public sealed record ReauthenticationRequired(int UserId) : ResetUserMfaError;

    /// <summary>
    /// Indicates that the user exists but has no Cognito account, so there was no MFA to reset. The
    /// step-up token has been used and the user's issued tokens revoked.
    /// </summary>
    /// <param name="UserId">The identifier of the user that has no Cognito account.</param>
    public sealed record CognitoAccountNotFound(int UserId) : ResetUserMfaError;

    /// <summary>
    /// Indicates that the user's MFA was reset but the recovery email could not be sent.
    /// </summary>
    /// <param name="UserId">The identifier of the user whose MFA was reset.</param>
    public sealed record RecoveryEmailNotSent(int UserId) : ResetUserMfaError;

    internal TResult Match<TResult>(
        Func<TResult> notAllowed,
        Func<TResult> userNotFound,
        Func<TResult> cannotResetSelf,
        Func<TResult> reauthenticationRequired,
        Func<TResult> cognitoAccountNotFound,
        Func<TResult> recoveryEmailNotSent
    )
    {
        return this switch
        {
            NotAllowed => notAllowed(),
            UserNotFound => userNotFound(),
            CannotResetSelf => cannotResetSelf(),
            ReauthenticationRequired => reauthenticationRequired(),
            CognitoAccountNotFound => cognitoAccountNotFound(),
            RecoveryEmailNotSent => recoveryEmailNotSent(),
            _ => throw new UnreachableException($"Unrecognised {nameof(ResetUserMfaError)}"),
        };
    }
}
