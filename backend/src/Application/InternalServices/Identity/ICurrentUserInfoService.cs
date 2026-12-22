using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Application.InternalServices.Identity;

/// <summary>
/// A service for retrieving information about the current user of the system.
/// </summary>
public interface ICurrentUserInfoService
{
    /// <summary>
    /// Gets the information of the current user.
    /// </summary>
    /// <returns>A <see cref="CurrentUser"/> object containing the current user's information.</returns>
    CurrentUser GetCurrentUserInfo();

    /// <summary>
    /// Gets the Amazon Cognito username of the current user. Unlike
    /// <see cref="GetCurrentUserInfo"/>, this does not require an organisation to have
    /// been resolved for the user.
    /// </summary>
    /// <returns>The Cognito username of the current user.</returns>
    CognitoUsername GetCurrentCognitoUsername();

    /// <summary>
    /// As <see cref="GetCurrentCognitoUsername"/>, but <see langword="null"/> when the request is
    /// not authenticated, for endpoints that also serve anonymous callers.
    /// </summary>
    CognitoUsername? FindCurrentCognitoUsername();

    /// <summary>
    /// When the current session was originally authenticated (the token's <c>auth_time</c>,
    /// which survives refreshes), or <see langword="null"/> if the token does not say.
    /// </summary>
    DateTime? GetCurrentSessionAuthenticatedAt();
}
