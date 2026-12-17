using System.Text.Json;
using Amazon.Extensions.NETCore.Setup;
using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using Npgsql;

namespace UKPS.Api.Persistence;

internal static class DatabaseDataSourceFactory
{
    // RDS rotates a managed master password every 7 days and the old one stops working at once.
    // New connections use the cached password until the next refresh, so this bounds how long
    // they can fail after a rotation. Connections already open are not affected.
    internal static readonly TimeSpan PasswordRefreshInterval = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan PasswordRetryInterval = TimeSpan.FromSeconds(10);

    public static NpgsqlDataSource Create(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var dataSourceBuilder = new NpgsqlDataSourceBuilder(
            DatabaseConnectionStringFactory.GetConnectionString(configuration)
        );

        string? passwordSecretArn = GetPasswordSecretArn(configuration);
        if (passwordSecretArn is not null)
        {
            AWSOptions awsOptions = configuration.GetAWSOptions();
            IAmazonSecretsManager secretsManager =
                awsOptions.CreateServiceClient<IAmazonSecretsManager>();

            dataSourceBuilder.UsePeriodicPasswordProvider(
                (_, cancellationToken) =>
                    ReadPasswordAsync(secretsManager, passwordSecretArn, cancellationToken),
                PasswordRefreshInterval,
                PasswordRetryInterval
            );
        }

        return dataSourceBuilder.Build();
    }

    // A full connection string (as in local development and tests) takes precedence, and
    // carries its own password.
    private static string? GetPasswordSecretArn(IConfiguration configuration)
    {
        if (!string.IsNullOrWhiteSpace(configuration.GetConnectionString("DefaultConnection")))
        {
            return null;
        }

        string? arn = configuration
            .GetSection(DatabaseOptions.SectionName)
            .Get<DatabaseOptions>()
            ?.PasswordSecretArn;
        return string.IsNullOrWhiteSpace(arn) ? null : arn;
    }

    internal static async ValueTask<string> ReadPasswordAsync(
        IAmazonSecretsManager secretsManager,
        string secretArn,
        CancellationToken cancellationToken
    )
    {
        GetSecretValueResponse response = await secretsManager.GetSecretValueAsync(
            new GetSecretValueRequest { SecretId = secretArn },
            cancellationToken
        );

        return ParsePassword(response.SecretString);
    }

    internal static string ParsePassword(string? secretString)
    {
        if (string.IsNullOrWhiteSpace(secretString))
        {
            throw new InvalidOperationException("The database password secret has no value.");
        }

        using JsonDocument document = JsonDocument.Parse(secretString);
        if (
            document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("password", out JsonElement password)
            && password.ValueKind == JsonValueKind.String
            && !string.IsNullOrEmpty(password.GetString())
        )
        {
            return password.GetString()!;
        }

        // The message never includes the secret's content.
        throw new InvalidOperationException(
            "The database password secret does not contain a \"password\" string."
        );
    }
}
