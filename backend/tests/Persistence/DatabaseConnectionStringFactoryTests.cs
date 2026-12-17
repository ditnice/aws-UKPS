using Microsoft.Extensions.Configuration;
using Npgsql;
using Shouldly;
using UKPS.Api.Persistence;

namespace UKPS.Api.Tests.Persistence;

public sealed class DatabaseConnectionStringFactoryTests
{
    [Fact]
    public void GetConnectionString_ShouldReturnConfiguredConnectionString_WhenDefaultConnectionExists()
    {
        const string connectionString =
            "Host=localhost;Port=5432;Database=ukps_backend;Username=postgres;Password=postgres";
        IConfiguration configuration = CreateConfiguration(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["ConnectionStrings:DefaultConnection"] = connectionString,
                [$"{DatabaseOptions.SectionName}:Host"] = "aurora.example.com",
            }
        );

        string result = DatabaseConnectionStringFactory.GetConnectionString(configuration);

        result.ShouldBe(connectionString);
    }

    [Fact]
    public void GetConnectionString_ShouldBuildConnectionString_WhenDatabaseConfigurationExists()
    {
        IConfiguration configuration = CreateConfiguration(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [$"{DatabaseOptions.SectionName}:Host"] = "aurora.example.com",
                [$"{DatabaseOptions.SectionName}:Name"] = "ukpsdev_backend",
                [$"{DatabaseOptions.SectionName}:Password"] = "secret-password",
                [$"{DatabaseOptions.SectionName}:Port"] = "5432",
                [$"{DatabaseOptions.SectionName}:RootCertificate"] =
                    "/app/certs/eu-west-2-bundle.pem",
                [$"{DatabaseOptions.SectionName}:Username"] = "ukpsadmin",
            }
        );

        string result = DatabaseConnectionStringFactory.GetConnectionString(configuration);
        var builder = new NpgsqlConnectionStringBuilder(result);

        builder.Host.ShouldBe("aurora.example.com");
        builder.Port.ShouldBe(5432);
        builder.Database.ShouldBe("ukpsdev_backend");
        builder.Username.ShouldBe("ukpsadmin");
        builder.Password.ShouldBe("secret-password");
        builder.SslMode.ShouldBe(SslMode.VerifyFull);
        builder.RootCertificate.ShouldBe("/app/certs/eu-west-2-bundle.pem");
    }

    [Fact]
    public void GetConnectionString_ShouldThrow_WhenConnectionConfigurationIsMissing()
    {
        IConfiguration configuration = CreateConfiguration(
            new Dictionary<string, string?>(StringComparer.Ordinal)
        );

        Should.Throw<InvalidOperationException>(() =>
            DatabaseConnectionStringFactory.GetConnectionString(configuration)
        );
    }

    [Fact]
    public void GetConnectionString_ShouldThrow_WhenRootCertificateIsMissing()
    {
        IConfiguration configuration = CreateConfiguration(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [$"{DatabaseOptions.SectionName}:Host"] = "aurora.example.com",
                [$"{DatabaseOptions.SectionName}:Name"] = "ukps_backend",
                [$"{DatabaseOptions.SectionName}:Username"] = "ukpsadmin",
                [$"{DatabaseOptions.SectionName}:Password"] = "test-password",
            }
        );

        var exception = Should.Throw<InvalidOperationException>(() =>
            DatabaseConnectionStringFactory.GetConnectionString(configuration)
        );

        exception.Message.ShouldBe(
            "Database connection string is not configured. Set ConnectionStrings:DefaultConnection or Database:RootCertificate."
        );
    }

    [Fact]
    public void GetConnectionString_ShouldOmitPassword_WhenPasswordSecretArnIsSet()
    {
        IConfiguration configuration = CreateConfiguration(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [$"{DatabaseOptions.SectionName}:Host"] = "aurora.example.com",
                [$"{DatabaseOptions.SectionName}:Name"] = "ukpsdev_backend",
                [$"{DatabaseOptions.SectionName}:Password"] = "stale-password",
                [$"{DatabaseOptions.SectionName}:PasswordSecretArn"] =
                    "arn:aws:secretsmanager:eu-west-2:123456789012:secret:rds!cluster-abc",
                [$"{DatabaseOptions.SectionName}:RootCertificate"] =
                    "/app/certs/eu-west-2-bundle.pem",
                [$"{DatabaseOptions.SectionName}:Username"] = "ukpsadmin",
            }
        );

        string result = DatabaseConnectionStringFactory.GetConnectionString(configuration);
        var builder = new NpgsqlConnectionStringBuilder(result);

        builder.Password.ShouldBeNull();
        builder.Username.ShouldBe("ukpsadmin");
    }

    [Fact]
    public void GetConnectionString_ShouldNotRequirePassword_WhenPasswordSecretArnIsSet()
    {
        IConfiguration configuration = CreateConfiguration(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [$"{DatabaseOptions.SectionName}:Host"] = "aurora.example.com",
                [$"{DatabaseOptions.SectionName}:Name"] = "ukpsdev_backend",
                [$"{DatabaseOptions.SectionName}:PasswordSecretArn"] =
                    "arn:aws:secretsmanager:eu-west-2:123456789012:secret:rds!cluster-abc",
                [$"{DatabaseOptions.SectionName}:RootCertificate"] =
                    "/app/certs/eu-west-2-bundle.pem",
                [$"{DatabaseOptions.SectionName}:Username"] = "ukpsadmin",
            }
        );

        Should.NotThrow(() => DatabaseConnectionStringFactory.GetConnectionString(configuration));
    }

    private static IConfiguration CreateConfiguration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();
}
