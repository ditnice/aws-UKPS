using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UKPS.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUserPendingPasswordChange : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "verified_at",
                schema: "ukps",
                table: "user_password_session",
                newName: "check_started_at");

            migrationBuilder.AddColumn<DateTime>(
                name: "password_changed_at",
                schema: "ukps",
                table: "app_user",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "user_pending_password_change",
                schema: "ukps",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_pending_password_change", x => x.id);
                    table.ForeignKey(
                        name: "fk_user_pending_password_change_app_user_user_id",
                        column: x => x.user_id,
                        principalSchema: "ukps",
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_user_pending_password_change_user_id",
                schema: "ukps",
                table: "user_pending_password_change",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "user_pending_password_change",
                schema: "ukps");

            migrationBuilder.DropColumn(
                name: "password_changed_at",
                schema: "ukps",
                table: "app_user");

            migrationBuilder.RenameColumn(
                name: "check_started_at",
                schema: "ukps",
                table: "user_password_session",
                newName: "verified_at");
        }
    }
}
