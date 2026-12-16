using Microsoft.AspNetCore.Mvc;

namespace UKPS.Api.WebApi.CustomResponses;

/// <summary>
/// Represents problem details returned when a session refresh is refused.
/// </summary>
public sealed class RefreshProblemDetails : ProblemDetails
{
    /// <summary>
    /// Gets the code identifying why the refresh was refused. Only
    /// <see cref="RefreshFailCode.RefreshCredentialsRejected"/> means the session has ended.
    /// </summary>
    public RefreshFailCode? Code { get; init; }

    /// <summary>
    /// Creates problem details for a refresh whose CSRF token was missing or invalid.
    /// </summary>
    /// <returns>A <see cref="RefreshProblemDetails"/> for a failed CSRF check.</returns>
    public static RefreshProblemDetails CsrfValidationFailed() =>
        new()
        {
            Title = "CSRF validation failed",
            Detail =
                "The request could not be authenticated because the CSRF token was missing or invalid.",
            Status = StatusCodes.Status401Unauthorized,
            Code = RefreshFailCode.CsrfValidationFailed,
        };

    /// <summary>
    /// Creates problem details for a refresh token that is missing, expired, revoked or reused.
    /// </summary>
    /// <returns>A <see cref="RefreshProblemDetails"/> for rejected refresh credentials.</returns>
    public static RefreshProblemDetails RefreshCredentialsRejected() =>
        new()
        {
            Title = "Session has ended",
            Detail = "The refresh token is missing, expired or revoked. Sign in again.",
            Status = StatusCodes.Status401Unauthorized,
            Code = RefreshFailCode.RefreshCredentialsRejected,
        };

    /// <summary>
    /// Creates problem details for a refresh that could not be completed for a reason other than
    /// the refresh token.
    /// </summary>
    /// <returns>A <see cref="RefreshProblemDetails"/> for an unavailable refresh.</returns>
    public static RefreshProblemDetails Unavailable() =>
        new()
        {
            Title = "Session refresh unavailable",
            Detail = "The session could not be refreshed. Try again.",
            Status = StatusCodes.Status503ServiceUnavailable,
        };
}
