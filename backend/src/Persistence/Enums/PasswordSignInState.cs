namespace UKPS.Api.Persistence.Enums;

/// <summary>
/// How far the user has got towards signing in since their password was last set.
/// </summary>
public enum PasswordSignInState
{
    /// <summary>
    /// The current password has not been used to sign in.
    /// </summary>
    NotSignedIn = 0,

    /// <summary>
    /// The current password has been accepted, but the sign-in has not completed (e.g. MFA is
    /// outstanding).
    /// </summary>
    PasswordVerified = 1,

    /// <summary>
    /// A sign-in has completed with the current password.
    /// </summary>
    SignedIn = 2,
}
