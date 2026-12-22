using System.Diagnostics;

namespace UKPS.Api.Application.Authentication.Errors;

/// <summary>
/// Represents the ways in which sending a code to a new SMS multi-factor authentication phone
/// number can fail.
/// </summary>
public abstract record InitiateSmsMfaUpdateError
{
    /// <summary>
    /// The step-up token is missing, wrong, expired or already used, or could not be restored
    /// after the code was not sent, so the caller must re-authenticate.
    /// </summary>
    public sealed record ReauthenticationRequired : InitiateSmsMfaUpdateError;

    /// <summary>
    /// The code could not be sent. The step-up token was restored.
    /// </summary>
    public sealed record CodeDeliveryFailed : InitiateSmsMfaUpdateError;

    /// <summary>
    /// Too many requests were made. The step-up token was restored.
    /// </summary>
    public sealed record TooManyRequests : InitiateSmsMfaUpdateError;

    internal TResult Match<TResult>(
        Func<ReauthenticationRequired, TResult> reauthenticationRequired,
        Func<CodeDeliveryFailed, TResult> codeDeliveryFailed,
        Func<TooManyRequests, TResult> tooManyRequests
    ) =>
        this switch
        {
            ReauthenticationRequired x => reauthenticationRequired(x),
            CodeDeliveryFailed x => codeDeliveryFailed(x),
            TooManyRequests x => tooManyRequests(x),
            _ => throw new UnreachableException(
                $"Unhandled {nameof(InitiateSmsMfaUpdateError)} type: {GetType().Name}."
            ),
        };
}
