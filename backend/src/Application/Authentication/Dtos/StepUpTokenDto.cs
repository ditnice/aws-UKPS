namespace UKPS.Api.Application.Authentication.Dtos;

/// <summary>
/// A short-lived, single-use token proving the user has just re-authenticated.
/// Send it in the <c>X-Step-Up-Token</c> header of the protected request.
/// </summary>
public sealed record StepUpTokenDto
{
    /// <summary>
    /// Gets the step-up token.
    /// </summary>
    public required string StepUpToken { get; init; }

    /// <summary>
    /// Gets when the token stops being accepted.
    /// </summary>
    public required DateTimeOffset ExpiresAt { get; init; }
}
