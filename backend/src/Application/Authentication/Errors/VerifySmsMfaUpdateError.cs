using System.Diagnostics;

namespace UKPS.Api.Application.Authentication.Errors;

/// <summary>
/// Represents the ways in which verifying a new SMS multi-factor authentication phone number
/// can fail.
/// </summary>
public abstract record VerifySmsMfaUpdateError
{
    /// <summary>
    /// Cognito rejected the code, so the phone number was not changed.
    /// </summary>
    public sealed record InvalidCode : VerifySmsMfaUpdateError;

    /// <summary>
    /// Cognito is throttling the user, so the phone number was not changed.
    /// </summary>
    public sealed record TooManyRequests : VerifySmsMfaUpdateError;

    internal TResult Match<TResult>(
        Func<InvalidCode, TResult> invalidCode,
        Func<TooManyRequests, TResult> tooManyRequests
    ) =>
        this switch
        {
            InvalidCode x => invalidCode(x),
            TooManyRequests x => tooManyRequests(x),
            _ => throw new UnreachableException(
                $"Unhandled {nameof(VerifySmsMfaUpdateError)} type: {GetType().Name}."
            ),
        };
}
