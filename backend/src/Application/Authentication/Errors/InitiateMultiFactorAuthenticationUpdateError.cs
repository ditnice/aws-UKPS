using System.Diagnostics;

namespace UKPS.Api.Application.Authentication.Errors;

/// <summary>
/// Represents the ways in which starting an authenticator app update can fail.
/// </summary>
public abstract record InitiateMultiFactorAuthenticationUpdateError
{
    /// <summary>
    /// The step-up token is missing, wrong, expired or already used, so the caller must
    /// re-authenticate. Nothing was changed.
    /// </summary>
    public sealed record ReauthenticationRequired : InitiateMultiFactorAuthenticationUpdateError;

    internal TResult Match<TResult>(
        Func<ReauthenticationRequired, TResult> reauthenticationRequired
    ) =>
        this switch
        {
            ReauthenticationRequired x => reauthenticationRequired(x),
            _ => throw new UnreachableException(
                $"Unhandled {nameof(InitiateMultiFactorAuthenticationUpdateError)} type: {GetType().Name}."
            ),
        };
}
