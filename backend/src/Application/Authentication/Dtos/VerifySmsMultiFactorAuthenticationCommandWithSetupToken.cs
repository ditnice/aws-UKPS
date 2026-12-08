using System.ComponentModel.DataAnnotations;

namespace UKPS.Api.Application.Authentication.Dtos
{
    /// <summary>
    /// Verifies SMS multi-factor authentication setup for a user identified by their setup token.
    /// </summary>
    public record VerifySmsMultiFactorAuthenticationCommandWithSetupToken
        : VerifySmsMultiFactorAuthenticationCommand
    {
        /// <summary>
        /// Gets the unique token associated with the user onboarding record.
        /// </summary>
        [Required]
        public required Guid SetupToken { get; init; }
    }
}
