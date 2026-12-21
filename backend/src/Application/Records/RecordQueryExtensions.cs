using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Persistence.Entities.RecordWorkflow;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Records;

/// <summary>
/// Provides query extensions for records.
/// </summary>
internal static class RecordQueryExtensions
{
    /// <summary>
    /// Projects each record with its latest revision and the status shown to users. On hold and
    /// archived records show their record status; otherwise the latest revision's workflow status
    /// is shown, with a rejected revision shown as a draft since it is returned to the user to
    /// edit. The next update due date is only set for published records whose latest revision is
    /// not in QA review, and for on hold records.
    /// </summary>
    /// <param name="records">The records to project.</param>
    /// <returns>The records with their latest revision details.</returns>
    public static IQueryable<RecordWithLatestRevision> SelectLatestRevision(
        this IQueryable<Record> records
    ) =>
        records
            .Select(r => new
            {
                Record = r,
                Latest = r
                    .Revisions.OrderByDescending(rev => rev.CreatedAt)
                    .ThenByDescending(rev => rev.Id)
                    .FirstOrDefault(),
            })
            .Select(x => new RecordWithLatestRevision
            {
                Record = x.Record,
                LatestRevisionId = x.Latest == null ? null : x.Latest.Id,
                DisplayStatus =
                    x.Record.RecordStatus == RecordStatus.OnHold ? RecordDisplayStatus.OnHold
                    : x.Record.RecordStatus == RecordStatus.Archived ? RecordDisplayStatus.Archived
                    : x.Latest != null && x.Latest.WorkflowStatus == WorkflowStatus.QAReview
                        ? RecordDisplayStatus.QAReview
                    : x.Latest != null && x.Latest.WorkflowStatus == WorkflowStatus.Published
                        ? RecordDisplayStatus.Published
                    : RecordDisplayStatus.Draft,
                LatestRevisionStatus = x.Latest == null ? null : x.Latest.WorkflowStatus,
                HasSingleRevision = x.Record.Revisions.Count == 1,
                NextUpdateDue =
                    x.Record.ReviewedAt == null ? null
                    : x.Record.RecordStatus == RecordStatus.Published
                    && (x.Latest == null || x.Latest.WorkflowStatus != WorkflowStatus.QAReview)
                        ? x.Record.RecordType == RecordType.Vaccine
                                ? x.Record.ReviewedAt.Value.AddMonths(6)
                            : x.Record.ReviewedAt.Value.AddMonths(3)
                    : x.Record.RecordStatus == RecordStatus.OnHold
                        ? x.Record.ReviewedAt.Value.AddMonths(6)
                    : null,
            });

    /// <summary>
    /// Projects the QA reviews of a record, newest first. Callers take the first one. The reviews
    /// span all the record's revisions on purpose: the first save of an update branches a new draft
    /// revision, which has no review yet, and the alerts must stay until that revision is submitted.
    /// Submitting adds a pending review, which then counts as the newest. "Newest" is the highest
    /// <c>Id</c>, not <c>ReviewedAt</c>, because a pending review has no <c>ReviewedAt</c> yet.
    /// </summary>
    /// <param name="reviews">Every QA review in the table, unsorted, unfiltered.</param>
    /// <param name="recordId">The record whose reviews to select.</param>
    /// <returns>The record's QA reviews, newest first.</returns>
    public static IQueryable<LatestQaReview> QaReviewsForRecordNewestFirst(
        this IQueryable<QaReview> reviews,
        int recordId
    ) =>
        reviews
            .Where(r => r.Revision!.RecordId == recordId)
            .OrderByDescending(r => r.Id)
            .Select(r => new LatestQaReview
            {
                Outcome = r.Outcome,
                Note = r.Note,
                ReviewedAt = r.ReviewedAt,
            });
}
