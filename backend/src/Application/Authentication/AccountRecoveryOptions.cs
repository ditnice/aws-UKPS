using System.ComponentModel.DataAnnotations;
using UKPS.Api.WebApi.Configuration;

namespace UKPS.Api.Application.Authentication;

internal sealed record AccountRecoveryOptions : IAppOptions
{
    public static string SectionName => "AccountRecovery";

    /// <summary>
    /// How long after being requested a pending email change remains usable. Defaults to 2 hours.
    /// </summary>
    [Range(60, int.MaxValue)]
    public int PendingEmailChangeTimeoutSeconds { get; set; } = 2 * 60 * 60;

    public TimeSpan PendingEmailChangeTimeout =>
        TimeSpan.FromSeconds(PendingEmailChangeTimeoutSeconds);

    /// <summary>
    /// How long an emailed MFA reset link remains usable. Defaults to 30 minutes.
    /// </summary>
    [Range(60, int.MaxValue)]
    public int MfaResetTokenLifetimeSeconds { get; set; } = 30 * 60;

    public TimeSpan MfaResetTokenLifetime => TimeSpan.FromSeconds(MfaResetTokenLifetimeSeconds);

    /// <summary>
    /// The least time an MFA reset request takes, so its duration does not reveal whether the
    /// account exists. Keep above the slowest normal request. Defaults to 2 seconds.
    /// </summary>
    [Range(0, 30_000)]
    public int MfaResetMinimumDurationMilliseconds { get; set; } = 2_000;

    public TimeSpan MfaResetMinimumDuration =>
        TimeSpan.FromMilliseconds(MfaResetMinimumDurationMilliseconds);
}
