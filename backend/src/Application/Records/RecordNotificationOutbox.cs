using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Outbox;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Entities.RecordWorkflow;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Records;

internal sealed class RecordNotificationOutbox(AppDbContext dbContext, IOutbox outbox)
{
    /// <summary>
    /// Adds emails to the organisation's enabled champions and the extra recipients, once each. Call
    /// it before saving the change they are about, so that both are saved or neither is.
    /// </summary>
    public async Task AddEmailsToChampionsAnd(
        Record record,
        IEmail email,
        IEnumerable<User?> extraRecipients,
        CancellationToken cancellationToken
    )
    {
        List<User> champions = await dbContext
            .UserOrgMemberships.EnabledChampions(record.OrganisationId)
            .Select(m => m.User!)
            .ToListAsync(cancellationToken);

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

        await outbox.AddEmails(OutboxEntityKey.ForRecord(record.Id), commands, cancellationToken);
    }
}
