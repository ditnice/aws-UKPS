using System.Text.Json;
using UKPS.Api.Application.InternalServices.Communication;

namespace UKPS.Api.Application.InternalServices.Outbox;

/// <summary>Puts the email on the SQS queue, which has its own retries from there to SES.</summary>
internal sealed class SendEmailOutboxHandler(IEmailService emailService) : IOutboxMessageHandler
{
    public string MessageType => OutboxMessageTypes.SendEmail;

    public Task Handle(string data, CancellationToken cancellationToken)
    {
        SendEmailCommand command =
            JsonSerializer.Deserialize<SendEmailCommand>(data)
            ?? throw new JsonException("Outbox email deserialized to null.");

        return emailService.SendEmail(command, cancellationToken);
    }
}
