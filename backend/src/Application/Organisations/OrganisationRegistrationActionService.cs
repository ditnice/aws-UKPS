using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Configurations;
using UKPS.Api.Persistence.Configurations.Identity;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using ActionOutcome = UKPS.Api.Application.Common.Result<UKPS.Api.Application.Organisations.Errors.OrganisationRegistrationActionError>;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;
using ScopeResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Organisations.Dtos.OrganisationRegistrationType,
    UKPS.Api.Application.Organisations.Errors.OrganisationRegistrationActionError
>;

namespace UKPS.Api.Application.Organisations;

// Each action locks the organisation's name, as registering does, then the organisation and every
// other with its name, and checks RegistrationReviewPolicy against it as it now stands. So two
// decisions on organisations sharing a name are made one after the other, and the second is refused
// if the first changed what it allows.
// Approving an organisation supersedes the latest request of each other organisation with its name,
// as only one of them can hold it.
// A request is found as the review list shows it: by the organisation's scope while it is the
// latest, or its own once superseded, when nothing can be done with it.
// Emails are sent once the decision is committed, so nobody hears of one that was rolled back.
// A failure to send them is logged, not thrown: the decision stands either way.
internal sealed partial class OrganisationRegistrationActionService(
    AppDbContext dbContext,
    ICurrentUserInfoService currentUserInfoService,
    CurrentDbUserEntityService currentDbUserEntityService,
    IDateTimeProvider dateTimeProvider,
    IEmailService emailService,
    ILogger<OrganisationRegistrationActionService> logger
) : IOrganisationRegistrationActionService
{
    public Task<ActionOutcome> Approve(int id, CancellationToken cancellationToken) =>
        Act(
            id,
            OrganisationRegistrationAction.Approve,
            target =>
                target
                    .Organisation.TryApprove(
                        target.Request,
                        target.Body,
                        target.ReviewerId,
                        target.Now
                    )
                    .Success
                    ? new Notice([new OrganisationRegistrationApprovedEmail()])
                    : null,
            cancellationToken
        );

    public Task<ActionOutcome> Reject(int id, CancellationToken cancellationToken) =>
        Act(
            id,
            OrganisationRegistrationAction.Reject,
            target =>
                target
                    .Organisation.TryReject(
                        target.Request,
                        target.Body,
                        target.ReviewerId,
                        target.Now
                    )
                    .Success
                    ? new Notice([new OrganisationRegistrationRejectedEmail()])
                    : null,
            cancellationToken
        );

    public Task<ActionOutcome> OverturnRejection(int id, CancellationToken cancellationToken) =>
        Act(
            id,
            OrganisationRegistrationAction.OverturnRejection,
            target =>
                target
                    .Organisation.TryOverturnRejection(
                        target.Request,
                        target.Body,
                        target.ReviewerId,
                        target.Now
                    )
                    .Success
                    ? new Notice([new OrganisationRegistrationApprovedEmail()])
                    : null,
            cancellationToken
        );

    public Task<ActionOutcome> ChangeScope(
        int id,
        ChangeOrganisationRegistrationScopeCommand command,
        CancellationToken cancellationToken
    )
    {
        OrganisationRegistrationType to = command.Scope!.Value;
        return Act(
            id,
            OrganisationRegistrationAction.ChangeScope,
            target => ChangeScopeOf(target, to),
            cancellationToken
        );
    }

    private static Notice? ChangeScopeOf(ActionTarget target, OrganisationRegistrationType to)
    {
        Organisation organisation = target.Organisation;
        UserOrgStatus before = organisation.Status;
        if (
            !RegistrationReviewPolicy.CanChangeScope(
                target.Body,
                target.Scope,
                before,
                to,
                organisation.ApprovalBody
            )
            || !organisation
                .TryChangeScope(
                    target.Request,
                    OrganisationRegistrationTypeMapping.ToScope(target.Scope),
                    OrganisationRegistrationTypeMapping.ToScope(to),
                    target.Body,
                    target.ReviewerId,
                    target.Now
                )
                .Success
        )
        {
            return null;
        }

        var typeChanged = new OrganisationTypeChangedEmail { OrganisationType = to };
        ApprovalBody managingBody = RegistrationReviewPolicy.GetManagingBody(to);
        return before switch
        {
            // A request handed to another body is new to that body.
            UserOrgStatus.RequestedAccess => new Notice(
                [typeChanged],
                managingBody == RegistrationReviewPolicy.GetManagingBody(target.Scope)
                    ? null
                    : managingBody
            ),
            UserOrgStatus.Rejected => new Notice([
                typeChanged,
                new OrganisationRegistrationApprovedEmail(),
            ]),
            // The post-registration type change email isn't built yet.
            _ => new Notice([]),
        };
    }

    // apply makes the change and says who to tell, or returns null when the organisation can't
    // make it.
    private async Task<ActionOutcome> Act(
        int id,
        OrganisationRegistrationAction action,
        Func<ActionTarget, Notice?> apply,
        CancellationToken cancellationToken
    )
    {
        if (currentUserInfoService.GetCurrentUserInfo().ApprovalBody is not { } body)
        {
            return ActionOutcome.Err(new OrganisationRegistrationActionError.NotAllowed());
        }

        // Loaded before the organisation is locked, to keep the lock short.
        User reviewer = await currentDbUserEntityService.GetCurrentUser(cancellationToken);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            cancellationToken
        );

        if (await LockOrganisationsNamedAs(id, cancellationToken) is not { } locked)
        {
            return ActionOutcome.Err(new OrganisationRegistrationActionError.NotFound());
        }
        (Organisation organisation, List<Organisation> namesakes) = locked;
        OrganisationRegistrationRequest request =
            await dbContext.OrganisationRegistrationRequests.SingleAsync(
                r => r.Id == id,
                cancellationToken
            );

        ScopeResult permitted = CheckPermitted(organisation, request, body, action);
        if (permitted.TryGetErrorValue(out OrganisationRegistrationActionError? error))
        {
            return ActionOutcome.Err(error);
        }
        permitted.TryGetSuccessValue(out OrganisationRegistrationType currentScope);

        var target = new ActionTarget(
            organisation,
            request,
            currentScope,
            body,
            reviewer.Id,
            dateTimeProvider.GetUtcNow()
        );
        UserOrgStatus before = organisation.Status;
        if (apply(target) is not { } notice)
        {
            return ActionOutcome.Err(new OrganisationRegistrationActionError.NotPermitted());
        }
        List<OrganisationRegistrationRequest> supersededPending =
            organisation.Status == UserOrgStatus.ApprovedPendingSignature
            && before != UserOrgStatus.ApprovedPendingSignature
                ? await SupersedeNamesakes(namesakes, target, cancellationToken)
                : [];

        if (!await TrySave(cancellationToken))
        {
            return ActionOutcome.Err(
                new OrganisationRegistrationActionError.OrganisationNameConflict()
            );
        }
        await transaction.CommitAsync(cancellationToken);
        await Send(notice, request, supersededPending);
        return ActionOutcome.Ok();
    }

    // False when approving would make the organisation hold a name another holds already.
    private async Task<bool> TrySave(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException updateException)
            when (ConstraintExceptions.IsUniqueOrganisationNameException(updateException))
        {
            return false;
        }
    }

    // Returns the requests that were pending, whose champions haven't heard of a decision yet.
    // The namesakes that hold the name already make the approval fail when it is saved.
    private async Task<List<OrganisationRegistrationRequest>> SupersedeNamesakes(
        List<Organisation> namesakes,
        ActionTarget target,
        CancellationToken cancellationToken
    )
    {
        int[] ids =
        [
            .. namesakes
                .Where(o => OrganisationNameRules.NonNameHoldingStatuses.Contains(o.Status))
                .Select(o => o.Id),
        ];
        List<OrganisationRegistrationRequest> latest = await dbContext
            .OrganisationRegistrationRequests.Where(r =>
                ids.Contains(r.OrganisationId) && r.Status != RegistrationRequestStatus.Superseded
            )
            .ToListAsync(cancellationToken);

        List<OrganisationRegistrationRequest> wasPending = [];
        foreach (OrganisationRegistrationRequest request in latest)
        {
            bool pending = request.Status == RegistrationRequestStatus.Pending;
            Organisation organisation = namesakes.Single(o => o.Id == request.OrganisationId);
            if (
                organisation.TrySupersede(request, target.ReviewerId, target.Now).Success && pending
            )
            {
                wasPending.Add(request);
            }
        }
        return wasPending;
    }

    // Runs after the decision is committed, so it isn't cancelled with the request and a failure
    // is logged rather than thrown.
    private async Task Send(
        Notice notice,
        OrganisationRegistrationRequest request,
        List<OrganisationRegistrationRequest> supersededPending
    )
    {
        try
        {
            await SendUnguarded(notice, request, supersededPending);
        }
#pragma warning disable CA1031 // Do not catch general exception types
        catch (Exception ex)
        {
            LogNoticeFailed(ex, request.Id);
        }
#pragma warning restore CA1031 // Do not catch general exception types
    }

    private async Task SendUnguarded(
        Notice notice,
        OrganisationRegistrationRequest request,
        List<OrganisationRegistrationRequest> supersededPending
    )
    {
        var related = new EmailRelatedEntity(
            EmailRelatedEntityType.OrganisationRegistration,
            request.Id
        );
        List<SendEmailCommand> commands = notice
            .ToChampion.Select(email => new SendEmailCommand
            {
                PersonIdentifier = PersonIdentifier.FromOrganisationRegistrationId(request.Id),
                RecipientAddress = request.ChampionEmail,
                Email = email,
                RelatedEntity = related,
            })
            .ToList();
        if (notice.ToBody is { } body)
        {
            var members = await dbContext
                .UserOrgMemberships.Where(m =>
                    m.Organisation!.ApprovalBody == body
                    && UserOrgMembership.EnabledStatuses.Contains(m.Status)
                )
                .Select(m => new { m.User!.CognitoUsername, m.User.WorkEmail })
                .ToListAsync(CancellationToken.None);
            commands.AddRange(
                members.Select(member => new SendEmailCommand
                {
                    PersonIdentifier = member.CognitoUsername,
                    RecipientAddress = member.WorkEmail,
                    Email = new OrganisationAwaitingApprovalEmail(),
                    RelatedEntity = related,
                })
            );
        }
        // A champion who also made the approved request has just heard it was approved.
        commands.AddRange(
            supersededPending
                .Where(superseded =>
                    !string.Equals(
                        superseded.ChampionEmail,
                        request.ChampionEmail,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                .Select(superseded => new SendEmailCommand
                {
                    PersonIdentifier = PersonIdentifier.FromOrganisationRegistrationId(
                        superseded.Id
                    ),
                    RecipientAddress = superseded.ChampionEmail,
                    Email = new OrganisationRegistrationRejectedEmail(),
                    RelatedEntity = new(
                        EmailRelatedEntityType.OrganisationRegistration,
                        superseded.Id
                    ),
                })
        );
        if (commands.Count > 0)
        {
            await emailService.SendEmails(commands, CancellationToken.None);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Emails for the decision on registration request {RequestId} could not be sent."
    )]
    private partial void LogNoticeFailed(Exception ex, int requestId);

    // The organisation's current scope, when the body can see the request and take the action.
    private static ScopeResult CheckPermitted(
        Organisation organisation,
        OrganisationRegistrationRequest request,
        ApprovalBody body,
        OrganisationRegistrationAction action
    )
    {
        // Approval body organisations have no scope, and are never listed.
        OrganisationRegistrationType? scope = OrganisationRegistrationTypeMapping.FromOrganisation(
            organisation.OrganisationType,
            organisation.AllowedPharmaceuticalEntity
        );
        bool isLatest = request.Status != RegistrationRequestStatus.Superseded;
        OrganisationRegistrationType? shownScope = isLatest
            ? scope
            : OrganisationRegistrationTypeMapping.FromOrganisation(
                request.OrganisationType,
                request.AllowedPharmaceuticalEntity
            );
        if (
            scope is not { } currentScope
            || shownScope is not { } requestScope
            || !RegistrationReviewPolicy.CanView(body, requestScope, organisation.ApprovalBody)
        )
        {
            return ScopeResult.Err(new OrganisationRegistrationActionError.NotFound());
        }

        bool permitted =
            isLatest
            && RegistrationReviewPolicy
                .GetPermittedActions(
                    body,
                    currentScope,
                    organisation.Status,
                    organisation.ApprovalBody
                )
                .Contains(action);
        return permitted
            ? ScopeResult.Ok(currentScope)
            : ScopeResult.Err(new OrganisationRegistrationActionError.NotPermitted());
    }

    // The request's organisation, and every other with its name. The name is locked first, so no
    // organisation can register under it meanwhile. The rows are locked in id order, so that
    // actions wait for each other rather than deadlock. Held until the transaction ends. Not
    // composed into a larger query, which would move the lock into a subquery.
    private async Task<(
        Organisation Organisation,
        List<Organisation> Namesakes
    )?> LockOrganisationsNamedAs(int requestId, CancellationToken cancellationToken)
    {
        var found = await dbContext
            .OrganisationRegistrationRequests.Where(r => r.Id == requestId)
            .Select(r => new { r.OrganisationId, r.Organisation!.OrganisationName })
            .SingleOrDefaultAsync(cancellationToken);
        if (found is null)
        {
            return null;
        }
        await dbContext.LockOrganisationName(found.OrganisationName, cancellationToken);

        List<Organisation> locked = await dbContext
            .Organisations.FromSql(
                $"""
                SELECT * FROM ukps.organisations
                WHERE id = {found.OrganisationId}
                    OR normalised_organisation_name = ukps.normalise_organisation_name({found.OrganisationName})
                ORDER BY id
                FOR UPDATE
                """
            )
            .ToListAsync(cancellationToken);
        Organisation organisation = locked.Single(o => o.Id == found.OrganisationId);
        // An active organisation may have been renamed since its name was read. It is found by its
        // id, and those with its old name are no longer its namesakes.
        return (
            organisation,
            [
                .. locked.Where(o =>
                    o != organisation
                    && string.Equals(
                        o.NormalisedOrganisationName,
                        organisation.NormalisedOrganisationName,
                        StringComparison.Ordinal
                    )
                ),
            ]
        );
    }

    private sealed record ActionTarget(
        Organisation Organisation,
        OrganisationRegistrationRequest Request,
        OrganisationRegistrationType Scope,
        ApprovalBody Body,
        int ReviewerId,
        DateTime Now
    );

    // Who to tell about a decision: the champion, and the body now managing the request when a
    // scope change hands it to another body. Champions of superseded requests are told apart.
    private sealed record Notice(IReadOnlyList<IEmail> ToChampion, ApprovalBody? ToBody = null);
}
