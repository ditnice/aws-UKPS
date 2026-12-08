// backend/src/Application/InternalServices/Identity/UserMfaDetails.cs
namespace UKPS.Api.Application.InternalServices.Identity;

/// <summary>
/// Describes the MFA configuration currently in effect for a Cognito user.
/// </summary>
internal sealed record UserMfaDetails
{
    /// <summary>
    /// The MFA method in use: "Sms" or "AuthenticatorApp".
    /// </summary>
    public required string MfaMethod { get; init; }

    /// <summary>
    /// The backup MFA method in use, when more than one method is enabled.
    /// "Sms" or "AuthenticatorApp", or <see langword="null"/> when there is no backup method.
    /// </summary>
    public string? BackupMfaMethod { get; init; }

    /// <summary>
    /// The user's phone number, obfuscated for display (e.g. "+44******0123").
    /// Shows the country code and the last 4 digits. Empty when no phone number is stored
    /// or SMS is not the method.
    /// </summary>
    public required string MfaPhoneNumber { get; init; }
}
