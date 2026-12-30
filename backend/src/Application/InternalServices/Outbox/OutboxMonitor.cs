using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Persistence;

namespace UKPS.Api.Application.InternalServices.Outbox;

/// <summary>
/// Alerts when messages are not being handled, and deletes failed ones that have been kept too long.
/// </summary>
internal sealed partial class OutboxMonitor(
    AppDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    IOptions<OutboxOptions> options,
    ILogger<OutboxMonitor> logger
)
{
    /// <summary>
    /// Logs an error, which raises an alarm, while the oldest pending message is too old. Messages
    /// held back by a failed one are left out, as that failure has raised its own alarm.
    /// </summary>
    public async Task CheckForOldMessages(CancellationToken cancellationToken)
    {
        DateTime cutoff = dateTimeProvider.GetUtcNow() - options.Value.PendingAlertAge;
        var oldest = await dbContext
            .OutboxMessages.Where(m =>
                m.FailedAt == null
                && m.CreatedAt < cutoff
                && !dbContext.OutboxMessages.Any(earlier =>
                    earlier.EntityKey == m.EntityKey
                    && earlier.Sequence < m.Sequence
                    && earlier.FailedAt != null
                )
            )
            .OrderBy(m => m.CreatedAt)
            .Select(m => new
            {
                m.Id,
                m.Type,
                m.CreatedAt,
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (oldest is not null)
        {
            LogOldMessage(oldest.Id, oldest.Type, oldest.CreatedAt);
        }
    }

    /// <summary>
    /// Deletes failed messages after the retention period, as they can hold personal data. This
    /// releases any messages they were holding back.
    /// </summary>
    public async Task DeleteExpiredFailures(CancellationToken cancellationToken)
    {
        DateTime cutoff = dateTimeProvider.GetUtcNow() - options.Value.FailedRetention;
        var expired = await dbContext
            .OutboxMessages.Where(m => m.FailedAt < cutoff)
            .Select(m => new { m.Id, m.Type })
            .ToListAsync(cancellationToken);
        foreach (var message in expired)
        {
            // Checked again, in case the message has just been replayed.
            int deleted = await dbContext
                .OutboxMessages.Where(m => m.Id == message.Id && m.FailedAt < cutoff)
                .ExecuteDeleteAsync(cancellationToken);
            if (deleted > 0)
            {
                LogExpiredFailureDeleted(message.Id, message.Type);
            }
        }
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Outbox message {MessageId} ({MessageType}) has been waiting since {CreatedAt:O}. See documentation/runbooks/outbox.md."
    )]
    private partial void LogOldMessage(Guid messageId, string messageType, DateTime createdAt);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Outbox message {MessageId} ({MessageType}) failed and was never replayed, so it was deleted at the end of its retention period."
    )]
    private partial void LogExpiredFailureDeleted(Guid messageId, string messageType);
}
