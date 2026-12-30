# ADR-007: Scheduled actions

**Status:** Proposed

## Context

UKPS needs behaviour that is driven by the passage of time rather than by a user request. The
agreed rules fall into four groups.

**State changes made by the system**

- A user is marked inactive 1 year after their last activity.
- A record whose only revision is a draft is discarded after 1 year with no activity.
- A published medicine record is archived 90 days after its UK availability date.
- A published medicine record is archived after 1 year with no activity.
- Vaccine records are never archived automatically.

**Emails relative to a date**

- Hold reminder: every 6 months while a record is on hold, to the record owner and the
  organisation's champions. These stop once the hold is removed.
- Archive warning: 1 week before either automatic archive (medicines only).
- Archive confirmation: after either automatic archive.
- Draft discard warning: 1 week before automatic discard.
- Draft discard confirmation: after automatic discard.
- Medicine update due: updates are required 3 months after the last submission to QA, or after
  the last "confirm as current".
- Service readiness mandatory: service readiness becomes mandatory 12 months before market
  authorisation. The record owner and champions are told when it does.
- User agreement not signed: while an organisation's user agreement is unsigned, the signing
  authority gets a reminder once a week for 2 weeks. The organisation's champions are told it
  hasn't been signed, once a week for 2 weeks, until it is signed.

**Emails on fixed calendar dates**

- Vaccine update reminders: the 2nd Monday in January and the 2nd Monday in June, at 08:00 UTC,
  to line up with annual reporting.

**Overdue status**

- Vaccine: not updated for 6 months.
- Medicine: one day after the next update is due (3 months, as above).
- Overdue clears only when a user updates the record, confirms it as current, or changes its
  status.

Emails are already sent asynchronously. `QueuedEmailService` puts a `SendEmailCommand` on an SQS
queue, and `EmailQueueListener` (a `BackgroundService` in the API) and `EmailQueueProcessor`
consume it and send through SES. `EmailAuditWriter` records each email SES accepts in
`EmailAudit`, with its `EmailTemplateType`, a `RecipientIdentifier` (a `PersonIdentifier`, not
an address) and the `RelatedEntity` it is about. `RecordNotificationSender` already resolves an
organisation's champions (`UserOrgMemberships.EnabledChampions`).

`EmailTemplateType` already lists templates for most of the scheduled emails:
`RecordArchivalWarning90Days`, `RecordArchivalWarningInactivity`, `RecordArchived`,
`RecordDiscardedWarning`, `RecordDiscarded`, `RecordOnHoldReminder`, `RecordUpdateReminder`,
`VaccineRecordUpdateReminder` and `ServiceReadinessMandatory`.

[ADR-008](ADR-008-transactional-outbox.md) proposes a transactional outbox for side effects such
as queuing an email: the intent is saved in the same transaction as the state change, and a drain
in the API performs it afterwards.

Inactivity is tracked per organisation membership. `UserOrgMembershipStatus` has an `Inactive`
status and the membership state machine a `MarkedAsInactive` command, but nothing triggers it
yet. Signing in sets `User.LastActive` and makes inactive memberships active again.

The domain already expects a scheduler, but nothing runs on a schedule and there is no
EventBridge in Terraform:

- `Record.ReviewedAt` documents the review-due rules;
- `RecordStatusChangeReason.ArchivedAutomatically` exists;
- `RecordConfiguration` has an index, `ix_record_type_status_reviewed_at`, "supporting the review
  reminder scheduling job";
- the [record lifecycle](../records/lifecycle.md) describes automatic archive (stage 12) and
  automatic discard (stage 13), with a NULL actor and `reviewed_at` left untouched;
- overdue is already worked out when records are queried: `RecordService` filters on
  `NextUpdateDue < now`.

The backend ECS service runs one task today, but nothing should assume it always will. The `sqs`
Terraform module already creates a queue with a DLQ, `max_receives` and a configurable
visibility timeout.

Whatever mechanism we choose must:

- never send the same warning twice for the same event;
- not lose a warning, or leave a record unarchived for ever, because a run was missed (a deploy
  or an outage);
