using System.Diagnostics;

namespace UKPS.Api.Application.Authentication.Errors;

/// <summary>
/// Represents the ways in which starting an authenticator app update can fail.
/// </summary>
public abstract record InitiateMultiFactorAuthenticationUpdateError
{
    /// <summary>
    /// The step-up token is missing, wrong, expired or already used, or could not be restored
    /// after a rejected setup, so the caller must re-authenticate. Nothing was changed.
    /// </summary>
    public sealed record ReauthenticationRequired : InitiateMultiFactorAuthenticationUpdateError;

    /// <summary>
    /// Cognito rejected the request, so no secret was created and the step-up token was
    /// restored. The caller can retry with the same token.
    /// </summary>
    public sealed record SetupRejected : InitiateMultiFactorAuthenticationUpdateError;

    internal TResult Match<TResult>(
        Func<ReauthenticationRequired, TResult> reauthenticationRequired,
        Func<SetupRejected, TResult> setupRejected
    ) =>
        this switch
        {
            ReauthenticationRequired x => reauthenticationRequired(x),
            SetupRejected x => setupRejected(x),
            _ => throw new UnreachableException(
                $"Unhandled {nameof(InitiateMultiFactorAuthenticationUpdateError)} type: {GetType().Name}."
            ),
        };
}
