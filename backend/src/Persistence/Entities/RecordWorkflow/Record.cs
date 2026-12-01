using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Persistence.Entities.RecordWorkflow;

internal sealed class Record
{
    public int Id { get; set; }
    public int OrganisationId { get; set; }
    public RecordType RecordType { get; set; }
    public RecordStatus RecordStatus { get; private set; }

    /// <summary>
    /// Immutable after insert. Timestamp of initial row creation / first draft.
    /// </summary>
    public DateTime CreatedAt { get; set; }
    public int? CreatedBy { get; set; }

    /// <summary>
    /// Last time the submitting organisation confirmed the record is current. Set on:
    ///   RecordPublished        -> the published revision's SubmittedToQa event time (the
    ///                             pharma submission timestamp, not the QA decision timestamp)
    ///   RecordReviewedNoChange -> the current time
    ///   RecordStatusChanged    -> the current time, when a user changes the status
    ///                             (not when the record is archived automatically)
    /// Not touched by any other event, including QA rejection (QA tracks data
    /// validity, not currency).
    /// Next review due:
    ///   medicine + published -> reviewed_at + 3 months
    ///   medicine + on_hold   -> reviewed_at + 6 months
    ///   vaccine + published  -> reviewed_at + 6 months
    /// </summary>
    public DateTime? ReviewedAt { get; set; }

    // Navigation
    public Identity.Organisation? Organisation { get; set; }
    public Identity.User? CreatedByUser { get; set; }
    public ICollection<RecordRevision> Revisions { get; set; } = [];
    public ICollection<RecordStatusHistory> StatusHistory { get; set; } = [];
    public ICollection<RecordEvent> Events { get; set; } = [];

    /// <summary>
    /// Gets the actions a user can take on a record, in <see cref="RecordAction"/> order.
    /// </summary>
    /// <param name="state">The record's status and its latest revision's workflow status.</param>
    /// <param name="hasSingleRevision">Whether the record has only one revision.</param>
    /// <param name="canUpdate">Whether the user may edit the record's content.</param>
    /// <param name="canChangeStatus">Whether the user may put the record on hold, resume it or archive it.</param>
    /// <param name="canConfirm">Whether the user may confirm the record's information or hold is current.</param>
    /// <param name="canDiscard">Whether the user may discard the record's draft.</param>
    /// <returns>The permitted actions.</returns>
    internal static IReadOnlyCollection<RecordAction> GetPermittedActions(
        RecordLifecycleState state,
        bool hasSingleRevision,
        bool canUpdate,
        bool canChangeStatus,
        bool canConfirm,
        bool canDiscard
    )
    {
        return new RecordLifecycleStateMachine(state)
            .GetPermittedCommands()
            .Where(x => x != RecordLifecycleStateMachine.Command.Discard || hasSingleRevision)
            .Select(x => ConvertCommandToAction(x, state.RecordStatus))
            .OfType<RecordAction>()
            .Where(x => canUpdate || x != RecordAction.Update)
            .Where(x => canChangeStatus || x != RecordAction.ChangeStatus)
            .Where(x =>
                canConfirm || x is not (RecordAction.ConfirmCurrent or RecordAction.ConfirmOnHold)
            )
            .Where(x => canDiscard || x != RecordAction.Discard)
            .Append(RecordAction.ViewTimeline)
            .Distinct()
            .Order()
            .ToArray();
    }

    /// <summary>
    /// Whether the content of the latest revision can be edited in place. Only a draft can be,
    /// and not while the record is on hold or archived.
    /// </summary>
    /// <param name="latestRevision">The record's latest revision.</param>
    internal bool CanEditDraft(RecordRevision latestRevision) =>
        new RecordLifecycleStateMachine(new(RecordStatus, latestRevision.WorkflowStatus))
            .GetPermittedCommands()
            .Contains(RecordLifecycleStateMachine.Command.EditDraft);

