using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UKPS.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AllowSupersedingPendingRegistrationRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_organisation_registration_request_status_matches_decision",
                schema: "ukps",
                table: "organisation_registration_requests");

            migrationBuilder.AddCheckConstraint(
                name: "ck_organisation_registration_request_status_matches_decision",
                schema: "ukps",
                table: "organisation_registration_requests",
                sql: "(status = 0 AND approved_at IS NULL AND rejected_at IS NULL)\nOR (status = 1 AND approved_at IS NOT NULL)\nOR (status = 2 AND approved_at IS NULL AND rejected_at IS NOT NULL)\nOR (status = 3 AND approved_at IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_organisation_registration_request_status_matches_decision",
                schema: "ukps",
                table: "organisation_registration_requests");

            migrationBuilder.AddCheckConstraint(
                name: "ck_organisation_registration_request_status_matches_decision",
                schema: "ukps",
                table: "organisation_registration_requests",
                sql: "(status = 0 AND approved_at IS NULL AND rejected_at IS NULL)\nOR (status = 1 AND approved_at IS NOT NULL)\nOR (status IN (2, 3) AND approved_at IS NULL AND rejected_at IS NOT NULL)");
        }
    }
}
