using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace UKPS.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrganisationRegistrationRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "registration_request_id",
                schema: "ukps",
                table: "terms_acceptances",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "signed_name",
                schema: "ukps",
                table: "terms_acceptances",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "organisation_registration_requests",
                schema: "ukps",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    organisation_id = table.Column<int>(type: "integer", nullable: false),
                    champion_full_name = table.Column<string>(type: "text", nullable: false),
                    champion_email = table.Column<string>(type: "text", nullable: false),
                    champion_telephone = table.Column<string>(type: "text", nullable: false),
                    signatory_name = table.Column<string>(type: "text", nullable: false),
                    signatory_email = table.Column<string>(type: "text", nullable: false),
                    signatory_job_title = table.Column<string>(type: "text", nullable: false),
                    approved_at = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    approved_by_user_id = table.Column<int>(type: "integer", nullable: true),
                    rejected_at = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    rejected_by_user_id = table.Column<int>(type: "integer", nullable: true),
                    rejection_reason = table.Column<string>(type: "text", nullable: true),
                    resulting_champion_user_id = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_organisation_registration_requests", x => x.id);
                    table.CheckConstraint("ck_organisation_registration_request_approved_at_rejected_at", "approved_at IS NULL OR rejected_at IS NULL");
                    table.ForeignKey(
                        name: "fk_organisation_registration_requests_organisations_organisati",
                        column: x => x.organisation_id,
                        principalSchema: "ukps",
                        principalTable: "organisations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_organisation_registration_requests_users_approved_by_user_id",
                        column: x => x.approved_by_user_id,
                        principalSchema: "ukps",
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_organisation_registration_requests_users_rejected_by_user_id",
                        column: x => x.rejected_by_user_id,
                        principalSchema: "ukps",
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_organisation_registration_requests_users_resulting_champion",
                        column: x => x.resulting_champion_user_id,
                        principalSchema: "ukps",
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_terms_acceptances_registration_request_id",
                schema: "ukps",
                table: "terms_acceptances",
                column: "registration_request_id");

            migrationBuilder.CreateIndex(
                name: "ix_organisation_registration_requests_approved_by_user_id",
                schema: "ukps",
                table: "organisation_registration_requests",
                column: "approved_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_organisation_registration_requests_organisation_id",
                schema: "ukps",
                table: "organisation_registration_requests",
                column: "organisation_id");

            migrationBuilder.CreateIndex(
                name: "ix_organisation_registration_requests_rejected_by_user_id",
                schema: "ukps",
                table: "organisation_registration_requests",
                column: "rejected_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_organisation_registration_requests_resulting_champion_user_",
                schema: "ukps",
                table: "organisation_registration_requests",
                column: "resulting_champion_user_id");

            migrationBuilder.AddForeignKey(
                name: "fk_terms_acceptances_organisation_registration_requests_regist",
                schema: "ukps",
                table: "terms_acceptances",
                column: "registration_request_id",
                principalSchema: "ukps",
                principalTable: "organisation_registration_requests",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_terms_acceptances_organisation_registration_requests_regist",
                schema: "ukps",
                table: "terms_acceptances");

            migrationBuilder.DropTable(
                name: "organisation_registration_requests",
                schema: "ukps");

            migrationBuilder.DropIndex(
                name: "ix_terms_acceptances_registration_request_id",
                schema: "ukps",
                table: "terms_acceptances");

            migrationBuilder.DropColumn(
                name: "registration_request_id",
                schema: "ukps",
                table: "terms_acceptances");

            migrationBuilder.DropColumn(
                name: "signed_name",
                schema: "ukps",
                table: "terms_acceptances");
        }
    }
}
