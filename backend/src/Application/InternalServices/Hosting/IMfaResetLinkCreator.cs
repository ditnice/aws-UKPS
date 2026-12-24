namespace UKPS.Api.Application.InternalServices.Hosting;

/// <summary>
/// Provides an abstraction for creating links to the self-service MFA reset page.
/// </summary>
public interface IMfaResetLinkCreator
{
    /// <summary>
    /// Creates a link to the MFA reset page.
    /// </summary>
    /// <param name="token">The single-use token proving the user received the email.</param>
    /// <returns>A URL that allows the user to reset their MFA.</returns>
    Uri GetMfaResetLink(string token);
}
