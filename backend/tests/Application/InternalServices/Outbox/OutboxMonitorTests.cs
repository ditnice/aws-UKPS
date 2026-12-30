using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Shouldly;
using UKPS.Api.Application.InternalServices.Outbox;
using UKPS.Api.Persistence.Entities.Outbox;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;

namespace UKPS.Api.Tests.Application.InternalServices.Outbox;

[Collection(DatabaseCollection.Name)]
public class OutboxMonitorTests : DatabaseTestBase
{
    private static readonly DateTime _now = new(2026, 9, 1, 16, 0, 0, DateTimeKind.Utc);
    private readonly ServiceTestHarness<OutboxMonitor> _harness;
    private long _sequence;

    public OutboxMonitorTests(PostgresFixture fixture)
        : base(fixture)
    {
        _harness = new ServiceTestHarness<OutboxMonitor>(Context);
        _harness.UpdateCurrentTime(_now);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CheckForOldMessages_WhenAMessageHasWaitedTooLong_ShouldLogAnError()
    {
        OutboxMessage old = await AddMessage("record:1", _now.AddMinutes(-16));

        await _harness.Service.CheckForOldMessages(Token);

        LogEntry entry = _harness.Logs.Entries.Single(x => x.LogLevel == LogLevel.Error);
        entry.Message.ShouldContain(old.Id.ToString());
    }

    [Fact]
    public async Task CheckForOldMessages_WhenMessagesAreRecentOrHeldBackByAFailure_ShouldNotLogAnError()
    {
        await AddMessage("record:1", _now.AddMinutes(-14));
        await AddMessage("record:2", _now.AddDays(-1), failedAt: _now.AddDays(-1));
        await AddMessage("record:2", _now.AddDays(-1));

        await _harness.Service.CheckForOldMessages(Token);

        _harness.Logs.Entries.ShouldNotContain(x => x.LogLevel == LogLevel.Error);
    }

    [Fact]
    public async Task DeleteExpiredFailures_ShouldDeleteOnlyMessagesThatFailedOverThirtyDaysAgo()
    {
        OutboxMessage expired = await AddMessage(
            "record:1",
            _now.AddDays(-32),
            failedAt: _now.AddDays(-31)
        );
        OutboxMessage recent = await AddMessage(
            "record:2",
            _now.AddDays(-32),
            failedAt: _now.AddDays(-29)
        );
        OutboxMessage pending = await AddMessage("record:3", _now.AddDays(-32));

        await _harness.Service.DeleteExpiredFailures(Token);

        List<Guid> remaining = await Context
            .OutboxMessages.OrderBy(m => m.Sequence)
            .Select(m => m.Id)
            .ToListAsync(Token);
        remaining.ShouldBe([recent.Id, pending.Id]);
        _harness.Logs.Entries.ShouldContain(x =>
            x.LogLevel == LogLevel.Warning
            && x.Message.Contains(expired.Id.ToString(), StringComparison.Ordinal)
        );
    }

    private Task<OutboxMessage> AddMessage(
        string entityKey,
        DateTime createdAt,
        DateTime? failedAt = null
    ) =>
        AddEntity(
            new OutboxMessage
            {
                Type = "Test",
                EntityKey = entityKey,
                Sequence = ++_sequence,
                Data = "{}",
                CreatedAt = createdAt,
                NextAttemptAt = createdAt,
                FailedAt = failedAt,
            },
            Token
        );
}