- run each job once, however many API tasks there are;
- give users the promised week's warning before a destructive action;
- let a "1 year" rule be tested end to end without waiting a year.

## Decision

Time-based actions are run by **EventBridge Scheduler triggering database sweeps through an SQS
jobs queue**. Nothing is scheduled per record: each run works out from the data what is due now.

### How it fits together

```mermaid
flowchart LR
    subgraph AWS["AWS"]
        EB["EventBridge Scheduler<br/>(one cron per job type)"]
        JQ[["scheduled-jobs queue"]]
        JDLQ[["jobs DLQ"]]
        EQ[["email queue<br/>(existing)"]]
        SES["SES<br/>(existing)"]
    end

    subgraph API["Backend API (ECS task)"]
        JL["ScheduledJobListener"]
        JOB["IScheduledJob<br/>e.g. archive-availability"]
        DISP["Outbox drain<br/>(ADR-008)"]
        EL["EmailQueueListener<br/>(existing)"]
    end

    subgraph DB["Postgres"]
        DATA[("records, users,<br/>terms_acceptances")]
        LOG[("scheduled_action_log")]
        OUT[("outbox_messages<br/>(ADR-008)")]
    end

    EB -- "1. on schedule: { jobType, scheduledFor }" --> JQ
    JQ -- "2. receive" --> JL
    JQ -. "fails max_receives times" .-> JDLQ
    JL -- "3. run job" --> JOB
    JOB -- "4. find what is due,<br/>skip what is already logged" --> DATA
    JOB -- "5. one transaction per item:<br/>state change + log row + email messages" --> LOG
    JOB --> OUT
    DISP -- "6. drain pending messages" --> OUT
    DISP -- "7. email handler publishes" --> EQ
    EQ --> EL -- "8. send (unchanged)" --> SES
```

1. **EventBridge is only an alarm clock.** At the scheduled time it drops a message saying
   "run job X" on the jobs queue. It knows nothing about records or emails.
