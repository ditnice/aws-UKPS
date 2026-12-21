using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Shouldly;
using UKPS.Api.Tests.Utilities.Fixtures;

namespace UKPS.Api.Tests.Persistence;

[Collection(DatabaseCollection.Name)]
public sealed class BackendAppDatabaseRoleMigrationTests(PostgresFixture fixture)
    : DatabaseTestBase(fixture)
{
    private const string AppRole = "ukps_backend_app";
    private const string MigrationBeforeAppRole =
        "20261217110303_EmailTemplatesCatalogueAndAuditColumns";

    // Also covers tables from later migrations, through the default privileges: a table the
    // app cannot use shows up here.
    [Fact]
    public async Task AppRole_CanReadAndWriteEveryTable()
    {
        List<string> tablesWithoutAccess = await TablesWithoutAppRoleAccess(
            TestContext.Current.CancellationToken
        );

        tablesWithoutAccess.ShouldBeEmpty();
    }

    [Fact]
    public async Task AppRole_CannotChangeTheSchema()
    {
        bool canCreate = await Context
            .Database.SqlQuery<bool>(
                $"SELECT has_schema_privilege({AppRole}, 'ukps', 'CREATE') AS \"Value\""
            )
            .SingleAsync(TestContext.Current.CancellationToken);

        canCreate.ShouldBeFalse();
    }

    // The role outlives a reseed, which drops the database, so Up must cope with it existing.
    [Fact]
    public async Task Up_ShouldSucceed_WhenRoleAlreadyExists()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        IMigrator migrator = Context.GetService<IMigrator>();

        await migrator.MigrateAsync(MigrationBeforeAppRole, ct);
        try
        {
            (await TablesWithoutAppRoleAccess(ct)).ShouldNotBeEmpty();
        }
        finally
        {
            await migrator.MigrateAsync(cancellationToken: ct);
        }

        (await TablesWithoutAppRoleAccess(ct)).ShouldBeEmpty();
    }

    // has_table_privilege is true if any one listed privilege is held, hence one call each.
    private Task<List<string>> TablesWithoutAppRoleAccess(CancellationToken ct) =>
        Context
            .Database.SqlQuery<string>(
                $"""
                SELECT c.relname AS "Value"
                FROM pg_class c
                JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = 'ukps'
                  AND c.relkind IN ('r', 'p')
                  AND NOT (
                      has_table_privilege({AppRole}, c.oid, 'SELECT')
                      AND has_table_privilege({AppRole}, c.oid, 'INSERT')
                      AND has_table_privilege({AppRole}, c.oid, 'UPDATE')
                      AND has_table_privilege({AppRole}, c.oid, 'DELETE')
                  )
                """
            )
            .ToListAsync(ct);
}