    /// <summary>
    /// Whether the latest revision can be submitted. Only a draft can be, and not while the
    /// record is on hold or archived.
    /// </summary>
    /// <param name="latestRevision">The record's latest revision.</param>
    internal bool CanSubmit(RecordRevision latestRevision) =>
        new RecordLifecycleStateMachine(new(RecordStatus, latestRevision.WorkflowStatus))
            .GetPermittedCommands()
            .Contains(RecordLifecycleStateMachine.Command.Submit);

    /// <summary>
    /// Submits the latest revision, if the record's state permits. A medicine revision goes to QA
    /// review, with a pending QA review and the timeline event. The record status and
    /// <see cref="ReviewedAt"/> are unchanged until QA approves it.
    /// </summary>
    /// <param name="latestRevision">The record's latest revision.</param>
    /// <param name="time">When the revision was submitted.</param>
    /// <param name="submittedBy">The user who submitted it.</param>
    /// <returns>Whether the revision was submitted. Nothing is changed when it can't be.</returns>
    internal bool TrySubmit(RecordRevision latestRevision, DateTime time, User submittedBy)
    {
        var result = new RecordLifecycleStateMachine(
            new(RecordStatus, latestRevision.WorkflowStatus)
        ).TrySendCommand(RecordLifecycleStateMachine.Command.Submit);
        if (!result.Success)
        {
            return false;
        }

        switch (RecordType)
        {
            case RecordType.Medicine:
                SubmitToQa(
                    latestRevision,
                    result.CurrentState.LatestRevisionStatus,
                    time,
                    submittedBy
                );
                return true;
            case RecordType.Vaccine:
                // TODO: vaccines skip QA review and are published on submission. Needs a vaccine
                // Submit transition in RecordLifecycleStateMachine, then: revision and record to
                // published, a status history row on first publication only, ReviewedAt = time,
                // and a RecordPublished event.
                throw new NotSupportedException(
                    "Submitting a vaccine record is not supported yet."
                );
            default:
                throw new InvalidOperationException($"Unsupported record type {RecordType}.");
        }
    }

    private void SubmitToQa(
        RecordRevision latestRevision,
        WorkflowStatus toStatus,
        DateTime time,
        User submittedBy
    )
    {
        latestRevision.WorkflowStatus = toStatus;
        QaReview review = new() { Revision = latestRevision };
        latestRevision.QaReviews.Add(review);
        Events.Add(
            new RecordEvent
            {
                Record = this,
                Revision = latestRevision,
                QaReview = review,
                EventType = RecordEventType.SubmittedToQa,
                PerformedAt = time,
                PerformedByUser = submittedBy,
            }
        );
    }

    /// <summary>
    /// Approves the latest revision, with or without requested changes, if the record's state
    /// permits. Completes the pending QA review, publishes the revision and record, and adds the
    /// timeline event. <see cref="ReviewedAt"/> becomes the submission time, not the QA decision
    /// time.
    /// </summary>
    /// <param name="latestRevision">The record's latest revision.</param>
    /// <param name="outcome">Approved or ApprovedWithChanges.</param>
    /// <param name="note">The requested changes, for ApprovedWithChanges.</param>
    /// <param name="time">When QA decided.</param>
    /// <param name="submittedAt">When the revision was submitted to QA.</param>
    /// <param name="reviewer">The QA user.</param>
    /// <returns>Whether the revision was approved. Nothing is changed when it can't be.</returns>
    internal bool TryApprove(
        RecordRevision latestRevision,
        QaOutcome outcome,
        string? note,
        DateTime time,
        DateTime submittedAt,
        User reviewer
    )
    {
        ArgumentOutOfRangeException.ThrowIfEqual(outcome, QaOutcome.Rejected);

        if (
            !TryDecide(
                RecordLifecycleStateMachine.Command.Approve,
                latestRevision,
                outcome,
                note,
                time,
                reviewer,
                RecordEventType.RecordPublished
            )
        )
        {
            return false;
        }

        ReviewedAt = submittedAt;
        return true;
    }

