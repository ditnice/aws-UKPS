using System.Web;
using Amazon;
using Amazon.Runtime;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Shouldly;
using UKPS.Api.Persistence;

namespace UKPS.Api.Tests.Persistence;

public sealed class DatabaseDataSourceFactoryTests
{
    private const string Host = "ukps-dev-backend.cluster-abc.eu-west-2.rds.amazonaws.com";

    [Fact]
    public async Task GenerateAuthTokenAsync_ShouldSignConnectRequestForDatabaseUser()
    {
        string token = await DatabaseDataSourceFactory.GenerateAuthTokenAsync(
            new BasicAWSCredentials("AKIAEXAMPLE", "example-secret-key"),
            RegionEndpoint.EUWest2,
            Host,
            5432,
            "ukps_backend_app"
        );

        token.ShouldStartWith($"{Host}:5432/?");
        var query = HttpUtility.ParseQueryString(
            token[token.IndexOf('?', StringComparison.Ordinal)..]
        );
        query["Action"].ShouldBe("connect");
        query["DBUser"].ShouldBe("ukps_backend_app");
        query["X-Amz-Credential"].ShouldNotBeNull().ShouldContain("/eu-west-2/rds-db/");
        query["X-Amz-Signature"].ShouldNotBeNullOrEmpty();
    }

    // Npgsql refuses a data source with both a password and a password provider, so this
    // builds only if the connection string's own password is used.
    [Fact]
    public void Create_ShouldUseConnectionStringPassword_WhenDefaultConnectionExists()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>(StringComparer.Ordinal)
                {
                    ["ConnectionStrings:DefaultConnection"] =
                        "Host=localhost;Database=ukps_backend;Username=postgres;Password=postgres",
                    [$"{DatabaseOptions.SectionName}:UseIamAuthentication"] = "true",
                }
            )
            .Build();

        Should.NotThrow(() =>
        {
            using NpgsqlDataSource dataSource = DatabaseDataSourceFactory.Create(configuration);
        });
    }
}
