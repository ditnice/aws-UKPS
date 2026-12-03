using System.Diagnostics;

namespace UKPS.Api.Application.Authentication.Errors;

/// <summary>
/// Represents the possible errors when starting re-authentication with the user's password.
/// </summary>
public abstract record StartReauthenticationError
{
    /// <summary>
    /// The supplied password is incorrect.
    /// </summary>
    public sealed record IncorrectPassword : StartReauthenticationError;

    /// <summary>
    /// The user has no multi-factor authentication method to challenge, so a second factor
    /// cannot be proven.
    /// </summary>
    public sealed record MultiFactorAuthenticationNotConfigured : StartReauthenticationError;

    /// <summary>
    /// Too many requests have been made.
    /// </summary>
    public sealed record TooManyRequests : StartReauthenticationError;

    /// <summary>
    /// Maps this error to a result by invoking the handler that corresponds to its concrete type.
    /// </summary>
    internal TResult Match<TResult>(
        Func<IncorrectPassword, TResult> incorrectPassword,
        Func<
            MultiFactorAuthenticationNotConfigured,
            TResult
        > multiFactorAuthenticationNotConfigured,
        Func<TooManyRequests, TResult> tooManyRequests
    ) =>
        this switch
        {
            IncorrectPassword x => incorrectPassword(x),
            MultiFactorAuthenticationNotConfigured x => multiFactorAuthenticationNotConfigured(x),
            TooManyRequests x => tooManyRequests(x),
            _ => throw new UnreachableException(
                $"Unhandled {nameof(StartReauthenticationError)} type: {GetType().Name}."
            ),
        };
}
