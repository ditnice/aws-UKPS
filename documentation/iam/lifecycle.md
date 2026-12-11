# Onboarding lifecycle: what is written at each stage

Follows one organisation from registering, through review and signing its user agreement, to its champion setting up an account. Then it follows the champion bringing in other users, and those users' memberships changing over time. Each stage gives a short explanation of what happens, then every row inserted or updated, table by table, including the audit rows.

Each stage is marked:

- **Built**: the rows are what the code writes today.
- **Proposed**: the intended design, agreed but not yet built.

Audit rows are written in every built stage. [Auditing](auditing.md) covers the conventions and lists every event in one place.

**Contents**

- [Overview](#overview)
- [Conventions](#conventions)
- [Stage 1: Organisation registers](#stage-1-organisation-registers)
- [Stage 2: Reviewer rejects the registration](#stage-2-reviewer-rejects-the-registration)
- [Stage 3: Rejected organisation requests access again](#stage-3-rejected-organisation-requests-access-again)
- [Stage 4: Reviewer approves, and the agreement is sent](#stage-4-reviewer-approves-and-the-agreement-is-sent)
- [Stage 5: The agreement is resent](#stage-5-the-agreement-is-resent)
- [Stage 6: Signing authority signs, and the champion is invited](#stage-6-signing-authority-signs-and-the-champion-is-invited)
- [Stage 7: Champion sets up their account](#stage-7-champion-sets-up-their-account)
- [Stage 8: Champion invites a user](#stage-8-champion-invites-a-user)
- [Stage 9: A user asks to join, and the champion approves](#stage-9-a-user-asks-to-join-and-the-champion-approves)
- [Stage 10: Membership changes](#stage-10-membership-changes)
- [Stage 11: A user changes their details or email](#stage-11-a-user-changes-their-details-or-email)
- [Gotchas index](#gotchas-index)

## Overview

### The lifecycle at a glance

Numbers refer to the stages below. Dashed arrows are proposed.

```mermaid
%%{init: {"flowchart": {"nodeSpacing": 70, "rankSpacing": 60}}}%%
flowchart TD
    REGISTER["1. Organisation registers<br/>registration request created"] --> REVIEW{"Reviewer decision"}
    REVIEW -.->|"2. reject"| REJECTED(["Rejected"])
    REJECTED -->|"3. request access again<br/>new registration request"| REVIEW
    REVIEW -.->|"4. approve<br/>agreement created and sent"| SENT["Awaiting signature"]
    SENT -.->|"5. resend"| SENT
    SENT -.->|"6. signing authority signs<br/>champion invited"| SETUP["7. Champion sets up account"]
    SETUP --> ACTIVE(["Organisation active"])
    ACTIVE --> INVITE["8. Champion invites a user"]
    ACTIVE --> REQUEST["9. User asks to join<br/>champion approves or rejects"]
    INVITE --> MEMBER["User sets up account"]
    REQUEST --> MEMBER
    MEMBER --> CHANGES["10, 11. Role, status and detail changes"]
```

<br>

### Two records per registration

Each registration attempt is a **registration request**: who is asking, who will sign, and the reviewer's decision. The **agreement** (`terms_acceptances`) is only created once a request is approved, and records who it was sent to and their signature. The organisation's own details stay on `organisations`, so neither table repeats them.

| Table | One row per | Holds |
| --- | --- | --- |
| `organisations` | Organisation | Its details and status. Reopened, not duplicated, when a rejected organisation asks again |
| `organisation_registration_requests` | Registration attempt | The champion's and signing authority's details, and the decision: who, when and why |
| `terms_acceptances` | Agreement sent | Who it was sent to, the link expiry, and the signature |

<br>

### Status models

Four things move together: `organisations.status`, the state of the latest registration request, the latest agreement's `status`, and each `user_org_memberships.status`. [Status management](status-management.md) covers which combinations are allowed and the transitions.

```mermaid
stateDiagram-v2
    direction LR
    state "organisations.status" as org {
        [*] --> RequestedAccess: 1. registers
        RequestedAccess --> Rejected: 2. reviewer rejects
        Rejected --> RequestedAccess: 3. requests access again
        RequestedAccess --> ApprovedPendingSignature: 4. reviewer approves
        Rejected --> ApprovedPendingSignature: NICE overturns, or changes the scope
        ApprovedPendingSignature --> AwaitingSetup: 6. agreement signed
        AwaitingSetup --> Active: 7. champion sets up their account
        Active --> Removed: NICE revokes access
        Removed --> Active: NICE restores access
    }
```

```mermaid
stateDiagram-v2
    direction LR
    state "user_org_memberships.status" as membership {
        [*] --> AwaitingSetup: 6, 8, 9. user invited or approved
        AwaitingSetup --> Active: 7. account set up
        Active --> Inactive: no sign-in for a while (not yet triggered)
        Inactive --> Active: signs in
        Active --> Deactivated: champion deactivates
        Inactive --> Deactivated: champion deactivates
        Deactivated --> Active: champion reactivates
        AwaitingSetup --> Removed: super user removes
        Active --> Removed: super user removes
        Inactive --> Removed: super user removes
        Deactivated --> Removed: super user removes
    }
```

<br>

---

<br>

## Conventions

### Mock organisation and people

| Who | Identifier | Notes |
| --- | --- | --- |
| Acme Pharma Ltd | `organisations.id` 42 | A treatment medicines organisation |
| Jo Bloggs | `app_user.id` 31, once invited | Registers the organisation, and becomes its champion |
| Jane Smith | No account | Director, and the signing authority |
| Reviewer | `app_user.id` 15 | A member of the ABPI organisation, so reviews treatment medicines registrations for ABPI. See [Approval bodies](approval-bodies.md) |
| Sam Patel | `app_user.id` 32, once invited | Invited by the champion |
| Alex Jones | `app_user.id` 33, once approved | Asks to join |

<br>

### Reading the tables

Each table shows one row per database row written, with every column.

- **Inserted** rows show the values written.
- **Updated** rows show the whole existing row, with each changed value as ~~old~~ new. Only those columns are written; the rest of the row is untouched.

Enum columns store integers, but the tables show the member name in snake_case (for example `status` `requested_access` = 0). Audit values are text, so audit rows show them exactly as stored (see [Auditing](auditing.md#column-conventions)).

Email sends are listed under each stage. Only Cognito and the application log record them today: `email_audits` exists, but nothing writes to it.

<br>

---

<br>

## Stage 1: Organisation registers

**Built.** `POST /organisations/registrations`, `OrganisationRegistrationService.RegisterOrganisation`.

Jo, without signing in, works through the registration journey and selects **Agree and send** on check your answers (4 January, 10:15). The your details page asks for Jo's full name, email address and phone number. The organisation is created awaiting review, with a registration request holding Jo's and Jane's details.

The request is refused with a 409 only if an organisation that holds its name has the same name, ignoring case and surrounding spaces. Every status holds the name except `requested_access` (awaiting review) and `rejected`. Registration is anonymous, so a registration made in another organisation's name must not block the genuine one: several registrations awaiting review may share a name, and the reviewer approves the genuine one. A rejected organisation with the same name is reopened instead (see [stage 3](#stage-3-rejected-organisation-requests-access-again)).

**`organisations`: inserted**

| `id` | `organisation_name` | `organisation_type` | `allowed_pharmaceutical_entity` | `country_or_region` | `head_office_address` | `head_office_email` | `head_office_telephone` | `status` | `last_active` | `created_at` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 42 | `Acme pharma ltd` | `pharma_company` | `medicines` | NULL | `1 High Street`<br>`London`<br>`SW1A 1AA` | `office@acme.example` | `01632 960 001` | `requested_access` | NULL | 2027-01-04 10:15 |

The database also generates `normalised_organisation_name` (`acme pharma ltd`: lower case and trimmed). Its unique index covers only organisations that hold their name (`WHERE status NOT IN (0, 3)`: neither `requested_access` nor `rejected`), so registrations awaiting review may share a name, but two approved organisations can't. Approving an organisation whose name another approved organisation already holds fails on the index.

**`organisation_registration_requests`: inserted**

| `id` | `organisation_id` | `champion_full_name` | `champion_email` | `champion_telephone` | `signatory_name` | `signatory_email` | `signatory_job_title` | `organisation_type` | `allowed_pharmaceutical_entity` | `status` | `approved_at` | `approved_by_user_id` | `approved_by_approval_body` | `rejected_at` | `rejected_by_user_id` | `rejected_by_approval_body` | `rejection_reason` | `resulting_champion_user_id` | `created_at` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | 42 | `Jo Bloggs` | `jo.bloggs@acme.example` | `07700 900 111` | `Jane Smith` | `jane.smith@acme.example` | `Director` | `pharma_company` | `medicines` | `pending` | NULL | NULL | NULL | NULL | NULL | NULL | NULL | NULL | 2027-01-04 10:15 |

The request stores the scope it is reviewed under, copied from the organisation. It changes with the organisation's until the request is approved or superseded, then stays fixed, so a rejected request stays visible to the bodies it was relevant to (see [Approval bodies](approval-bodies.md#registering-again-after-a-rejection)).

No agreement is written yet.

**`organisation_audits`: inserted**

| `id` | `organisation_id` | `event_type` | `updated_by` | `updated_at` | `field_path` | `old_value` | `new_value` | `registration_request_id` | `terms_acceptance_id` | `reason` | `notes` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | 42 | `created` | NULL | 2027-01-04 10:15 | NULL | NULL | NULL | 1 | NULL | NULL | NULL |

`updated_by` is NULL because nobody is signed in. A single `created` row stands for every value on the new row, as `record_field_audit` does for a new record.

**Emails:** Jo receives a confirmation that the request will be assessed, once the request is saved (`OrganisationRegistrationReceivedEmail`). A request refused with a 409 sends nothing.

<br>

## Stage 2: Reviewer rejects the registration

**Proposed.**

The reviewer decides Acme doesn't meet the criteria and rejects the registration with a reason (6 January, 14:00). The organisation becomes rejected. No agreement exists yet, so nothing is closed.

**`organisations`: updated**

| `id` | `organisation_name` | ... | `status` |
| --- | --- | --- | --- |
| 42 | `Acme pharma ltd` | ... | ~~`requested_access`~~ `rejected` |

**`organisation_registration_requests`: updated**

| `id` | `organisation_id` | ... | `status` | `rejected_at` | `rejected_by_user_id` | `rejected_by_approval_body` | `rejection_reason` |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | 42 | ... | ~~`pending`~~ `rejected` | ~~NULL~~ 2027-01-06 14:00 | ~~NULL~~ 15 | ~~NULL~~ `abpi` | ~~NULL~~ `Incorrect address for this organisation` |

**`organisation_audits`: inserted**

| `id` | `organisation_id` | `event_type` | `updated_by` | `updated_at` | `field_path` | `old_value` | `new_value` | `registration_request_id` | `terms_acceptance_id` | `reason` | `notes` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 2 | 42 | `registration_rejected` | 15 | 2027-01-06 14:00 | `Status` | `RequestedAccess` | `Rejected` | 1 | NULL | NULL | NULL |

The reason lives on the request, which the audit row links to through `registration_request_id`, rather than being copied into `reason`.

**Emails:** Jo is told the registration was not approved, and why. The registration submitted page already promises this.

<br>

## Stage 3: Rejected organisation requests access again

**Built.** Same endpoint as stage 1.

Jo registers again under the same name (11 January, 09:30), this time typed as `Acme Pharma Ltd`, with a corrected address. Because the existing organisation is rejected, the same row is reopened rather than a new one created:

- The status goes back to `requested_access`.
- The name takes the new capitalisation, and the type, pharmaceutical entity and head office details are replaced with the new answers.
- `id` and `created_at` stay the same.
- A new registration request is added, and behaves like any first request. The rejected one is kept, with its decision and scope, but moves to `superseded` and is frozen: nobody can act on it, and the bodies that could see it still can ([Approval bodies](approval-bodies.md#registering-again-after-a-rejection)). There's no separate "resubmitted" status.

**`organisations`: updated**

| `id` | `organisation_name` | `organisation_type` | `allowed_pharmaceutical_entity` | `head_office_address` | `head_office_email` | `head_office_telephone` | `status` | `created_at` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 42 | ~~`Acme pharma ltd`~~ `Acme Pharma Ltd` | `pharma_company` | `medicines` | ~~`1 High Street`<br>`London`<br>`SW1A 1AA`~~ `2 Market Square`<br>`Leeds`<br>`LS1 1AA` | `office@acme.example` | `01632 960 001` | ~~`rejected`~~ `requested_access` | 2027-01-04 10:15 |

Every answered column is written, even when unchanged. Only the changed ones get audit rows.

**`organisation_registration_requests`: updated**

| `id` | `organisation_id` | ... | `status` |
| --- | --- | --- | --- |
| 1 | 42 | ... | ~~`rejected`~~ `superseded` |

**`organisation_registration_requests`: inserted**

| `id` | `organisation_id` | `champion_full_name` | `champion_email` | `champion_telephone` | `signatory_name` | `signatory_email` | `signatory_job_title` | `organisation_type` | `allowed_pharmaceutical_entity` | `status` | `approved_at` | `approved_by_user_id` | `approved_by_approval_body` | `rejected_at` | `rejected_by_user_id` | `rejected_by_approval_body` | `rejection_reason` | `resulting_champion_user_id` | `created_at` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 2 | 42 | `Jo Bloggs` | `jo.bloggs@acme.example` | `07700 900 111` | `Jane Smith` | `jane.smith@acme.example` | `Director` | `pharma_company` | `medicines` | `pending` | NULL | NULL | NULL | NULL | NULL | NULL | NULL | NULL | 2027-01-11 09:30 |

**`organisation_audits`: inserted**

| `id` | `organisation_id` | `event_type` | `updated_by` | `updated_at` | `field_path` | `old_value` | `new_value` | `registration_request_id` | `terms_acceptance_id` | `reason` | `notes` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 3 | 42 | `status_changed` | NULL | 2027-01-11 09:30 | `Status` | `Rejected` | `RequestedAccess` | 2 | NULL | NULL | NULL |
| 4 | 42 | `field_updated` | NULL | 2027-01-11 09:30 | `OrganisationName` | `Acme pharma ltd` | `Acme Pharma Ltd` | 2 | NULL | NULL | NULL |
| 5 | 42 | `field_updated` | NULL | 2027-01-11 09:30 | `HeadOfficeAddress` | `1 High Street`<br>`London`<br>`SW1A 1AA` | `2 Market Square`<br>`Leeds`<br>`LS1 1AA` | 2 | NULL | NULL | NULL |

**Emails:** the same confirmation as [stage 1](#stage-1-organisation-registers), sent to the champion on the new request.

<br>

## Stage 4: Reviewer approves, and the agreement is sent

**Proposed.**

The reviewer approves the latest request (13 January, 11:00). The organisation moves to approved, pending signature, and an agreement is created from the request and sent to Jane to sign, with a link that expires.

**`organisations`: updated**

| `id` | `organisation_name` | ... | `status` |
| --- | --- | --- | --- |
| 42 | `Acme Pharma Ltd` | ... | ~~`requested_access`~~ `approved_pending_signature` |

Approval bodies can only view the organisation from here until it is active (see [Approval bodies](approval-bodies.md#what-each-body-can-do)). It moves to `awaiting_setup` when the agreement is signed ([stage 6](#stage-6-signing-authority-signs-and-the-champion-is-invited)), and to `active` when the champion sets up their account ([stage 7](#stage-7-champion-sets-up-their-account)).

**`organisation_registration_requests`: updated**

| `id` | `organisation_id` | ... | `status` | `approved_at` | `approved_by_user_id` | `approved_by_approval_body` |
| --- | --- | --- | --- | --- | --- | --- |
| 2 | 42 | ... | ~~`pending`~~ `approved` | ~~NULL~~ 2027-01-13 11:00 | ~~NULL~~ 15 | ~~NULL~~ `abpi` |

Had Acme not registered again, NICE could instead have overturned the rejection of request 1 at stage 2. That row would keep its `rejected_*` values, gain `approved_*` values with `approved_by_approval_body` `nice`, and move to `approved`; the audit row would be `rejection_overturned`. Request 1 is `superseded` here, so it can't be overturned. See [Approval bodies](approval-bodies.md#overturning-a-rejection).

**`terms_acceptances`: inserted**

| `id` | `organisation_id` | `registration_request_id` | `relevant_pharmaceutical_entity` | `signatory_name` | `signatory_email` | `signatory_job_title` | `status` | `link_expires_at` | `signed_at` | `signed_name` | `ip_address` | `created_at` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 101 | 42 | 2 | `medicines` | `Jane Smith` | `jane.smith@acme.example` | `Director` | `sent` | 2027-01-27 11:00 | NULL | NULL | NULL | 2027-01-13 11:00 |

The signatory is copied from the request, so each agreement records who it was actually sent to. The entity comes from the organisation. The 14-day expiry is a placeholder.

**`organisation_audits`: inserted**

| `id` | `organisation_id` | `event_type` | `updated_by` | `updated_at` | `field_path` | `old_value` | `new_value` | `registration_request_id` | `terms_acceptance_id` | `reason` | `notes` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 6 | 42 | `registration_approved` | 15 | 2027-01-13 11:00 | `Status` | `RequestedAccess` | `ApprovedPendingSignature` | 2 | NULL | NULL | NULL |
| 7 | 42 | `terms_requested` | 15 | 2027-01-13 11:00 | NULL | NULL | NULL | NULL | 101 | NULL | NULL |

**Emails:** Jane receives the agreement link.

<br>

## Stage 5: The agreement is resent

**Proposed.** How expiry is recorded is deferred, and will be designed separately.

If Jane needs a new link, resending inserts a new agreement row from the same request, with a new `link_expires_at` and another `terms_requested` audit row. A new row keeps one link, one expiry and one signature per row, as the setup tokens do (see [ADR-001](../ADR/ADR-001-stale-setup-token-after-resend.md)). There's no limit on resends.

The rest of this walkthrough assumes Jane signs the first link.

<br>

## Stage 6: Signing authority signs, and the champion is invited

**Proposed.** The user creation at the end reuses the built `User.CreateInitialisedUser`.

Jane opens the link, enters her full name, confirms she has read the agreement, and signs (15 January, 16:20). That moves the organisation to awaiting setup and invites Jo as its champion, in one transaction.

**`terms_acceptances`: updated**

| `id` | `organisation_id` | ... | `status` | `link_expires_at` | `signed_at` | `signed_name` | `ip_address` |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 101 | 42 | ... | ~~`sent`~~ `signed` | 2027-01-27 11:00 | ~~NULL~~ 2027-01-15 16:20 | ~~NULL~~ `Jane Smith` | ~~NULL~~ `203.0.113.24` |

`signed_name` is what Jane typed, which may differ from the `signatory_name` the champion entered. The read confirmation is required to sign, so a signed row implies it and it needs no column.

**`organisations`: updated**

| `id` | `organisation_name` | ... | `status` |
| --- | --- | --- | --- |
| 42 | `Acme Pharma Ltd` | ... | ~~`approved_pending_signature`~~ `awaiting_setup` |

The organisation only becomes active when Jo sets up their account ([stage 7](#stage-7-champion-sets-up-their-account)).

**`app_user`: inserted**

| `id` | `cognito_username` | `user_type` | `title` | `full_name` | `job_title` | `work_email` | `work_telephone` | `last_active` | `created_at` | `updated_at` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 31 | *generated* | `pharma_user` | NULL | `Jo Bloggs` | NULL | `jo.bloggs@acme.example` | `07700 900 111` | NULL | 2027-01-15 16:20 | NULL |

The name, email and phone come from the approved request. Pending email columns and `tokens_valid_after` are NULL, and `normalised_work_email` is generated by the database.

**`user_onboarding_records`: inserted**

| `setup_token` | `onboarding_flow` | `correlation_id` | `created_by_user_id` | `resulting_user_id` | `consumed_at` | `resend_count` | `sms_setup_attempt_count` | `last_sms_setup_attempt_at` | `created_at` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| *new GUID* | `organisation_registration` | NULL | 15 | 31 | NULL | 0 | 0 | NULL | 2027-01-15 16:20 |

- `onboarding_flow` gains a third value, `organisation_registration`, to tell the champion's setup apart from invites and requests to join.
- `created_by_user_id` is the reviewer who approved the request (its `approved_by_user_id`), since Jane has no account and the approval is what led to Jo being invited.

**`user_org_memberships`: inserted**

| `id` | `user_id` | `organisation_id` | `user_role` | `status` | `allowed_pharmaceutical_entity` | `is_selected_as_current_organisation` | `created_at` |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 501 | 31 | 42 | `champion` | `awaiting_setup` | `medicines` | false | 2027-01-15 16:20 |

`CreateInitialisedUser` always sets the role to `standard` and the pharmaceutical entity to `both` (URP 435). The champion needs `champion`, and the entity should come from the organisation.

**`organisation_registration_requests`: updated**

| `id` | `organisation_id` | ... | `resulting_champion_user_id` |
| --- | --- | --- | --- |
| 2 | 42 | ... | ~~NULL~~ 31 |

**`organisation_audits`: inserted**

| `id` | `organisation_id` | `event_type` | `updated_by` | `updated_at` | `field_path` | `old_value` | `new_value` | `registration_request_id` | `terms_acceptance_id` | `reason` | `notes` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 8 | 42 | `terms_signed` | NULL | 2027-01-15 16:20 | NULL | NULL | NULL | NULL | 101 | NULL | NULL |
| 9 | 42 | `status_changed` | NULL | 2027-01-15 16:20 | `Status` | `ApprovedPendingSignature` | `AwaitingSetup` | NULL | 101 | NULL | NULL |

**`user_audits`: inserted**

| `id` | `user_id` | `organisation_id` | `event_type` | `updated_by` | `updated_at` | `field_path` | `old_value` | `new_value` | `reason` | `notes` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | 31 | 42 | `created` | NULL | 2027-01-15 16:20 | NULL | NULL | NULL | NULL | NULL |

`updated_by` is NULL, although the onboarding record's `created_by_user_id` is the reviewer. `CreateInitialisedUser` uses one ID for both today, so it needs a separate, nullable audit actor (TODO in code). The membership should also be created as `champion`: changing the role afterwards would add a `role_changed` row.

**Emails:** Jo receives the account setup link.

<br>

## Stage 7: Champion sets up their account

**Built.** `IdentityAdministrationService` `SetupUser` and `VerifyMultiFactorAuthentication`. The Cognito steps are in [Cognito auth flows](../auth/sequences.md).

Jo opens the setup link, sets a password and sets up MFA (15 January, 16:45). The setup token is consumed when the password is set. Completing MFA finalises every membership and records the first sign-in. The phone number from registration can pre-fill the SMS MFA setup.

**`user_onboarding_records`: updated**

| `setup_token` | ... | `resulting_user_id` | `consumed_at` |
| --- | --- | --- | --- |
| *GUID* | ... | 31 | ~~NULL~~ 2027-01-15 16:45 |

**`user_org_memberships`: updated**

| `id` | `user_id` | `organisation_id` | `user_role` | `status` |
| --- | --- | --- | --- | --- |
| 501 | 31 | 42 | `champion` | ~~`awaiting_setup`~~ `active` |

**`app_user`: updated**

| `id` | ... | `last_active` |
| --- | --- | --- |
| 31 | ... | ~~NULL~~ 2027-01-15 16:45 |

**`organisations`: updated**

| `id` | ... | `status` | `last_active` |
| --- | --- | --- | --- |
| 42 | ... | ~~`awaiting_setup`~~ `active` | ~~NULL~~ 2027-01-15 16:45 |

**Proposed:** the `status` change. Today setup only sets `last_active`. Setup has to make the organisation `active` in the same step, because a membership can only be selected while its organisation is active (`UserOrgMembership.IsSelectable`), so Jo couldn't use the account otherwise.

**`organisation_audits`: inserted (proposed)**

| `id` | `organisation_id` | `event_type` | `updated_by` | `updated_at` | `field_path` | `old_value` | `new_value` | `registration_request_id` | `terms_acceptance_id` | `reason` | `notes` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 10 | 42 | `status_changed` | 31 | 2027-01-15 16:45 | `Status` | `AwaitingSetup` | `Active` | NULL | NULL | NULL | NULL |

**`user_audits`: inserted**

| `id` | `user_id` | `organisation_id` | `event_type` | `updated_by` | `updated_at` | `field_path` | `old_value` | `new_value` | `reason` | `notes` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 2 | 31 | 42 | `status_changed` | 31 | 2027-01-15 16:45 | `Membership.Status` | `AwaitingSetup` | `Active` | NULL | NULL |

A user mid-setup with several memberships gets one row per membership, each with its own `organisation_id`.

<br>

## Stage 8: Champion invites a user

**Built.** `UserAdministrationService.OnboardUser`, then `UserOnboardingService.OnboardUserToOrganisation` with `OnboardingFlow.Invite`.

Jo invites Sam (18 January, 09:00). A Cognito user is created first, then the rows below. If Sam already has an account, only a membership is added, active straight away unless Sam is still mid-setup elsewhere (`User.TryAddMembership`).

**`app_user`: inserted**

| `id` | `cognito_username` | `user_type` | `title` | `full_name` | `job_title` | `work_email` | `work_telephone` | `last_active` | `created_at` | `updated_at` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 32 | *generated* | `pharma_user` | NULL | `Sam Patel` | NULL | `sam.patel@acme.example` | `07700 900 982` | NULL | 2027-01-18 09:00 | NULL |

**`user_onboarding_records`: inserted**

| `setup_token` | `onboarding_flow` | `correlation_id` | `created_by_user_id` | `resulting_user_id` | `consumed_at` | `resend_count` | `sms_setup_attempt_count` | `last_sms_setup_attempt_at` | `created_at` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| *new GUID* | `invite` | NULL | 31 | 32 | NULL | 0 | 0 | NULL | 2027-01-18 09:00 |

**`user_org_memberships`: inserted**

| `id` | `user_id` | `organisation_id` | `user_role` | `status` | `allowed_pharmaceutical_entity` | `is_selected_as_current_organisation` | `created_at` |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 502 | 32 | 42 | `standard` | `awaiting_setup` | `both` | false | 2027-01-18 09:00 |

**`user_audits`: inserted**

| `id` | `user_id` | `organisation_id` | `event_type` | `updated_by` | `updated_at` | `field_path` | `old_value` | `new_value` | `reason` | `notes` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 3 | 32 | 42 | `created` | 31 | 2027-01-18 09:00 | NULL | NULL | NULL | NULL | NULL |

For an existing user, the row is `status_changed` on `Membership.Status`, with `old_value` NULL and `new_value` `AwaitingSetup` or `Active` instead.

**Emails:** Sam receives the setup link, or, as an existing user, a notice of being added to the organisation.

Sam's setup then writes the same rows as [stage 7](#stage-7-champion-sets-up-their-account).

<br>

## Stage 9: A user asks to join, and the champion approves

**Built.** `UserRegistrationService` `RegisterUser`, then `ApproveRequest` or `RejectRequest`.

Alex finds Acme in the list of active organisations and asks to join (20 January, 08:30). Only active organisations accept requests.

**`user_registration_requests`: inserted**

| `id` | `organisation_id` | `full_name` | `work_email` | `phone_number` | `approved_at` | `approved_by_user_id` | `rejected_at` | `rejected_by_user_id` | `resulting_user_id` | `created_at` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 7 | 42 | `Alex Jones` | `alex.jones@acme.example` | `07700 900 123` | NULL | NULL | NULL | NULL | NULL | 2027-01-20 08:30 |

Jo approves the request (21 January, 10:00). In one transaction, the request is approved, then Alex is onboarded exactly as in [stage 8](#stage-8-champion-invites-a-user), but with `onboarding_flow` `self_sign_up` and `created_by_user_id` 31.

**`user_registration_requests`: updated**

| `id` | ... | `approved_at` | `approved_by_user_id` | `resulting_user_id` |
| --- | --- | --- | --- | --- |
| 7 | ... | ~~NULL~~ 2027-01-21 10:00 | ~~NULL~~ 31 | ~~NULL~~ 33 |

A rejection instead sets `rejected_at` and `rejected_by_user_id`, and creates no user.

**Audit:** the request row already records who decided and when, so approval needs only the `created` row for user 33 from stage 8. A rejection has no user to audit, and the request row is its record. Organisation registration requests link to their audit rows the other way, through `organisation_audits.registration_request_id` (see [Auditing](auditing.md#requests-record-their-own-decisions)).

**Emails:** Alex receives a confirmation of the request. Once it's decided, Alex receives either a setup link (or, as an existing user, a notice of being added) or a rejection notice.

<br>

## Stage 10: Membership changes

**Built.** `OrganisationMembershipService` and `UserService.RemoveUser`.

Each change updates one `user_org_memberships` row and inserts one `user_audits` row with that membership's `organisation_id`. `updated_by` is the user who made the change. No row is written when nothing changes, such as a role change to the same role.

| Action | Who | Membership change | Audit row |
| --- | --- | --- | --- |
| Change role | Champion or super user, not their own; the last champion can't be demoted | `user_role` ~~`standard`~~ `champion` | `role_changed`, `Membership.UserRole`, `Standard` → `Champion` |
| Deactivate | Champion or super user, not themselves; not the last champion | `status` ~~`active`~~ `deactivated` | `disabled`, `Membership.Status`, `Active` → `Deactivated` |
| Reactivate | Champion or super user | `status` ~~`deactivated`~~ `active` | `enabled`, `Membership.Status`, `Deactivated` → `Active` |
| Marked inactive | System, after no sign-in for a while | `status` ~~`active`~~ `inactive` | Proposed: `status_changed`, `updated_by` NULL |
| Marked active | System, on the next sign-in | `status` ~~`inactive`~~ `active` | `status_changed`, `Membership.Status`, `Inactive` → `Active`, `updated_by` the user |
| Remove user | Super user only, never themselves; across every organisation | Every membership becomes `removed` | One `deleted` row, `updated_by` the super user, `organisation_id` NULL because removal covers every organisation |

Marking a membership inactive is in the state machine, but nothing triggers it yet, so its audit row is proposed.

Removing a user also anonymises them:

- the `app_user` personal columns
- approved `user_registration_requests`
- `old_value` and `new_value` on that user's audit rows for personal fields (`UserAuditFieldPaths.PersonalFields`)

It also deletes their `user_onboarding_records` row and their Cognito user. The `deleted` row is written before the audit history is anonymised, and it has no field values, so nothing in it needs anonymising. Whether a removed champion's `organisation_registration_requests` rows are anonymised too is an [open question](auditing.md#open-questions).

**Emails:** deactivation and reactivation each send a notice. Removal sends none.

<br>

## Stage 11: A user changes their details or email

**Built.** `UserService` `UpdateUserDetails` and the pending email methods.

Name and phone changes update `app_user` and `updated_at`. An email change is held as a pending email until the new address is verified, then replaces `work_email`.

**`user_audits`: inserted**, for Sam changing their phone number, then their email:

| `id` | `user_id` | `organisation_id` | `event_type` | `updated_by` | `updated_at` | `field_path` | `old_value` | `new_value` | `reason` | `notes` |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 10 | 32 | NULL | `field_updated` | 32 | 2027-02-01 09:00 | `WorkTelephone` | `07700 900 982` | `07700 900 456` | NULL | NULL |
| 11 | 32 | NULL | `field_updated` | 32 | 2027-02-03 12:10 | `WorkEmail` | `sam.patel@acme.example` | `sam.patel@acmepharma.example` | NULL | NULL |

Only the user can change their own details, so `updated_by` is always them. `organisation_id` is NULL because a user's details aren't tied to one organisation. The email row is written when the change completes, not when it's requested. A request that's cancelled or expires changes nothing, so it gets no row. These field paths are personal, so removal blanks the values.

<br>

---

<br>

## Gotchas index

- **User audit rows are written by the `User` and `UserOrgMembership` methods**, which take the acting user's ID. Setting a membership's status or role directly skips the audit. [Stages 7-11](#stage-7-champion-sets-up-their-account)
- **`email_audits` is never written.** Email sends are only logged. [Conventions](#reading-the-tables)
- **Each registration attempt is its own request row, but the organisation row is reused.** A rejected organisation is reopened, including taking the new capitalisation of its name. The old details survive only in `organisation_audits`. [Stage 3](#stage-3-rejected-organisation-requests-access-again)
- **There is no agreement until a request is approved**, so rejecting closes nothing. [Stage 2](#stage-2-reviewer-rejects-the-registration)
- **The signatory is copied onto each agreement**, and `signed_name` records what the signer typed, which can differ. [Stages 4](#stage-4-reviewer-approves-and-the-agreement-is-sent) and [6](#stage-6-signing-authority-signs-and-the-champion-is-invited)
- **The organisation must become active as the champion finishes setting up**, or the champion can't select it. [Stage 7](#stage-7-champion-sets-up-their-account)
- **The champion's onboarding record is created by the approving reviewer**, although nobody is signed in when it's written. [Stage 6](#stage-6-signing-authority-signs-and-the-champion-is-invited)
- **New memberships are always `standard` with `both`** (URP 435), which is wrong for the champion. [Stage 6](#stage-6-signing-authority-signs-and-the-champion-is-invited)
- **`user_audits.organisation_id` is NULL for user-level events**: detail changes and removal. [Stages 10](#stage-10-membership-changes) and [11](#stage-11-a-user-changes-their-details-or-email)
- **Users can only ask to join active organisations**, and the name check on the registration journey only sees active ones. [Stage 9](#stage-9-a-user-asks-to-join-and-the-champion-approves)
- **Nothing marks memberships inactive** yet. [Stage 10](#stage-10-membership-changes)
