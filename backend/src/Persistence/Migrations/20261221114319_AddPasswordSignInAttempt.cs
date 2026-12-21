using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace UKPS.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPasswordSignInAttempt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "password_sign_in_attempt",
                schema: "ukps",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    password_check_passed_at = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    mfa_completed_at = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    session_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_password_sign_in_attempt", x => x.id);
                    table.ForeignKey(
                        name: "fk_password_sign_in_attempt_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "ukps",
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_password_sign_in_attempt_user_id_session_hash",
                schema: "ukps",
                table: "password_sign_in_attempt",
                columns: new[] { "user_id", "session_hash" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "password_sign_in_attempt",
                schema: "ukps");
        }
    }
}
