using Amazon.SimpleEmailV2;
using Amazon.SimpleEmailV2.Model;
using Microsoft.Extensions.Options;

namespace UKPS.Api.Application.InternalServices.Communication;

internal sealed partial class SesEmailService : IEmailService
{
    private readonly IAmazonSimpleEmailServiceV2 _ses;
    private readonly EmailOptions _configuration;
    private readonly EmailAuditWriter _auditWriter;
    private readonly ILogger<SesEmailService> _logger;

    public SesEmailService(
        IAmazonSimpleEmailServiceV2 ses,
        IOptions<EmailOptions> configuration,
        EmailAuditWriter auditWriter,
        ILogger<SesEmailService> logger
    )
    {
        _ses = ses;
        _auditWriter = auditWriter;
        _logger = logger;
        _configuration = configuration.Value;
    }

    public async Task SendEmail(SendEmailCommand command, CancellationToken cancellationToken)
    {
        LogEmailProcessStart(command.PersonIdentifier, command.Email.Subject);

        List<string> toAddresses = [command.RecipientAddress];

        if (_configuration.TestingEmailAddress is not null)
        {
            toAddresses.Add(_configuration.TestingEmailAddress);
        }

        var request = new SendEmailRequest
        {
            FromEmailAddress = _configuration.FromAddress,
            Destination = new Destination { ToAddresses = toAddresses },
            Content = new EmailContent
            {
                Simple = new Message
                {
                    Subject = new Content { Data = command.Email.Subject, Charset = "UTF-8" },
                    Body = new Body
                    {
                        Html = new Content
                        {
                            Data = WrapHtml(
                                command.Email.GetHtmlContent(
                                    new EmailContextData
                                    {
                                        HelpDeskEmail = _configuration.HelpDeskAddress,
                                    }
                                )
                            ),
                            Charset = "UTF-8",
                        },
                    },
                },
            },
        };

        SendEmailResponse response;
        try
        {
            response = await _ses.SendEmailAsync(request, cancellationToken);
            LogSuccessfulEmailSent(command.PersonIdentifier, response.MessageId);
        }
        catch (Exception ex)
        {
            LogEmailSendError(command.PersonIdentifier, command.Email.Subject, ex);
            throw;
        }

        await _auditWriter.WriteSentEmail(command, response.MessageId, cancellationToken);
    }

    // Required by IEmailService. Emails are only batched when queued; the queue processor
    // send them through SES one at a time.
    public async Task SendEmails(
        IReadOnlyCollection<SendEmailCommand> commands,
        CancellationToken cancellationToken
    )
    {
        foreach (SendEmailCommand command in commands)
        {
            await SendEmail(command, cancellationToken);
        }
    }

    private static string WrapHtml(string v)
    {
        return $"""<!DOCTYPE html><html lang="en"><body>{v}</body></html>""";
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Sending email to {Username} with subject {Subject}"
    )]
    private partial void LogEmailProcessStart(PersonIdentifier username, string subject);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Email successfully sent to {Username}. Message ID: {MessageId}"
    )]
    private partial void LogSuccessfulEmailSent(PersonIdentifier username, string messageId);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Failed to send email to {Username} with subject {Subject}"
    )]
    private partial void LogEmailSendError(PersonIdentifier username, string subject, Exception ex);
}
