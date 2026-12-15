using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UKPS.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUserPasswordSession : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // PasswordVerified (1) was removed and SignedIn moved from 2 to 1.
            migrationBuilder.Sql(
                "UPDATE ukps.app_user SET password_sign_in_state = CASE password_sign_in_state WHEN 2 THEN 1 ELSE 0 END WHERE password_sign_in_state <> 0;");

            migrationBuilder.DropColumn(
                name: "password_verified_session_hash",
                schema: "ukps",
                table: "app_user");

            migrationBuilder.AddColumn<int>(
                name: "password_version",
                schema: "ukps",
                table: "app_user",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "user_password_session",
                schema: "ukps",
                columns: table => new
                {
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    session_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    password_version = table.Column<int>(type: "integer", nullable: false),
                    verified_at = table.Column<DateTime>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_password_session", x => new { x.user_id, x.session_hash });
                    table.ForeignKey(
                        name: "fk_user_password_session_app_user_user_id",
                        column: x => x.user_id,
                        principalSchema: "ukps",
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE ukps.app_user SET password_sign_in_state = 2 WHERE password_sign_in_state = 1;");

            migrationBuilder.DropTable(
                name: "user_password_session",
                schema: "ukps");

            migrationBuilder.DropColumn(
                name: "password_version",
                schema: "ukps",
                table: "app_user");

            migrationBuilder.AddColumn<string>(
                name: "password_verified_session_hash",
                schema: "ukps",
                table: "app_user",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);
        }
    }
}
