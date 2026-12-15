namespace UKPS.Api.Persistence.Enums;

/// <summary>
/// Whether the user has signed in since their password was last set.
/// </summary>
public enum PasswordSignInState
{
    /// <summary>
    /// No sign-in has completed with the current password.
    /// </summary>
    NotSignedIn = 0,

    /// <summary>
    /// A sign-in has completed with the current password.
    /// </summary>
    SignedIn = 1,
}
