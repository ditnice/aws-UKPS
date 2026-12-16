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

**Emails relative to a date on the record**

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

### What exists today

- Emails are queued and sent asynchronously. [`QueuedEmailService`](../../backend/src/Application/InternalServices/Communication/QueuedEmailService.cs)
  puts a `SendEmailCommand` on an SQS queue. [`EmailQueueListener`](../../backend/src/Application/InternalServices/Communication/EmailQueueListener.cs),
  a `BackgroundService` in the API, and [`EmailQueueProcessor`](../../backend/src/Application/InternalServices/Communication/EmailQueueProcessor.cs)
  consume the queue and send through SES. Each send is recorded in `EmailAudit`.
- Champions are already resolved for record notifications by
  [`RecordNotificationSender`](../../backend/src/Application/Records/RecordNotificationSender.cs)
  (`UserOrgMemberships.EnabledChampions`).
- The domain already expects a scheduler:
  - [`Record.ReviewedAt`](../../backend/src/Persistence/Entities/RecordWorkflow/Record.cs)
    documents the review-due rules.
  - `RecordStatusChangeReason.ArchivedAutomatically` exists.
  - [`RecordConfiguration`](../../backend/src/Persistence/Configurations/RecordWorkflow/RecordConfiguration.cs)
    has `ix_record_type_status_reviewed_at` "supporting the review reminder scheduling job".
  - The [record lifecycle](../records/lifecycle.md) describes automatic archive (stage 12) and
    automatic discard (stage 13): a NULL actor, and `reviewed_at` left untouched.
- Overdue is already worked out when records are queried: `RecordService` filters on
  `NextUpdateDue < now`.
- Nothing runs on a schedule. There is no EventBridge in Terraform.
- The backend ECS service runs one task today, but nothing should assume it always will.
- The [`sqs` Terraform module](../../infrastructure/modules/sqs/) already creates a queue with a
  DLQ, `max_receives` and a configurable visibility timeout.

### Forces

- **No duplicates.** A user must never get the same warning twice for the same event.
- **No silent gaps.** A failed or missed run (a deploy, an outage) must not lose a warning or
  leave a record unarchived for ever.
- **Safe at any task count.** A job must run once, however many API tasks there are.
- **Fair notice.** Users must get the promised week's warning before a destructive action.
- **Testable.** A "1 year" rule must be testable end to end without waiting a year.

## Decision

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
        DISP["Outbox dispatcher"]
        EL["EmailQueueListener<br/>(existing)"]
    end

    subgraph DB["Postgres"]
        DATA[("records, users,<br/>terms_acceptances")]
        LOG[("scheduled_action_log")]
        OUT[("email_outbox")]
    end

    EB -- "1. on schedule: { jobType, scheduledFor }" --> JQ
    JQ -- "2. receive" --> JL
    JQ -. "fails max_receives times" .-> JDLQ
    JL -- "3. run job" --> JOB
    JOB -- "4. find what is due,<br/>skip what is already logged" --> DATA
    JOB -- "5. one transaction per item:<br/>state change + log row + emails" --> LOG
    JOB --> OUT
    DISP -- "6. pick up pending emails" --> OUT
    DISP -- "7. IEmailService.SendEmails" --> EQ
    EQ --> EL -- "8. send (unchanged)" --> SES
