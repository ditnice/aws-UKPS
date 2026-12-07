using System.ComponentModel.DataAnnotations;

namespace UKPS.Api.Application.Authentication.Dtos;

/// <summary>
/// Represents the request to complete authenticator app setup when signing in to an account
/// that has not yet set up multi-factor authentication.
/// </summary>
public sealed record RespondToMultiFactorAuthenticationSetupChallengeCommand
{
    /// <summary>
    /// Gets the email address the user signed in with.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public required string Username { get; init; }

    /// <summary>
    /// Gets the code from the user's authenticator app.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    [RegularExpression(@"^\d{6}$", ErrorMessage = "Code must be a six-digit number.")]
    public required string Code { get; init; }

    /// <summary>
    /// Gets the authentication session returned with the setup challenge.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    [StringLength(
        4096,
        MinimumLength = 20,
        ErrorMessage = "Authentication session must be between 20 and 4096 characters."
    )]
    public required string AuthenticationSession { get; init; }
}
