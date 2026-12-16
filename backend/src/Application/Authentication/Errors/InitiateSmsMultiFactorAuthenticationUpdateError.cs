using System.Diagnostics;

namespace UKPS.Api.Application.Authentication.Errors;

/// <summary>
/// Represents the ways in which starting an SMS phone number update can fail.
/// </summary>
public abstract record InitiateSmsMultiFactorAuthenticationUpdateError
{
    /// <summary>
    /// The verification code could not be delivered.
    /// </summary>
    public sealed record CodeDeliveryFailed : InitiateSmsMultiFactorAuthenticationUpdateError;

    /// <summary>
    /// Too many requests were made.
    /// </summary>
    public sealed record TooManyRequests : InitiateSmsMultiFactorAuthenticationUpdateError;

    /// <summary>
    /// The step-up token is missing, wrong, expired or already used, so the caller must
    /// re-authenticate. Nothing was changed or sent.
    /// </summary>
    public sealed record ReauthenticationRequired : InitiateSmsMultiFactorAuthenticationUpdateError;

    internal TResult Match<TResult>(
        Func<CodeDeliveryFailed, TResult> codeDeliveryFailed,
        Func<TooManyRequests, TResult> tooManyRequests,
        Func<ReauthenticationRequired, TResult> reauthenticationRequired
    ) =>
        this switch
        {
            CodeDeliveryFailed x => codeDeliveryFailed(x),
            TooManyRequests x => tooManyRequests(x),
            ReauthenticationRequired x => reauthenticationRequired(x),
            _ => throw new UnreachableException(
                $"Unhandled {nameof(InitiateSmsMultiFactorAuthenticationUpdateError)} type: {GetType().Name}."
            ),
        };
}
