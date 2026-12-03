using System.ComponentModel.DataAnnotations;

namespace UKPS.Api.Application.Authentication.Dtos;

/// <summary>
/// Completes re-authentication by answering the MFA challenge returned when it was started.
/// </summary>
public record CompleteReauthenticationCommand
{
    /// <summary>
    /// Gets the authentication session returned by the start of re-authentication.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public required string AuthenticationSession { get; init; }

    /// <summary>
    /// Gets the code from the user's current authenticator app or text message.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public required string Code { get; init; }
}
