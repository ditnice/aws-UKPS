using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UKPS.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUserPasswordSignIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "user_password_sign_in",
                schema: "ukps",
                columns: table => new
                {
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    password_set_at = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    first_sign_in_at = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    last_sign_in_at = table.Column<DateTime>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_password_sign_in", x => x.user_id);
                    table.ForeignKey(
                        name: "fk_user_password_sign_in_app_user_user_id",
                        column: x => x.user_id,
                        principalSchema: "ukps",
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            // When existing passwords were set is unknown; any user who has signed in counts.
            migrationBuilder.Sql(
                """
                INSERT INTO ukps.user_password_sign_in (user_id, first_sign_in_at, last_sign_in_at)
                SELECT id, last_active, last_active FROM ukps.app_user WHERE last_active IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "user_password_sign_in",
                schema: "ukps");
        }
    }
}
