using Microsoft.EntityFrameworkCore;

namespace UKPS.Api.Persistence;

internal static partial class WebApplicationDatabaseWarmUpExtensions
{
    private static readonly TimeSpan WarmUpTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Builds the EF Core model and opens the first database connection before the app starts
    /// serving, so the first request after a deploy (a readiness check or a user) does not pay
    /// for it. Best-effort: a failure is logged as a Warning here and startup carries on.
    /// </summary>
    /// <remarks>
    /// When the connection fails, EF Core also logs it at Error level, which raises the backend
    /// error-logs alarm. That is intended, since the app cannot serve requests without the
    /// database. EF Core's entry does not include the exception, so the Warning here is the one
    /// that carries the cause. A warm-up that times out is logged only here.
    /// </remarks>
    public static async Task WarmUpDatabase(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        DatabaseOptions settings =
            app.Configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>()
            ?? new DatabaseOptions();

        if (!settings.WarmUpOnStartup)
        {
            return;
        }

        ILogger logger = app
            .Services.GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(WebApplicationDatabaseWarmUpExtensions));
        IHostApplicationLifetime lifetime =
            app.Services.GetRequiredService<IHostApplicationLifetime>();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            lifetime.ApplicationStopping
        );
        timeout.CancelAfter(WarmUpTimeout);

#pragma warning disable CA1031 // Do not catch general exception types
        try
        {
            await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
            AppDbContext dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // Reading the model builds it; opening the connection (rather than CanConnectAsync,
            // which swallows the error) lets a failure be logged with its cause.
            _ = dbContext.Model;
            await dbContext.Database.OpenConnectionAsync(timeout.Token);
            await dbContext.Database.CloseConnectionAsync();
        }
        catch (OperationCanceledException)
            when (lifetime.ApplicationStopping.IsCancellationRequested)
        {
            // The app is shutting down, so there is nothing to warm up for.
        }
        catch (OperationCanceledException)
        {
            LogWarmUpTimedOut(logger, WarmUpTimeout.TotalSeconds);
        }
        catch (Exception ex)
        {
            LogWarmUpFailed(logger, ex);
        }
#pragma warning restore CA1031 // Do not catch general exception types
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Database warm-up failed; the first request will retry."
    )]
    private static partial void LogWarmUpFailed(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Database warm-up did not finish within {TimeoutSeconds} seconds; continuing startup."
    )]
    private static partial void LogWarmUpTimedOut(ILogger logger, double timeoutSeconds);
}
