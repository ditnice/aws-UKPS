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
| Organisation | `organisations.status` (`UserOrgStatus`) | `requested_access`, `rejected`, `approved_pending_signature`, `awaiting_setup`, `active`, `removed` |
| Registration request | `organisation_registration_requests.status` (`RegistrationRequestStatus`) | `pending`, `approved`, `rejected`, `superseded` |
| Agreement | `terms_acceptances.status` (`TermsAcceptanceStatus`) | `sent`, `signed`, `expired` |
| Membership | `user_org_memberships.status` (`UserOrgMembershipStatus`) | `awaiting_setup`, `active`, `inactive`, `deactivated`, `removed` |

An organisation can have several requests (one per registration attempt) and several agreements (one per send). Only the latest of each, by `created_at`, describes where the organisation is; the rest are history.

`UserOrgStatus` is shared by organisations and memberships, and each value means the same thing for both. Some only apply to one: `approved_pending_signature` only to organisations, and `inactive` and `deactivated` only to memberships. Memberships never use `rejected` or `requested_access` either; those report a request to join.

<br>

## Allowed combinations

| `organisations.status` | Latest request | Latest agreement | Meaning | Stage |
| --- | --- | --- | --- | --- |
| `requested_access` | `pending` | None, or from an earlier approval | Awaiting review | 1, 3 |
| `rejected` | `rejected` | None | Rejected; may request access again | 2 |
| `rejected` | `superseded` | None | Another organisation with its name was approved | 4 |
| `approved_pending_signature` | `approved` | `sent` | Agreement sent, awaiting signature | 4, 5 |
| `approved_pending_signature` | `approved` | `expired` | Link expired; awaiting a resend (expiry deferred) | 5 |
| `awaiting_setup` | `approved` | `signed` | Agreement signed; champion invited, not yet set up | 6 |
| `active` | `approved` | `signed` | Champion set up | 7 onwards |
| `removed` | `approved` | `signed` | NICE revoked access; its members can't select it | Proposed |

Every earlier request is `superseded`. Any other pairing is invalid. For example: a pending request on an `active` organisation, an approved request with no agreement, or `active` without a signed agreement.

An earlier agreement only appears on a `requested_access` organisation if onboarding is ever restarted after approval, which no stage does yet.

<br>

## Registration request state

**Built**, decisions proposed. `status` is stored, and a check constraint keeps it in step with the decision timestamps. Unlike a request to join, both timestamps can be set, but only when NICE overturns a rejection, so a check constraint requires the rejection to come first. An approval is never followed by a rejection. Each decision also records the [approval body](approval-bodies.md) that made it.

| `status` | `approved_at` | `rejected_at` | Meaning |
| --- | --- | --- | --- |
| `pending` | NULL | NULL | Awaiting a decision |
| `approved` | Set | NULL | Approved |
| `approved` | Set, after `rejected_at` | Set | Rejection overturned by NICE |
| `rejected` | NULL | Set | Rejected, and still the latest request |
| `superseded` | NULL | Set | Rejected, then the organisation registered again or another organisation with its name was approved. Frozen: visible, but nobody can act on it |
| `superseded` | NULL | NULL | Pending when another organisation with its name was approved. Frozen |

Any other combination is refused, including an approval before a rejection.

```mermaid
stateDiagram-v2
    direction LR
    [*] --> Pending: 1, 3. registers
    Pending --> Approved: 4. reviewer approves
    Pending --> Rejected: 2. reviewer rejects
    Rejected --> Approved: NICE overturns, or changes the scope
    Pending --> Superseded: another with its name approved
    Rejected --> Superseded: 3. registers again, or another with its name approved
    Approved --> [*]
    Superseded --> [*]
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
| `requested_access` | `rejected` | Rejects the latest request | Reviewer | Built |
| `rejected` | `requested_access` | Registers again under the same name | Anyone, not signed in | Built |
| `requested_access` | `rejected` | Another organisation with its name is approved | The approving body | Built |
| `requested_access` | `approved_pending_signature` | Approves the latest request; agreement sent | Managing body | Built, except the agreement |
| `rejected` | `approved_pending_signature` | Overturns the rejection, or changes the scope; agreement sent | NICE | Built, except the agreement |
| `approved_pending_signature` | `awaiting_setup` | Agreement signed; champion invited | Signing authority, not signed in | Proposed |
| `awaiting_setup` | `active` | Champion sets up their account | The champion | Proposed |
| `active` | `removed` | Revokes access | NICE | Proposed |
| `removed` | `active` | Restores access | NICE | Proposed |

Every status except `requested_access` and `rejected` holds the organisation's name, and registering under a held name is refused with a 409. Registrations awaiting review may share a name with each other, and registering under a rejected organisation's name reopens it. Approving a request is refused when another organisation already holds the name. Otherwise it supersedes the latest request of every other organisation with the name that is awaiting review or rejected, and those organisations become (or stay) `rejected` ([Approval bodies](approval-bodies.md#when-another-organisation-with-the-name-is-approved)).

Who can do what in each status is in [Approval bodies](approval-bodies.md#what-each-body-can-do). Organisations are never `inactive` or `deactivated`.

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

- **`approved_pending_signature` follows approval, and `awaiting_setup` follows signing.** The organisation only becomes `active` when the champion sets up their account. Setup has to make it `active` in the same step, because the champion can't select an organisation that isn't active.
- **Registration requests and agreements are separate tables.** The request holds who asked, its status and the decision; the agreement holds who it was sent to and the signature.
- **Agreement statuses are `sent`, `signed` and `expired`.** Awaiting approval and rejected are request states.
- **Resending has no limit.**
- **Expiry is deferred**: whether a job sets `expired`, or it's worked out from `link_expires_at` when the link is used.
