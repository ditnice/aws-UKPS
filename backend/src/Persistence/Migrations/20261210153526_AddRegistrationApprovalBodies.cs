using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UKPS.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRegistrationApprovalBodies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_organisation_registration_request_approved_at_rejected_at",
                schema: "ukps",
                table: "organisation_registration_requests");

            migrationBuilder.AddColumn<int>(
                name: "approval_body",
                schema: "ukps",
                table: "organisations",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "allowed_pharmaceutical_entity",
                schema: "ukps",
                table: "organisation_registration_requests",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "approved_by_approval_body",
                schema: "ukps",
                table: "organisation_registration_requests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "organisation_type",
                schema: "ukps",
                table: "organisation_registration_requests",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "rejected_by_approval_body",
                schema: "ukps",
                table: "organisation_registration_requests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "status",
                schema: "ukps",
                table: "organisation_registration_requests",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Each request takes its organisation's current scope. An earlier request of an
            // organisation that registered again gets the newer scope: the scope it was decided
            // under wasn't stored.
            migrationBuilder.Sql(
                """
                UPDATE ukps.organisation_registration_requests AS r
                SET organisation_type = o.organisation_type,
                    allowed_pharmaceutical_entity = o.allowed_pharmaceutical_entity
                FROM ukps.organisations AS o
                WHERE o.id = r.organisation_id;
                """
            );

            // Status from the decision: approved, rejected, or superseded when the organisation
            // has registered again since.
            migrationBuilder.Sql(
                """
                UPDATE ukps.organisation_registration_requests AS r
                SET status = CASE
                    WHEN r.approved_at IS NOT NULL THEN 1
                    WHEN r.rejected_at IS NULL THEN 0
                    WHEN EXISTS (
                        SELECT 1 FROM ukps.organisation_registration_requests AS later
                        WHERE later.organisation_id = r.organisation_id
                        AND later.created_at > r.created_at
                    ) THEN 3
                    ELSE 2
                END;
                """
            );

            // For an organisation, awaiting_setup meant approved and awaiting signature. It now
            // means signed and awaiting the champion's setup, as it does for a user.
            migrationBuilder.Sql(
                "UPDATE ukps.organisations SET status = 7 WHERE status = 1;"
            );

            migrationBuilder.CreateIndex(
                name: "ux_organisation_approval_body",
                schema: "ukps",
                table: "organisations",
                column: "approval_body",
                unique: true,
                filter: "approval_body IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_organisation_registration_request_approved_by_approval_body",
                schema: "ukps",
                table: "organisation_registration_requests",
                sql: "(approved_at IS NULL) = (approved_by_approval_body IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_organisation_registration_request_rejected_by_approval_body",
                schema: "ukps",
                table: "organisation_registration_requests",
                sql: "(rejected_at IS NULL) = (rejected_by_approval_body IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_organisation_registration_request_rejection_before_approval",
                schema: "ukps",
                table: "organisation_registration_requests",
                sql: "approved_at IS NULL OR rejected_at IS NULL OR rejected_at < approved_at");

            migrationBuilder.AddCheckConstraint(
                name: "ck_organisation_registration_request_status_matches_decision",
                schema: "ukps",
                table: "organisation_registration_requests",
                sql: "(status = 0 AND approved_at IS NULL AND rejected_at IS NULL)\nOR (status = 1 AND approved_at IS NOT NULL)\nOR (status IN (2, 3) AND approved_at IS NULL AND rejected_at IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE ukps.organisations SET status = 1 WHERE status = 7;"
            );

            migrationBuilder.DropIndex(
                name: "ux_organisation_approval_body",
                schema: "ukps",
                table: "organisations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_organisation_registration_request_approved_by_approval_body",
                schema: "ukps",
                table: "organisation_registration_requests");

            migrationBuilder.DropCheckConstraint(
                name: "ck_organisation_registration_request_rejected_by_approval_body",
                schema: "ukps",
                table: "organisation_registration_requests");

            migrationBuilder.DropCheckConstraint(
                name: "ck_organisation_registration_request_rejection_before_approval",
                schema: "ukps",
                table: "organisation_registration_requests");

            migrationBuilder.DropCheckConstraint(
                name: "ck_organisation_registration_request_status_matches_decision",
                schema: "ukps",
                table: "organisation_registration_requests");

            migrationBuilder.DropColumn(
                name: "approval_body",
                schema: "ukps",
                table: "organisations");

            migrationBuilder.DropColumn(
                name: "allowed_pharmaceutical_entity",
                schema: "ukps",
                table: "organisation_registration_requests");

            migrationBuilder.DropColumn(
                name: "approved_by_approval_body",
                schema: "ukps",
                table: "organisation_registration_requests");

            migrationBuilder.DropColumn(
                name: "organisation_type",
                schema: "ukps",
                table: "organisation_registration_requests");

            migrationBuilder.DropColumn(
                name: "rejected_by_approval_body",
                schema: "ukps",
                table: "organisation_registration_requests");

            migrationBuilder.DropColumn(
                name: "status",
                schema: "ukps",
                table: "organisation_registration_requests");

            migrationBuilder.AddCheckConstraint(
                name: "ck_organisation_registration_request_approved_at_rejected_at",
                schema: "ukps",
                table: "organisation_registration_requests",
                sql: "approved_at IS NULL OR rejected_at IS NULL");
        }
    }
}
