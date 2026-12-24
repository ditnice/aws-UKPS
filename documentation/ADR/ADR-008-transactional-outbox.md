# ADR-008: Transactional outbox for external side effects

**Status:** Proposed

## Context

Many operations change our database and also need a side effect in another system, such as queuing an
email in SQS or updating a user in Cognito. No transaction covers both, so a failure between the two
leaves them disagreeing. Today each service picks its own order:

- **Commit, then call.** If the call fails, the side effect is lost.
  - `RecordNotificationSender` logs the failure and never sends the notification.
  - `UserRegistrationService.RejectRequest` returns an error although the rejection is saved. A
    retry sees it as already rejected and returns success, so the email is never sent.
- **Call, then commit.** If the commit fails, the side effect has already happened.
  - `UserService.UpdateEmailToCompletePendingEmailChange` can leave Cognito with the new email
    address and the database with the old one.
  - `UserOnboardingService` can leave a Cognito user with no matching database user.

SQS retries and dead-letters do not help: the gap is before the message reaches the queue.

## Decision

We will add a **transactional outbox**: the intent to perform a side effect is saved as a row in the
same transaction as the state change, and a background process performs it afterwards.

### Writing

- An `outbox_messages` table holds the message type, created time, attempt count, next attempt time,
  `locked_until`, last error and failed time. It must also be able to hold the data each side effect
  needs; how that data is stored is left to implementation.
- Services add messages through the same `AppDbContext` as the state change and do not call the
  external system themselves.
- **Messages hold IDs by default**, and the handler looks up the rest. Only values that cannot be
  read later are copied into the message, such as the previous address for a security notification
  after an email change. This limits the personal data held and keeps the message contract small.

### Draining

- **Triggered drain.** The call that made the database change triggers a drain once its transaction
  has committed. This is the normal path.
- **Scheduled drain.** A `BackgroundService` in the API process also drains at a configurable
  interval (TBD). It catches messages whose trigger never ran, such as after a crash between commit
  and trigger, and picks up retries that have become due.
- **Asynchronous by default.** The triggering call does not wait for the drain, and a drain failure
  does not fail the call.
- **Every drain handles all unhandled messages**, however it was started, not only those added by the
  call that triggered it. It keeps going until none are left, skipping only messages that are waiting
  for their next attempt time, marked as failed or already claimed by another drain.
- **Claiming.** A drain claims one message at a time in a short transaction that commits before the
  handler runs. It selects the row with `FOR UPDATE SKIP LOCKED`, increments the attempt count and
  sets `locked_until`. Triggered and scheduled drains can therefore overlap, across several API
  tasks, and no transaction is held open during external calls.
- **Crashes.** The message is released when `locked_until` expires, which must be longer than the
  handler timeout. The attempt still counts, so a message that crashes the process cannot be retried
  forever: if it has no attempts left, the next drain marks it as failed instead of running it.
- **Finishing.** A drain only deletes or reschedules a message if it still holds the claim, so a slow
  drain cannot overwrite the result of a later one.
- Each message type has one handler. The email handler publishes to the existing SQS queue; the path
  from SQS to SES is unchanged.
- **On success** the row is deleted, because some messages contain email addresses or live links,
  which `email_audits` deliberately does not store.
- **On failure** the message is retried with increasing delays. After a maximum number of attempts
  it is marked as failed, kept for investigation and raises an alert.

### Failed messages

- **Alerting.** Marking a message as failed logs an `Error`, which the existing backend log alarm
  picks up. The scheduled drain also logs an `Error` when the oldest pending message is older than a
  configurable threshold (TBD). Logs include the message ID and type, never its data.
- **Ownership.** The DIT team owns these alerts and acts on them.
- **Replay.** Once the cause is fixed, the DIT team resets the message's attempt count, next attempt
  time and failed time, and the next drain picks it up. This is a manual database update following a
  runbook; an admin screen can be added if it is needed often.

### Rules for handlers

- **Idempotent.** Delivery is at least once. For example, deleting a Cognito user who is already
  gone counts as success.
- **No reliance on order.** Retries can reorder messages. If one step depends on another, the first
  step's handler adds the message for the second.
- **Prefer current state to a snapshot.** Read synced values from the database at run time, so a late
  retry does not restore an old value. If two messages for the same entity could run at once, lock
  that entity too.
- **Backwards-compatible messages.** Messages can outlive a deployment, so type names and message data
  are a contract.

### When to use it

This ADR provides the mechanism; whether a flow uses it is decided case by case. It fits when the
side effect must happen if the change is saved, can happen slightly later, and has a result the user
does not need in the response. It does not fit when the user is waiting on the result, such as
signing in, setting a password or checking an MFA code.

| Example flow | Benefit | To consider |
|---|---|---|
| Email on a state change, e.g. a record or registration decision | The email cannot be lost once the change is saved | A failed send is no longer reported to the user |
| Changing a user's email address | Cognito catches up with the database | Until it does, Cognito sends password reset codes to the old address |
| Removing a user | The database can commit first; `RemoveUser` notes that this needs durable retries | The database must block access from the moment of commit; see the prerequisite below |
| Creating a user | No orphaned Cognito users | The setup link must only be emailed once the Cognito user exists |

**Prerequisite for removing a user:** `RemoveUser` must revoke issued tokens in the same transaction
as the removal before this flow moves to the outbox. The API already rejects users with no authorised
membership, but the Cognito user and their refresh tokens will outlive the commit until the message
is drained, so access should not depend on that check alone. `RevokeIssuedTokens` currently opens its
own transaction, so it must first be changed to join an existing one.

### Alternatives rejected

- **Keep choosing an order per flow.** Every order has a failure that needs manual repair.
- **Undo the external call if the commit fails.** The undo can also fail, and an email cannot be
  unsent.
- **Send every side effect through SQS.** Sending to SQS is itself a separate write, so the gap
  remains.
- **Send emails from the outbox straight to SES.** Gives up the retries, dead-letter queue and alarms
  we already have.
- **Change data capture from the Postgres log.** Avoids polling, but the infrastructure is out of
  proportion to our volume.

## Consequences

- **Positive:** a crash or outage can no longer separate a saved change from its side effect.
- **Positive:** for flows that move, SQS or Cognito outages do not slow or fail requests.
- **Positive:** retries and failures are handled in one place.
- **Negative: eventual consistency.** Systems disagree until the message is drained, usually for
  seconds but longer in an outage or if the trigger is missed. Each flow that moves must
  be safe in that window.
- **Negative: failures are not visible to the user.** The DIT team must act on alerts for failed
  messages and for the age of the oldest pending message.
- **Negative: duplicates are possible**, including the occasional repeated email.
- **Negative: personal data at rest.** Storing IDs limits this, but some pending and failed messages
  will still hold email addresses or live links. Failed messages need a retention
  limit, and removing a user must account for them.
- **Negative: shared resources.** The drain competes with API requests for CPU and database
  connections, and only runs while the API does.

## Future consideration

- **Move the drain to a separate process**, such as its own ECS service, if it affects API
  performance or needs to scale or deploy separately. Row claiming already supports this, but the
  trigger would need to cross processes, for example with Postgres `LISTEN`/`NOTIFY`.
