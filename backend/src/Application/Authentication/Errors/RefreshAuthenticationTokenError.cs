using System.Diagnostics;

namespace UKPS.Api.Application.Authentication.Errors;

/// <summary>
/// Represents the reasons refreshing an authentication session can fail.
/// </summary>
/// <remarks>
/// Only <see cref="CredentialsRejected"/> means the session has ended. Clients keep the user's
/// session, and any unsaved work, for every other failure.
/// </remarks>
public abstract record RefreshAuthenticationTokenError
{
    /// <summary>
    /// Indicates that the refresh token is missing, expired, revoked or has been reused.
    /// </summary>
    public sealed record CredentialsRejected : RefreshAuthenticationTokenError;

    /// <summary>
    /// Indicates that the refresh could not be completed for a reason other than the refresh
    /// token, such as a configuration error, throttling or an identity provider outage.
    /// </summary>
    public sealed record Unavailable : RefreshAuthenticationTokenError;

    internal TResult Match<TResult>(Func<TResult> credentialsRejected, Func<TResult> unavailable) =>
        this switch
        {
            CredentialsRejected => credentialsRejected(),
            Unavailable => unavailable(),
            _ => throw new UnreachableException("Unknown refresh authentication token error."),
        };
}
