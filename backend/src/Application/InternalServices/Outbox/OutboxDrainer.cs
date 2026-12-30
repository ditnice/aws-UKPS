using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Outbox;

namespace UKPS.Api.Application.InternalServices.Outbox;

/// <summary>
/// Handles the messages in the outbox, one at a time, until none are ready. See "Draining" in ADR-008.
/// </summary>
internal sealed partial class OutboxDrainer(
    IDbContextFactory<AppDbContext> dbContextFactory,
    IEnumerable<IOutboxMessageHandler> handlers,
    IDateTimeProvider dateTimeProvider,
    IOptions<OutboxOptions> options,
    ILogger<OutboxDrainer> logger
)
{
    /// <summary>Identifies the advisory lock. Only has to differ from other locks we take.</summary>
    internal const long AdvisoryLockKey = 8_008_008_008;

    private readonly OutboxOptions _options = options.Value;

    /// <summary>
    /// Returns false if another drain is running, in this process or another, and leaves it to that one.
    /// </summary>
    public async Task<bool> Drain(CancellationToken cancellationToken)
    {
        // The lock belongs to this connection, so it is released if the process or connection dies.
        // It is held outside a transaction, as handlers call other systems while it is held.
        await using AppDbContext lockContext = await dbContextFactory.CreateDbContextAsync(
            cancellationToken
        );
        await lockContext.Database.OpenConnectionAsync(cancellationToken);
        if (!await TryLock(lockContext, cancellationToken))
        {
            return false;
        }

        try
        {
            bool handled;
            do
            {
                handled = await TryHandleNext(cancellationToken);
            } while (handled);
        }
        finally
        {
            await lockContext.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_unlock({AdvisoryLockKey})",
                CancellationToken.None
            );
        }

        return true;
    }

    private static async Task<bool> TryLock(
        AppDbContext lockContext,
        CancellationToken cancellationToken
    )
    {
        List<bool> locked = await lockContext
            .Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({AdvisoryLockKey})")
            .ToListAsync(cancellationToken);
        return locked.Single();
    }

    /// <summary>Returns false once no message is ready.</summary>
    private async Task<bool> TryHandleNext(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // One context per message, each statement committing by itself, so no transaction or
        // tracked state is held while the handler runs.
        await using AppDbContext dbContext = await dbContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        if (await FindNext(dbContext, cancellationToken) is not { } message)
        {
            return false;
        }

        if (message.AttemptCount >= _options.MaxAttempts)
        {
            // The last attempt neither succeeded nor failed, so it probably crashed the process.
            await MarkFailed(dbContext, message, "The last attempt did not finish.");
            return true;
        }

        if (await TryClaim(dbContext, message, cancellationToken) is { } claimed)
        {
            await Handle(dbContext, claimed, cancellationToken);
        }

        return true;
    }

    /// <summary>
    /// The oldest message that is due and unclaimed, and has no earlier message for its entity.
    /// </summary>
    private Task<OutboxMessage?> FindNext(
        AppDbContext dbContext,
        CancellationToken cancellationToken
    )
    {
        DateTime now = dateTimeProvider.GetUtcNow();
        return dbContext
            .OutboxMessages.AsNoTracking()
            .Where(m =>
                m.FailedAt == null
                && m.NextAttemptAt <= now
                && (m.LockedUntil == null || m.LockedUntil <= now)
                && !dbContext.OutboxMessages.Any(earlier =>
                    earlier.EntityKey == m.EntityKey && earlier.Sequence < m.Sequence
                )
            )
            .OrderBy(m => m.Sequence)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>Returns null if the message changed since it was read.</summary>
    private async Task<OutboxMessage?> TryClaim(
        AppDbContext dbContext,
        OutboxMessage message,
        CancellationToken cancellationToken
    )
    {
        int attemptCount = message.AttemptCount + 1;
        DateTime lockedUntil = TruncateToMicroseconds(
            dateTimeProvider.GetUtcNow() + _options.LockDuration
        );

        int updated = await dbContext
            .OutboxMessages.Where(IsUnchanged(message))
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(m => m.AttemptCount, attemptCount)
                        .SetProperty(m => m.LockedUntil, lockedUntil),
                cancellationToken
            );
        if (updated == 0)
        {
            return null;
        }

        message.AttemptCount = attemptCount;
        message.LockedUntil = lockedUntil;
        return message;
    }

    private async Task Handle(
        AppDbContext dbContext,
        OutboxMessage message,
        CancellationToken cancellationToken
    )
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.HandlerTimeout);

