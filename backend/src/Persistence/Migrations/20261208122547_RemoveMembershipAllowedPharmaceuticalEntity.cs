using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UKPS.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveMembershipAllowedPharmaceuticalEntity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_user_org_membership_user_org_entity",
                schema: "ukps",
                table: "user_org_memberships");

            migrationBuilder.DropColumn(
                name: "allowed_pharmaceutical_entity",
                schema: "ukps",
                table: "user_org_memberships");

            migrationBuilder.CreateIndex(
                name: "ix_user_org_membership_user_org",
                schema: "ukps",
                table: "user_org_memberships",
                columns: new[] { "user_id", "organisation_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_user_org_membership_user_org",
                schema: "ukps",
                table: "user_org_memberships");

            migrationBuilder.AddColumn<int>(
                name: "allowed_pharmaceutical_entity",
                schema: "ukps",
                table: "user_org_memberships",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Memberships inherit their organisation's value.
            migrationBuilder.Sql(
                """
                UPDATE ukps.user_org_memberships m
                SET allowed_pharmaceutical_entity = o.allowed_pharmaceutical_entity
                FROM ukps.organisations o
                WHERE o.id = m.organisation_id;
                """);

            migrationBuilder.CreateIndex(
                name: "ix_user_org_membership_user_org_entity",
                schema: "ukps",
                table: "user_org_memberships",
                columns: new[] { "user_id", "organisation_id", "allowed_pharmaceutical_entity" },
                unique: true);
        }
    }
}
