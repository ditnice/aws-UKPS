using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Persistence.Configurations.Email;

/// <summary>
/// The agreed email templates seeded into <c>email_templates</c>, from the UKPS email templates document.
/// </summary>
internal static class EmailTemplateCatalogue
{
    internal sealed record Entry(EmailTemplateType Type, string Description, bool IsActive = false);

    public static IReadOnlyList<Entry> Entries { get; } =
    [
        // Organisation onboarding
        new(
            EmailTemplateType.OrganisationApplicationSubmitted,
            "Organisation application submitted",
            IsActive: true
        ),
        new(EmailTemplateType.OrganisationApplicationApproved, "Organisation application approved"),
        new(EmailTemplateType.OrganisationApplicationRejected, "Organisation application rejected"),
        new(EmailTemplateType.OrganisationAwaitingApproval, "Organisation awaiting approval"),
        new(
            EmailTemplateType.PreRegistrationOrganisationTypeChanged,
            "Pre-registration organisation type changed"
        ),
        new(
            EmailTemplateType.PostRegistrationOrganisationTypeChanged,
            "Post registration organisation type changed"
        ),
        new(EmailTemplateType.SignUserAgreement, "Sign user agreement email"),
        new(EmailTemplateType.OrganisationAccessRemoved, "Organisation access removed"),
        new(EmailTemplateType.OrganisationAccessReinstated, "Organisation access reinstated"),
        new(
            EmailTemplateType.ChampionNotifiedUserAgreementShared,
            "Champion user notified of user agreement being shared"
        ),
        new(EmailTemplateType.UserAgreementSigned, "User agreement signed"),
        new(EmailTemplateType.ChampionAccountSetup, "Account setup – Champion user"),
        // Users
        new(
            EmailTemplateType.AccountSetupInvitedByChampion,
            "Account setup confirmation – Invited by a champion user",
            IsActive: true
        ),
        new(
            EmailTemplateType.AccountSetupApprovedByChampion,
            "Account setup confirmation – Approved by champion user",
            IsActive: true
        ),
        new(
            EmailTemplateType.AccessRequestSubmitted,
            "Request to access UKPS submitted",
            IsActive: true
        ),
        new(EmailTemplateType.UserRegistrationRejected, "User rejection email", IsActive: true),
        new(EmailTemplateType.ChampionRoleGranted, "Champion user created"),
        new(EmailTemplateType.ChampionRoleRevoked, "Champion user role revoked"),
        new(EmailTemplateType.AccountActivated, "Account activated"),
        new(EmailTemplateType.AccountDeactivated, "Account deactivated", IsActive: true),
        new(EmailTemplateType.AccountReactivated, "Account reactivated", IsActive: true),
        new(EmailTemplateType.AccountRemoved, "Account removed"),
        new(
            EmailTemplateType.AddedToOrganisationInvitedByChampion,
            "Added to organisation - Invited by a champion user",
            IsActive: true
        ),
        new(
            EmailTemplateType.AddedToOrganisationApprovedByChampion,
            "Added to organisation - Approved by champion user",
            IsActive: true
        ),
        // Records
        new(
            EmailTemplateType.RecordArchivalWarning90Days,
            "Record archival warning email – 90 days"
        ),
        new(
            EmailTemplateType.RecordArchivalWarningInactivity,
            "Record archival warning email – Inactivity"
        ),
        new(EmailTemplateType.RecordArchived, "Archival email", IsActive: true),
        new(EmailTemplateType.RecordDiscarded, "Record discarded"),
        new(EmailTemplateType.RecordDiscardedWarning, "Record discarded warning"),
        new(EmailTemplateType.RecordOnHold, "Record on hold email", IsActive: true),
        new(EmailTemplateType.RecordOnHoldReminder, "Record on hold reminder"),
        new(EmailTemplateType.RecordConfirmedAsCurrent, "Information confirmed as current"),
        new(EmailTemplateType.RecordUpdateReminder, "Update record email"),
        new(EmailTemplateType.VaccineRecordUpdateReminder, "Vaccine update record reminder"),
        new(EmailTemplateType.RecordSubmitted, "Record submission email"),
        new(EmailTemplateType.RecordApproved, "Record approval email", IsActive: true),
        new(EmailTemplateType.RecordRejected, "Record rejection email", IsActive: true),
        new(
            EmailTemplateType.RecordApprovedWithChanges,
            "Record approved with requested changes",
            IsActive: true
        ),
        new(EmailTemplateType.ServiceReadinessMandatory, "Service readiness becomes mandatory"),
        // Security
        new(EmailTemplateType.ConfirmEmailChange, "Confirm email change", IsActive: true),
        new(EmailTemplateType.EmailChanged, "Email changed successfully", IsActive: true),
        new(EmailTemplateType.PasswordChanged, "Password reset successful", IsActive: true),
        new(EmailTemplateType.PasswordReset, "Password reset"),
        new(EmailTemplateType.MfaAdded, "MFA added"),
        new(EmailTemplateType.MfaRecovery, "MFA recovery", IsActive: true),
        new(EmailTemplateType.MfaUpdated, "MFA updated", IsActive: true),
        new(EmailTemplateType.PhoneNumberChanged, "Phone number changed", IsActive: true),
        // Other
        new(EmailTemplateType.CompanyCodeUpdated, "Company code updated"),
    ];
}
