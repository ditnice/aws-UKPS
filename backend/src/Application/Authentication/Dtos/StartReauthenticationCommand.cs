using System.ComponentModel.DataAnnotations;

namespace UKPS.Api.Application.Authentication.Dtos;

/// <summary>
/// Starts re-authentication of the signed-in user before a sensitive change.
/// </summary>
public record StartReauthenticationCommand
{
    /// <summary>
    /// Gets the signed-in user's current password.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public required string Password { get; init; }

    /// <summary>
    /// Gets the MFA method the user would prefer to be challenged with, when more than one is enabled.
    /// </summary>
    public MfaMethod? Preference { get; init; }
}
