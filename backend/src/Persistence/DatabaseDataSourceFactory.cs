using Amazon;
using Amazon.Extensions.NETCore.Setup;
using Amazon.RDS.Util;
using Amazon.Runtime;
using Npgsql;

namespace UKPS.Api.Persistence;

internal static class DatabaseDataSourceFactory
{
    // An IAM authentication token is valid for 15 minutes, and only when a connection is opened:
    // connections already open stay open after it expires. Refreshing well inside that window
    // means a new connection never uses an expired token.
    internal static readonly TimeSpan TokenRefreshInterval = TimeSpan.FromMinutes(10);
    internal static readonly TimeSpan TokenRetryInterval = TimeSpan.FromSeconds(10);

    public static NpgsqlDataSource Create(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var dataSourceBuilder = new NpgsqlDataSourceBuilder(
            DatabaseConnectionStringFactory.GetConnectionString(configuration)
        );

        if (DatabaseConnectionStringFactory.UsesIamAuthentication(configuration))
        {
            NpgsqlConnectionStringBuilder settings = dataSourceBuilder.ConnectionStringBuilder;
            AWSOptions awsOptions = configuration.GetAWSOptions();
            string host = settings.Host!;
            int port = settings.Port;
            string username = settings.Username!;

            dataSourceBuilder.UsePeriodicPasswordProvider(
                (_, _) =>
                    GenerateAuthTokenAsync(
                        awsOptions.Credentials,
                        awsOptions.Region,
                        host,
                        port,
                        username
                    ),
                TokenRefreshInterval,
                TokenRetryInterval
            );
        }

        return dataSourceBuilder.Build();
    }

    /// <summary>
    /// Signs an IAM authentication token for the database user. Signing is local, so this makes
    /// no network call. With no credentials or region given, the SDK's defaults are used: in ECS,
    /// the task role's credentials and the task's region.
    /// </summary>
    internal static async ValueTask<string> GenerateAuthTokenAsync(
        AWSCredentials? credentials,
        RegionEndpoint? region,
        string host,
        int port,
        string username
    ) =>
        (credentials, region) switch
        {
            (not null, not null) => await RDSAuthTokenGenerator.GenerateAuthTokenAsync(
                credentials,
                region,
                host,
                port,
                username
            ),
            (not null, null) => await RDSAuthTokenGenerator.GenerateAuthTokenAsync(
                credentials,
                host,
                port,
                username
            ),
            (null, not null) => await RDSAuthTokenGenerator.GenerateAuthTokenAsync(
                region,
                host,
                port,
                username
            ),
            (null, null) => await RDSAuthTokenGenerator.GenerateAuthTokenAsync(
                host,
                port,
                username
            ),
        };
}
