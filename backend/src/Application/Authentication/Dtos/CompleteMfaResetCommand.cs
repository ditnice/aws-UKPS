using System.ComponentModel.DataAnnotations;

namespace UKPS.Api.Application.Authentication.Dtos;

/// <summary>
/// Represents a signed-out user's use of an emailed link to reset their own MFA.
/// </summary>
public sealed record CompleteMfaResetCommand
{
    /// <summary>
    /// Gets the token from the emailed link.
    /// </summary>
    [Required]
    public required string Token { get; init; }

    /// <summary>
    /// Gets the work email address of the user.
    /// </summary>
    [EmailAddress]
    [Required]
    public required string Email { get; init; }

    /// <summary>
    /// Gets the user's current password.
    /// </summary>
    [Required]
    [RegularExpression(@".*\S.*", ErrorMessage = "Password cannot be empty or whitespace.")]
    public required string Password { get; init; }
}