    /// <summary>
    /// Rejects the latest revision, if the record's state permits. Completes the pending QA
    /// review and adds the timeline event. <see cref="ReviewedAt"/> is unchanged: QA tracks data
    /// validity, not currency.
    /// </summary>
    /// <param name="latestRevision">The record's latest revision.</param>
    /// <param name="note">The changes QA requires.</param>
    /// <param name="time">When QA decided.</param>
    /// <param name="reviewer">The QA user.</param>
    /// <returns>Whether the revision was rejected. Nothing is changed when it can't be.</returns>
    internal bool TryReject(
        RecordRevision latestRevision,
        string note,
        DateTime time,
        User reviewer
    ) =>
        TryDecide(
            RecordLifecycleStateMachine.Command.Reject,
            latestRevision,
            QaOutcome.Rejected,
            note,
            time,
            reviewer,
            RecordEventType.RevisionRejected
        );

    private bool TryDecide(
        RecordLifecycleStateMachine.Command command,
        RecordRevision latestRevision,
        QaOutcome outcome,
        string? note,
        DateTime time,
        User reviewer,
        RecordEventType eventType
    )
    {
        QaReview? review = latestRevision.QaReviews.SingleOrDefault(x => x.Outcome is null);
        var result = new RecordLifecycleStateMachine(
            new(RecordStatus, latestRevision.WorkflowStatus)
        ).TrySendCommand(command);
        if (!result.Success || review is null)
        {
            return false;
        }

        review.Outcome = outcome;
        review.Note = note;
        review.ReviewedByUser = reviewer;
        review.ReviewedAt = time;
        latestRevision.WorkflowStatus = result.CurrentState.LatestRevisionStatus;
        if (RecordStatus != result.CurrentState.RecordStatus)
        {
            ChangeStatus(result.CurrentState.RecordStatus, time, reviewer);
        }

        Events.Add(
            new RecordEvent
            {
                Record = this,
                Revision = latestRevision,
                QaReview = review,
                EventType = eventType,
                PerformedAt = time,
                PerformedByUser = reviewer,
                Note = note,
            }
        );
        return true;
    }

    private static RecordAction? ConvertCommandToAction(
        RecordLifecycleStateMachine.Command command,
        RecordStatus recordStatus
    )
    {
        return command switch
        {
            RecordLifecycleStateMachine.Command.EditDraft
            or RecordLifecycleStateMachine.Command.CreateRevision => RecordAction.Update,
            RecordLifecycleStateMachine.Command.PutOnHold
            or RecordLifecycleStateMachine.Command.Resume
            or RecordLifecycleStateMachine.Command.Archive => RecordAction.ChangeStatus,
            RecordLifecycleStateMachine.Command.ConfirmCurrent => recordStatus
            == RecordStatus.OnHold
                ? RecordAction.ConfirmOnHold
                : RecordAction.ConfirmCurrent,
            RecordLifecycleStateMachine.Command.Discard => RecordAction.Discard,
            _ => null,
        };
    }

    /// <summary>Changes the record's status and records the change in its status history.</summary>
    /// <param name="toStatus">The new status.</param>
    /// <param name="time">When the status changed.</param>
    /// <param name="changedBy">The user who changed it, or null for system-triggered changes.</param>
    /// <param name="reason">Why the status changed.</param>
    /// <param name="note">Further details about the change.</param>
    internal void ChangeStatus(
        RecordStatus toStatus,
        DateTime time,
        User? changedBy,
        RecordStatusChangeReason? reason = null,
        string? note = null
    )
    {
        StatusHistory.Add(
            new RecordStatusHistory
            {
                Record = this,
                FromStatus = RecordStatus,
                ToStatus = toStatus,
                Reason = reason,
                Note = note,
                UpdatedAt = time,
                UpdatedByUser = changedBy,
            }
        );
        RecordStatus = toStatus;
    }

