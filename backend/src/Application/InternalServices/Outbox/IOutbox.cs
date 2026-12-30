using UKPS.Api.Application.InternalServices.Communication;

namespace UKPS.Api.Application.InternalServices.Outbox;

/// <summary>
/// Saves side effects in other systems alongside the database change that needs them, so that
/// neither happens without the other. See ADR-008.
/// </summary>
internal interface IOutbox
{
    /// <summary>
    /// Adds emails to the current <c>AppDbContext</c>, to be sent in the order given. They are only
    /// sent if the caller saves, so add them before the save that makes the change, or in the same
    /// transaction. Each email is its own message, so a retry does not email the others again.
    /// </summary>
    Task AddEmails(
        OutboxEntityKey entityKey,
        IReadOnlyCollection<SendEmailCommand> commands,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Asks for the outbox to be drained soon, without waiting for it. Call it once the change has
    /// been committed. If it is missed, the scheduled drain picks the messages up.
    /// </summary>
    void TriggerDrain();

    /// <summary>
    /// Deletes every email waiting to be sent to the given people. Runs straight away, in the
    /// caller's transaction if there is one.
    /// </summary>
    Task DeleteEmailsTo(
        IEnumerable<PersonIdentifier> recipients,
        CancellationToken cancellationToken
    );
}
