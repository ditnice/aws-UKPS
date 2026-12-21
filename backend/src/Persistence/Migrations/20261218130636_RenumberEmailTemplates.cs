using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UKPS.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RenumberEmailTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Template 10 was a duplicate of the approval email and was never sent, so the later
            // templates move down one. Audits move with their template. Titles are unique, so they
            // are cleared out of the way before being rewritten.
            migrationBuilder.Sql(
                "UPDATE ukps.email_audits SET template_id = template_id - 1 WHERE template_id > 10;"
            );

            migrationBuilder.Sql(
                "UPDATE ukps.email_templates SET title = 'renumbering_' || id WHERE id >= 10;"
            );

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 10,
                columns: new[] { "description", "title" },
                values: new object[] { "User agreement signed", "UserAgreementSigned" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 11,
                columns: new[] { "description", "title" },
                values: new object[] { "Account setup – Champion user", "ChampionAccountSetup" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 12,
                columns: new[] { "description", "title" },
                values: new object[] { "Account setup confirmation – Invited by a champion user", "AccountSetupInvitedByChampion" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 13,
                columns: new[] { "description", "title" },
                values: new object[] { "Account setup confirmation – Approved by champion user", "AccountSetupApprovedByChampion" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 14,
                columns: new[] { "description", "title" },
                values: new object[] { "Request to access UKPS submitted", "AccessRequestSubmitted" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 15,
                columns: new[] { "description", "title" },
                values: new object[] { "User rejection email", "UserRegistrationRejected" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 16,
                columns: new[] { "description", "title" },
                values: new object[] { "Champion user created", "ChampionRoleGranted" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 17,
                columns: new[] { "description", "title" },
                values: new object[] { "Champion user role revoked", "ChampionRoleRevoked" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 18,
                columns: new[] { "description", "title" },
                values: new object[] { "Account activated", "AccountActivated" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 19,
                columns: new[] { "description", "title" },
                values: new object[] { "Account deactivated", "AccountDeactivated" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 20,
                columns: new[] { "description", "title" },
                values: new object[] { "Account reactivated", "AccountReactivated" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 21,
                columns: new[] { "description", "title" },
                values: new object[] { "Account removed", "AccountRemoved" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 22,
                columns: new[] { "description", "title" },
                values: new object[] { "Added to organisation - Invited by a champion user", "AddedToOrganisationInvitedByChampion" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 23,
                columns: new[] { "description", "title" },
                values: new object[] { "Added to organisation - Approved by champion user", "AddedToOrganisationApprovedByChampion" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 24,
                columns: new[] { "description", "title" },
                values: new object[] { "Record archival warning email – 90 days", "RecordArchivalWarning90Days" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 25,
                columns: new[] { "description", "title" },
                values: new object[] { "Record archival warning email – Inactivity", "RecordArchivalWarningInactivity" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 26,
                columns: new[] { "description", "title" },
                values: new object[] { "Archival email", "RecordArchived" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 27,
                columns: new[] { "description", "title" },
                values: new object[] { "Record discarded", "RecordDiscarded" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 28,
                columns: new[] { "description", "title" },
                values: new object[] { "Record discarded warning", "RecordDiscardedWarning" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 29,
                columns: new[] { "description", "title" },
                values: new object[] { "Record on hold email", "RecordOnHold" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 30,
                columns: new[] { "description", "title" },
                values: new object[] { "Record on hold reminder", "RecordOnHoldReminder" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 31,
                columns: new[] { "description", "title" },
                values: new object[] { "Information confirmed as current", "RecordConfirmedAsCurrent" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 32,
                columns: new[] { "description", "title" },
                values: new object[] { "Update record email", "RecordUpdateReminder" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 33,
                columns: new[] { "description", "title" },
                values: new object[] { "Vaccine update record reminder", "VaccineRecordUpdateReminder" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 34,
                columns: new[] { "description", "title" },
                values: new object[] { "Record submission email", "RecordSubmitted" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 35,
                columns: new[] { "description", "title" },
                values: new object[] { "Record approval email", "RecordApproved" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 36,
                columns: new[] { "description", "title" },
                values: new object[] { "Record rejection email", "RecordRejected" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 37,
                columns: new[] { "description", "title" },
                values: new object[] { "Record approved with requested changes", "RecordApprovedWithChanges" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 38,
                columns: new[] { "description", "title" },
                values: new object[] { "Service readiness becomes mandatory", "ServiceReadinessMandatory" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 39,
                columns: new[] { "description", "title" },
                values: new object[] { "Confirm email change", "ConfirmEmailChange" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 40,
                columns: new[] { "description", "title" },
                values: new object[] { "Email changed successfully", "EmailChanged" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 41,
                columns: new[] { "description", "title" },
                values: new object[] { "Password reset successful", "PasswordChanged" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 42,
                columns: new[] { "description", "title" },
                values: new object[] { "Password reset", "PasswordReset" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 43,
                columns: new[] { "description", "title" },
                values: new object[] { "MFA added", "MfaAdded" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 44,
                columns: new[] { "description", "title" },
                values: new object[] { "MFA recovery", "MfaRecovery" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 45,
                columns: new[] { "description", "title" },
                values: new object[] { "MFA updated", "MfaUpdated" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 46,
                columns: new[] { "description", "title" },
                values: new object[] { "Phone number changed", "PhoneNumberChanged" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 47,
                columns: new[] { "description", "title" },
                values: new object[] { "Company code updated", "CompanyCodeUpdated" });

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 48);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE ukps.email_templates SET title = 'renumbering_' || id WHERE id >= 10;"
            );

            migrationBuilder.InsertData(
                schema: "ukps",
                table: "email_templates",
                columns: new[] { "id", "description", "is_archived", "title" },
                values: new object[] { 48, "Company code updated", false, "CompanyCodeUpdated" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 10,
                columns: new[] { "description", "title" },
                values: new object[] { "Champion user notified of user agreement being shared", "ChampionNotifiedUserAgreementShared" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 11,
                columns: new[] { "description", "title" },
                values: new object[] { "User agreement signed", "UserAgreementSigned" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 12,
                columns: new[] { "description", "title" },
                values: new object[] { "Account setup – Champion user", "ChampionAccountSetup" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 13,
                columns: new[] { "description", "title" },
                values: new object[] { "Account setup confirmation – Invited by a champion user", "AccountSetupInvitedByChampion" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 14,
                columns: new[] { "description", "title" },
                values: new object[] { "Account setup confirmation – Approved by champion user", "AccountSetupApprovedByChampion" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 15,
                columns: new[] { "description", "title" },
                values: new object[] { "Request to access UKPS submitted", "AccessRequestSubmitted" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 16,
                columns: new[] { "description", "title" },
                values: new object[] { "User rejection email", "UserRegistrationRejected" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 17,
                columns: new[] { "description", "title" },
                values: new object[] { "Champion user created", "ChampionRoleGranted" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 18,
                columns: new[] { "description", "title" },
                values: new object[] { "Champion user role revoked", "ChampionRoleRevoked" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 19,
                columns: new[] { "description", "title" },
                values: new object[] { "Account activated", "AccountActivated" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 20,
                columns: new[] { "description", "title" },
                values: new object[] { "Account deactivated", "AccountDeactivated" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 21,
                columns: new[] { "description", "title" },
                values: new object[] { "Account reactivated", "AccountReactivated" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 22,
                columns: new[] { "description", "title" },
                values: new object[] { "Account removed", "AccountRemoved" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 23,
                columns: new[] { "description", "title" },
                values: new object[] { "Added to organisation - Invited by a champion user", "AddedToOrganisationInvitedByChampion" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 24,
                columns: new[] { "description", "title" },
                values: new object[] { "Added to organisation - Approved by champion user", "AddedToOrganisationApprovedByChampion" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 25,
                columns: new[] { "description", "title" },
                values: new object[] { "Record archival warning email – 90 days", "RecordArchivalWarning90Days" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 26,
                columns: new[] { "description", "title" },
                values: new object[] { "Record archival warning email – Inactivity", "RecordArchivalWarningInactivity" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 27,
                columns: new[] { "description", "title" },
                values: new object[] { "Archival email", "RecordArchived" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 28,
                columns: new[] { "description", "title" },
                values: new object[] { "Record discarded", "RecordDiscarded" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 29,
                columns: new[] { "description", "title" },
                values: new object[] { "Record discarded warning", "RecordDiscardedWarning" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 30,
                columns: new[] { "description", "title" },
                values: new object[] { "Record on hold email", "RecordOnHold" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 31,
                columns: new[] { "description", "title" },
                values: new object[] { "Record on hold reminder", "RecordOnHoldReminder" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 32,
                columns: new[] { "description", "title" },
                values: new object[] { "Information confirmed as current", "RecordConfirmedAsCurrent" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 33,
                columns: new[] { "description", "title" },
                values: new object[] { "Update record email", "RecordUpdateReminder" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 34,
                columns: new[] { "description", "title" },
                values: new object[] { "Vaccine update record reminder", "VaccineRecordUpdateReminder" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 35,
                columns: new[] { "description", "title" },
                values: new object[] { "Record submission email", "RecordSubmitted" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 36,
                columns: new[] { "description", "title" },
                values: new object[] { "Record approval email", "RecordApproved" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 37,
                columns: new[] { "description", "title" },
                values: new object[] { "Record rejection email", "RecordRejected" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 38,
                columns: new[] { "description", "title" },
                values: new object[] { "Record approved with requested changes", "RecordApprovedWithChanges" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 39,
                columns: new[] { "description", "title" },
                values: new object[] { "Service readiness becomes mandatory", "ServiceReadinessMandatory" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 40,
                columns: new[] { "description", "title" },
                values: new object[] { "Confirm email change", "ConfirmEmailChange" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 41,
                columns: new[] { "description", "title" },
                values: new object[] { "Email changed successfully", "EmailChanged" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 42,
                columns: new[] { "description", "title" },
                values: new object[] { "Password reset successful", "PasswordChanged" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 43,
                columns: new[] { "description", "title" },
                values: new object[] { "Password reset", "PasswordReset" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 44,
                columns: new[] { "description", "title" },
                values: new object[] { "MFA added", "MfaAdded" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 45,
                columns: new[] { "description", "title" },
                values: new object[] { "MFA recovery", "MfaRecovery" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 46,
                columns: new[] { "description", "title" },
                values: new object[] { "MFA updated", "MfaUpdated" });

            migrationBuilder.UpdateData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 47,
                columns: new[] { "description", "title" },
                values: new object[] { "Phone number changed", "PhoneNumberChanged" });

            migrationBuilder.Sql(
                "UPDATE ukps.email_audits SET template_id = template_id + 1 WHERE template_id >= 10;"
            );
        }
    }
}
