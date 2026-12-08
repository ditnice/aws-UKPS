using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Email;

namespace UKPS.Api.Application.InternalServices.Communication;

/// <summary>
/// Records each email accepted by SES in <c>email_audits</c>.
/// </summary>
internal sealed partial class EmailAuditWriter
{
    private readonly AppDbContext _dbContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ILogger<EmailAuditWriter> _logger;

    public EmailAuditWriter(
        AppDbContext dbContext,
        IDateTimeProvider dateTimeProvider,
        ILogger<EmailAuditWriter> logger
    )
    {
        _dbContext = dbContext;
        _dateTimeProvider = dateTimeProvider;
        _logger = logger;
    }

    /// <summary>
    /// Saves the audit row. The email has already been sent, so a failure is logged and never
    /// thrown: throwing would leave the message on the queue and send the email again.
    /// </summary>
    public async Task WriteSentEmail(
        SendEmailCommand command,
        string? sesMessageId,
        CancellationToken cancellationToken
    )
    {
        var audit = new EmailAudit
        {
            TemplateId = (int)command.Email.Template,
            SentAt = _dateTimeProvider.GetUtcNow(),
            RecipientAddress = command.RecipientAddress,
            RecipientIdentifier = command.PersonIdentifier.ToString(),
            Subject = command.Email.Subject,
            SesMessageId = sesMessageId,
            RelatedEntityType = command.RelatedEntity?.Type,
            RelatedEntityId = command.RelatedEntity?.Id,
        };

#pragma warning disable CA1031 // Do not catch general exception types
        try
        {
            _dbContext.EmailAudits.Add(audit);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _dbContext.Entry(audit).State = EntityState.Detached;
            LogEmailAuditFailure(ex, command.PersonIdentifier, sesMessageId);
        }
#pragma warning restore CA1031 // Do not catch general exception types
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Email to {Username} was sent but could not be audited. Message ID: {MessageId}"
    )]
    private partial void LogEmailAuditFailure(
        Exception ex,
        PersonIdentifier username,
        string? messageId
    );
}
