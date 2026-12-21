using UKPS.Api.WebApi.Configuration;

namespace UKPS.Api.Persistence;

internal sealed record DatabaseOptions : IAppOptions
{
    public static string SectionName => "Database";
    public bool MigrateOnStartup { get; init; }
    public bool WarmUpOnStartup { get; init; } = true;
    public string? Host { get; init; }
    public string? Name { get; init; }
    public string? Password { get; init; }
    public int? Port { get; init; }
    public string? RootCertificate { get; init; }

    /// <summary>
    /// When true, the app signs in with IAM database authentication instead of a password: it
    /// signs a short-lived token for <see cref="Username"/> with its AWS credentials, refreshed
    /// periodically. <see cref="Password"/> is then not used.
    /// </summary>
    public bool UseIamAuthentication { get; init; }
    public string? Username { get; init; }
}
