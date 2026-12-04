using System.ComponentModel.DataAnnotations;

namespace UKPS.Api.Application.Authentication.Dtos;

/// <summary>
/// Represents a command for an authenticated user to change their password.
/// </summary>
public record ChangePasswordCommand
{
    /// <summary>
    /// Gets the user's current password.
    /// </summary>
    [Required]
    [MaxLength(256, ErrorMessage = "Password can be no longer than 256 characters")]
    public required string CurrentPassword { get; init; }

    /// <summary>
    /// Gets the new password.
    /// </summary>
    [Required]
    [MinLength(8, ErrorMessage = "Password must be at least 8 characters long")]
    [MaxLength(256, ErrorMessage = "Password can be no longer than 256 characters")]
    public required string NewPassword { get; init; }
}
