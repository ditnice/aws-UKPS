using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shouldly;
using UKPS.Api.Persistence;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;

namespace UKPS.Api.Tests.Persistence;

[Collection(DatabaseCollection.Name)]
public sealed class WebApplicationDatabaseWarmUpExtensionsTests(PostgresFixture fixture)
{
    // Nothing listens on port 1, so opening a connection is refused straight away.
    private const string UnreachableConnectionString =
        "Host=127.0.0.1;Port=1;Database=ukps;Username=ukps;Password=ukps";

    private static readonly string WarmUpCategory =
        typeof(WebApplicationDatabaseWarmUpExtensions).FullName!;

    [Fact]
    public async Task WarmUpDatabase_ShouldThrow_WhenApplicationIsNull()
    {
        WebApplication? app = null;

        Func<Task> act = () => app!.WarmUpDatabase();

        await Should.ThrowAsync<ArgumentNullException>(act);
    }

    [Fact]
    public async Task WarmUpDatabase_ShouldLogNothing_WhenDatabaseIsReachable()
    {
        await using AppDbContext context = fixture.CreateContext();
        string connectionString = context.Database.GetConnectionString()!;
        using MockLoggerProvider logs = new();
        await using WebApplication app = CreateApplication(connectionString, logs);

        await app.WarmUpDatabase();

        // Only the warm-up's own entries: EF Core logs model validation Warnings the first time
        // a process builds the model, which depends on test order.
        WarmUpEntries(logs).ShouldBeEmpty();
        logs.Entries.ShouldNotContain(entry => entry.LogLevel >= LogLevel.Error);
    }

    [Fact]
    public async Task WarmUpDatabase_ShouldLogWarningWithTheException_WhenConnectionFails()
    {
        using MockLoggerProvider logs = new();
        await using WebApplication app = CreateApplication(UnreachableConnectionString, logs);

        await app.WarmUpDatabase();

        LogEntry warning = WarmUpEntries(logs).ShouldHaveSingleItem();
        warning.LogLevel.ShouldBe(LogLevel.Warning);
        warning.Exception.ShouldNotBeNull();
    }

    [Fact]
    public async Task WarmUpDatabase_ShouldLeaveEfCoreToLogAnError_WhenConnectionFails()
    {
        using MockLoggerProvider logs = new();
        await using WebApplication app = CreateApplication(UnreachableConnectionString, logs);

        await app.WarmUpDatabase();

        // This Error raises the backend error-logs alarm, which the warm-up relies on.
        logs.Entries.ShouldContain(entry =>
            string.Equals(
                entry.CategoryName,
                DbLoggerCategory.Database.Connection.Name,
                StringComparison.Ordinal
            )
            && entry.LogLevel == LogLevel.Error
        );
    }

    [Fact]
    public async Task WarmUpDatabase_ShouldLogNothing_WhenApplicationIsStopping()
    {
        using MockLoggerProvider logs = new();
        await using WebApplication app = CreateApplication(UnreachableConnectionString, logs);
        app.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();

        await app.WarmUpDatabase();

        WarmUpEntries(logs).ShouldBeEmpty();
        logs.Entries.ShouldNotContain(entry => entry.LogLevel >= LogLevel.Error);
    }

    private static IEnumerable<LogEntry> WarmUpEntries(MockLoggerProvider logs) =>
        logs.Entries.Where(entry =>
            string.Equals(entry.CategoryName, WarmUpCategory, StringComparison.Ordinal)
        );

    private static WebApplication CreateApplication(
        string connectionString,
        MockLoggerProvider logs
    )
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();

        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(logs);

        builder.Services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention()
        );

        return builder.Build();
    }
}
