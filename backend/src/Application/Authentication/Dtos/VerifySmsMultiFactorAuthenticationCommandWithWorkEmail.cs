using System.ComponentModel.DataAnnotations;

namespace UKPS.Api.Application.Authentication.Dtos
{
    /// <summary>
    /// Verifies SMS multi-factor authentication setup for a user identified by their work email.
    /// </summary>
    public record VerifySmsMultiFactorAuthenticationCommandWithWorkEmail
        : VerifySmsMultiFactorAuthenticationCommand
    {
        /// <summary>
        /// Gets the work email address used to identify the user.
        /// </summary>
        [EmailAddress]
        public required string WorkEmail { get; init; }
    }
}
