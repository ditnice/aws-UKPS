namespace UKPS.Api.WebApi;

/// <summary>
/// Represents the reasons a session refresh can be refused.
/// </summary>
/// <remarks>
/// Kept separate from <see cref="AuthenticationFailCode"/>, which clients use to send the user to
/// the authentication error page.
/// </remarks>
public enum RefreshFailCode
{
    /// <summary>
    /// The CSRF token was missing or did not match the CSRF cookie. The session may still be valid.
    /// </summary>
    CsrfValidationFailed = 0,

    /// <summary>
    /// The refresh token is missing, expired, revoked or has been reused, so the session has ended.
    /// </summary>
    RefreshCredentialsRejected = 1,
}
