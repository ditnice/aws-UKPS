using Npgsql;

namespace UKPS.Api.Persistence;

internal static class DatabaseConnectionStringFactory
{
    public static string GetConnectionString(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        string? configuredConnectionString = configuration.GetConnectionString("DefaultConnection");
        if (!string.IsNullOrWhiteSpace(configuredConnectionString))
        {
            return configuredConnectionString;
        }

        DatabaseOptions settings =
            configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>()
            ?? new DatabaseOptions();

        EnsureConfigured(settings.Host, nameof(DatabaseOptions.Host));
        EnsureConfigured(settings.Name, nameof(DatabaseOptions.Name));
        EnsureConfigured(settings.Username, nameof(DatabaseOptions.Username));
        if (!settings.UseIamAuthentication)
        {
            EnsureConfigured(settings.Password, nameof(DatabaseOptions.Password));
        }
        EnsureConfigured(settings.RootCertificate, nameof(DatabaseOptions.RootCertificate));

        return new NpgsqlConnectionStringBuilder
        {
            Host = settings.Host,
            Port = settings.Port ?? 5432,
            Database = settings.Name,
            Username = settings.Username,
            // Left out with IAM authentication: see DatabaseDataSourceFactory.
            Password = settings.UseIamAuthentication ? null : settings.Password,
            SslMode = SslMode.VerifyFull,
            RootCertificate = settings.RootCertificate,
        }.ConnectionString;
    }

    /// <summary>
    /// Whether the app signs in with IAM database authentication. A full connection string (as in
    /// local development and tests) takes precedence, and carries its own password.
    /// </summary>
    public static bool UsesIamAuthentication(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        if (!string.IsNullOrWhiteSpace(configuration.GetConnectionString("DefaultConnection")))
        {
            return false;
        }

        return configuration
                .GetSection(DatabaseOptions.SectionName)
                .Get<DatabaseOptions>()
                ?.UseIamAuthentication
            ?? false;
    }

    private static void EnsureConfigured(string? value, string settingName)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        throw new InvalidOperationException(
            $"Database connection string is not configured. Set ConnectionStrings:DefaultConnection or Database:{settingName}."
        );
    }
}
