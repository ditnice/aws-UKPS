namespace UKPS.Api.Application.InternalServices.Identity;

internal sealed record MfaOptions
{
    public bool? AuthenticatorAppEnabled { get; init; }
    public bool? SmsEnabled { get; init; }
    public static MfaOptions AllDisabled =>
        new() { AuthenticatorAppEnabled = false, SmsEnabled = false };
}
