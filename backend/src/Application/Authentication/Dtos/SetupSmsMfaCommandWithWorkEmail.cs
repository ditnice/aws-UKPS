using System.ComponentModel.DataAnnotations;

namespace UKPS.Api.Application.Authentication.Dtos;

/// <summary>
/// Sets up SMS multi-factor authentication for a user identified by their work email.
/// </summary>
public record SetupSmsMfaCommandWithWorkEmail : SetupSmsMfaCommand
{
    /// <summary>
    /// Gets the work email address used to identify the user.
    /// </summary>
    [EmailAddress]
    public required string WorkEmail { get; init; }
}
