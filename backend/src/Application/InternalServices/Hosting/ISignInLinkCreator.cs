namespace UKPS.Api.Application.InternalServices.Hosting;

/// <summary>
/// Provides an abstraction for creating links to the sign-in page.
/// </summary>
public interface ISignInLinkCreator
{
    /// <summary>
    /// Creates a link to the sign-in page.
    /// </summary>
    /// <returns>A URL that takes the user to the sign-in page.</returns>
    Uri GetSignInLink();
}
