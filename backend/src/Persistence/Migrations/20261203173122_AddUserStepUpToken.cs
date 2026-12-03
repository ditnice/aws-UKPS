using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UKPS.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUserStepUpToken : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "step_up_token_expires_at",
                schema: "ukps",
                table: "app_user",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "step_up_token_hash",
                schema: "ukps",
                table: "app_user",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "step_up_token_expires_at",
                schema: "ukps",
                table: "app_user");

            migrationBuilder.DropColumn(
                name: "step_up_token_hash",
                schema: "ukps",
                table: "app_user");
        }
    }
}
