namespace UKPS.Api.Application.Authentication.Dtos;

/// <summary>
/// Sets up SMS multi-factor authentication for a user identified by their setup token.
/// </summary>
public record SetupSmsMfaCommandWithSetupToken : SetupSmsMfaCommand
{
    /// <summary>
    /// Gets the unique token used to identify and validate the pending user setup request.
    /// </summary>
    public required Guid SetupToken { get; init; }
}
