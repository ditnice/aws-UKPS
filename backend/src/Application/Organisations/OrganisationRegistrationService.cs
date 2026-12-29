using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace UKPS.Api.Application.Organisations;

// Emails are sent once the registration is saved. A failure to send them is logged, not thrown: the
// registration stands either way, and an error would invite a duplicate.
internal sealed partial class OrganisationRegistrationService(
    AppDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    IEmailService emailService,
    ILogger<OrganisationRegistrationService> logger
) : IOrganisationRegistrationService
{
    public async Task<Result<RegisterOrganisationError>> RegisterOrganisation(
        RegisterOrganisationCommandDto command,
        CancellationToken cancellationToken
    )
    {
        string organisationName = command.OrganisationName.Trim();

        // An approval under this name finishes first, so the checks below see its outcome, or
        // waits until this registration is saved, and supersedes it.
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            cancellationToken
        );
        await dbContext.LockOrganisationName(organisationName, cancellationToken);

        // Only an approved organisation holds its name. Registrations awaiting review may share
        // one, so a registration in another organisation's name cannot block the genuine one.
        bool nameHeld = await dbContext
            .Organisations.WhereHoldsName(organisationName)
            .AnyAsync(cancellationToken);
        if (nameHeld)
        {
            return Result<RegisterOrganisationError>.Err(
                new RegisterOrganisationError.OrganisationNameConflict()
            );
        }

        DateTime now = dateTimeProvider.GetUtcNow();
        // The agreement is created from this request, and sent, once it is approved.
        OrganisationRegistrationRequest request = NewRequest(command, now);

        // A rejected organisation with the same name requests access again.
        Organisation? organisation = await dbContext
            .Organisations.Include(o =>
                o.RegistrationRequests.Where(r => r.Status == RegistrationRequestStatus.Rejected)
            )
            .WithName(organisationName)
            .Where(o => o.Status == UserOrgStatus.Rejected)
            .OrderBy(o => o.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (organisation is null)
        {
            organisation = NewOrganisation(command, request, now);
            dbContext.Organisations.Add(organisation);
        }
        else
        {
            RequestAccessAgain(organisation, command, request, now);
        }

        organisation.RegistrationRequests.Add(request);

        // The organisation is saved awaiting review, so it does not hold the name and cannot clash
        // with the unique index; a clash is only possible when an organisation is approved.
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await TrySend(request.Id, () => SendReceivedEmail(request));
        await TrySend(
            request.Id,
            () => SendAwaitingApprovalEmails(request.Id, command.OrganisationType)
        );

        return Result<RegisterOrganisationError>.Ok();
    }

    private static Organisation NewOrganisation(
        RegisterOrganisationCommandDto command,
        OrganisationRegistrationRequest request,
        DateTime now
    )
    {
        (OrganisationType organisationType, PharmaceuticalEntity pharmaceuticalEntity) =
            OrganisationRegistrationTypeMapping.ToOrganisation(command.OrganisationType);
        var organisation = new Organisation
        {
            OrganisationName = command.OrganisationName.Trim(),
            OrganisationType = organisationType,
            AllowedPharmaceuticalEntity = pharmaceuticalEntity,
            HeadOfficeAddress = command.HeadOfficeAddress.Trim(),
            HeadOfficeEmail = command.HeadOfficeEmail.Trim(),
            HeadOfficeTelephone = command.HeadOfficeTelephone.Trim(),
            Status = UserOrgStatus.RequestedAccess,
            CreatedAt = now,
        };
        // One row stands for every value on the new organisation.
        organisation.OrganisationAudits.Add(NewAudit(IamEventType.Created, request, now));
        return organisation;
    }

    // Reopens a rejected organisation with the new answers. The status change gets an audit
    // row, and so does each detail the answers changed.
    private static void RequestAccessAgain(
        Organisation organisation,
        RegisterOrganisationCommandDto command,
        OrganisationRegistrationRequest request,
        DateTime now
    )
    {
        (string FieldPath, string Value)[] before = AuditedFields(organisation);
        UserOrgStatus previousStatus = organisation.Status;

        (organisation.OrganisationType, organisation.AllowedPharmaceuticalEntity) =
            OrganisationRegistrationTypeMapping.ToOrganisation(command.OrganisationType);
        organisation.OrganisationName = command.OrganisationName.Trim();
        organisation.HeadOfficeAddress = command.HeadOfficeAddress.Trim();
        organisation.HeadOfficeEmail = command.HeadOfficeEmail.Trim();
        organisation.HeadOfficeTelephone = command.HeadOfficeTelephone.Trim();
        organisation.Status = UserOrgStatus.RequestedAccess;

        // The rejected request is frozen: still visible, but nobody can act on it.
        foreach (OrganisationRegistrationRequest rejected in organisation.RegistrationRequests)
        {
            rejected.Status = RegistrationRequestStatus.Superseded;
        }

        organisation.OrganisationAudits.Add(
            NewAudit(
                IamEventType.StatusChanged,
                request,
                now,
                OrganisationAuditFieldPaths.Status,
                previousStatus.ToString(),
                organisation.Status.ToString()
            )
        );

        foreach (
            ((string fieldPath, string oldValue), (_, string newValue)) in before.Zip(
                AuditedFields(organisation)
            )
        )
        {
            if (!string.Equals(oldValue, newValue, StringComparison.Ordinal))
            {
                organisation.OrganisationAudits.Add(
                    NewAudit(IamEventType.FieldUpdated, request, now, fieldPath, oldValue, newValue)
                );
            }
        }
    }

    // The details a registration sets, as audit text: enums by member name.
    private static (string FieldPath, string Value)[] AuditedFields(Organisation organisation) =>
        [
            (OrganisationAuditFieldPaths.OrganisationName, organisation.OrganisationName),
            (
                OrganisationAuditFieldPaths.OrganisationType,
                organisation.OrganisationType.ToString()
            ),
            (
                OrganisationAuditFieldPaths.AllowedPharmaceuticalEntity,
                organisation.AllowedPharmaceuticalEntity.ToString()
            ),
            (OrganisationAuditFieldPaths.HeadOfficeAddress, organisation.HeadOfficeAddress),
            (OrganisationAuditFieldPaths.HeadOfficeEmail, organisation.HeadOfficeEmail),
            (OrganisationAuditFieldPaths.HeadOfficeTelephone, organisation.HeadOfficeTelephone),
        ];

    // Nobody is signed in when registering, so UpdatedBy is left null.
    private static OrganisationAudit NewAudit(
        IamEventType eventType,
        OrganisationRegistrationRequest request,
        DateTime now,
        string? fieldPath = null,
        string? oldValue = null,
        string? newValue = null
    ) =>
        new()
        {
            EventType = eventType,
            RegistrationRequest = request,
            UpdatedAt = now,
            FieldPath = fieldPath,
            OldValue = oldValue,
            NewValue = newValue,
        };

    // Each send is guarded separately, so a failure to tell the managing body doesn't stop the
    // champion being told, or the reverse.
    private async Task TrySend(int requestId, Func<Task> send)
    {
        try
        {
            await send();
        }
#pragma warning disable CA1031 // Do not catch general exception types
        catch (Exception ex)
        {
            LogEmailsFailed(ex, requestId);
        }
#pragma warning restore CA1031 // Do not catch general exception types
    }

    // The sends run after the registration is saved, so they aren't cancelled with the request.
    private Task SendReceivedEmail(OrganisationRegistrationRequest request) =>
        emailService.SendEmail(
            new()
            {
                PersonIdentifier = PersonIdentifier.FromOrganisationRegistrationId(request.Id),
                RecipientAddress = request.ChampionEmail,
                Email = new OrganisationRegistrationReceivedEmail(),
                RelatedEntity = new(EmailRelatedEntityType.OrganisationRegistration, request.Id),
            },
            CancellationToken.None
        );

    private async Task SendAwaitingApprovalEmails(int requestId, OrganisationRegistrationType scope)
    {
        ApprovalBody managingBody = RegistrationReviewPolicy.GetManagingBody(scope);
        IReadOnlyCollection<SendEmailCommand> commands =
            await AwaitingApprovalEmails.BuildForEnabledMembers(
                dbContext.UserOrgMemberships,
                managingBody,
                requestId,
                CancellationToken.None
            );
        if (commands.Count == 0)
        {
            LogNoReviewers(requestId, managingBody);
            return;
        }
        await emailService.SendEmails(commands, CancellationToken.None);
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Emails for new registration request {RequestId} could not be sent."
    )]
    private partial void LogEmailsFailed(Exception ex, int requestId);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "No reviewer was told about registration request {RequestId}: {ManagingBody} has no enabled members."
    )]
    private partial void LogNoReviewers(int requestId, ApprovalBody managingBody);

    private static OrganisationRegistrationRequest NewRequest(
        RegisterOrganisationCommandDto command,
        DateTime now
    )
    {
        (OrganisationType organisationType, PharmaceuticalEntity pharmaceuticalEntity) =
            OrganisationRegistrationTypeMapping.ToOrganisation(command.OrganisationType);
        return new()
        {
            OrganisationType = organisationType,
            AllowedPharmaceuticalEntity = pharmaceuticalEntity,
            ChampionFullName = command.ChampionFullName.Trim(),
            ChampionEmail = command.ChampionEmail.Trim(),
            ChampionTelephone = command.ChampionTelephone.Trim(),
            SignatoryName = command.SigningAuthorityName.Trim(),
            SignatoryEmail = command.SigningAuthorityEmail.Trim(),
            SignatoryJobTitle = command.SigningAuthorityRole.Trim(),
            CreatedAt = now,
        };
    }
}
