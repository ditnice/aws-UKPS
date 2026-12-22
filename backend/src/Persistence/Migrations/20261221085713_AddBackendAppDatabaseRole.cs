using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UKPS.Api.Persistence.Migrations
{
    /// <summary>
    /// Adds the least-privilege role the API connects as in AWS, signing in with IAM database
    /// authentication. Migrations and seeding still run as the master user (in the migrator
    /// Lambda), which owns the schema.
    /// </summary>
    public partial class AddBackendAppDatabaseRole : Migration
    {
        /// <summary>The role the API connects as. Terraform grants rds-db:connect on this name.</summary>
        internal const string AppRoleName = "ukps_backend_app";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A role belongs to the cluster, not to this database, so it survives a reseed
            // (which drops the database) and may already exist. Another database on the same
            // server can create it at the same moment, hence duplicate_object is ignored too.
            // rds_iam exists only on RDS: elsewhere the role is created but cannot sign in.
            migrationBuilder.Sql(
                $"""
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = '{AppRoleName}') THEN
                        CREATE ROLE {AppRoleName} LOGIN;
                    END IF;
                EXCEPTION
                    WHEN duplicate_object THEN NULL;
                END
                $$;

                DO $$
                BEGIN
                    IF EXISTS (SELECT FROM pg_roles WHERE rolname = 'rds_iam') THEN
                        GRANT rds_iam TO {AppRoleName};
                    END IF;
                END
                $$;
                """
            );

            // Grants live in this database, so a reseed removes them and replaying the
            // migrations puts them back. Default privileges cover objects that later migrations
            // create, as long as migrations keep running as the same (master) user as this one.
            migrationBuilder.Sql(
                $"""
                GRANT USAGE ON SCHEMA ukps TO {AppRoleName};
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA ukps TO {AppRoleName};
                GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA ukps TO {AppRoleName};
                GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA ukps TO {AppRoleName};

                ALTER DEFAULT PRIVILEGES IN SCHEMA ukps
                    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO {AppRoleName};
                ALTER DEFAULT PRIVILEGES IN SCHEMA ukps
                    GRANT USAGE, SELECT ON SEQUENCES TO {AppRoleName};
                ALTER DEFAULT PRIVILEGES IN SCHEMA ukps
                    GRANT EXECUTE ON FUNCTIONS TO {AppRoleName};
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The role itself is kept: it belongs to the cluster, and other databases on the
            // same server may still use it.
            migrationBuilder.Sql(
                $"""
                ALTER DEFAULT PRIVILEGES IN SCHEMA ukps
                    REVOKE EXECUTE ON FUNCTIONS FROM {AppRoleName};
                ALTER DEFAULT PRIVILEGES IN SCHEMA ukps
                    REVOKE USAGE, SELECT ON SEQUENCES FROM {AppRoleName};
                ALTER DEFAULT PRIVILEGES IN SCHEMA ukps
                    REVOKE SELECT, INSERT, UPDATE, DELETE ON TABLES FROM {AppRoleName};

                REVOKE EXECUTE ON ALL FUNCTIONS IN SCHEMA ukps FROM {AppRoleName};
                REVOKE USAGE, SELECT ON ALL SEQUENCES IN SCHEMA ukps FROM {AppRoleName};
                REVOKE SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA ukps FROM {AppRoleName};
                REVOKE USAGE ON SCHEMA ukps FROM {AppRoleName};
                """
            );
        }
    }
}
