using Microsoft.Extensions.Options;
using UKPS.Api.WebApi.OpenApi;

namespace UKPS.Api.Application.InternalServices.Outbox;

/// <summary>
/// Drains the outbox when triggered and at an interval, and checks on it at the same interval. The
/// two run separately, so that a long drain cannot delay an alert.
/// </summary>
internal sealed partial class OutboxDrainService(
    IServiceScopeFactory serviceScopeFactory,
    OutboxDrainSignal drainSignal,
    IOptions<OutboxOptions> options,
    ILogger<OutboxDrainService> logger
) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Hosted services also start while the build generates the OpenAPI documents, with no database.
        if (!options.Value.DrainEnabled || OpenApiDocumentGeneration.IsRunning)
        {
            LogDrainDisabled();
            return Task.CompletedTask;
        }

        return Task.WhenAll(DrainRepeatedly(stoppingToken), CheckRepeatedly(stoppingToken));
    }

    private async Task DrainRepeatedly(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await Run<OutboxDrainer>(drainer => drainer.Drain(stoppingToken), stoppingToken);
            await drainSignal.Wait(options.Value.DrainInterval, stoppingToken);
        }
    }

    private async Task CheckRepeatedly(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // Waits first, to give the drain time to catch up after a restart.
            await Task.Delay(options.Value.DrainInterval, stoppingToken);
            await Run<OutboxMonitor>(x => x.CheckForOldMessages(stoppingToken), stoppingToken);
            await Run<OutboxMonitor>(x => x.DeleteExpiredFailures(stoppingToken), stoppingToken);
        }
    }

    private async Task Run<T>(Func<T, Task> action, CancellationToken stoppingToken)
        where T : notnull
    {
#pragma warning disable CA1031 // Do not catch general exception types
        try
        {
            await using AsyncServiceScope scope = serviceScopeFactory.CreateAsyncScope();
            await action(scope.ServiceProvider.GetRequiredService<T>());
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogRunFailed(ex, typeof(T).Name);
        }
#pragma warning restore CA1031 // Do not catch general exception types
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The outbox drain is disabled.")]
    private partial void LogDrainDisabled();

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "{Task} failed. It will run again at the next interval."
    )]
    private partial void LogRunFailed(Exception ex, string task);
}
