namespace UKPS.Api.WebApi.Controllers;

internal static class AuthenticationCookies
{
    public const string RefreshCookieName = "refresh_token";
    public const string AccessCookieName = "access_token";
    public const string CsrfCookieName = "csrf_token";

    public const string RootCookiePath = "/";
    public const string AuthCookiePath = "/auth";

    /// <summary>
    /// Expires the access, refresh and CSRF cookies so the browser no longer holds a session.
    /// </summary>
    public static void ClearCookies(HttpResponse response, DateTimeOffset now)
    {
        DateTimeOffset expires = now.AddDays(-1);

        ExpireCookie(response, AccessCookieName, RootCookiePath, httpOnly: true, expires);
        ExpireCookie(response, RefreshCookieName, AuthCookiePath, httpOnly: true, expires);
        ExpireCookie(response, CsrfCookieName, RootCookiePath, httpOnly: false, expires);
    }

    private static void ExpireCookie(
        HttpResponse response,
        string name,
        string path,
        bool httpOnly,
        DateTimeOffset expires
    )
    {
        response.Cookies.Append(
            name,
            string.Empty,
            new CookieOptions
            {
                Path = path,
                HttpOnly = httpOnly,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Expires = expires,
            }
        );
    }
}
