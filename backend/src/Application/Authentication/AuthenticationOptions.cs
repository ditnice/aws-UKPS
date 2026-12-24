namespace UKPS.Api.Application.Authentication;

internal sealed record AuthenticationOptions
{
    public required bool CanSelfResetMfa { get; init; }
}
