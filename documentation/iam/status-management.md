# Onboarding status management

Where an organisation is in onboarding is read from three things: `organisations.status`, the state of its latest `organisation_registration_requests` row, and the status of its latest `terms_acceptances` row. Each user's access to an organisation is a fourth: `user_org_memberships.status`. This document covers which combinations can exist, what each means, and the transitions. Each stage is marked **Built** or **Proposed**, as in the [lifecycle](lifecycle.md).

**Contents**

- [The state](#the-state)
- [Allowed combinations](#allowed-combinations)
- [Registration request state](#registration-request-state)
- [Agreement status](#agreement-status)
- [Organisation transitions](#organisation-transitions)
- [Membership transitions](#membership-transitions)
- [Decisions](#decisions)

## The state

| State | Source | Values |
| --- | --- | --- |
| Organisation | `organisations.status` (`UserOrgStatus`) | `requested_access`, `awaiting_setup`, `active`, `rejected`, `inactive`, `deactivated`, `removed` |
| Registration request | Worked out from `approved_at` and `rejected_at` | Pending, approved, rejected |
| Agreement | `terms_acceptances.status` (`TermsAcceptanceStatus`) | `sent`, `signed`, `expired` |
| Membership | `user_org_memberships.status` (`UserOrgMembershipStatus`) | `awaiting_setup`, `active`, `inactive`, `deactivated`, `removed` |

An organisation can have several requests (one per registration attempt) and several agreements (one per send). Only the latest of each, by `created_at`, describes where the organisation is; the rest are history.

`UserOrgStatus` is also used to report membership statuses to the frontend, so it has values, such as `rejected`, that memberships never use.

<br>

## Allowed combinations

| `organisations.status` | Latest request | Latest agreement | Meaning | Stage |
| --- | --- | --- | --- | --- |
| `requested_access` | Pending | None, or from an earlier approval | Awaiting review | 1, 3 |
| `rejected` | Rejected | None | Rejected; may request access again | 2 |
| `awaiting_setup` | Approved | `sent` | Agreement sent, awaiting signature | 4, 5 |
| `awaiting_setup` | Approved | `expired` | Link expired; awaiting a resend (expiry deferred) | 5 |
| `active` | Approved | `signed` | Agreement signed; champion invited or set up | 6 onwards |

Any other pairing is invalid. For example: a pending request on an `active` organisation, an approved request with no agreement, or `active` without a signed agreement.

An earlier agreement only appears on a `requested_access` organisation if onboarding is ever restarted after approval, which no stage does yet.

<br>

## Registration request state

**Built**, decisions proposed. `organisation_registration_requests` follows `user_registration_requests`: the state is worked out from two timestamps rather than stored, and a check constraint stops both being set. Once the approval and rejection endpoints are built, a decided request can't be decided again.

| `approved_at` | `rejected_at` | State |
| --- | --- | --- |
| NULL | NULL | Pending |
| Set | NULL | Approved |
| NULL | Set | Rejected |
| Set | Set | Invalid |

```mermaid
stateDiagram-v2
    direction LR
    [*] --> Pending: 1, 3. registers
    Pending --> Approved: 4. reviewer approves
    Pending --> Rejected: 2. reviewer rejects
    Approved --> [*]
    Rejected --> [*]: a new attempt adds a new request
```

<br>

## Agreement status

**Built** values, transitions proposed: nothing creates an agreement yet. An agreement row is only created when a request is approved, so it needs no "awaiting approval" or "rejected" values. Those are the request's states.

| Value | Meaning |
| --- | --- |
| `sent` | Sent to the signing authority, awaiting signature |
| `signed` | Signed. `signed_at`, `signed_name` and `ip_address` are set |
| `expired` | The link expired before signing. How this is recorded is deferred |

```mermaid
stateDiagram-v2
    direction LR
    [*] --> Sent: 4. reviewer approves, or 5. resend
    Sent --> Signed: 6. signing authority signs
    Sent --> Expired: link expires (deferred)
    Signed --> [*]
    Expired --> [*]: a resend adds a new row
```

`TermsAcceptanceStatus` is `Sent` = 0, `Signed` = 1, `Expired` = 2.

<br>

## Organisation transitions

| From | To | Trigger | Who | Status |
| --- | --- | --- | --- | --- |
| (new) | `requested_access` | Registers | Anyone, not signed in | Built |
| `requested_access` | `rejected` | Rejects the latest request | Reviewer | Proposed |
| `rejected` | `requested_access` | Registers again under the same name | Anyone, not signed in | Built |
| `requested_access` | `awaiting_setup` | Approves the latest request; agreement sent | Reviewer | Proposed |
| `awaiting_setup` | `active` | Agreement signed; champion invited | Signing authority, not signed in | Proposed |

Every status except `requested_access` and `rejected` holds the organisation's name, and registering under a held name is refused with a 409. Registrations awaiting review may share a name with each other, and registering under a rejected organisation's name reopens it. Approving a request will need to fail cleanly when another approved organisation already holds the name.

The lifecycle after `active` (`inactive`, `deactivated`, `removed`) isn't designed yet, and is out of scope here.

<br>

## Membership transitions

**Built**, from `UserOrgMembershipStateMachine`.

| From | Command | To | Triggered by |
| --- | --- | --- | --- |
| `awaiting_setup` | `FinaliseSetup` | `active` | The user completing MFA setup ([lifecycle stage 7](lifecycle.md#stage-7-champion-sets-up-their-account)) |
| `awaiting_setup`, `active`, `inactive`, `deactivated` | `Remove` | `removed` | A super user removing the user |
| `active` | `MarkedAsInactive` | `inactive` | Nothing yet |
| `inactive` | `MarkedAsActive` | `active` | The user signing in |
| `active`, `inactive` | `Deactivate` | `deactivated` | A champion or super user |
| `deactivated` | `Reactivate` | `active` | A champion or super user |

`removed` is terminal. A membership can only be selected as the current organisation while it is `active`, `inactive` or `deactivated` and its organisation is `active`. The state machine also defines `AccessGranted` and `RequestRejected` commands, but no state uses them.

<br>

## Decisions

- **`awaiting_setup` follows approval**, and the organisation becomes `active` when the agreement is signed, because the champion can't select an organisation that isn't active.
- **Registration requests and agreements are separate tables.** The request holds who asked and the decision; the agreement holds who it was sent to and the signature.
- **Agreement statuses are `sent`, `signed` and `expired`.** Awaiting approval and rejected are request states.
- **Resending has no limit.**
- **Expiry is deferred**: whether a job sets `expired`, or it's worked out from `link_expires_at` when the link is used.
