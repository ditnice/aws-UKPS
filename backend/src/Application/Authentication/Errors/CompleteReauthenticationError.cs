using System.Diagnostics;

namespace UKPS.Api.Application.Authentication.Errors;

/// <summary>
/// Represents the possible errors when completing re-authentication with an MFA code.
/// </summary>
public abstract record CompleteReauthenticationError
{
    /// <summary>
    /// The code was wrong, or the re-authentication session has expired or been used up.
    /// </summary>
    public sealed record InvalidCode : CompleteReauthenticationError;

    /// <summary>
    /// Too many requests have been made.
    /// </summary>
    public sealed record TooManyRequests : CompleteReauthenticationError;

    /// <summary>
    /// Maps this error to a result by invoking the handler that corresponds to its concrete type.
    /// </summary>
    internal TResult Match<TResult>(
        Func<InvalidCode, TResult> invalidCode,
        Func<TooManyRequests, TResult> tooManyRequests
    ) =>
        this switch
        {
            InvalidCode x => invalidCode(x),
            TooManyRequests x => tooManyRequests(x),
            _ => throw new UnreachableException(
                $"Unhandled {nameof(CompleteReauthenticationError)} type: {GetType().Name}."
            ),
        };
}
