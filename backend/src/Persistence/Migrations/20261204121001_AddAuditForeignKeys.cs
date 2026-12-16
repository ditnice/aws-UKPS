using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UKPS.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditForeignKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "organisation_id",
                schema: "ukps",
                table: "user_audits",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "registration_request_id",
                schema: "ukps",
                table: "organisation_audits",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "terms_acceptance_id",
                schema: "ukps",
                table: "organisation_audits",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_user_audits_organisation_id",
                schema: "ukps",
                table: "user_audits",
                column: "organisation_id");

            migrationBuilder.CreateIndex(
                name: "ix_organisation_audits_registration_request_id",
                schema: "ukps",
                table: "organisation_audits",
                column: "registration_request_id");

            migrationBuilder.CreateIndex(
                name: "ix_organisation_audits_terms_acceptance_id",
                schema: "ukps",
                table: "organisation_audits",
                column: "terms_acceptance_id");

            migrationBuilder.AddForeignKey(
                name: "fk_organisation_audits_organisation_registration_requests_regi",
                schema: "ukps",
                table: "organisation_audits",
                column: "registration_request_id",
                principalSchema: "ukps",
                principalTable: "organisation_registration_requests",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_organisation_audits_terms_acceptances_terms_acceptance_id",
                schema: "ukps",
                table: "organisation_audits",
                column: "terms_acceptance_id",
                principalSchema: "ukps",
                principalTable: "terms_acceptances",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_user_audits_organisations_organisation_id",
                schema: "ukps",
                table: "user_audits",
                column: "organisation_id",
                principalSchema: "ukps",
                principalTable: "organisations",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_organisation_audits_organisation_registration_requests_regi",
                schema: "ukps",
                table: "organisation_audits");

            migrationBuilder.DropForeignKey(
                name: "fk_organisation_audits_terms_acceptances_terms_acceptance_id",
                schema: "ukps",
                table: "organisation_audits");

            migrationBuilder.DropForeignKey(
                name: "fk_user_audits_organisations_organisation_id",
                schema: "ukps",
                table: "user_audits");

            migrationBuilder.DropIndex(
                name: "ix_user_audits_organisation_id",
                schema: "ukps",
                table: "user_audits");

            migrationBuilder.DropIndex(
                name: "ix_organisation_audits_registration_request_id",
                schema: "ukps",
                table: "organisation_audits");

            migrationBuilder.DropIndex(
                name: "ix_organisation_audits_terms_acceptance_id",
                schema: "ukps",
                table: "organisation_audits");

            migrationBuilder.DropColumn(
                name: "organisation_id",
                schema: "ukps",
                table: "user_audits");

            migrationBuilder.DropColumn(
                name: "registration_request_id",
                schema: "ukps",
                table: "organisation_audits");

            migrationBuilder.DropColumn(
                name: "terms_acceptance_id",
                schema: "ukps",
                table: "organisation_audits");
        }
    }
}
