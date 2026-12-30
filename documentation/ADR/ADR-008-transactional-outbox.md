# ADR-008: Transactional outbox for external side effects

**Status:** Accepted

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

- An `outbox_messages` table holds the message type, entity key, sequence number, created time,
  attempt count, next attempt time, `locked_until`, last error and failed time. The entity key
  identifies the entity the message is about, such as a user, and is used to keep its messages in
  order. The table must also be able to hold the data each side effect needs; how that data is stored
  is left to implementation.
- Services add messages through the same `AppDbContext` as the state change and do not call the
  external system themselves.
- **Messages only reference immutable data.** A message can hold an ID for the handler to look up
  data that never changes. Data that can change, such as a user's email address, is copied into the
  message, so the handler acts on the values as they were when the change was made.

### Draining

- **Triggered drain.** The call that made the database change triggers a drain once its transaction
  has committed. This is the normal path.
- **Scheduled drain.** A `BackgroundService` in the API process also drains at a configurable
  interval (TBD). It catches messages whose trigger never ran, such as after a crash between commit
  and trigger, and picks up retries that have become due.
- **Asynchronous by default.** The triggering call does not wait for the drain, and a drain failure
  does not fail the call.
- **One drain at a time.** Messages are consumed by a single process, one message at a time, which
  avoids the concerns of parallel workers. The API can run as several tasks, so a drain must first
  take a Postgres advisory lock. If another drain holds it, the new one exits.
- **Every drain handles all unhandled messages**, however it was started, not only those added by the
  call that triggered it. It keeps going until no message is ready to run.
- **In order per entity.** Messages for the same entity are handled in sequence. One that is claimed,
  waiting for a retry or marked as failed holds back later messages for that entity, but not those
  for other entities.
- **Claiming.** A drain claims a message in a short transaction that commits before the handler runs,
  incrementing the attempt count and setting `locked_until`. No transaction is held open during
  external calls, and the claim still protects the message if a drain loses the advisory lock while
  its handler is running.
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
  time and failed time, and the next drain picks it up, followed by any messages it was holding back.
  If it should not be replayed, deleting it releases them. This is a manual database update following
  a runbook; an admin screen can be added if it is needed often.
- **Blocking.** A failed message holds back every later message for its entity, whatever their type, as
  this is the only way to guarantee order. The catch is that one failed email could hold up a later
  Cognito update for the same user. Ordering per entity and side effect type would avoid that, but
  loses the order between types.
- **Retention.** A failed message is deleted 30 days after it failed, as it can hold personal data. This
  also releases any messages it was holding back.

### Rules for handlers

- **Idempotent.** Delivery is at least once. For example, deleting a Cognito user who is already
  gone counts as success.
- **Order is only guaranteed per entity.** If a step depends on one for a different entity, the first
  step's handler adds the message for the second.
- **Use the message for mutable data.** Do not read it from the database at run time, as it may have
  changed since the message was written.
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
- **Parallel workers on one queue.** Messages for the same entity could run at once or out of order,
  and our volume does not need it.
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
- **Negative: personal data at rest.** Copying mutable data means pending and failed messages can hold
  personal data, such as email addresses, as well as live links. Failed messages are deleted after
  30 days, and removing a user deletes the emails waiting to be sent to them.
- **Negative: limited throughput.** With one message handled at a time, a slow handler delays every
  message behind it.
- **Negative: a failed message blocks its entity.** Later messages for that entity wait until it is
  replayed or deleted.
- **Negative: shared resources.** The drain competes with API requests for CPU and database
  connections, and only runs while the API does.

## Future consideration

- **Move the drain to a separate process**, such as its own ECS service, if it affects API
  performance or needs to deploy separately. The trigger would need to cross processes, for
  example with Postgres `LISTEN`/`NOTIFY`.
- **Split messages across multiple queues** if one process cannot keep up. Each queue has its own
  single process, and messages for the same entity always go to the same queue, for example by hashing
  the entity key, so they are still consumed in order.
