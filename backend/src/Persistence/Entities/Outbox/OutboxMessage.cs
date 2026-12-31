namespace UKPS.Api.Persistence.Entities.Outbox;

/// <summary>
/// A side effect to perform in another system, saved in the same transaction as the change that
/// needs it. The row is deleted once the side effect has been performed. See ADR-008.
/// </summary>
internal sealed class OutboxMessage
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    /// <summary>Identifies the handler. Rows outlive deployments, so values must not change.</summary>
    public required string Type { get; init; }

    /// <summary>
    /// The entity the message is about, e.g. <c>record:12</c>. Messages that share a key are handled
    /// in order.
    /// </summary>
    public required string EntityKey { get; init; }

    /// <summary>The order messages were added in, from <c>outbox_message_sequence</c>.</summary>
    public required long Sequence { get; init; }

    /// <summary>
    /// The data the handler needs, as JSON. Can hold personal data and live links, so never log it.
    /// </summary>
    public required string Data { get; init; }

    public required DateTime CreatedAt { get; init; }
    public int AttemptCount { get; set; }
    public required DateTime NextAttemptAt { get; set; }

    /// <summary>While in the future, a drain has claimed the message and is handling it.</summary>
    public DateTime? LockedUntil { get; set; }

    public string? LastError { get; set; }

    /// <summary>Set when no attempts are left. The message then waits to be replayed or deleted.</summary>
    public DateTime? FailedAt { get; set; }
}
