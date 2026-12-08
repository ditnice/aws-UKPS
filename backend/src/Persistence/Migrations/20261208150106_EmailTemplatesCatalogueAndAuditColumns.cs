using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace UKPS.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmailTemplatesCatalogueAndAuditColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "body",
                schema: "ukps",
                table: "email_templates");

            migrationBuilder.DropColumn(
                name: "govnotify_template_id",
                schema: "ukps",
                table: "email_templates");

            migrationBuilder.RenameColumn(
                name: "recipients",
                schema: "ukps",
                table: "email_audits",
                newName: "recipient_address");

            migrationBuilder.AlterColumn<int>(
                name: "id",
                schema: "ukps",
                table: "email_templates",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer")
                .OldAnnotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);

            // Postgres can't cast text to integer implicitly.
            migrationBuilder.Sql(
                """
                ALTER TABLE ukps.email_audits
                ALTER COLUMN related_entity_type TYPE integer USING related_entity_type::integer;
                """);

            migrationBuilder.AddColumn<string>(
                name: "subject",
                schema: "ukps",
                table: "email_audits",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "recipient_identifier",
                schema: "ukps",
                table: "email_audits",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ses_message_id",
                schema: "ukps",
                table: "email_audits",
                type: "text",
                nullable: true);

            migrationBuilder.InsertData(
                schema: "ukps",
                table: "email_templates",
                columns: new[] { "id", "description", "is_active", "subject", "title" },
                values: new object[,]
                {
                    { 1, "Organisation application submitted", true, "UKPS Organisation Registration Request Received", "OrganisationApplicationSubmitted" },
                    { 2, "Organisation application approved", false, null, "OrganisationApplicationApproved" },
                    { 3, "Organisation application rejected", false, null, "OrganisationApplicationRejected" },
                    { 4, "Organisation awaiting approval", false, null, "OrganisationAwaitingApproval" },
                    { 5, "Pre-registration organisation type changed", false, null, "PreRegistrationOrganisationTypeChanged" },
                    { 6, "Post registration organisation type changed", false, null, "PostRegistrationOrganisationTypeChanged" },
                    { 7, "Sign user agreement email", false, null, "SignUserAgreement" },
                    { 8, "Organisation access removed", false, null, "OrganisationAccessRemoved" },
                    { 9, "Organisation access reinstated", false, null, "OrganisationAccessReinstated" },
                    { 10, "Champion user notified of user agreement being shared", false, null, "ChampionNotifiedUserAgreementShared" },
                    { 11, "User agreement signed", false, null, "UserAgreementSigned" },
                    { 12, "Account setup – Champion user", false, null, "ChampionAccountSetup" },
                    { 13, "Account setup confirmation – Invited by a champion user", true, "UKPS Sign Up Request", "AccountSetupInvitedByChampion" },
                    { 14, "Account setup confirmation – Approved by champion user", true, "UKPS Membership Request Approved", "AccountSetupApprovedByChampion" },
                    { 15, "Request to access UKPS submitted", true, "UKPS Requested Access", "AccessRequestSubmitted" },
                    { 16, "User rejection email", true, "UKPS Membership Request Rejected", "UserRegistrationRejected" },
                    { 17, "Champion user created", false, null, "ChampionRoleGranted" },
                    { 18, "Champion user role revoked", false, null, "ChampionRoleRevoked" },
                    { 19, "Account activated", false, null, "AccountActivated" },
                    { 20, "Account deactivated", true, "UKPS Membership Deactivated", "AccountDeactivated" },
                    { 21, "Account reactivated", true, "UKPS Membership Reactivated", "AccountReactivated" },
                    { 22, "Account removed", false, null, "AccountRemoved" },
                    { 23, "Added to organisation - Invited by a champion user", true, "UKPS Added to Organisation", "AddedToOrganisationInvitedByChampion" },
                    { 24, "Added to organisation - Approved by champion user", true, "UKPS Membership Request Approved", "AddedToOrganisationApprovedByChampion" },
                    { 25, "Record archival warning email – 90 days", false, null, "RecordArchivalWarning90Days" },
                    { 26, "Record archival warning email – Inactivity", false, null, "RecordArchivalWarningInactivity" },
                    { 27, "Archival email", true, "UKPS Record Archived", "RecordArchived" },
                    { 28, "Record discarded", false, null, "RecordDiscarded" },
                    { 29, "Record discarded warning", false, null, "RecordDiscardedWarning" },
                    { 30, "Record on hold email", true, "UKPS Record On Hold", "RecordOnHold" },
                    { 31, "Record on hold reminder", false, null, "RecordOnHoldReminder" },
                    { 32, "Information confirmed as current", false, null, "RecordConfirmedAsCurrent" },
                    { 33, "Update record email", false, null, "RecordUpdateReminder" },
                    { 34, "Vaccine update record reminder", false, null, "VaccineRecordUpdateReminder" },
                    { 35, "Record submission email", false, null, "RecordSubmitted" },
                    { 36, "Record approval email", true, "UKPS Record Approved", "RecordApproved" },
                    { 37, "Record rejection email", true, "UKPS Record Rejected", "RecordRejected" },
                    { 38, "Record approved with requested changes", true, "UKPS Record Approved With Requested Changes", "RecordApprovedWithChanges" },
                    { 39, "Service readiness becomes mandatory", false, null, "ServiceReadinessMandatory" },
                    { 40, "Confirm email change", true, "New Email Verification Required", "ConfirmEmailChange" },
                    { 41, "Email changed successfully", true, "Your email was changed", "EmailChanged" },
                    { 42, "Password reset successful", true, "Your password was changed", "PasswordChanged" },
                    { 43, "Password reset", false, null, "PasswordReset" },
                    { 44, "MFA added", false, null, "MfaAdded" },
                    { 45, "MFA recovery", true, "Reset your UK PharmaScan authenticator", "MfaRecovery" },
                    { 46, "MFA updated", true, "Your authenticator app was changed", "MfaUpdated" },
                    { 47, "Phone number changed", true, "Your phone number was changed", "PhoneNumberChanged" },
                    { 48, "Company code updated", false, null, "CompanyCodeUpdated" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_email_templates_title",
                schema: "ukps",
                table: "email_templates",
                column: "title",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_email_audits_related_entity_type_related_entity_id",
                schema: "ukps",
                table: "email_audits",
                columns: new[] { "related_entity_type", "related_entity_id" });

            migrationBuilder.CreateIndex(
                name: "ix_email_audits_sent_at",
                schema: "ukps",
                table: "email_audits",
                column: "sent_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_email_templates_title",
                schema: "ukps",
                table: "email_templates");

            migrationBuilder.DropIndex(
                name: "ix_email_audits_related_entity_type_related_entity_id",
                schema: "ukps",
                table: "email_audits");

            migrationBuilder.DropIndex(
                name: "ix_email_audits_sent_at",
                schema: "ukps",
                table: "email_audits");

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 1);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 2);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 3);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 4);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 5);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 6);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 7);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 8);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 9);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 10);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 11);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 12);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 13);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 14);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 15);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 16);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 17);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 18);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 19);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 20);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 21);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 22);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 23);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 24);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 25);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 26);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 27);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 28);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 29);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 30);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 31);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 32);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 33);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 34);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 35);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 36);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 37);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 38);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 39);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 40);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 41);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 42);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 43);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 44);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 45);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 46);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 47);

            migrationBuilder.DeleteData(
                schema: "ukps",
                table: "email_templates",
                keyColumn: "id",
                keyValue: 48);

            migrationBuilder.DropColumn(
                name: "subject",
                schema: "ukps",
                table: "email_audits");

            migrationBuilder.DropColumn(
                name: "recipient_identifier",
                schema: "ukps",
                table: "email_audits");

            migrationBuilder.DropColumn(
                name: "ses_message_id",
                schema: "ukps",
                table: "email_audits");

            migrationBuilder.RenameColumn(
                name: "recipient_address",
                schema: "ukps",
                table: "email_audits",
                newName: "recipients");

            migrationBuilder.AlterColumn<int>(
                name: "id",
                schema: "ukps",
                table: "email_templates",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer")
                .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);

            migrationBuilder.AddColumn<string>(
                name: "body",
                schema: "ukps",
                table: "email_templates",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "govnotify_template_id",
                schema: "ukps",
                table: "email_templates",
                type: "text",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "related_entity_type",
                schema: "ukps",
                table: "email_audits",
                type: "text",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);
        }
    }
}
