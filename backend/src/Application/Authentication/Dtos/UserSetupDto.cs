namespace UKPS.Api.Application.Authentication.Dtos;

/// <summary>
/// Represents the outcome of a successful user setup.
/// </summary>
public record UserSetupDto
{
    /// <summary>
    /// Gets the work email address the user signs in with.
    /// </summary>
    public required string WorkEmail { get; init; }
}
