using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Outbox;

namespace UKPS.Api.Application.InternalServices.Outbox;

internal sealed class OutboxWriter(
    AppDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    OutboxDrainSignal drainSignal
) : IOutbox
{
    public async Task AddEmails(
        OutboxEntityKey entityKey,
        IReadOnlyCollection<SendEmailCommand> commands,
        CancellationToken cancellationToken
    )
    {
        // Numbered here rather than on insert, as EF does not insert rows in the order they were added.
        List<long> sequences = await dbContext
            .Database.SqlQuery<long>(
                $"SELECT nextval('ukps.outbox_message_sequence') FROM generate_series(1, {commands.Count})"
            )
            .ToListAsync(cancellationToken);
        sequences.Sort();

        DateTime now = dateTimeProvider.GetUtcNow();
        dbContext.OutboxMessages.AddRange(
            commands.Zip(
                sequences,
                (command, sequence) =>
                    new OutboxMessage
                    {
                        Type = OutboxMessageTypes.SendEmail,
                        EntityKey = entityKey.ToString(),
                        Sequence = sequence,
                        Data = JsonSerializer.Serialize(command),
                        CreatedAt = now,
                        NextAttemptAt = now,
                    }
            )
        );
    }

    public void TriggerDrain() => drainSignal.Notify();

    public Task DeleteEmailsTo(
        IEnumerable<PersonIdentifier> recipients,
        CancellationToken cancellationToken
    )
    {
        string[] identifiers = [.. recipients.Select(x => x.ToString())];
        return dbContext.Database.ExecuteSqlAsync(
            $"""
            DELETE FROM ukps.outbox_messages
            WHERE type = {OutboxMessageTypes.SendEmail}
                AND data ->> 'PersonIdentifier' = ANY ({identifiers})
            """,
            cancellationToken
        );
    }
}
