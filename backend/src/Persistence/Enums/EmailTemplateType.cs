using System.Diagnostics.CodeAnalysis;

namespace UKPS.Api.Persistence.Enums;

/// <summary>
/// The agreed email templates. Each value is also the template's <c>email_templates.id</c>, which
/// audits reference: never renumber or remove a value. Add new templates at the end, and archive
/// one that is no longer sent in <c>EmailTemplateCatalogue</c>.
/// </summary>
[SuppressMessage(
    "Design",
    "CA1008:Enums should have zero value",
    Justification = "Values are email_templates ids. 0 is left unused so an unset template matches no row."
)]
public enum EmailTemplateType
{
    // Organisation onboarding
    /// <summary>Organisation application submitted.</summary>
    OrganisationApplicationSubmitted = 1,

    /// <summary>Organisation application approved.</summary>
    OrganisationApplicationApproved = 2,

    /// <summary>Organisation application rejected.</summary>
    OrganisationApplicationRejected = 3,

    /// <summary>Organisation awaiting approval.</summary>
    OrganisationAwaitingApproval = 4,

    /// <summary>Pre-registration organisation type changed.</summary>
    PreRegistrationOrganisationTypeChanged = 5,

    /// <summary>Post registration organisation type changed.</summary>
    PostRegistrationOrganisationTypeChanged = 6,

    /// <summary>Sign user agreement email.</summary>
    SignUserAgreement = 7,

    /// <summary>Organisation access removed.</summary>
    OrganisationAccessRemoved = 8,

    /// <summary>Organisation access reinstated.</summary>
    OrganisationAccessReinstated = 9,

    /// <summary>Champion user notified of user agreement being shared.</summary>
    ChampionNotifiedUserAgreementShared = 10,

    /// <summary>User agreement signed.</summary>
    UserAgreementSigned = 11,

    /// <summary>Account setup – Champion user.</summary>
    ChampionAccountSetup = 12,

    // Users
    /// <summary>Account setup confirmation – Invited by a champion user.</summary>
    AccountSetupInvitedByChampion = 13,

    /// <summary>Account setup confirmation – Approved by champion user.</summary>
    AccountSetupApprovedByChampion = 14,

    /// <summary>Request to access UKPS submitted.</summary>
    AccessRequestSubmitted = 15,

    /// <summary>User rejection email.</summary>
    UserRegistrationRejected = 16,

    /// <summary>Champion user created.</summary>
    ChampionRoleGranted = 17,

    /// <summary>Champion user role revoked.</summary>
    ChampionRoleRevoked = 18,

    /// <summary>Account activated.</summary>
    AccountActivated = 19,

    /// <summary>Account deactivated.</summary>
    AccountDeactivated = 20,

    /// <summary>Account reactivated.</summary>
    AccountReactivated = 21,

    /// <summary>Account removed.</summary>
    AccountRemoved = 22,

    /// <summary>Added to organisation - Invited by a champion user.</summary>
    AddedToOrganisationInvitedByChampion = 23,

    /// <summary>Added to organisation - Approved by champion user.</summary>
    AddedToOrganisationApprovedByChampion = 24,

    // Records
    /// <summary>Record archival warning email – 90 days.</summary>
    RecordArchivalWarning90Days = 25,

    /// <summary>Record archival warning email – Inactivity.</summary>
    RecordArchivalWarningInactivity = 26,

    /// <summary>Archival email.</summary>
    RecordArchived = 27,

    /// <summary>Record discarded.</summary>
    RecordDiscarded = 28,

    /// <summary>Record discarded warning.</summary>
    RecordDiscardedWarning = 29,

    /// <summary>Record on hold email.</summary>
    RecordOnHold = 30,

    /// <summary>Record on hold reminder.</summary>
    RecordOnHoldReminder = 31,

    /// <summary>Information confirmed as current.</summary>
    RecordConfirmedAsCurrent = 32,

    /// <summary>Update record email.</summary>
    RecordUpdateReminder = 33,

    /// <summary>Vaccine update record reminder.</summary>
    VaccineRecordUpdateReminder = 34,

    /// <summary>Record submission email.</summary>
    RecordSubmitted = 35,

    /// <summary>Record approval email.</summary>
    RecordApproved = 36,

    /// <summary>Record rejection email.</summary>
    RecordRejected = 37,

    /// <summary>Record approved with requested changes.</summary>
    RecordApprovedWithChanges = 38,

    /// <summary>Service readiness becomes mandatory.</summary>
    ServiceReadinessMandatory = 39,

    // Security
    /// <summary>Confirm email change.</summary>
    ConfirmEmailChange = 40,

    /// <summary>Email changed successfully.</summary>
    EmailChanged = 41,

    /// <summary>Password reset successful.</summary>
    PasswordChanged = 42,

    /// <summary>Password reset.</summary>
    PasswordReset = 43,

    /// <summary>MFA added.</summary>
    MfaAdded = 44,

    /// <summary>MFA recovery.</summary>
    MfaRecovery = 45,

    /// <summary>MFA updated.</summary>
    MfaUpdated = 46,

    /// <summary>Phone number changed.</summary>
    PhoneNumberChanged = 47,

    // Other
    /// <summary>Company code updated.</summary>
    CompanyCodeUpdated = 48,
}
