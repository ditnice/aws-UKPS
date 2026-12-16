namespace UKPS.Api.Application.Authentication.Dtos;

/// <summary>
/// A multi-factor authentication method.
/// </summary>
public enum MfaMethod
{
    /// <summary>
    /// A time-based one-time password from an authenticator app.
    /// </summary>
    AuthenticatorApp = 0,

    /// <summary>
    /// A one-time code sent by SMS.
    /// </summary>
    Sms = 1,
}
