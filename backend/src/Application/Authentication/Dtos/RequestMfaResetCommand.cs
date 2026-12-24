using System.ComponentModel.DataAnnotations;

namespace UKPS.Api.Application.Authentication.Dtos;

/// <summary>
/// Represents a request from a signed-out user to reset their own MFA.
/// </summary>
public sealed record RequestMfaResetCommand
{
    /// <summary>
    /// Gets the work email address of the user.
    /// </summary>
    [EmailAddress]
    [Required]
    public required string Email { get; init; }
}
