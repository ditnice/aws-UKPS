using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UKPS.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSetupTokenConsumptionState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "consumption_state",
                schema: "ukps",
                table: "user_onboarding_records",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Records consumed before this column existed must be marked Consumed (2),
            // otherwise the claim query would treat them as Unused.
            migrationBuilder.Sql(
                """
                UPDATE ukps.user_onboarding_records
                SET consumption_state = 2
                WHERE consumed_at IS NOT NULL;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "consumption_state",
                schema: "ukps",
                table: "user_onboarding_records");
        }
    }
}
