// backend/src/Application/InternalServices/Identity/UserMfaDetails.cs
using UKPS.Api.Application.Authentication.Dtos;

namespace UKPS.Api.Application.InternalServices.Identity;

/// <summary>
/// Describes the MFA configuration currently in effect for a Cognito user.
/// </summary>
internal sealed record UserMfaDetails
{
    public required IReadOnlyList<MfaMethod> EnabledMethods { get; init; }

    /// <summary>
    /// The user's phone number, obfuscated for display (e.g. "+44******0123").
    /// Shows the country code and the last 4 digits. Empty when no phone number is stored
    /// or SMS is not the method.
    /// </summary>
    public required string MfaPhoneNumber { get; init; }
}