    /// <summary>
    /// Puts the record on hold, resumes it or archives it for a user, if its state permits. Adds
    /// the status history row and timeline event, and sets <see cref="ReviewedAt"/>. The latest
    /// revision keeps its workflow status.
    /// </summary>
    /// <param name="command">PutOnHold, Resume or Archive.</param>
    /// <param name="latestRevision">The record's latest revision.</param>
    /// <param name="time">When the status changed.</param>
    /// <param name="changedBy">The user who changed it.</param>
    /// <param name="reason">Why the status changed.</param>
    /// <param name="note">Further details about the change.</param>
    /// <returns>Whether the status changed. Nothing is changed when the state doesn't permit it.</returns>
    internal bool TryChangeStatusByUser(
        RecordLifecycleStateMachine.Command command,
        RecordRevision latestRevision,
        DateTime time,
        User changedBy,
        RecordStatusChangeReason reason,
        string? note
    )
    {
        var result = new RecordLifecycleStateMachine(
            new(RecordStatus, latestRevision.WorkflowStatus)
        ).TrySendCommand(command);
        if (!result.Success)
        {
            return false;
        }

        ChangeStatus(result.CurrentState.RecordStatus, time, changedBy, reason, note);
        ReviewedAt = time;

        // Record-level: the revision's status doesn't change, so the event has no revision.
        Events.Add(
            new RecordEvent
            {
                Record = this,
                EventType = RecordEventType.RecordStatusChanged,
                PerformedAt = time,
                PerformedByUser = changedBy,
            }
        );
        return true;
    }

    internal static (Record record, RecordRevision recordRevision) CreateInitial(
        Organisation organisation,
        DateTime time,
        User currentUser
    )
    {
        Record record = new Record()
        {
            OrganisationId = organisation.Id,
            RecordType = RecordType.Medicine,
            CreatedAt = time,
            CreatedByUser = currentUser,
            RecordStatus = RecordStatus.Unpublished,
            StatusHistory =
            [
                new RecordStatusHistory()
                {
                    FromStatus = null,
                    ToStatus = RecordStatus.Unpublished,
                    UpdatedAt = time,
                    UpdatedByUser = currentUser,
                },
            ],
        };
        RecordRevision revision = new RecordRevision()
        {
            CreatedAt = time,
            CreatedByUser = currentUser,
            WorkflowStatus = WorkflowStatus.Draft,
            Record = record,
        };
        record.Events.Add(
            new RecordEvent()
            {
                Revision = revision,
                EventType = RecordEventType.RecordCreated,
                PerformedAt = time,
                PerformedByUser = currentUser,
            }
        );

        return (record, revision);
    }

    /// <summary>
    /// Discards the record and its latest revision, and adds the timeline event. A record can only
    /// be discarded while its only revision is a draft.
    /// </summary>
    /// <param name="latestRevision">The record's latest revision.</param>
    /// <param name="hasSingleRevision">Whether the latest revision is the record's only one.</param>
    /// <param name="time">When the record was discarded.</param>
    /// <param name="discardedBy">The user who discarded it, or null when discarded automatically.</param>
    /// <param name="reason">Why the record was discarded.</param>
    /// <returns>Whether the record was discarded. Nothing is changed when it can't be.</returns>
    internal bool TryDiscard(
        RecordRevision latestRevision,
        bool hasSingleRevision,
        DateTime time,
        User? discardedBy,
        RecordStatusChangeReason reason
    )
    {
        if (!hasSingleRevision)
        {
            return false;
        }

        var result = new RecordLifecycleStateMachine(
            new(RecordStatus, latestRevision.WorkflowStatus)
        ).TrySendCommand(RecordLifecycleStateMachine.Command.Discard);
        if (!result.Success)
        {
            return false;
        }

        latestRevision.WorkflowStatus = result.CurrentState.LatestRevisionStatus;
        ChangeStatus(result.CurrentState.RecordStatus, time, discardedBy, reason);
        Events.Add(
            new RecordEvent
            {
                Record = this,
                Revision = latestRevision,
                EventType = RecordEventType.RecordStatusChanged,
                PerformedAt = time,
                PerformedByUser = discardedBy,
            }
        );
        return true;
    }
}
