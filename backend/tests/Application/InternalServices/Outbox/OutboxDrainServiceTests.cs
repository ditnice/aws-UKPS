using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using UKPS.Api.Application.InternalServices.Outbox;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Outbox;
using UKPS.Api.Tests.Utilities.Fixtures;

namespace UKPS.Api.Tests.Application.InternalServices.Outbox;

[Collection(DatabaseCollection.Name)]
public class OutboxDrainServiceTests(PostgresFixture fixture) : DatabaseTestBase(fixture)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ExecuteAsync_WhenTriggered_ShouldDrainWithoutWaitingForTheInterval()
    {
        var handler = new SignallingHandler();
        await using ServiceProvider provider = BuildProvider(handler);
        using var signal = new OutboxDrainSignal();
        using OutboxDrainService service = NewService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            signal,
            new OutboxOptions { DrainIntervalSeconds = 60 * 60 }
        );
        await AddMessage(1);
        await service.StartAsync(Token);
        // The drain at startup.
        (await handler.Handled.WaitAsync(TimeSpan.FromSeconds(10), Token)).ShouldBeTrue();

        await AddMessage(2);
        signal.Notify();

        (await handler.Handled.WaitAsync(TimeSpan.FromSeconds(10), Token)).ShouldBeTrue();
        await service.StopAsync(Token);
    }

    [Fact]
    public async Task ExecuteAsync_WhenNotTriggered_ShouldDrainAtTheInterval()
    {
        var handler = new SignallingHandler();
        await using ServiceProvider provider = BuildProvider(handler);
        using var signal = new OutboxDrainSignal();
        using OutboxDrainService service = NewService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            signal,
            new OutboxOptions { DrainIntervalSeconds = 1 }
        );
        await AddMessage(1);
        await service.StartAsync(Token);
        (await handler.Handled.WaitAsync(TimeSpan.FromSeconds(10), Token)).ShouldBeTrue();

        await AddMessage(2);

        (await handler.Handled.WaitAsync(TimeSpan.FromSeconds(10), Token)).ShouldBeTrue();
        await service.StopAsync(Token);
    }

    [Fact]
    public async Task ExecuteAsync_WhenDisabled_ShouldNotDrain()
    {
        var scopeFactory = Substitute.For<IServiceScopeFactory>();
        using var signal = new OutboxDrainSignal();
        using OutboxDrainService service = NewService(
            scopeFactory,
            signal,
            new OutboxOptions { DrainEnabled = false }
        );

        await service.StartAsync(Token);
        await service.ExecuteTask!;

        scopeFactory.DidNotReceive().CreateScope();
    }

    private static OutboxDrainService NewService(
        IServiceScopeFactory scopeFactory,
        OutboxDrainSignal signal,
        OutboxOptions options
    ) =>
        new(scopeFactory, signal, Options.Create(options), NullLogger<OutboxDrainService>.Instance);

    private ServiceProvider BuildProvider(IOutboxMessageHandler handler) =>
        new ServiceCollection()
            .AddLogging()
            .AddOptions()
            .AddScoped(_ => Fixture.CreateContext())
            .AddSingleton<IDbContextFactory<AppDbContext>>(new ContextFactory(Fixture))
            .AddSingleton<IDateTimeProvider, SystemDateTimeProvider>()
            .AddSingleton(handler)
            .AddScoped<OutboxDrainer>()
            .AddScoped<OutboxMonitor>()
            .BuildServiceProvider();

    private async Task AddMessage(long sequence)
    {
        DateTime createdAt = DateTime.UtcNow.AddSeconds(-1);
        await AddEntity(
            new OutboxMessage
            {
                Type = "Test",
                EntityKey = "record:1",
                Sequence = sequence,
                Data = "{}",
                CreatedAt = createdAt,
                NextAttemptAt = createdAt,
            },
            Token
        );
    }

    private sealed class ContextFactory(PostgresFixture fixture) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => fixture.CreateContext();
    }

    private sealed class SignallingHandler : IOutboxMessageHandler
    {
        public SemaphoreSlim Handled { get; } = new(0);
        public string MessageType => "Test";

        public Task Handle(string data, CancellationToken cancellationToken)
        {
            Handled.Release();
            return Task.CompletedTask;
        }
    }
}
