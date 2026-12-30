# IAM auditing

What `user_audits` and `organisation_audits` record for each onboarding and access change, and how their columns are filled in. Every built action writes its audit rows; the rows for actions not yet built are proposed. The [lifecycle](lifecycle.md) shows each row in context.

**Contents**

- [What is audited today](#what-is-audited-today)
- [The tables](#the-tables)
- [Column conventions](#column-conventions)
- [Event matrix](#event-matrix)
- [Requests record their own decisions](#requests-record-their-own-decisions)
- [Anonymisation](#anonymisation)
- [Other audit tables](#other-audit-tables)

## What is audited today

| Action | Audit rows | Written by |
| --- | --- | --- |
| An organisation registers, or registers again after rejection | `organisation_audits` | `OrganisationRegistrationService` |
| A user is invited or approved, or an existing user is added to an organisation | `user_audits` | `User.CreateInitialisedUser`, `User.TryAddMembership` |
| A user completes setup, or signs in to an inactive membership | `user_audits` | `User.FinaliseSetup`, `User.RecordSignIn` |
| A membership's role changes, or it is deactivated or reactivated | `user_audits` | `UserOrgMembership` `ChangeRole`, `TryDeactivate`, `TryReactivate` |
| A user changes their details or completes an email change | `user_audits` | `User.UpdateDetails`, `User.CompletePendingEmail` |
| A user resets their own MFA | `user_audits` | `MfaAuditWriter` |
| A super user removes a user | `user_audits` | `UserService.AddUserRemovedAudit` |
| A super user resets a user's MFA | `user_audits` | `MfaAuditWriter` |
| An approval body approves, rejects, overturns a rejection or changes the scope | `organisation_audits` | `Organisation` `TryApprove`, `TryReject`, `TryOverturnRejection`, `TryChangeScope` |
| Another organisation with the same name is approved | `organisation_audits` | `Organisation.TrySupersede` |

Revoking and restoring access, the agreement and signing aren't built, so nothing writes their rows yet. Nothing marks a membership inactive, so that has no row either. The [event matrix](#event-matrix) has every action.

<br>

## The tables

Both tables have the same shape, keyed to the user or the organisation the event is about:

| Column | Meaning |
| --- | --- |
| `user_id` / `organisation_id` | Who or what the event is about |
| `user_audits.organisation_id` | A nullable FK to `organisations`: the organisation a user event happened in. Set for membership events and for `created` rows from an invite; NULL for user-level events such as detail changes and removal |
| `organisation_audits.registration_request_id` | A nullable FK to `organisation_registration_requests`: the registration attempt an organisation event came from |
| `organisation_audits.terms_acceptance_id` | A nullable FK to `terms_acceptances`: the agreement a `terms_*` event, or the status change it caused, is about |
| `event_type` | `IamEventType` |
| `updated_by` | The user who did it. NULL when nobody is signed in, or the system did it |
| `updated_at` | When |
| `field_path` | The property that changed, for field and status events. NULL for events that stand alone, such as `created` |
| `old_value`, `new_value` | The value before and after, as text |
| `reason` | Why, when the person was asked and the reason isn't stored elsewhere |
| `notes` | Free text. Not used for links to other rows, which get their own FK columns |

Rows are only inserted, never updated, except when anonymised (see [Anonymisation](#anonymisation)).

Links to other rows are real FK columns rather than IDs in `notes`, so they're enforced and can be joined. `user_audits.organisation_id` points at the organisation rather than the membership. That makes "this organisation's membership history" a simple query, and it still works for a user who belongs to several organisations.

<br>

## Column conventions

### `event_type`

| Value | Used for |
| --- | --- |
| `created` | A new organisation or user. One row stands for every value on the new row |
| `field_updated` | A detail changed, one row per field |
| `status_changed` | A status changed, unless a more specific event below fits |
| `role_changed` | A membership's role changed |
| `enabled`, `disabled` | A membership reactivated or deactivated |
| `deleted` | A user removed |
| `mfa_reset` | A user reset their own MFA with an emailed link, or a super user reset it for them. `notes` is set if a super user's reset failed part-way |
| `terms_requested`, `terms_signed`, `terms_expired` | An agreement was sent, signed, or expired |
| `registration_approved`, `registration_rejected`, `rejection_overturned` | An [approval body](approval-bodies.md#how-decisions-are-recorded) decided a registration. The row carries the status change |
| `scope_changed` | An approval body changed an organisation's scope. `field_path` `Scope`, values are registration types |
| `access_revoked`, `access_restored` | NICE removed an active organisation's access, or gave it back. The row carries the status change |
| `registration_superseded` | Another organisation with the same name was approved, so this one's latest request was superseded. The row carries the status change |
| `information_requested` | Unused. Kept for a reviewer asking for more information, if that's wanted |

### `field_path`

The C# property name, from `UserAuditFieldPaths` and `OrganisationAuditFieldPaths`:

- **User details**: `FullName`, `WorkTelephone`, `WorkEmail` and so on.
- **Organisation details**: `OrganisationName`, `OrganisationType`, `AllowedPharmaceuticalEntity`, `HeadOfficeAddress`, `HeadOfficeEmail`, `HeadOfficeTelephone` and `Status`, plus `Scope` for `scope_changed` rows: the registration type the two scope fields map to together.
- **Membership changes** in `user_audits`, prefixed with `Membership.`: `Membership.Status` and `Membership.UserRole`.

### `old_value` and `new_value`

As in [record auditing](../records/lifecycle.md#audit-field-paths-and-values): text is stored trimmed, enums as the C# member name (`RequestedAccess`, `Champion`), and NULL means no value.

### `updated_by`

| Who acted | `updated_by` |
| --- | --- |
| A signed-in user | Their `app_user.id` |
| Someone not signed in: registering an organisation, the signing authority | NULL |
| The system: a scheduled job, or a side effect such as being marked active on sign-in | NULL, or the user it happened to when it's their own action |

<br>

## Event matrix

Every onboarding and access action, its audit rows, and where it stands. "Organisation" and "user" mean `organisation_audits` and `user_audits`.

| Action | Table | Event and field | `updated_by` | Code | Audit |
| --- | --- | --- | --- | --- | --- |
| Organisation registers | Organisation | `created`, `registration_request_id` | NULL | Built | Built |
| Reviewer rejects | Organisation | `registration_rejected` `Status`, `registration_request_id` | Reviewer | Built | Built |
| Rejected organisation requests access again | Organisation | `status_changed` `Status`, plus `field_updated` per changed detail, all with the new `registration_request_id` | NULL | Built | Built |
| Reviewer approves; agreement sent | Organisation | `registration_approved` `Status`, `registration_request_id`; `terms_requested`, `terms_acceptance_id` | Reviewer | Built, except the agreement | Built, except `terms_requested` |
| Reviewer changes the scope | Organisation | `scope_changed` `Scope`, the latest `registration_request_id` (NULL when active); plus the approval rows when NICE changes a rejected organisation | Reviewer | Built, except the agreement | Built, except `terms_requested` |
| NICE overturns a rejection; agreement sent | Organisation | `rejection_overturned` `Status`, `registration_request_id`; `terms_requested`, `terms_acceptance_id` | NICE user | Built, except the agreement | Built, except `terms_requested` |
| Another organisation with the name is approved | Organisation | `registration_superseded` `Status`, the superseded `registration_request_id` | Reviewer | Built | Built |
| NICE revokes an organisation's access | Organisation | `access_revoked` `Status`, `registration_request_id` NULL | NICE user | Proposed | Proposed |
| NICE restores an organisation's access | Organisation | `access_restored` `Status`, `registration_request_id` NULL | NICE user | Proposed | Proposed |
| Champion sets up their account | Organisation | `status_changed` `Status` (`AwaitingSetup` → `Active`) | The champion | Proposed | Proposed |
| Agreement resent | Organisation | `terms_requested`, the new `terms_acceptance_id` | Who resent it | Proposed | Proposed |
| Agreement link expires | Organisation | `terms_expired`, `terms_acceptance_id` | NULL | Deferred | Deferred |
| Signing authority signs | Organisation | `terms_signed` and `status_changed` `Status`, both with `terms_acceptance_id` | NULL | Proposed | Proposed |
| Champion invited | User | `created`, with `organisation_id` | NULL | Proposed | Proposed (TODO in code) |
| Champion invites a user | User | `created`, or `status_changed` `Membership.Status` for an existing user, with `organisation_id` | Champion | Built | Built |
| Champion approves a request to join | User | As for an invite | Champion | Built | Built |
| Champion rejects a request to join | None | Recorded on `user_registration_requests` | | Built | Not needed |
| User completes setup | User | `status_changed` `Membership.Status`, one per membership | The user | Built | Built |
| Role changed | User | `role_changed` `Membership.UserRole` | Champion or super user | Built | Built |
| Membership deactivated | User | `disabled` `Membership.Status` | Champion or super user | Built | Built |
| Membership reactivated | User | `enabled` `Membership.Status` | Champion or super user | Built | Built |
| Membership marked inactive | User | `status_changed` `Membership.Status` | NULL | Not triggered | Proposed |
| Membership marked active on sign-in | User | `status_changed` `Membership.Status` | The user | Built | Built |
| User details changed | User | `field_updated` per field, `organisation_id` NULL | The user | Built | Built |
| Email change completed | User | `field_updated` `WorkEmail`, `organisation_id` NULL | The user | Built | Built |
| User resets their own MFA | User | `mfa_reset`, `organisation_id` NULL | The user | Built, except the endpoint | Built |
| User removed | User | `deleted`, `organisation_id` NULL | Super user | Built | Built |
| User's MFA reset | User | `mfa_reset`, `organisation_id` NULL | Super user | Built | Built |

<br>

## Requests record their own decisions

`organisation_registration_requests` and `user_registration_requests` both record who decided, when, and (for organisations) why and for which [approval body](approval-bodies.md). The audit tables don't repeat that. The two kinds of request link to the audit history differently, because they relate to different things:

| | Request to join | Organisation registration |
| --- | --- | --- |
| Requests per subject | One per person asking; a new attempt is a new request | Several per organisation, one per attempt |
| What it leads to | A new user, linked from the request by `resulting_user_id` | A change to an existing organisation's status |
| Audit row on approval | User `created`, found from the request through `resulting_user_id` | Organisation `registration_approved`, with `registration_request_id` |
| Audit row on rejection | None: no user exists | Organisation `registration_rejected`, with `registration_request_id` |

A request to join already points at what it produced, so its audit row needs no link back. An organisation has several requests and is changed rather than created by each one, so its audit rows need `registration_request_id` to say which attempt they came from.

The request rows are the history of each registration attempt: who was named as champion and signing authority each time, and each decision. Organisation detail changes between attempts are in the `field_updated` rows, linked to the attempt that made them.

<br>

## Anonymisation

**Built.** When a user is removed, `UserService.AnonymiseUserAuditHistory` sets `old_value` and `new_value` to NULL on that user's rows whose `field_path` is personal (`UserAuditFieldPaths.PersonalFields`: title, full name, job title, work telephone and work email). The rows themselves stay, so the history of what changed and who changed it survives.

Points to note:

- Rows a removed user made about other people keep their `updated_by`. That's an ID, and the user row is anonymised separately.
- Personal data now also sits outside `app_user`: the champion's and signatory's details on `organisation_registration_requests`, and the signatory and `signed_name` on `terms_acceptances`. Removing the champion doesn't touch those today. Whether it should, as approved `user_registration_requests` are anonymised, is an open question.

<br>

## Other audit tables

| Table | Records | Relation to IAM audits |
| --- | --- | --- |
| `record_field_audit` | Record content changes | Same column conventions, separate domain |
| `report_audits` | Report runs | Separate domain |
| `email_audits` | Email sends | IAM audits don't repeat that an email was sent |

<br>
