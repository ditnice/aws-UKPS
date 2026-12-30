using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.InternalServices.Outbox;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Application.RecordForms.Dtos;
using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Application.Records.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Entities.RecordWorkflow;
using UKPS.Api.Persistence.Enums;
using DecideResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.Records.Errors.QaReviewError>;
using GetReviewResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Records.Dtos.QaReviewDto,
    UKPS.Api.Application.Records.Errors.QaReviewError
>;

namespace UKPS.Api.Application.Records;

internal sealed class QaReviewService(
    AppDbContext dbContext,
    IDateTimeProvider timeProvider,
    ICurrentUserInfoService currentUserInfoService,
    CurrentDbUserEntityService currentDbUserEntityService,
    IRecordViewService recordViewService,
    RecordNotificationOutbox notificationOutbox,
    IOutbox outbox
) : IQaReviewService
{
    public async Task<GetReviewResult> GetReview(int recordId, CancellationToken cancellationToken)
    {
        if (!IsSuperUser())
        {
            return GetReviewResult.Err(new QaReviewError.NotAllowed());
        }

        ReviewRow? row = await GetReviewRow(recordId, cancellationToken);

        if (row is null)
        {
            return GetReviewResult.Err(new QaReviewError.NotFound());
        }

        if (row.DisplayStatus != RecordDisplayStatus.QAReview)
        {
            return GetReviewResult.Err(new QaReviewError.NotInQaReview());
        }

        if (row.LatestRevisionId is not int latestRevisionId)
        {
            return GetReviewResult.Err(new QaReviewError.NotFound());
        }

        // Reuses the answers the record page shows. Super users may read any organisation.
        var detail = await recordViewService.GetRecordDetail(
            recordId,
            RecordType.Medicine,
            row.OrganisationId,
            cancellationToken
        );

        if (!detail.TryGetSuccessValue(out var d))
        {
            return GetReviewResult.Err(new QaReviewError.NotFound());
        }

        bool isUpdate = row.RecordStatus == RecordStatus.Published;

        IReadOnlyList<RecordAnswersSectionDto> previousSections = isUpdate
            ? await GetPreviousPublishedAnswers(recordId, latestRevisionId, cancellationToken)
            : [];

        return GetReviewResult.Ok(
            new QaReviewDto
            {
                RecordId = recordId,
                OrganisationName = row.OrganisationName,
                CompanyCode = d.Overview.CompanyCode,
                QaRecordType = isUpdate ? QaRecordType.Updated : QaRecordType.New,
                Sections = d.Sections,
                Changes = QaReviewChanges.Between(previousSections, d.Sections),
            }
        );
    }

    public async Task<DecideResult> Decide(
        int recordId,
        QaReviewDecisionDto decision,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(decision);

        if (!IsSuperUser())
        {
            return DecideResult.Err(new QaReviewError.NotAllowed());
        }

        if (decision.Decision is not { } kind)
        {
            return DecideResult.Err(new QaReviewError.InvalidDecision());
        }

        string? details = kind == QaDecision.Approve ? null : NullIfBlank(decision.Details);
        if (kind != QaDecision.Approve && details is null)
        {
            return DecideResult.Err(new QaReviewError.DetailsRequired());
        }

        LoadedRecord? loaded = await LoadRecord(recordId, cancellationToken);
        if (loaded is null)
        {
            return DecideResult.Err(new QaReviewError.NotFound());
        }

        Submission? submission = await GetSubmission(loaded, cancellationToken);
        User reviewer = await currentDbUserEntityService.GetCurrentUser(cancellationToken);

        // A revision in QA review always has its submission event, so a missing one only
        // guards against bad data.
        if (submission is null || !TryApplyDecision(loaded, kind, details, submission.At, reviewer))
        {
            return DecideResult.Err(new QaReviewError.NotInQaReview());
        }

        await notificationOutbox.AddEmailsToChampionsAnd(
            loaded.Record,
            BuildEmail(kind, recordId, details),
            [submission.SubmittedBy],
            cancellationToken
        );

        DecideResult saved = await Save(cancellationToken);
        if (saved.IsOk)
        {
            outbox.TriggerDrain();
        }

        return saved;
    }

    private bool IsSuperUser() =>
        currentUserInfoService.GetCurrentUserInfo().UserRole == UserRole.Super;

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private bool TryApplyDecision(
        LoadedRecord loaded,
        QaDecision kind,
        string? details,
        DateTime submittedAt,
        User reviewer
    )
    {
        DateTime now = timeProvider.GetUtcNow();
        return kind switch
        {
            QaDecision.Reject => loaded.Record.TryReject(
                loaded.LatestRevision,
                details!,
                now,
                reviewer
            ),
            QaDecision.Approve => loaded.Record.TryApprove(
                loaded.LatestRevision,
                QaOutcome.Approved,
                note: null,
                now,
                submittedAt,
                reviewer
            ),
            QaDecision.ApproveWithChanges => loaded.Record.TryApprove(
                loaded.LatestRevision,
                QaOutcome.ApprovedWithChanges,
                details,
                now,
                submittedAt,
                reviewer
            ),
            _ => throw new UnreachableException($"Unhandled QA decision {kind}."),
        };
    }

    /// <summary>
    /// Loads the medicine record, its latest revision and that revision's reviews for tracking.
    /// </summary>
    private async Task<LoadedRecord?> LoadRecord(int recordId, CancellationToken cancellationToken)
    {
        // One query, so the record and its latest revision are read at the same moment.
        var loaded = await dbContext
            .Records.Where(r => r.Id == recordId && r.RecordType == RecordType.Medicine)
            .Select(r => new
            {
                Record = r,
                LatestRevision = r
                    .Revisions.OrderByDescending(rev => rev.CreatedAt)
                    .ThenByDescending(rev => rev.Id)
                    .FirstOrDefault(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (loaded?.LatestRevision is null)
        {
            return null;
        }

        await dbContext
            .Entry(loaded.LatestRevision)
            .Collection(r => r.QaReviews)
            .LoadAsync(cancellationToken);
        return new LoadedRecord(loaded.Record, loaded.LatestRevision);
    }

    private Task<Submission?> GetSubmission(
        LoadedRecord loaded,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .RecordEvents.AsNoTracking()
            .Where(e =>
                e.RecordId == loaded.Record.Id
                && e.RevisionId == loaded.LatestRevision.Id
                && e.EventType == RecordEventType.SubmittedToQa
            )
            .OrderByDescending(e => e.PerformedAt)
            .Select(e => new Submission(e.PerformedAt, e.PerformedByUser))
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<DecideResult> Save(CancellationToken cancellationToken)
    {
        // The revision's status always changes, so its row is updated, checked against the
        // version read with it. Another reviewer deciding first fails this save and nothing is
        // written.
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return DecideResult.Err(new QaReviewError.ConcurrencyError());
        }

        return DecideResult.Ok();
    }

    private static IEmail BuildEmail(QaDecision kind, int recordId, string? details) =>
        kind switch
        {
            QaDecision.Approve => new RecordApprovedNotificationEmail { RecordId = recordId },
            // Details are validated before any decision that carries them.
            QaDecision.ApproveWithChanges => new RecordApprovedWithChangesNotificationEmail
            {
                RecordId = recordId,
                RequestedChanges = details!,
            },
            QaDecision.Reject => new RecordRejectedNotificationEmail
            {
                RecordId = recordId,
                RequestedChanges = details!,
            },
            _ => throw new UnreachableException($"Unhandled QA decision {kind}."),
        };

    private async Task<IReadOnlyList<RecordAnswersSectionDto>> GetPreviousPublishedAnswers(
        int recordId,
        int latestRevisionId,
        CancellationToken cancellationToken
    )
    {
        int? previousRevisionId = await FindPreviousPublishedRevisionId(
            recordId,
            latestRevisionId,
            cancellationToken
        );

        if (previousRevisionId is not int previousId)
        {
            return [];
        }

        return await recordViewService.GetRevisionAnswers(
            RecordType.Medicine,
            previousId,
            cancellationToken
        );
    }

    private Task<int?> FindPreviousPublishedRevisionId(
        int recordId,
        int latestRevisionId,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .RecordRevisions.AsNoTracking()
            .Where(r =>
                r.RecordId == recordId
                && r.WorkflowStatus == WorkflowStatus.Published
                && r.Id != latestRevisionId
            )
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .Select(r => (int?)r.Id)
            .FirstOrDefaultAsync(cancellationToken);

    private Task<ReviewRow?> GetReviewRow(int recordId, CancellationToken cancellationToken) =>
        dbContext
            .Records.AsNoTracking()
            .Where(r => r.Id == recordId && r.RecordType == RecordType.Medicine)
            .SelectLatestRevision()
            .Select(x => new ReviewRow(
                x.Record.OrganisationId,
                x.Record.Organisation!.OrganisationName,
                x.Record.RecordStatus,
                x.LatestRevisionId,
                x.DisplayStatus
            ))
            .SingleOrDefaultAsync(cancellationToken);

    private sealed record ReviewRow(
        int OrganisationId,
        string OrganisationName,
        RecordStatus RecordStatus,
        int? LatestRevisionId,
        RecordDisplayStatus DisplayStatus
    );

    private sealed record LoadedRecord(Record Record, RecordRevision LatestRevision);

    private sealed record Submission(DateTime At, User? SubmittedBy);
}