```

In words:

1. **EventBridge is only an alarm clock.** At the scheduled time it drops a message saying
   "run job X" on the jobs queue. It knows nothing about records or emails.
2. **The API picks the message up.** SQS hands it to exactly one ECS task, so the job runs once.
3. **The job asks the database what is due now** (for example, "published medicines whose UK
   availability date was more than 90 days ago"), and leaves out anything the action log says
   has already been done.
4. **For each item, one transaction** makes the state change (if any), writes the log row, and
   writes the emails to the outbox. Either all of it happens or none of it does.
5. **The outbox dispatcher hands the emails to the existing email queue.** From there, the
   current listener sends them through SES exactly as it does today.

Nothing is scheduled per record. There is no "send this email on 3 March" stored anywhere:
every run works out from the data what is due *now*. That is why a missed run catches up, and
why editing a date on a record needs no rescheduling.

### 1. Trigger: EventBridge Scheduler → SQS jobs queue → consumer in the API

- A new standard SQS queue, `scheduled-jobs`, is created with the existing `sqs` module, which
  includes a DLQ.
- There is one **EventBridge Scheduler** schedule per job type. Each one targets the queue through
  an IAM role that may only `sqs:SendMessage` to it.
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

Other options we rejected:

- **ECS RunTask from EventBridge:** needs a separate entrypoint and task definition.
- **An in-process timer with a Postgres advisory lock:** we would own cron parsing, timezones and
  missed runs.
- **Hangfire or Quartz:** a new dependency and its own tables, for a scheduling need that
  EventBridge already meets.

### 2. Overdue is derived, not scheduled

Overdue stays a query-time comparison (`NextUpdateDue < now`). No job sets or clears a flag.
Updating, confirming or changing status already moves the anchor date, so overdue clears itself.
Only the *email* about an update falling due is a scheduled action.

### 3. Idempotent sweeps and an action log

- A job never matches "exactly day N". Each run selects **everything currently eligible**, so a
  missed run is caught up by the next one.
- A new table, `scheduled_action_log`, records what has been done:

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
    Job->>DB: BEGIN: insert log row + outbox emails, COMMIT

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

### 4. A warning always comes before the action, with full notice

- A destructive action (archive, discard) needs a warning log row **for the same anchor**.
- It becomes eligible only at `max(threshold date, warning.performed_at + 7 days)`.
- If the warning was late (a missed run) or the anchor changed (the UK availability date was
  edited), the action slips. Users always get a full week's notice.
- The action, its log row and its confirmation email are written in one transaction (see 5).

What one archive job decides for each published medicine, on each daily run:

```mermaid
flowchart TD
    A["Published medicine"] --> B{"UK availability + 90 days<br/>minus 7 days has passed?"}
    B -- no --> Z["Nothing yet"]
    B -- yes --> C{"Warning logged<br/>for this anchor?"}
    C -- no --> W["Send warning now<br/>(log row + outbox email)"]
    C -- yes --> D{"Availability + 90 days passed<br/>AND warning + 7 days passed?"}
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

### 5. Emails go through a transactional outbox

- Writing the log row and putting a message on SQS can't be one atomic step.
- The job therefore writes, **in one DB transaction**:
  - the state change (if any);
  - the `scheduled_action_log` row;
  - one `email_outbox` row per recipient (the serialised `SendEmailCommand` and a status).
- A dispatcher pushes pending outbox rows to the existing email queue through `IEmailService`,
  then marks them dispatched.
- The result is **at least once**: an email is never lost, but a crash between pushing and
  marking can rarely cause one duplicate. `EmailAudit` stays the record of what SES actually sent.
- The outbox is used for scheduled emails only. Existing user-triggered notifications are not
  changed by this ADR.

### 6. Rules in code, durations in configuration

- Each rule is a typed definition in code: eligibility query, anchor, warning, action, email
  template and recipients.
- Durations live in a `ScheduledActionOptions` section in appsettings: inactivity 1 year,
  archive 90 days after availability, warning lead time 7 days, hold reminder 6 months, update
  due 3 months, service readiness 12 months. Dev and test can cut these to minutes for end-to-end
  testing.
- All time comes from the injected `TimeProvider`. Unit tests use a fake clock.
- System actions follow the [lifecycle](../records/lifecycle.md) conventions:
  - `performed_by` and `updated_by` are NULL;
  - `reason` is `ArchivedAutomatically`, or a new `AutomaticallyDiscarded` reason, which needs
    adding next to `ManuallyDiscarded`;
  - `reviewed_at` is not touched.

### 7. Job catalogue