#pragma warning disable CA1031 // Do not catch general exception types
        try
        {
            IOutboxMessageHandler handler =
                handlers.SingleOrDefault(h =>
                    string.Equals(h.MessageType, message.Type, StringComparison.Ordinal)
                )
                ?? throw new InvalidOperationException(
                    $"No handler for message type '{message.Type}'."
                );
            await handler.Handle(message.Data, timeout.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await Release(dbContext, message);
            throw;
        }
        catch (Exception ex)
        {
            await RecordFailedAttempt(dbContext, message, ex);
            return;
        }
#pragma warning restore CA1031 // Do not catch general exception types

        // The side effect has happened, so record it even when shutting down, or it is repeated.
        int deleted = await dbContext
            .OutboxMessages.Where(IsUnchanged(message))
            .ExecuteDeleteAsync(CancellationToken.None);
        LogIfClaimLost(deleted, message);
    }

    /// <summary>
    /// Hands back a message interrupted by a shutdown, so that deployments do not use up attempts.
    /// </summary>
    private static async Task Release(AppDbContext dbContext, OutboxMessage message) =>
        await dbContext
            .OutboxMessages.Where(IsUnchanged(message))
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(m => m.AttemptCount, message.AttemptCount - 1)
                        .SetProperty(m => m.LockedUntil, (DateTime?)null),
                CancellationToken.None
            );

    private async Task RecordFailedAttempt(
        AppDbContext dbContext,
        OutboxMessage message,
        Exception exception
    )
    {
        string error = $"{exception.GetType().Name}: {exception.Message}";
        if (message.AttemptCount >= _options.MaxAttempts)
        {
            await MarkFailed(dbContext, message, error);
            return;
        }

        DateTime nextAttemptAt =
            dateTimeProvider.GetUtcNow() + _options.GetRetryDelay(message.AttemptCount);
        int updated = await dbContext
            .OutboxMessages.Where(IsUnchanged(message))
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(m => m.NextAttemptAt, nextAttemptAt)
                        .SetProperty(m => m.LockedUntil, (DateTime?)null)
                        .SetProperty(m => m.LastError, error),
                CancellationToken.None
            );
        if (LogIfClaimLost(updated, message))
        {
            return;
        }

        // Only the exception's type, as its message can repeat the message's data.
        LogAttemptFailed(
            message.Id,
            message.Type,
            message.AttemptCount,
            exception.GetType().Name,
            nextAttemptAt
        );
    }

    private async Task MarkFailed(AppDbContext dbContext, OutboxMessage message, string error)
    {
        DateTime now = dateTimeProvider.GetUtcNow();
        int updated = await dbContext
            .OutboxMessages.Where(IsUnchanged(message))
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(m => m.FailedAt, now)
                        .SetProperty(m => m.LockedUntil, (DateTime?)null)
                        .SetProperty(m => m.LastError, error),
                CancellationToken.None
            );
        if (!LogIfClaimLost(updated, message))
        {
            LogMessageFailed(message.Id, message.Type, message.AttemptCount);
        }
    }

    /// <summary>
    /// Matches the row only while its claim is the one held in <paramref name="message"/>. Another
    /// drain claiming it changes both values.
    /// </summary>
    private static Expression<Func<OutboxMessage, bool>> IsUnchanged(OutboxMessage message)
    {
        (Guid id, int attemptCount, DateTime? lockedUntil) = (
            message.Id,
            message.AttemptCount,
            message.LockedUntil
        );
        return m =>
            m.Id == id
            && m.AttemptCount == attemptCount
            && m.LockedUntil == lockedUntil
            && m.FailedAt == null;
    }

    // Postgres stores microseconds, so a more precise value would not match when compared later.
    private static DateTime TruncateToMicroseconds(DateTime value) =>
        value.AddTicks(-(value.Ticks % TimeSpan.TicksPerMicrosecond));

    private bool LogIfClaimLost(int affectedRows, OutboxMessage message)
    {
        if (affectedRows > 0)
        {
            return false;
        }

        LogClaimLost(message.Id, message.Type);
        return true;
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Outbox message {MessageId} ({MessageType}) failed attempt {AttemptCount} with {ErrorType}. Next attempt at {NextAttemptAt:O}."
    )]
    private partial void LogAttemptFailed(
        Guid messageId,
        string messageType,
        int attemptCount,
        string errorType,
        DateTime nextAttemptAt
    );

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Outbox message {MessageId} ({MessageType}) failed after {AttemptCount} attempts and needs action. See documentation/runbooks/outbox.md."
    )]
    private partial void LogMessageFailed(Guid messageId, string messageType, int attemptCount);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Outbox message {MessageId} ({MessageType}) was deleted or claimed elsewhere while it was being handled."
    )]
    private partial void LogClaimLost(Guid messageId, string messageType);
}
