using System.Diagnostics;

namespace UKPS.Api.Application.Authentication.Errors;

/// <summary>
/// Represents the possible errors when a user resets their own MFA with an emailed link.
/// </summary>
public abstract record CompleteMfaResetError
{
    /// <summary>
    /// The link cannot be used: it is wrong, expired, replaced or already used, or the user is not
    /// eligible. Deliberately not broken down, so that it does not reveal whether an account exists.
    /// </summary>
    public sealed record InvalidLink : CompleteMfaResetError;

    /// <summary>
    /// The supplied password is incorrect. The link can still be used.
    /// </summary>
    public sealed record IncorrectPassword : CompleteMfaResetError;

    /// <summary>
    /// Too many requests have been made. The link can still be used.
    /// </summary>
    public sealed record TooManyRequests : CompleteMfaResetError;

    /// <summary>
    /// Maps this error to a result by invoking the handler that corresponds to its concrete type.
    /// </summary>
    internal TResult Match<TResult>(
        Func<InvalidLink, TResult> invalidLink,
        Func<IncorrectPassword, TResult> incorrectPassword,
        Func<TooManyRequests, TResult> tooManyRequests
    ) =>
        this switch
        {
            InvalidLink x => invalidLink(x),
            IncorrectPassword x => incorrectPassword(x),
            TooManyRequests x => tooManyRequests(x),
            _ => throw new UnreachableException(
                $"Unhandled {nameof(CompleteMfaResetError)} type: {GetType().Name}."
            ),
        };
}