| Job type | Schedule | Eligible when | Anchor | Warning first | Effect | Email (recipients) |
| --- | --- | --- | --- | --- | --- | --- |
| `user-inactivation` | daily | `LastActive` older than 1 year | `LastActive` | no | user marked inactive | none specified |
| `draft-discard-warning` | daily | one revision, still `draft`, last activity ≥ 1 year − 7 days ago | last activity | n/a | none | discard warning (owner, champions) |
| `draft-discard` | daily | warned for this anchor, and `max(last activity + 1 year, warned + 7 days)` has passed | last activity | yes | revision and record `discarded` | discard confirmation (owner, champions) |
| `archive-availability-warning` | daily | medicine, `published`, UK availability + 90 days − 7 days has passed | UK availability date | n/a | none | archive warning (owner, champions) |
| `archive-availability` | daily | warned, `max(availability + 90 days, warned + 7 days)` has passed, not in QA review | UK availability date | yes | record `archived` | archive confirmation (owner, champions) |
| `archive-inactivity-warning` | daily | medicine, `published`, last activity ≥ 1 year − 7 days ago | last activity | n/a | none | archive warning (owner, champions) |
| `archive-inactivity` | daily | warned, `max(last activity + 1 year, warned + 7 days)` has passed, not in QA review | last activity | yes | record `archived` | archive confirmation (owner, champions) |
| `hold-reminder` | daily | `on_hold`, `reviewed_at + n × 6 months` has passed | the current 6-month period start | no | none | hold reminder (owner, champions) |
| `medicine-update-due` | daily | medicine, `NextUpdateDue` has passed | `reviewed_at` | no | none (overdue is derived) | update reminder (owner, champions) |
| `service-readiness-mandatory` | daily | market authorisation − 12 months has passed | market authorisation date | no | none (the form makes it required) | readiness now mandatory (owner, champions) |
| `user-agreement-reminder` | daily | `TermsAcceptance` unsigned (`SignedAt` null), `CreatedAt + n × 7 days` has passed, n ≤ 2 | the current week start (`CreatedAt + n × 7 days`) | no | none | signing reminder (signing authority, by `SignatoryEmail`); agreement not signed (champions) |
| `vaccine-update-reminder` | `cron(0 8 ? 1,6 MON#2 *)` | vaccine, `published` or `on_hold` | scheduled run date | no | none | update reminder (owner, champions) |

Notes:

- A record can't be archived while its latest revision is in QA review
  ([status management](../records/status-management.md)). Such a record stays eligible and is
  archived on the first run after the review ends. Its warning still counts, because the anchor
  is unchanged.
- Discarded records are excluded from every job by the existing query filter on `Record`.
- The signing authority may not have a UKPS account, so the user agreement job sends to
  `TermsAcceptance.SignatoryEmail` directly instead of looking up a `User`. Recipient resolution
  in the outbox must allow a bare address.

## Consequences

### Positive

- One mechanism for every time-based rule, including the ones not built yet.
- Safe at any ECS task count, with no locking code.
- Missed runs catch up, the unique log stops duplicates, and the outbox means no lost emails.
- Users always get at least a week's notice before archive or discard.
- Each rule is testable in isolation with a fake clock, and end to end with shortened durations.
- It follows the SQS consumer pattern the team already knows.

### Negative

- New AWS resources per environment: the Scheduler schedules, an IAM role, and the jobs queue
  and its DLQ.
- Two new tables (`scheduled_action_log`, `email_outbox`) and a dispatcher to run.
- An action can happen up to a week later than its nominal date when a warning was late.
- A long sweep has to finish within the queue's visibility timeout, or extend it as it goes.
  Batching keeps each unit of work small.
- Local development has no EventBridge. Jobs are started by putting a message on the queue by
  hand, or through a dev-only endpoint.
- At-least-once delivery means a rare duplicate email is possible.

### Operational

- Alarm on messages in the jobs DLQ and on outbox rows left undispatched past a threshold.
- Log each job run with counts: eligible, warned, actioned and skipped.

## Open questions

- **Record "last activity".** For drafts, lifecycle.md defines it as the latest
  `record_field_audit.changed_at`, or `record_revisions.created_at` if there is none. For
  published records, which events count: edits, confirm as current, status changes, or anything
  in `record_events`?
- **Which fields?** Which content field is the "UK availability date", and which is the market
  authorisation date that drives service readiness?
- **Record owner.** Is the owner `Record.CreatedBy`, or someone else, such as the author of the
  latest revision?
- **User inactivation.** Does it mark the user inactive, or their organisation memberships? What
  should happen to records they own? `User.LastActive` exists already.
- **Medicine update reminder.** Sent once per cycle, or repeated while the record stays overdue?
  Vaccines get the twice-yearly calendar reminder. Should they also get an overdue email at
  6 months?
- **Calendar reminder recipients.** Should the vaccine reminder go to records that are already up
  to date?
- **User agreement: "2 weeks" or "until signed"?** The rules say the champion is told "once a
  week for 2 weeks - until signed". Do champion notifications stop after 2 sends even if the
  agreement is still unsigned, or carry on weekly until it is signed? The catalogue currently
  assumes 2 sends for both recipients.
- **User agreement: link expiry.** `TermsAcceptance.LinkExpiresAt` limits the signing link. If
  it expires within the 2 weeks, a reminder would contain a dead link. Should a reminder issue a
  fresh link, or tell the signing authority to contact their champion?
