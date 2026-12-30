namespace UKPS.Api.Application.InternalServices.Outbox;

/// <summary>
/// Performs the side effect for one type of message. Must be idempotent, as a message can be handled
/// more than once, and must use the values in the message rather than reading ones that may have
/// changed since. See "Rules for handlers" in ADR-008.
/// </summary>
internal interface IOutboxMessageHandler
{
    /// <summary>The <see cref="OutboxMessageTypes"/> value this handles.</summary>
    string MessageType { get; }

    /// <summary>Throws if the side effect was not performed, so that it is retried.</summary>
    Task Handle(string data, CancellationToken cancellationToken);
}
