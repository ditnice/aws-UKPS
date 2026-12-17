using System.Diagnostics;

namespace UKPS.Api.Application.Authentication.Errors;

/// <summary>
/// Represents the ways in which verifying a new SMS multi-factor authentication phone number
/// can fail.
/// </summary>
public abstract record VerifySmsMfaUpdateError
{
    /// <summary>
    /// The step-up token is missing, wrong, expired or already used, or could not be restored,
    /// so the caller must re-authenticate.
    /// </summary>
    public sealed record ReauthenticationRequired : VerifySmsMfaUpdateError;

    /// <summary>
    /// Cognito rejected the code, so the phone number was not changed. The step-up token was
    /// restored.
    /// </summary>
    public sealed record InvalidCode : VerifySmsMfaUpdateError;

    /// <summary>
    /// Cognito is throttling the user, so the phone number was not changed. The step-up token
    /// was restored.
    /// </summary>
    public sealed record TooManyRequests : VerifySmsMfaUpdateError;

    internal TResult Match<TResult>(
        Func<ReauthenticationRequired, TResult> reauthenticationRequired,
        Func<InvalidCode, TResult> invalidCode,
        Func<TooManyRequests, TResult> tooManyRequests
    ) =>
        this switch
        {
            ReauthenticationRequired x => reauthenticationRequired(x),
            InvalidCode x => invalidCode(x),
            TooManyRequests x => tooManyRequests(x),
            _ => throw new UnreachableException(
                $"Unhandled {nameof(VerifySmsMfaUpdateError)} type: {GetType().Name}."
            ),
        };
}
