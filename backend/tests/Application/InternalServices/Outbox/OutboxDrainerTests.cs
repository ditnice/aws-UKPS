using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shouldly;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Outbox;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Entities.Outbox;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;

namespace UKPS.Api.Tests.Application.InternalServices.Outbox;

[Collection(DatabaseCollection.Name)]
public class OutboxDrainerTests : DatabaseTestBase
{
    private const string TestType = "Test";
    private const int MaxAttempts = 3;
    private static readonly DateTime _now = new(2026, 9, 1, 16, 0, 0, DateTimeKind.Utc);

    private readonly TestHandler _handler = new();
    private readonly ServiceTestHarness<OutboxDrainer> _harness;
    private long _sequence;

    public OutboxDrainerTests(PostgresFixture fixture)
        : base(fixture)
    {
        _harness = new ServiceTestHarness<OutboxDrainer>(Context);
        _harness
            .UpdateCurrentTime(_now)
            .ConfigureServices(services =>
                services
                    .AddSingleton<IOutboxMessageHandler>(_handler)
                    .AddSingleton(
                        Options.Create(
                            new OutboxOptions
                            {
                                MaxAttempts = MaxAttempts,
                                HandlerTimeoutSeconds = 1,
                                LockSeconds = 120,
                                FirstRetryDelaySeconds = 30,
                                MaxRetryDelaySeconds = 45,
                            }
                        )
                    )
            );
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Drain_ShouldHandleEveryMessageInOrderAndDeleteThem()
    {
        await AddMessage("a", "record:1");
        await AddMessage("b", "record:2");
        await AddMessage("c", "record:1");

        bool drained = await _harness.Service.Drain(Token);

        drained.ShouldBeTrue();
        _handler.Handled.ShouldBe(["a", "b", "c"]);
        (await GetMessages()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Drain_ShouldHandleMessagesAddedWhileItRuns()
    {
        await AddMessage("first", "record:1");
        _handler.OnHandle = async (data, _) =>
        {
            if (string.Equals(data, "first", StringComparison.Ordinal))
            {
                await AddMessage("second", "record:2");
            }
        };

        await _harness.Service.Drain(Token);

        _handler.Handled.ShouldBe(["first", "second"]);
    }

    [Fact]
    public async Task Drain_WhenAnEmailIsWaiting_ShouldQueueIt()
    {
        CognitoUsername recipient = CognitoUsername.GenerateNew();
        var command = new SendEmailCommand
        {
            PersonIdentifier = recipient,
            RecipientAddress = "person@example.com",
            Email = new UserRegisterEmail { OrganisationName = "Acme" },
        };
        await AddMessage(
            JsonSerializer.Serialize(command),
            "user:1",
            type: OutboxMessageTypes.SendEmail
        );

        await _harness.Service.Drain(Token);

        SendEmailCommand sent = _harness.Emails.SentCommands.ShouldHaveSingleItem();
        sent.PersonIdentifier.Username.ShouldBe(recipient);
        sent.Email.ShouldBeOfType<UserRegisterEmail>().OrganisationName.ShouldBe("Acme");
        (await GetMessages()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Drain_WhenAHandlerFails_ShouldRetryLaterAndHoldBackOnlyItsEntity()
    {
        await AddMessage("fails", "record:1");
        await AddMessage("behind", "record:1");
        await AddMessage("other", "record:2");
        _handler.FailOn("fails");

        await _harness.Service.Drain(Token);

        _handler.Handled.ShouldBe(["fails", "other"]);
        List<OutboxMessage> messages = await GetMessages();
        messages.Select(Name).ShouldBe(["fails", "behind"]);
        messages[0].AttemptCount.ShouldBe(1);
        messages[0].NextAttemptAt.ShouldBe(_now.AddSeconds(30));
        messages[0].LockedUntil.ShouldBeNull();
        messages[0].FailedAt.ShouldBeNull();
        messages[0].LastError.ShouldBe("InvalidOperationException: Cannot handle fails");
        messages[1].AttemptCount.ShouldBe(0);
        _harness.Logs.Entries.ShouldNotContain(x => x.LogLevel >= LogLevel.Error);
    }

    [Fact]
    public async Task Drain_WhenARetryIsDue_ShouldHandleItAndThenTheMessagesBehindIt()
    {
        await AddMessage("fails once", "record:1");
        await AddMessage("behind", "record:1");
        _handler.FailOn("fails once");
        await _harness.Service.Drain(Token);
        _handler.Reset();

        await _harness.Service.Drain(Token);
        _handler.Handled.ShouldBeEmpty();

        _harness.UpdateCurrentTime(_now.AddSeconds(30));
        await _harness.Service.Drain(Token);

        _handler.Handled.ShouldBe(["fails once", "behind"]);
        (await GetMessages()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Drain_WhenTheLastAttemptFails_ShouldMarkTheMessageFailedAndLogAnErrorWithoutItsData()
    {
        await AddMessage("secret", "record:1", attemptCount: MaxAttempts - 1);
        await AddMessage("behind", "record:1");
        _handler.FailOn("secret");

        await _harness.Service.Drain(Token);
        _harness.UpdateCurrentTime(_now.AddDays(1));
        await _harness.Service.Drain(Token);

        _handler.Handled.ShouldBe(["secret"]);
        OutboxMessage failed = (await GetMessages())[0];
        failed.FailedAt.ShouldBe(_now);
        failed.AttemptCount.ShouldBe(MaxAttempts);
        failed.LockedUntil.ShouldBeNull();
        LogEntry error = _harness.Logs.Entries.Single(x => x.LogLevel == LogLevel.Error);
        error.Message.ShouldContain(failed.Id.ToString());
        _harness.Logs.Entries.ShouldNotContain(x =>
            x.Message.Contains("secret", StringComparison.Ordinal) || (x.Exception != null)
        );
    }

    [Fact]
    public async Task Drain_WhenAFailedMessageIsReplayed_ShouldHandleItAndThenTheMessagesBehindIt()
    {
        await AddMessage("failed", "record:1", attemptCount: MaxAttempts, failedAt: _now);
        await AddMessage("behind", "record:1");

        // The statement in documentation/runbooks/outbox.md, with the test's clock.
        await Context.Database.ExecuteSqlAsync(
            $"""
            UPDATE ukps.outbox_messages
            SET attempt_count = 0, next_attempt_at = {_now}, failed_at = NULL
            WHERE failed_at IS NOT NULL
            """,
            Token
        );
        await _harness.Service.Drain(Token);

        _handler.Handled.ShouldBe(["failed", "behind"]);
    }

    [Fact]
    public async Task Drain_WhenAnotherDrainCrashed_ShouldWaitForItsLockToExpire()
    {
        DateTime lockedUntil = _now.AddMinutes(1);
        await AddMessage("claimed", "record:1", attemptCount: 1, lockedUntil: lockedUntil);
        await AddMessage("behind", "record:1");

        await _harness.Service.Drain(Token);
        _handler.Handled.ShouldBeEmpty();

        _harness.UpdateCurrentTime(lockedUntil);
        await _harness.Service.Drain(Token);
        _handler.Handled.ShouldBe(["claimed", "behind"]);
    }

    [Fact]
    public async Task Drain_WhenTheLastAttemptCrashed_ShouldMarkTheMessageFailedWithoutRunningIt()
    {
        await AddMessage(
            "crashes",
            "record:1",
            attemptCount: MaxAttempts,
            lockedUntil: _now.AddMinutes(-1)
        );

        await _harness.Service.Drain(Token);

        _handler.Handled.ShouldBeEmpty();
        (await GetMessages()).ShouldHaveSingleItem().FailedAt.ShouldBe(_now);
        _harness.Logs.Entries.ShouldContain(x => x.LogLevel == LogLevel.Error);
    }

    [Fact]
    public async Task Drain_WhileHandling_ShouldHaveCommittedTheClaim()
    {
        await AddMessage("a", "record:1");
        OutboxMessage? seen = null;
        _handler.OnHandle = async (_, _) => seen = (await GetMessages()).Single();

        await _harness.Service.Drain(Token);

        seen.ShouldNotBeNull();
        seen.AttemptCount.ShouldBe(1);
        seen.LockedUntil.ShouldBe(_now.AddSeconds(120));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Drain_WhenAnotherDrainTookOverTheMessage_ShouldNotChangeIt(bool handlerFails)
    {
        await AddMessage("slow", "record:1");
        DateTime takenOverUntil = _now.AddMinutes(10);
        _handler.OnHandle = async (_, _) =>
        {
            await using AppDbContext other = Fixture.CreateContext();
            await other.OutboxMessages.ExecuteUpdateAsync(
                s =>
                    s.SetProperty(m => m.AttemptCount, 2)
                        .SetProperty(m => m.LockedUntil, takenOverUntil),
                Token
            );
            if (handlerFails)
            {
                throw new InvalidOperationException("Too late");
            }
        };

        await _harness.Service.Drain(Token);

        OutboxMessage message = (await GetMessages()).ShouldHaveSingleItem();
        message.AttemptCount.ShouldBe(2);
        message.LockedUntil.ShouldBe(takenOverUntil);
        message.LastError.ShouldBeNull();
    }

    [Fact]
    public async Task Drain_WhenAnotherDrainIsRunning_ShouldLeaveTheMessagesToIt()
    {
        await AddMessage("a", "record:1");
        await AddMessage("b", "record:2");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _handler.OnHandle = async (_, cancellationToken) =>
        {
            started.TrySetResult();
            await finish.Task.WaitAsync(cancellationToken);
        };

        Task<bool> first = _harness.Service.Drain(Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
        bool second = await _harness.Service.Drain(Token);
        finish.SetResult();

        second.ShouldBeFalse();
        (await first).ShouldBeTrue();
        _handler.Handled.ShouldBe(["a", "b"]);
        // The lock was released, so a later drain can run.
        (await _harness.Service.Drain(Token)).ShouldBeTrue();
    }

    [Fact]
    public async Task Drain_WhenAHandlerTimesOut_ShouldCountAFailedAttempt()
    {
        await AddMessage("hangs", "record:1");
        _handler.OnHandle = (_, cancellationToken) =>
            Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);

        await _harness.Service.Drain(Token);

        OutboxMessage message = (await GetMessages()).ShouldHaveSingleItem();
        message.AttemptCount.ShouldBe(1);
        message.LastError.ShouldNotBeNull();
    }

    [Fact]
    public async Task Drain_WhenShuttingDown_ShouldHandBackTheMessageWithoutUsingAnAttempt()
    {
        await AddMessage("interrupted", "record:1");
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _handler.OnHandle = async (_, cancellationToken) =>
        {
            await shutdown.CancelAsync();
            cancellationToken.ThrowIfCancellationRequested();
        };

        await Should.ThrowAsync<OperationCanceledException>(() =>
            _harness.Service.Drain(shutdown.Token)
        );

        OutboxMessage message = (await GetMessages()).ShouldHaveSingleItem();
        message.AttemptCount.ShouldBe(0);
        message.LockedUntil.ShouldBeNull();
    }

    [Fact]
    public async Task Drain_WhenNoHandlerMatchesTheType_ShouldRetryLater()
    {
        // A task still running the previous version can see a type added by the new one.
        await AddMessage("new", "record:1", type: "FromTheFuture");

        await _harness.Service.Drain(Token);

        (await GetMessages()).ShouldHaveSingleItem().NextAttemptAt.ShouldBe(_now.AddSeconds(30));
    }

    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(7, 1920)]
    [InlineData(8, 3600)]
    [InlineData(100, 3600)]
    public void RetryDelay_ShouldDoubleUpToTheMaximum(int attemptCount, int expectedSeconds)
    {
        new OutboxOptions()
            .GetRetryDelay(attemptCount)
            .ShouldBe(TimeSpan.FromSeconds(expectedSeconds));
    }

    [Fact]
    public void Options_WhenTheLockIsNotLongerThanTheHandlerTimeout_ShouldBeInvalid()
    {
        var options = new OutboxOptions { LockSeconds = 30, HandlerTimeoutSeconds = 30 };

        options.Validate(new(options)).ShouldHaveSingleItem();
        new OutboxOptions().Validate(new(options)).ShouldBeEmpty();
    }

    private static string Name(OutboxMessage message) =>
        JsonSerializer.Deserialize<string>(message.Data)!;

    private async Task AddMessage(
        string data,
        string entityKey,
        string type = TestType,
        int attemptCount = 0,
        DateTime? lockedUntil = null,
        DateTime? failedAt = null
    )
    {
        await using AppDbContext context = Fixture.CreateContext();
        context.OutboxMessages.Add(
            new OutboxMessage
            {
                Type = type,
                EntityKey = entityKey,
                Sequence = ++_sequence,
                Data = string.Equals(type, OutboxMessageTypes.SendEmail, StringComparison.Ordinal)
                    ? data
                    : JsonSerializer.Serialize(data),
                CreatedAt = _now,
                NextAttemptAt = _now,
                AttemptCount = attemptCount,
                LockedUntil = lockedUntil,
                FailedAt = failedAt,
            }
        );
        await context.SaveChangesAsync(Token);
    }

    private async Task<List<OutboxMessage>> GetMessages()
    {
        await using AppDbContext context = Fixture.CreateContext();
        return await context.OutboxMessages.OrderBy(m => m.Sequence).ToListAsync(Token);
    }

    private sealed class TestHandler : IOutboxMessageHandler
    {
        private readonly List<string> _handled = [];

        public string MessageType => TestType;
        public IReadOnlyList<string> Handled => _handled;
        public Func<string, CancellationToken, Task>? OnHandle { get; set; }

        public void FailOn(string name) =>
            OnHandle = (data, _) =>
                string.Equals(data, name, StringComparison.Ordinal)
                    ? throw new InvalidOperationException($"Cannot handle {name}")
                    : Task.CompletedTask;

        public void Reset()
        {
            _handled.Clear();
            OnHandle = null;
        }

        public async Task Handle(string data, CancellationToken cancellationToken)
        {
            string name = JsonSerializer.Deserialize<string>(data)!;
            _handled.Add(name);
            if (OnHandle is not null)
            {
                await OnHandle(name, cancellationToken);
            }
        }
    }
}
