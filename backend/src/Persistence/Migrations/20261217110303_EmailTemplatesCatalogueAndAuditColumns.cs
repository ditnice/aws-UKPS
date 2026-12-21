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
            // Nothing wrote to these tables before this migration, so any rows are hand-added and
            // meaningless: audits lose their recipients below, and templates would clash with the
            // seeded ids and unique titles. Clear them so the migration cannot fail partway.
            // Audits go first, as they reference templates.
            migrationBuilder.Sql("DELETE FROM ukps.email_audits;");
            migrationBuilder.Sql("DELETE FROM ukps.email_templates;");

            migrationBuilder.DropColumn(
                name: "body",
                schema: "ukps",
                table: "email_templates");

            migrationBuilder.DropColumn(
                name: "govnotify_template_id",
                schema: "ukps",
                table: "email_templates");

            migrationBuilder.DropColumn(
                name: "subject",
                schema: "ukps",
                table: "email_templates");

            migrationBuilder.DropColumn(
                name: "is_active",
                schema: "ukps",
                table: "email_templates");

            migrationBuilder.AddColumn<bool>(
                name: "is_archived",
                schema: "ukps",
                table: "email_templates",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.DropColumn(
                name: "recipients",
                schema: "ukps",
                table: "email_audits");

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
                columns: new[] { "id", "description", "is_archived", "title" },
                values: new object[,]
                {
                    { 1, "Organisation application submitted", false, "OrganisationApplicationSubmitted" },
                    { 2, "Organisation application approved", false, "OrganisationApplicationApproved" },
                    { 3, "Organisation application rejected", false, "OrganisationApplicationRejected" },
                    { 4, "Organisation awaiting approval", false, "OrganisationAwaitingApproval" },
                    { 5, "Pre-registration organisation type changed", false, "PreRegistrationOrganisationTypeChanged" },
                    { 6, "Post registration organisation type changed", false, "PostRegistrationOrganisationTypeChanged" },
                    { 7, "Sign user agreement email", false, "SignUserAgreement" },
                    { 8, "Organisation access removed", false, "OrganisationAccessRemoved" },
                    { 9, "Organisation access reinstated", false, "OrganisationAccessReinstated" },
                    { 10, "Champion user notified of user agreement being shared", false, "ChampionNotifiedUserAgreementShared" },
                    { 11, "User agreement signed", false, "UserAgreementSigned" },
                    { 12, "Account setup – Champion user", false, "ChampionAccountSetup" },
                    { 13, "Account setup confirmation – Invited by a champion user", false, "AccountSetupInvitedByChampion" },
                    { 14, "Account setup confirmation – Approved by champion user", false, "AccountSetupApprovedByChampion" },
                    { 15, "Request to access UKPS submitted", false, "AccessRequestSubmitted" },
                    { 16, "User rejection email", false, "UserRegistrationRejected" },
                    { 17, "Champion user created", false, "ChampionRoleGranted" },
                    { 18, "Champion user role revoked", false, "ChampionRoleRevoked" },
                    { 19, "Account activated", false, "AccountActivated" },
                    { 20, "Account deactivated", false, "AccountDeactivated" },
                    { 21, "Account reactivated", false, "AccountReactivated" },
                    { 22, "Account removed", false, "AccountRemoved" },
                    { 23, "Added to organisation - Invited by a champion user", false, "AddedToOrganisationInvitedByChampion" },
                    { 24, "Added to organisation - Approved by champion user", false, "AddedToOrganisationApprovedByChampion" },
                    { 25, "Record archival warning email – 90 days", false, "RecordArchivalWarning90Days" },
                    { 26, "Record archival warning email – Inactivity", false, "RecordArchivalWarningInactivity" },
                    { 27, "Archival email", false, "RecordArchived" },
                    { 28, "Record discarded", false, "RecordDiscarded" },
                    { 29, "Record discarded warning", false, "RecordDiscardedWarning" },
                    { 30, "Record on hold email", false, "RecordOnHold" },
                    { 31, "Record on hold reminder", false, "RecordOnHoldReminder" },
                    { 32, "Information confirmed as current", false, "RecordConfirmedAsCurrent" },
                    { 33, "Update record email", false, "RecordUpdateReminder" },
                    { 34, "Vaccine update record reminder", false, "VaccineRecordUpdateReminder" },
                    { 35, "Record submission email", false, "RecordSubmitted" },
                    { 36, "Record approval email", false, "RecordApproved" },
                    { 37, "Record rejection email", false, "RecordRejected" },
                    { 38, "Record approved with requested changes", false, "RecordApprovedWithChanges" },
                    { 39, "Service readiness becomes mandatory", false, "ServiceReadinessMandatory" },
                    { 40, "Confirm email change", false, "ConfirmEmailChange" },
                    { 41, "Email changed successfully", false, "EmailChanged" },
                    { 42, "Password reset successful", false, "PasswordChanged" },
                    { 43, "Password reset", false, "PasswordReset" },
                    { 44, "MFA added", false, "MfaAdded" },
                    { 45, "MFA recovery", false, "MfaRecovery" },
                    { 46, "MFA updated", false, "MfaUpdated" },
                    { 47, "Phone number changed", false, "PhoneNumberChanged" },
                    { 48, "Company code updated", false, "CompanyCodeUpdated" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_email_templates_title",
                schema: "ukps",
                table: "email_templates",
                column: "title",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_email_audits_recipient_identifier",
                schema: "ukps",
                table: "email_audits",
                column: "recipient_identifier");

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
                name: "ix_email_audits_recipient_identifier",
                schema: "ukps",
                table: "email_audits");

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
                name: "recipient_identifier",
                schema: "ukps",
                table: "email_audits");

            migrationBuilder.DropColumn(
                name: "ses_message_id",
                schema: "ukps",
                table: "email_audits");

            migrationBuilder.AddColumn<string>(
                name: "recipients",
                schema: "ukps",
                table: "email_audits",
                type: "text",
                nullable: false,
                defaultValue: "");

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

            migrationBuilder.DropColumn(
                name: "is_archived",
                schema: "ukps",
                table: "email_templates");

            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                schema: "ukps",
                table: "email_templates",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "subject",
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
