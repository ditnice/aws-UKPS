namespace UKPS.Api.Application.Authentication.SecurityNotification;

/// <summary>
/// Specifies the type of user data that was changed.
/// </summary>
public enum ChangedUserData
{
    /// <summary>
    /// The user's password was changed.
    /// </summary>
    Password = 0,

    /// <summary>
    /// The user's email was changed.
    /// </summary>
    Email = 1,

    /// <summary>
    /// The user's authenticator app (TOTP) was changed.
    /// </summary>
    AuthenticatorApp = 2,

    /// <summary>
    /// The user's SMS multi-factor authentication phone number was changed.
    /// </summary>
    PhoneNumber = 3,
}
