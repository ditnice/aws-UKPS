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

    /// <summary>User agreement signed.</summary>
    UserAgreementSigned = 10,

    /// <summary>Account setup – Champion user.</summary>
    ChampionAccountSetup = 11,

    // Users
    /// <summary>Account setup confirmation – Invited by a champion user.</summary>
    AccountSetupInvitedByChampion = 12,

    /// <summary>Account setup confirmation – Approved by champion user.</summary>
    AccountSetupApprovedByChampion = 13,

    /// <summary>Request to access UKPS submitted.</summary>
    AccessRequestSubmitted = 14,

    /// <summary>User rejection email.</summary>
    UserRegistrationRejected = 15,

    /// <summary>Champion user created.</summary>
    ChampionRoleGranted = 16,

    /// <summary>Champion user role revoked.</summary>
    ChampionRoleRevoked = 17,

    /// <summary>Account activated.</summary>
    AccountActivated = 18,

    /// <summary>Account deactivated.</summary>
    AccountDeactivated = 19,

    /// <summary>Account reactivated.</summary>
    AccountReactivated = 20,

    /// <summary>Account removed.</summary>
    AccountRemoved = 21,

    /// <summary>Added to organisation - Invited by a champion user.</summary>
    AddedToOrganisationInvitedByChampion = 22,

    /// <summary>Added to organisation - Approved by champion user.</summary>
    AddedToOrganisationApprovedByChampion = 23,

    // Records
    /// <summary>Record archival warning email – 90 days.</summary>
    RecordArchivalWarning90Days = 24,

    /// <summary>Record archival warning email – Inactivity.</summary>
    RecordArchivalWarningInactivity = 25,

    /// <summary>Archival email.</summary>
    RecordArchived = 26,

    /// <summary>Record discarded.</summary>
    RecordDiscarded = 27,

    /// <summary>Record discarded warning.</summary>
    RecordDiscardedWarning = 28,

    /// <summary>Record on hold email.</summary>
    RecordOnHold = 29,

    /// <summary>Record on hold reminder.</summary>
    RecordOnHoldReminder = 30,

    /// <summary>Information confirmed as current.</summary>
    RecordConfirmedAsCurrent = 31,

    /// <summary>Update record email.</summary>
    RecordUpdateReminder = 32,

    /// <summary>Vaccine update record reminder.</summary>
    VaccineRecordUpdateReminder = 33,

    /// <summary>Record submission email.</summary>
    RecordSubmitted = 34,

    /// <summary>Record approval email.</summary>
    RecordApproved = 35,

    /// <summary>Record rejection email.</summary>
    RecordRejected = 36,

    /// <summary>Record approved with requested changes.</summary>
    RecordApprovedWithChanges = 37,

    /// <summary>Service readiness becomes mandatory.</summary>
    ServiceReadinessMandatory = 38,

    // Security
    /// <summary>Confirm email change.</summary>
    ConfirmEmailChange = 39,

    /// <summary>Email changed successfully.</summary>
    EmailChanged = 40,

    /// <summary>Password reset successful.</summary>
    PasswordChanged = 41,

    /// <summary>Password reset.</summary>
    PasswordReset = 42,

    /// <summary>MFA added.</summary>
    MfaAdded = 43,

    /// <summary>MFA recovery.</summary>
    MfaRecovery = 44,

    /// <summary>MFA updated.</summary>
    MfaUpdated = 45,

    /// <summary>Phone number changed.</summary>
    PhoneNumberChanged = 46,

    // Other
    /// <summary>Company code updated.</summary>
    CompanyCodeUpdated = 47,
}