2. **The API picks the message up.** SQS hands it to exactly one ECS task, so the job runs once.
3. **The job asks the database what is due now** (for example, "published medicines whose UK
   availability date was more than 90 days ago"), and leaves out anything the action log says
   has already been done.
4. **Each item is handled in one transaction.** The state change (if any), the log row and an
   outbox message for each email are written together, or not at all.
5. **The ADR-008 outbox drain publishes the emails to the existing email queue.** From there,
   the current listener sends them through SES exactly as it does today.

Because nothing stores "send this email on 3 March", a missed run catches up on the next one,
and editing a date on a record needs no rescheduling.

### Trigger

**Each job type has an EventBridge Scheduler schedule that puts a message on a new
`scheduled-jobs` SQS queue, and a listener in the API runs the job.**

- The queue is a standard queue created with the existing `sqs` module, which includes a DLQ.
- Each schedule targets the queue through an IAM role that may only `sqs:SendMessage` to it.
  - Daily sweep jobs run, for example, at `cron(0 7 * * ? *)` (UTC).
  - The vaccine reminder runs at `cron(0 8 ? 1,6 MON#2 *)`: 08:00 UTC on the 2nd Monday of
    January and June.
- The message body is `{ "jobType": "...", "scheduledFor": "<aws.scheduler.scheduled-time>" }`.
- A `ScheduledJobListener` (`BackgroundService`) mirrors `EmailQueueListener` and
  `EmailQueueProcessor`:
  - it can be turned off in configuration;
  - it long-polls the queue;
  - it dispatches each message to the `IScheduledJob` registered for its `jobType`;
  - it deletes the message only after the job succeeds.
- SQS gives each message to one consumer at a time, so a job runs once however many tasks there
  are. Failed messages are retried up to `max_receives`, then go to the DLQ.
- Schedules are defined in Terraform per environment, so a schedule can be turned off or retimed
  without a code change.

### Overdue is derived, not scheduled

**Overdue stays a query-time comparison (`NextUpdateDue < now`). No job sets or clears a flag.**
Updating, confirming or changing status already moves the anchor date, so overdue clears itself.
Only the *email* about an update falling due is a scheduled action.

### Idempotent sweeps and an action log

**Each run selects everything currently eligible, and a log table with a unique key stops any
action from happening twice.** A job never matches "exactly day N", so a missed run is caught up
by the next one.

A new table, `scheduled_action_log`, records what has been done:

| Column | Notes |
| --- | --- |
| `id` | PK |
| `action_type` | e.g. `archive_warning_availability`, `archive_availability`, `hold_reminder` |
| `subject_type` | `record`, `user` or `terms_acceptance` |
| `subject_id` | soft reference, like `EmailAudit.RelatedEntityId` |
| `anchor_at` | the date that started this cycle (see below) |
| `performed_at` | when the job did it |

It has a **UNIQUE** constraint on `(action_type, subject_type, subject_id, anchor_at)`.

- The **anchor** is the date the rule counts from:
  - `reviewed_at` for update-due and hold reminders;
  - the UK availability date for the 90-day archive;
  - the last-activity timestamp for inactivity rules;
  - the scheduled run date for calendar reminders;
  - `TermsAcceptance.CreatedAt` for user agreement reminders.

  When the anchor moves (the record is updated, confirmed, or its date is edited), the old log
  rows stop matching and a new cycle starts naturally.
- A repeating reminder uses the start of the current period as its anchor: for example
  `reviewed_at + n × 6 months` for the hold reminder.
- A reminder with a fixed number of sends limits `n`. The user agreement reminders use
  `CreatedAt + n × 7 days` for n = 1 and 2 only, so the log stops them after the second send.
- Each subject is processed in **its own transaction**, in batches. If a sweep crashes halfway,
  the message is redelivered, and subjects already in the log are skipped.

The same daily job, run on three days, for one on-hold record (`reviewed_at` = 1 January):

```mermaid
sequenceDiagram
    autonumber
    participant EB as EventBridge
    participant Job as hold-reminder job
    participant DB as Postgres

    Note over EB,DB: 1 July: the 6-month point is reached
    EB->>Job: run hold-reminder
    Job->>DB: on-hold records past reviewed_at + 6 months?
    DB-->>Job: record 42 (anchor 1 July)
    Job->>DB: log row for (hold_reminder, record 42, 1 July)?
    DB-->>Job: none
    Job->>DB: BEGIN: insert log row + outbox messages, COMMIT

    Note over EB,DB: 2 July: still due, already done
    EB->>Job: run hold-reminder
    Job->>DB: on-hold records past reviewed_at + 6 months?
    DB-->>Job: record 42 (anchor 1 July)
    Job->>DB: log row for (hold_reminder, record 42, 1 July)?
    DB-->>Job: exists, so skip

    Note over EB,DB: 1 January next year: a new 6-month period
    EB->>Job: run hold-reminder
    Job->>DB: on-hold records past reviewed_at + 12 months?
    DB-->>Job: record 42 (anchor 1 January)
    Job->>DB: log row for (hold_reminder, record 42, 1 January)?
    DB-->>Job: none, so send the next reminder
```

If the job had been down on 1 July, the 2 July run would find no log row and send the reminder
then. If the record had been taken off hold on 15 March, it would no longer match the query, and
no reminders would go out.

### Warning before action

**A destructive action (archive, discard) happens only after a warning for the same anchor, and
no sooner than 7 days after that warning was sent.**

- The action becomes eligible at `max(threshold date, warning.performed_at + 7 days)`.
- The action also waits while the warning's outbox message is still pending or has failed. ADR-008
  deletes a message once it succeeds, so a remaining message means the warning has not reached
  the email queue, and a failed one raises an alert. The 7 days count from when the warning was
  logged, so a short delay in draining is accepted.
- If the warning was late (a missed run) or the anchor changed (the UK availability date was
  edited), the action slips. Users always get a full week's notice.
- The action, its log row and its confirmation email are written in one transaction (see
  [Email outbox](#email-outbox)).

What one archive job decides for each published medicine, on each daily run:

```mermaid
flowchart TD
    A["Published medicine"] --> B{"UK availability + 90 days<br/>minus 7 days has passed?"}
    B -- no --> Z["Nothing yet"]
    B -- yes --> C{"Warning logged<br/>for this anchor?"}
    C -- no --> W["Send warning now<br/>(log row + outbox email)"]
    C -- yes --> D{"Availability + 90 days passed<br/>AND warning + 7 days passed<br/>AND warning message drained?"}
    D -- no --> Z
    D -- yes --> E{"Latest revision<br/>in QA review?"}
    E -- yes --> Z
    E -- no --> F["Archive<br/>(state change + log row + confirmation email)"]
```

A worked example, with a UK availability date of 1 January, so the archive is due on 1 April:

| Scenario | Warning sent | Archived |
| --- | --- | --- |
| Everything runs normally | 25 March | 1 April |
| Job down 20–27 March | 28 March (the first run after the outage) | 4 April (warning + 7 days) |
| Availability date edited to 1 February on 30 March | The old warning no longer matches. New warning 25 April | 2 May |

### Email outbox

**Scheduled emails go through the transactional outbox from
[ADR-008](ADR-008-transactional-outbox.md).** Writing a log row and putting a message on SQS
can't be one atomic step, so the job writes, in one DB transaction:

- the state change (if any);
- the `scheduled_action_log` row;
- one outbox message per recipient, holding the `SendEmailCommand` with its template,
  `RelatedEntity` and the recipient's address copied in, as ADR-008 requires for data that can
  change.

ADR-008's drain and email handler publish the messages to the existing email queue, and the
SQS → listener → SES send path is unchanged. `EmailAudit` stays the record of what SES actually
sent. Retries, alerts for failed messages, replay and at-least-once delivery all come from
ADR-008; this ADR adds no outbox of its own.

- **Entity key.** A message's entity key is the job's subject (the record, user or user
  agreement). ADR-008 handles messages for one entity in order, so a record's archive
  confirmation can never overtake its warning.
- **Draining.** A sweep triggers a drain once per batch, after its transactions commit. Anything
  it misses is caught by ADR-008's scheduled drain.

### Rules in code, durations in configuration

**Each rule is a typed definition in code, and its durations come from configuration.**

- A rule defines its eligibility query, anchor, warning, action, email template and recipients.
- Durations live in a `ScheduledActionOptions` section in appsettings: inactivity 1 year,
  archive 90 days after availability, warning lead time 7 days, hold reminder 6 months, update
  due 3 months, service readiness 12 months. Dev and test can cut these to minutes for end-to-end
  testing.
- All time comes from the injected `IDateTimeProvider`, as elsewhere in the API. Unit tests use
  a fake clock.
- System actions follow the [lifecycle](../records/lifecycle.md) conventions:
  - `performed_by` and `updated_by` are NULL;
  - `reason` is `ArchivedAutomatically`, or a new `AutomaticallyDiscarded` reason, which needs
    adding next to `ManuallyDiscarded`;
  - `reviewed_at` is not touched.

### Job catalogue

| Job type | Schedule | Eligible when | Anchor | Warning first | Effect | Email (recipients) |
| --- | --- | --- | --- | --- | --- | --- |
| `user-inactivation` | daily | `User.LastActive` older than 1 year, with an `Active` membership | `User.LastActive` | no | each `Active` membership `MarkedAsInactive` | none specified |
| `draft-discard-warning` | daily | one revision, still `draft`, last activity ≥ 1 year − 7 days ago | last activity | n/a | none | `RecordDiscardedWarning` (owner, champions) |
| `draft-discard` | daily | warned for this anchor, and `max(last activity + 1 year, warned + 7 days)` has passed | last activity | yes | revision and record `discarded` | `RecordDiscarded` (owner, champions) |
| `archive-availability-warning` | daily | medicine, `published`, UK availability + 90 days − 7 days has passed | UK availability date | n/a | none | `RecordArchivalWarning90Days` (owner, champions) |
| `archive-availability` | daily | warned, `max(availability + 90 days, warned + 7 days)` has passed, not in QA review | UK availability date | yes | record `archived` | `RecordArchived` (owner, champions) |
| `archive-inactivity-warning` | daily | medicine, `published`, last activity ≥ 1 year − 7 days ago | last activity | n/a | none | `RecordArchivalWarningInactivity` (owner, champions) |
| `archive-inactivity` | daily | warned, `max(last activity + 1 year, warned + 7 days)` has passed, not in QA review | last activity | yes | record `archived` | `RecordArchived` (owner, champions) |
| `hold-reminder` | daily | `on_hold`, `reviewed_at + n × 6 months` has passed | the current 6-month period start | no | none | `RecordOnHoldReminder` (owner, champions) |
| `medicine-update-due` | daily | medicine, `NextUpdateDue` has passed | `reviewed_at` | no | none (overdue is derived) | `RecordUpdateReminder` (owner, champions) |
| `service-readiness-mandatory` | daily | market authorisation − 12 months has passed | market authorisation date | no | none (the form makes it required) | `ServiceReadinessMandatory` (owner, champions) |
| `user-agreement-reminder` | daily | `TermsAcceptance.Status` is `Sent`, `CreatedAt + n × 7 days` has passed, n ≤ 2 | the current week start (`CreatedAt + n × 7 days`) | no | none | signing reminder (signing authority, by `SignatoryEmail`); agreement not signed (champions). No templates yet |
| `vaccine-update-reminder` | `cron(0 8 ? 1,6 MON#2 *)` | vaccine, `published` or `on_hold` | scheduled run date | no | none | `VaccineRecordUpdateReminder` (owner, champions) |

- A record can't be archived while its latest revision is in QA review
  ([status management](../records/status-management.md)). Such a record stays eligible and is
  archived on the first run after the review ends. Its warning still counts, because the anchor
  is unchanged.
- Discarded records are excluded from every job by the existing query filter on `Record`.
- The signing authority may not have a UKPS account, so the user agreement job sends to
  `TermsAcceptance.SignatoryEmail` directly instead of looking up a `User`. `PersonIdentifier`
  covers Cognito users and registration requests but not a signatory, so it needs a new kind of
  identifier (for example, the `TermsAcceptance` id) for the email audit.
- The user agreement reminders need new `EmailTemplateType` values, one for the signing authority
  and one for the champions, and `EmailRelatedEntityType` has no value for a user agreement yet.
- Marking a membership inactive is audited. The membership's audited commands take a non-null
  actor today, while `UserAudit.UpdatedBy` is nullable, so a system actor needs a nullable
  overload.

### Alternatives considered

- **SQS message delay (`DelaySeconds`).** Simple, and uses the existing email queue. Rejected
  because the delay is capped at 15 minutes, far short of the days and months these rules need.
- **A one-off EventBridge Scheduler schedule per reminder.** Precise timing with no sweep.
  Rejected because every edit that moves a date needs an AWS API call kept in step with the
  database, cancelling is a separate failure path, and the number of schedules grows with the
  number of records.
- **ECS RunTask from EventBridge.** Isolates job load from API traffic. Rejected because it
  needs a separate entrypoint, task definition and more Terraform, for jobs light enough to run
  in the API.
- **An in-process timer with a Postgres advisory lock.** No new AWS resources. Rejected because
  we would own cron parsing, timezones and missed-run handling.
- **Hangfire or Quartz.** Retries and a dashboard are built in. Rejected because it adds a
  dependency and its own tables, for a scheduling need that EventBridge already meets.
- **Exact-day matching instead of a sweep.** No log table. Rejected because a failed or missed
  run silently skips the item for good.
- **Reusing `EmailAudit` to detect duplicates.** No new table. Rejected because it ties
  scheduling to the email audit, and state-only actions (user inactivation) have no email to
  check.
- **Queueing emails straight after commit, without an outbox.** Simpler. Rejected because a
  failure between commit and queueing loses the email, which for a warning means the promised
  notice is never given.
- **A separate outbox for scheduled emails.** Rejected because ADR-008 already provides one, with
  retries, ordering and alerting that a second outbox would duplicate.

## Consequences

- **Positive:**
  - One mechanism for every time-based rule, including the ones not built yet.
  - Safe at any ECS task count, with no locking code.
  - Missed runs catch up, the unique log stops duplicates, and the ADR-008 outbox means no lost
    emails.
  - Users always get at least a week's notice before archive or discard.
  - Each rule is testable in isolation with a fake clock, and end to end with shortened
    durations.
  - It follows the SQS consumer pattern the team already knows.
- **Negative: new infrastructure and a table.** Each environment gets the Scheduler schedules, an
  IAM role, and the jobs queue and its DLQ. The database gets `scheduled_action_log`.
- **Depends on ADR-008.** Scheduled emails need the ADR-008 outbox to be built first. If ADR-008
  is not accepted, this ADR needs its own outbox again.
- **Negative: actions can slip.** An action can happen up to a week later than its nominal date
  when a warning was late.
- **Negative: rare duplicate emails.** ADR-008 delivers at least once, so a crash at the wrong
  moment can send one email twice.
- **Negative: a failed email holds back its subject.** Under ADR-008, a failed message holds back
  later messages for the same entity, and the warning rule above holds back the action, until the
  DIT team replays or deletes it.
- **Long sweeps must fit the visibility timeout.** A sweep has to finish within the queue's
  visibility timeout, or extend it as it goes. Batching keeps each unit of work small.
- **Local development has no EventBridge.** Jobs are started by putting a message on the queue
  by hand, or through a dev-only endpoint.
- **Monitoring is needed.** The jobs queue reuses the existing
  `infrastructure/modules/cloudwatch/sqs-alerts` module for its DLQ alarm. Failed outbox messages
  and old pending ones are alerted by ADR-008. Each job run logs its counts: eligible, warned,
  actioned and skipped.
- **Not yet settled, and needed before the affected jobs are built:**
  - **Record "last activity".** For drafts, lifecycle.md defines it as the latest
    `record_field_audit.changed_at`, or `record_revisions.created_at` if there is none. For
    published records, which events count: edits, confirm as current, status changes, or
    anything in `record_events`?
  - **Which fields?** Which content field is the "UK availability date", and which is the market
    authorisation date that drives service readiness?
  - **Record owner.** Is the owner `Record.CreatedBy`, or someone else, such as the author of the
    latest revision?
  - **User inactivation.** The catalogue marks memberships inactive, as the membership model
    expects. Should anything happen to records owned by an inactive user, and should anyone be
    emailed?
  - **Medicine update reminder.** Sent once per cycle, or repeated while the record stays
    overdue? Vaccines get the twice-yearly calendar reminder. Should they also get an overdue
    email at 6 months?
  - **Calendar reminder recipients.** Should the vaccine reminder go to records that are already
    up to date?
  - **User agreement: "2 weeks" or "until signed"?** The rules say the champion is told "once a
    week for 2 weeks - until signed". Do champion notifications stop after 2 sends even if the
    agreement is still unsigned, or carry on weekly until it is signed? The catalogue currently
    assumes 2 sends for both recipients.
  - **User agreement: link expiry.** `TermsAcceptance.LinkExpiresAt` limits the signing link,
    and `TermsAcceptanceStatus` has an `Expired` value. The application doesn't create agreements
    yet, but the seed data uses a 14-day link, so the second weekly reminder would go out the day
    the link expires. How long should the link last, and should a reminder issue a fresh link?

## Future consideration

- The action log could feed the record timeline, so users can see when a warning or reminder was
  sent for their record.

## References

- [EventBridge Scheduler: schedule types (cron syntax)](https://docs.aws.amazon.com/scheduler/latest/UserGuide/schedule-types.html)
- [EventBridge Scheduler: context attributes](https://docs.aws.amazon.com/scheduler/latest/UserGuide/managing-schedule-context-attributes.html)
- [Amazon SQS: delay queues](https://docs.aws.amazon.com/AWSSimpleQueueService/latest/SQSDeveloperGuide/sqs-delay-queues.html)
- [Amazon SQS: dead-letter queues](https://docs.aws.amazon.com/AWSSimpleQueueService/latest/SQSDeveloperGuide/sqs-dead-letter-queues.html)
- [Transactional outbox pattern](https://microservices.io/patterns/data/transactional-outbox.html)
