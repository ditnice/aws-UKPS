namespace UKPS.Api.Application.Users.Dtos;

/// <summary>
/// Identifies the user whose onboarding email should be resent.
/// </summary>
public sealed record ResendOnboardingEmailCommandDto
{
    /// <summary>
    /// The user to resend the onboarding email to.
    /// </summary>
    public required int UserId { get; init; }

    /// <summary>
    /// The organisation the resend is being made on behalf of.
    /// </summary>
    public required int OrganisationId { get; init; }
}
