using UKPS.Api.WebApi.Configuration;

namespace UKPS.Api.Persistence;

internal sealed record DatabaseOptions : IAppOptions
{
    public static string SectionName => "Database";
    public bool MigrateOnStartup { get; init; }
    public string? Host { get; init; }
    public string? Name { get; init; }
    public string? Password { get; init; }

    /// <summary>
    /// ARN of a Secrets Manager secret holding the database password under "password", as RDS
    /// writes for a managed master user. When set, the password is read from it periodically
    /// instead of from <see cref="Password"/>, so a rotated password is picked up without a restart.
    /// </summary>
    public string? PasswordSecretArn { get; init; }
    public int? Port { get; init; }
    public string? RootCertificate { get; init; }
    public string? Username { get; init; }
}
