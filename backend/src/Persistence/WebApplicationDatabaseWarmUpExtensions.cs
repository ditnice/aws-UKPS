namespace UKPS.Api.Persistence;

internal static partial class WebApplicationDatabaseWarmUpExtensions
{
    private static readonly TimeSpan WarmUpTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Builds the EF Core model and opens the first database connection before the app starts
    /// serving, so the first request after a deploy (a readiness check or a user) does not pay
    /// for it. Best-effort: a failure is logged and startup carries on.
    /// </summary>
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

        try
        {
            using var scope = app.Services.CreateScope();
            AppDbContext dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            if (!await dbContext.Database.CanConnectAsync(timeout.Token))
            {
                LogWarmUpCouldNotConnect(logger);
            }
        }
        catch (OperationCanceledException)
        {
            LogWarmUpTimedOut(logger, WarmUpTimeout.TotalSeconds);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Database warm-up could not connect; the first request will retry."
    )]
    private static partial void LogWarmUpCouldNotConnect(ILogger logger);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Database warm-up did not finish within {TimeoutSeconds} seconds; continuing startup."
    )]
    private static partial void LogWarmUpTimedOut(ILogger logger, double timeoutSeconds);
}
