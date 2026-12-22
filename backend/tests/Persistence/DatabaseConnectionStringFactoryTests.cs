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
    public void GetConnectionString_ShouldOmitPassword_WhenUsingIamAuthentication()
    {
        IConfiguration configuration = CreateConfiguration(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [$"{DatabaseOptions.SectionName}:Host"] = "aurora.example.com",
                [$"{DatabaseOptions.SectionName}:Name"] = "ukpsdev_backend",
                [$"{DatabaseOptions.SectionName}:Password"] = "stale-password",
                [$"{DatabaseOptions.SectionName}:UseIamAuthentication"] = "true",
                [$"{DatabaseOptions.SectionName}:RootCertificate"] =
                    "/app/certs/eu-west-2-bundle.pem",
                [$"{DatabaseOptions.SectionName}:Username"] = "ukps_backend_app",
            }
        );

        string result = DatabaseConnectionStringFactory.GetConnectionString(configuration);
        var builder = new NpgsqlConnectionStringBuilder(result);

        builder.Password.ShouldBeNull();
        builder.Username.ShouldBe("ukps_backend_app");
    }

    [Fact]
    public void GetConnectionString_ShouldNotRequirePassword_WhenUsingIamAuthentication()
    {
        IConfiguration configuration = CreateConfiguration(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [$"{DatabaseOptions.SectionName}:Host"] = "aurora.example.com",
                [$"{DatabaseOptions.SectionName}:Name"] = "ukpsdev_backend",
                [$"{DatabaseOptions.SectionName}:UseIamAuthentication"] = "true",
                [$"{DatabaseOptions.SectionName}:RootCertificate"] =
                    "/app/certs/eu-west-2-bundle.pem",
                [$"{DatabaseOptions.SectionName}:Username"] = "ukps_backend_app",
            }
        );

        Should.NotThrow(() => DatabaseConnectionStringFactory.GetConnectionString(configuration));
    }

    [Fact]
    public void UsesIamAuthentication_ShouldBeTrue_WhenEnabled()
    {
        IConfiguration configuration = CreateConfiguration(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [$"{DatabaseOptions.SectionName}:UseIamAuthentication"] = "true",
            }
        );

        DatabaseConnectionStringFactory.UsesIamAuthentication(configuration).ShouldBeTrue();
    }

    [Fact]
    public void UsesIamAuthentication_ShouldBeFalse_WhenDefaultConnectionExists()
    {
        IConfiguration configuration = CreateConfiguration(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["ConnectionStrings:DefaultConnection"] =
                    "Host=localhost;Database=ukps_backend;Username=postgres;Password=postgres",
                [$"{DatabaseOptions.SectionName}:UseIamAuthentication"] = "true",
            }
        );

        DatabaseConnectionStringFactory.UsesIamAuthentication(configuration).ShouldBeFalse();
    }

    [Fact]
    public void UsesIamAuthentication_ShouldBeFalse_ByDefault()
    {
        IConfiguration configuration = CreateConfiguration(
            new Dictionary<string, string?>(StringComparer.Ordinal)
        );

        DatabaseConnectionStringFactory.UsesIamAuthentication(configuration).ShouldBeFalse();
    }

    private static IConfiguration CreateConfiguration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();
}
