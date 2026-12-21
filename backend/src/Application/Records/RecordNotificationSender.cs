using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Entities.RecordWorkflow;
using UKPS.Api.Persistence.Enums;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace UKPS.Api.Application.Records;

internal sealed partial class RecordNotificationSender(
    AppDbContext dbContext,
    IEmailService emailService,
    ILogger<RecordNotificationSender> logger
)
{
    /// <summary>
    /// Emails the organisation's enabled champions and the extra recipients, once each. Runs after the
    /// change is saved, so a failure is logged and never thrown.
    /// </summary>
    public async Task SendToChampionsAnd(
        Record record,
        IEmail email,
        IEnumerable<User?> extraRecipients
    )
    {
        try
        {
            List<User> champions = await dbContext
                .UserOrgMemberships.EnabledChampions(record.OrganisationId)
                .Select(m => m.User!)
                .ToListAsync(CancellationToken.None);

            List<SendEmailCommand> commands = champions
                .Concat(extraRecipients.OfType<User>())
                .DistinctBy(u => u.Id)
                .Select(recipient => new SendEmailCommand()
                {
                    PersonIdentifier = recipient.CognitoUsername,
                    RecipientAddress = recipient.WorkEmail,
                    Email = email,
                    RelatedEntity = new(EmailRelatedEntityType.Record, record.Id),
                })
                .ToList();

            await emailService.SendEmails(commands, CancellationToken.None);
        }
#pragma warning disable CA1031 // Do not catch general exception types
        catch (Exception ex)
        {
            LogRecordNotificationFailed(ex, record.Id, email.Subject);
        }
#pragma warning restore CA1031 // Do not catch general exception types
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Notification '{Subject}' for record {RecordId} could not be sent."
    )]
    private partial void LogRecordNotificationFailed(Exception ex, int recordId, string subject);
}
