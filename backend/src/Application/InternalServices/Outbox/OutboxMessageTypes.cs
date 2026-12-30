namespace UKPS.Api.Application.InternalServices.Outbox;

/// <summary>
/// The stored names of the message types. Rows outlive deployments, so these must not change.
/// </summary>
internal static class OutboxMessageTypes
{
    public const string SendEmail = "SendEmail";
}
