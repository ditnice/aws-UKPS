using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Configurations;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using ActionOutcome = UKPS.Api.Application.Common.Result<UKPS.Api.Application.Organisations.Errors.OrganisationRegistrationActionError>;
using ScopeResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Organisations.Dtos.OrganisationRegistrationType,
    UKPS.Api.Application.Organisations.Errors.OrganisationRegistrationActionError
>;

namespace UKPS.Api.Application.Organisations;

// Each action locks the organisation, then checks RegistrationReviewPolicy against it as it now
// stands. So two decisions on one organisation are made one after the other, and the second is
// refused if the first changed what it allows.
// A request is found as the review list shows it: by the organisation's scope while it is the
// latest, or its own once superseded, when nothing can be done with it.
internal sealed class OrganisationRegistrationActionService(
    AppDbContext dbContext,
    ICurrentUserInfoService currentUserInfoService,
    CurrentDbUserEntityService currentDbUserEntityService,
    IDateTimeProvider dateTimeProvider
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
                    .Success,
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
                    .Success,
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
                    .Success,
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
            target =>
                RegistrationReviewPolicy.CanChangeScope(
                    target.Body,
                    target.Scope,
                    target.Organisation.Status,
                    to,
                    target.Organisation.ApprovalBody
                )
                && target
                    .Organisation.TryChangeScope(
                        target.Request,
                        to,
                        target.Body,
                        target.ReviewerId,
                        target.Now
                    )
                    .Success,
            cancellationToken
        );
    }

    // apply makes the change, and returns false when the organisation can't make it.
    private async Task<ActionOutcome> Act(
        int id,
        OrganisationRegistrationAction action,
        Func<ActionTarget, bool> apply,
        CancellationToken cancellationToken
    )
    {
        if (currentUserInfoService.GetCurrentUserInfo().ApprovalBody is not { } body)
        {
            return ActionOutcome.Err(new OrganisationRegistrationActionError.NotAllowed());
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            cancellationToken
        );

        Organisation? organisation = await LockOrganisationOf(id, cancellationToken);
        if (organisation is null)
        {
            return ActionOutcome.Err(new OrganisationRegistrationActionError.NotFound());
        }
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

        User reviewer = await currentDbUserEntityService.GetCurrentUser(cancellationToken);
        var target = new ActionTarget(
            organisation,
            request,
            currentScope,
            body,
            reviewer.Id,
            dateTimeProvider.GetUtcNow()
        );
        if (!apply(target))
        {
            return ActionOutcome.Err(new OrganisationRegistrationActionError.NotPermitted());
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        // Approving makes the organisation hold its name, which another may hold already.
        catch (DbUpdateException updateException)
            when (ConstraintExceptions.IsUniqueOrganisationNameException(updateException))
        {
            return ActionOutcome.Err(
                new OrganisationRegistrationActionError.OrganisationNameConflict()
            );
        }
        await transaction.CommitAsync(cancellationToken);
        return ActionOutcome.Ok();
    }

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

    // Held until the transaction ends. Not composed into a larger query, which would move the
    // lock into a subquery.
    private async Task<Organisation?> LockOrganisationOf(
        int requestId,
        CancellationToken cancellationToken
    )
    {
        int? organisationId = await dbContext
            .OrganisationRegistrationRequests.Where(r => r.Id == requestId)
            .Select(r => (int?)r.OrganisationId)
            .SingleOrDefaultAsync(cancellationToken);
        if (organisationId is null)
        {
            return null;
        }

        List<Organisation> locked = await dbContext
            .Organisations.FromSql(
                $"SELECT * FROM ukps.organisations WHERE id = {organisationId} FOR UPDATE"
            )
            .ToListAsync(cancellationToken);
        return locked.Single();
    }

    private sealed record ActionTarget(
        Organisation Organisation,
        OrganisationRegistrationRequest Request,
        OrganisationRegistrationType Scope,
        ApprovalBody Body,
        int ReviewerId,
        DateTime Now
    );
}
