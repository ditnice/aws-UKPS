# Approval bodies

Who reviews organisation registrations, what each reviewer can see and do at each stage of an organisation's life, and how each decision is recorded.

**Built:** the data model, the permission rules (`RegistrationReviewPolicy`), the endpoints and screen that list registration requests for each body ([Viewing registration requests](#viewing-registration-requests)), and approving, rejecting, overturning a rejection and changing the scope.
**Proposed:** revoking and restoring access, the Manage screen, the agreement an approval sends, and emailing the managing body when an organisation registers.

**Contents**

- [The three bodies](#the-three-bodies)
- [Who acts for a body](#who-acts-for-a-body)
- [Which body manages an organisation](#which-body-manages-an-organisation)
- [Organisation statuses](#organisation-statuses)
- [What each body can do](#what-each-body-can-do)
- [Viewing registration requests](#viewing-registration-requests)
- [Changing the scope](#changing-the-scope)
- [Overturning a rejection](#overturning-a-rejection)
- [Revoking and restoring access](#revoking-and-restoring-access)
- [Registering again after a rejection](#registering-again-after-a-rejection)
- [When another organisation with the name is approved](#when-another-organisation-with-the-name-is-approved)
- [How decisions are recorded](#how-decisions-are-recorded)
- [Open questions](#open-questions)
- [Not built yet](#not-built-yet)

## The three bodies

ABPI, JCVI and NICE are ordinary organisations with champion and standard users. Their members can ask to join them, like any other organisation. Two things are different about them:

- `organisations.approval_body` marks each one. A unique filtered index (`ux_organisation_approval_body`) allows only one organisation per body.
- They don't register through onboarding. They are created directly.

| Body | `approval_body` | `organisation_type` | `allowed_pharmaceutical_entity` |
| --- | --- | --- | --- |
| National Institute for Health and Care Excellence | `nice` | `horizon_scanning` | `medicines` |
| Joint Committee on Vaccination and Immunisation | `jcvi` | `horizon_scanning` | `vaccines` |
| Association of the British Pharmaceutical Industry | `abpi` | `strategic` | `medicines` |

JCVI is the only horizon scanning organisation that can view vaccine records.

The dev seed data appends all three after the synthetic organisations. Staging and production don't have them yet.

<br>

## Who acts for a body

Every enabled member of a body's organisation acts for that body while it is their selected organisation ([ADR-002](../ADR/ADR-002-acting-organisation-and-organisation-switching.md)). Champion and standard members have the same review permissions.

`TokenValidationHandler` adds an `approval_body` claim when the selected organisation is an approval body, and `CurrentUser.ApprovalBody` reads it. Every other user has no approval body, and can see no registrations. Approval body organisations never register, and are never reviewed: every `RegistrationReviewPolicy` method takes the organisation's own `approval_body`, and allows nothing when it's set, whichever body is acting. So NICE can't, for example, revoke its own access.

<br>

## Which body manages an organisation

An organisation's **scope** is the registration type it is currently stored as: its `organisation_type` and `allowed_pharmaceutical_entity`, mapped by `OrganisationRegistrationTypeMapping`.

| Scope | Managed by | Also visible to |
| --- | --- | --- |
| Treatment medicines | ABPI | NICE |
| Preventative vaccines | JCVI | NICE |
| Medicines and vaccines | ABPI | JCVI, NICE |
| Horizon scanning | NICE | |
| Strategic reporting | NICE | |

Visibility depends only on scope, so each body sees the same organisations in every status (`RegistrationReviewPolicy.CanView`). ABPI and JCVI never see horizon scanning or strategic organisations.

The managing body is worked out from the scope, not stored. So when the managing body changes a requested registration's scope, it moves to the body that manages the new one. For example, if JCVI widens a vaccines request to medicines and vaccines, ABPI now manages it, and JCVI can only view it.

<br>

## Organisation statuses

`organisations.status` is a `UserOrgStatus`. That enum is shared with memberships, and each value means the same thing for both: `awaiting_setup`, for example, is access granted but the account that will use it not yet set up. `approved_pending_signature` only applies to organisations. `inactive` and `deactivated` only apply to memberships.

| Design status | `organisations.status` | What it means |
| --- | --- | --- |
| Requested | `requested_access` | The latest registration request awaits review |
| Rejected | `rejected` | The latest request was rejected |
| Approved, pending signature | `approved_pending_signature` | Approved; the agreement is sent and awaits signature |
| Signed, awaiting setup | `awaiting_setup` | The agreement is signed; the champion hasn't signed in and set up their account |
| Active | `active` | The champion has set up their account |
| Removed | `removed` | NICE has revoked the organisation's access |

```mermaid
stateDiagram-v2
    direction LR
    [*] --> Requested: registers
    Requested --> Requested: managing body changes the scope
    Requested --> Rejected: managing body rejects
    Requested --> PendingSignature: managing body approves
    Rejected --> Requested: registers again
    Rejected --> PendingSignature: NICE overturns, or changes the scope
    PendingSignature --> AwaitingSetup: signing authority signs
    AwaitingSetup --> Active: champion sets up their account
    Active --> Active: NICE changes the scope
    Active --> Removed: NICE revokes access
    Removed --> Active: NICE restores access
    state "Approved, pending signature" as PendingSignature
    state "Signed, awaiting setup" as AwaitingSetup
```

Members can only select an organisation while it is `active` (`UserOrgMembership.IsOrganisationActive`). So the champion's first sign-in has to make the organisation `active` as part of finishing their setup.

<br>

## What each body can do

`RegistrationReviewPolicy.GetPermittedActions` takes the acting body, the organisation's scope, its status and its own approval body. It describes the organisation and its latest registration request; earlier requests are [frozen](#registering-again-after-a-rejection).

| Status | ABPI | JCVI | NICE |
| --- | --- | --- | --- |
| Requested | Manage medicines, and medicines and vaccines | Manage vaccines. View medicines and vaccines | Manage horizon scanning and strategic. View all pharma |
| Rejected | View | View | View, overturn, change scope |
| Approved, pending signature | View | View | View |
| Signed, awaiting setup | View | View | View |
| Active | View | View | View, revoke access, change scope |
| Removed | View | View | View, restore access |

**Manage** means view, approve, reject and change scope. Each body only views or acts on organisations whose scope it can see.

Each decision is checked against the organisation as it stands when the decision is made. If two reviewers act on the same organisation at once, the second is refused when the first has changed what it allows.

<br>

## Viewing registration requests

**Built.** `OrganisationRegistrationReviewService`, for any member acting for a body. Anyone else gets a 403.

Approval bodies work from a list of registration requests, one row per request, and act on one request at a time:

- `GET /organisations/registrations` lists the requests the body can see, whatever their organisation's status, a page at a time. It can be searched by organisation name or champion name, filtered by status and by type, and sorted by when the request was made (the default, newest first); alphabetically by organisation name, champion name, champion email or status label; or by type, in the order horizon scanning, strategic reporting, preventative vaccines, treatment medicines, then both. Each row has the champion's name and email, the organisation's name, the type, the status, when the request was made, and whether the body can manage the request (`CanManage`), so the screen can show a Manage link or "Not applicable".
- `GET /organisations/registrations/scopes` returns the types the body can see, so the list only offers those as type filters.
- `GET /organisations/registrations/{id}` returns one request's organisation name and type, what the body may do with it (`PermittedActions`) and, when it can change the scope, the scopes `CanChangeScope` allows (`ScopeChangeOptions`). The Manage page builds its options from these. It returns 404 when the request doesn't exist, or when the body can't see it.

Each request is shown as it stands for its organisation:

| Request | Type | Status | Actions |
| --- | --- | --- | --- |
| The latest (pending, rejected or approved) | The organisation's current scope | The organisation's status | From `GetPermittedActions` |
| Superseded | The scope it had when it was superseded | Rejected: its organisation registered again, or another organisation with its name was approved | None: it's [frozen](#registering-again-after-a-rejection) |

A body sees a request when it can see that type. So if JCVI rejected five vaccines requests and the organisation then asks for medicines and vaccines, JCVI sees all six, and can act on none: ABPI manages the new one. Had the organisation asked for treatment medicines instead, JCVI would see only its five.

Organisations with no request, such as the approval bodies themselves, aren't listed.

<br>

## Changing the scope

`RegistrationReviewPolicy.CanChangeScope` says which new scopes are allowed:

- **Requested:** the managing body can change the scope to any other registration type. For example, a vaccines request can become horizon scanning.
- **Rejected:** NICE can change the scope to any other registration type. This is itself the approval: the organisation moves to Approved, pending signature, and the new managing body doesn't review it.
- **Active:** NICE can change the scope, but each scope has at most one target:

| From | To |
| --- | --- |
| Treatment medicines | Medicines and vaccines |
| Preventative vaccines | Medicines and vaccines |
| Strategic reporting | Horizon scanning |
| Medicines and vaccines, or horizon scanning | Can't be changed |

In every other status, nobody can change the scope.

The champion is told the new organisation type when the scope changes before approval, including when NICE's change approves a rejected organisation. When a change moves a requested organisation to a different managing body, every enabled member of that body is told a request is awaiting their review, as they are when an organisation registers. When NICE changes an active organisation's scope, every enabled member of the organisation is told its new type.

<br>

## Overturning a rejection

NICE can approve any rejected organisation, whether ABPI, JCVI or NICE itself rejected it. Like an approval, this sends the agreement and moves the organisation to Approved, pending signature.

NICE can never overturn an approval, but it can [revoke the access](#revoking-and-restoring-access) of an active organisation.

<br>

## Revoking and restoring access

Only NICE can do these, whatever the organisation's scope.

- **Revoke access:** an active organisation moves to `removed`. This isn't overturning the approval: the request stays approved.
- **Restore access:** a removed organisation moves back to `active`.

Neither changes any membership. Every member of a removed organisation loses access at once, because members can only select an `active` organisation. Restoring access gives each member back the access they had.

A removed organisation still holds its name, because only `requested_access` and `rejected` don't. Nobody can register under it again; NICE restores it instead.

Each change is an `access_revoked` or `access_restored` row in `organisation_audits` (see [How decisions are recorded](#how-decisions-are-recorded)). There's no request to link to, so `registration_request_id` is NULL. No reason is asked for. Every enabled member of the organisation is told its access was removed or reinstated.

<br>

## Registering again after a rejection

A rejected organisation can register again through the public journey (built: see [lifecycle stage 3](lifecycle.md#stage-3-rejected-organisation-requests-access-again)). This adds a new request and moves the organisation back to Requested, whatever scope it chooses. There's no "resubmitted" status. The new request behaves like any other: its scope decides which body manages it, which may be a body that has never seen the organisation.

The rejected request becomes `superseded`: it's **frozen**. Nobody can act on it, overturn included, but every body that could see it still can. NICE sees every earlier request, so it can tell a resubmission from a first request.

To support this, each request stores its own scope (`organisation_type` and `allowed_pharmaceutical_entity`), because the organisation's scope changes when it registers again. A request's scope changes with the organisation's until the request is approved or superseded, then stays fixed. (A rejected request's scope can still change, because NICE changing it approves the request under the new scope.) So a vaccines request that JCVI rejected stays visible to JCVI after the organisation registers again for medicines. `RegistrationReviewPolicy.CanView` decides who can see a frozen request from its own scope, so JCVI still lists it, view-only (see [Viewing registration requests](#viewing-registration-requests)).

<br>

## When another organisation with the name is approved

Registrations awaiting review may share a name, so a registration made in another organisation's name can't block the genuine one. Only one of them can be approved, because an approved organisation holds its name.

So approving an organisation (by its managing body, by a NICE overturn, or by NICE changing a rejected organisation's scope) supersedes the latest request of every other organisation with its name, ignoring case and surrounding spaces, that is awaiting review or rejected. Each of those organisations becomes rejected. This happens whichever body manages them. The superseded requests are [frozen](#registering-again-after-a-rejection) like any other, so nobody can act on them, overturn included.

A request superseded while pending has no decision. One that was rejected keeps its rejection. Each organisation gets a `registration_superseded` audit row, by the approving user.

The champion of each request that was pending is told it was not approved, unless they are also the approved request's champion. Champions of requests that were already rejected have been told.

The organisations can't register again under the name, because it's now held. Registrations and decisions under one name are made one at a time (`OrganisationNameLock`), so a registration made during an approval is either superseded by it or refused with a 409.

<br>

## How decisions are recorded

There's no decisions table. As [Auditing](auditing.md#requests-record-their-own-decisions) describes, each request records its own decisions, and `organisation_audits` holds the history.

**`organisation_registration_requests`** has these columns for the review:

| Column | Set when |
| --- | --- |
| `status` | Always: `pending`, `approved`, `rejected`, or `superseded` once the organisation registers again after a rejection, or another organisation with its name is approved |
| `organisation_type`, `allowed_pharmaceutical_entity` | Registered, and changed with the organisation's until the request is approved or superseded |
| `approved_at`, `approved_by_user_id`, `approved_by_approval_body` | Approved: by the managing body, by a NICE overturn, or by NICE changing the scope of a rejected request |
| `rejected_at`, `rejected_by_user_id`, `rejected_by_approval_body` | Rejected |

Four check constraints apply:

- `ck_organisation_registration_request_status_matches_decision`: `pending` has no decision; `approved` has an approval, and may keep an overturned rejection; `rejected` has a rejection only; `superseded` has no approval, and keeps a rejection if it had one.
- `ck_organisation_registration_request_rejection_before_approval`: both can be set only when the rejection came first. An overturn keeps the rejection, so "rejected by JCVI, overturned by NICE" can be read straight off the row. An approval can never be followed by a rejection.
- `ck_organisation_registration_request_approved_by_approval_body`: an approval always records its body.
- `ck_organisation_registration_request_rejected_by_approval_body`: a rejection always records its body.

**`organisation_audits`** records each action as one row, with its own event type, and `updated_by` the user acting for the body. The row's values carry the status change the action caused, so there's no separate `status_changed` row:

| Action | `event_type` | `field_path` | `old_value` → `new_value`, for example | `registration_request_id` |
| --- | --- | --- | --- | --- |
| Approve | `registration_approved` | `Status` | `RequestedAccess` → `ApprovedPendingSignature` | The request |
| Reject | `registration_rejected` | `Status` | `RequestedAccess` → `Rejected` | The request |
| NICE overturns a rejection | `rejection_overturned` | `Status` | `Rejected` → `ApprovedPendingSignature` | The request |
| Change the scope | `scope_changed` | `Scope` | `PreventativeVaccines` → `TreatmentMedicinesAndPreventativeVaccines` | The latest request, or NULL when the organisation is active |
| NICE changes the scope of a rejected organisation | `scope_changed`, then `registration_approved` | As above | As above | The request |
| Another organisation with the name is approved | `registration_superseded` | `Status` | `RequestedAccess` → `Rejected`, or `Rejected` → `Rejected` | The superseded request |
| NICE revokes access | `access_revoked` | `Status` | `Active` → `Removed` | NULL |
| NICE restores access | `access_restored` | `Status` | `Removed` → `Active` | NULL |

`Scope` isn't a property. It's the registration type that `organisation_type` and `allowed_pharmaceutical_entity` map to together, so one row says "vaccines to medicines and vaccines" rather than two `field_updated` rows that have to be read together. The values are `OrganisationRegistrationType` member names.

<br>

## Open questions

- **Is the agreement resend** ([stage 5](lifecycle.md#stage-5-the-agreement-is-resent)) an approval body action, and if so whose? The designs show no actions while an organisation is pending signature.

<br>

## Not built yet

- Revoking and restoring access.
- The Manage screen for every action: the list's Manage link has no page yet.
- The agreement an approval sends. It comes with signing.
- Telling every enabled member of the managing body when an organisation registers or registers again.
- Telling an active organisation that its scope has changed.
- Signing moving the organisation to `awaiting_setup`, and the champion's setup moving it to `active`.
- Creating the three organisations in staging and production.
- Limiting horizon scanning and strategic users to their organisation's entities when they view records. The synthetic horizon scanning and strategic organisations are seeded with `both`.
