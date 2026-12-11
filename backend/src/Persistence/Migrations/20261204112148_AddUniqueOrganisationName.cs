using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UKPS.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueOrganisationName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
            CREATE FUNCTION ukps.normalise_organisation_name(text) RETURNS text
                LANGUAGE sql IMMUTABLE PARALLEL SAFE
                AS $$ SELECT lower(btrim($1)) $$;
            """);

            migrationBuilder.AddColumn<string>(
                name: "normalised_organisation_name",
                schema: "ukps",
                table: "organisations",
                type: "text",
                nullable: false,
                computedColumnSql: "ukps.normalise_organisation_name(organisation_name)",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "ix_organisations_normalised_organisation_name",
                schema: "ukps",
                table: "organisations",
                column: "normalised_organisation_name",
                unique: true,
                filter: "status NOT IN (0, 3)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_organisations_normalised_organisation_name",
                schema: "ukps",
                table: "organisations");

            migrationBuilder.DropColumn(
                name: "normalised_organisation_name",
                schema: "ukps",
                table: "organisations");

            migrationBuilder.Sql("DROP FUNCTION ukps.normalise_organisation_name(text);");
        }
    }
}
