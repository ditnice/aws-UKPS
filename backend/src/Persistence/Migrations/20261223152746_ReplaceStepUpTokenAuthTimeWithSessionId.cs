using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UKPS.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReplaceStepUpTokenAuthTimeWithSessionId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "session_authenticated_at",
                schema: "ukps",
                table: "user_step_up_token");

            migrationBuilder.AddColumn<string>(
                name: "session_id",
                schema: "ukps",
                table: "user_step_up_token",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "session_id",
                schema: "ukps",
                table: "user_step_up_token");

            migrationBuilder.AddColumn<DateTime>(
                name: "session_authenticated_at",
                schema: "ukps",
                table: "user_step_up_token",
                type: "timestamptz",
                nullable: true);
        }
    }
}
