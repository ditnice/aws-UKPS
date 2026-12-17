using System.ComponentModel.DataAnnotations;
using UKPS.Api.WebApi.Configuration;

namespace UKPS.Api.Application.Authentication;

internal sealed record ReauthenticationOptions : IAppOptions
{
    public static string SectionName => "Reauthentication";

    /// <summary>
    /// How long a step-up token stays usable after the user re-authenticates. Defaults to 5 minutes.
    /// </summary>
    [Range(30, 60 * 60)]
    public int StepUpTokenLifetimeSeconds { get; set; } = 5 * 60;

    public TimeSpan StepUpTokenLifetime => TimeSpan.FromSeconds(StepUpTokenLifetimeSeconds);
}
