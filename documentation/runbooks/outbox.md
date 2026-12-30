# Runbook: outbox messages

Emails sent because of a database change are saved in `ukps.outbox_messages`, then put on the email queue by a background process in the API. Rows are deleted once handled, so the table is normally almost empty. [ADR-008](../ADR/ADR-008-transactional-outbox.md) explains the design.

The DIT team owns these alerts. Both arrive through the backend error logs alarm.

| Log message | Meaning |
| --- | --- |
| `Outbox message … failed after … attempts and needs action` | Every attempt failed over about three hours. It will not be tried again until you act. |
| `Outbox message … has been waiting since …` | A message has been waiting for over 15 minutes. It is still being retried, or the drain is not running. Repeats every minute until it clears. |

## Act within a few days

- A failed message **holds back every later message for the same entity**, such as a record or user.
- It is **deleted 30 days after it failed**. The messages behind it are then sent, however old they are, so clear them before then.

## 1. Find the cause

`data` can hold email addresses and live links. Leave it out of queries, tickets and chat.

```sql
SELECT id, type, entity_key, sequence, created_at, attempt_count, next_attempt_at, failed_at, last_error
FROM ukps.outbox_messages
ORDER BY sequence;
```

`last_error` holds the latest error. It can repeat part of the data, so check it before sharing. For emails, first check that the API can reach the SQS queue. For a message that is waiting but has no attempts, check that the API is running and look for `OutboxDrainer failed` in its logs.

## 2. Decide what to do

See what the message is holding back:

```sql
SELECT id, type, created_at
FROM ukps.outbox_messages
WHERE entity_key = '<entity key>'
ORDER BY sequence;
```

Setup links expire after 30 minutes. Replaying an old invitation or approval sends a dead link, so delete it and resend the invitation instead.

### Replay it

Fix the cause first. The next drain, within a minute, handles the message and then the ones behind it.

```sql
UPDATE ukps.outbox_messages
SET attempt_count = 0, next_attempt_at = now(), failed_at = NULL
WHERE id = '<message id>' AND failed_at IS NOT NULL;
```

### Delete it

The side effect never happens, and the messages behind it are sent within a minute. If those are out of date too, delete them in the same transaction.

```sql
DELETE FROM ukps.outbox_messages
WHERE id = '<message id>' AND failed_at IS NOT NULL;
```

Each statement should change one row. If it changes none, the message has already been replayed or deleted.
