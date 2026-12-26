using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Iam.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class AuthorizationFreshness : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TABLE iam_authorization_versions (
                    kind text NOT NULL,
                    object_id text NOT NULL,
                    version bigint NOT NULL DEFAULT 1,
                    event_id uuid NOT NULL DEFAULT gen_random_uuid(),
                    pending_at timestamptz,
                    PRIMARY KEY (kind, object_id)
                );

                CREATE INDEX ix_iam_authorization_pending ON iam_authorization_versions(pending_at)
                    WHERE pending_at IS NOT NULL;

                -- Existing rows need a unique initial generation after an upgrade or a rollback/reinstall.
                INSERT INTO iam_authorization_versions(kind, object_id)
                    SELECT 'UserAuthorizationChanged', "Id"::text FROM "AbpUsers"
                    UNION SELECT 'RoleChanged', "Name" FROM "AbpRoles"
                    UNION SELECT 'ApiPermissionChanged', "Code" FROM "Applications";

                CREATE FUNCTION iam_authorization_change() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE
                    previous_id text := to_jsonb(OLD) ->> TG_ARGV[1];
                    current_id text := to_jsonb(NEW) ->> TG_ARGV[1];
                BEGIN
                    INSERT INTO iam_authorization_versions AS v (kind, object_id, pending_at)
                    SELECT DISTINCT TG_ARGV[0], id, statement_timestamp()
                    FROM unnest(ARRAY[previous_id, current_id]) id WHERE id IS NOT NULL
                    ON CONFLICT (kind, object_id) DO UPDATE
                       SET version = v.version + 1, event_id = gen_random_uuid(), pending_at = EXCLUDED.pending_at;
                    RETURN NULL;
                END;
                $$;

                CREATE TRIGGER auth_change AFTER INSERT OR UPDATE OR DELETE ON "AbpUserRoles"
                    FOR EACH ROW EXECUTE FUNCTION iam_authorization_change('UserAuthorizationChanged', 'UserId');
                CREATE TRIGGER auth_change AFTER INSERT OR DELETE ON "AbpUsers"
                    FOR EACH ROW EXECUTE FUNCTION iam_authorization_change('UserAuthorizationChanged', 'Id');
                CREATE TRIGGER auth_status AFTER UPDATE ON "AbpUsers"
                    FOR EACH ROW WHEN (OLD."IsActive" <> NEW."IsActive" OR OLD."IsDeleted" <> NEW."IsDeleted")
                    EXECUTE FUNCTION iam_authorization_change('UserAuthorizationChanged', 'Id');
                CREATE TRIGGER auth_change AFTER INSERT OR UPDATE OR DELETE ON "AbpRoles"
                    FOR EACH ROW EXECUTE FUNCTION iam_authorization_change('RoleChanged', 'Name');
                CREATE TRIGGER auth_change AFTER INSERT OR UPDATE OR DELETE ON "AbpPermissionGrants"
                    FOR EACH ROW EXECUTE FUNCTION iam_authorization_change('RoleChanged', 'ProviderKey');
                CREATE TRIGGER auth_change AFTER INSERT OR UPDATE OR DELETE ON "Applications"
                    FOR EACH ROW EXECUTE FUNCTION iam_authorization_change('ApiPermissionChanged', 'Code');
                CREATE TRIGGER auth_change AFTER INSERT OR UPDATE OR DELETE ON "PermissionManifests"
                    FOR EACH ROW EXECUTE FUNCTION iam_authorization_change('ApiPermissionChanged', 'Application');
                CREATE TRIGGER auth_change AFTER INSERT OR UPDATE OR DELETE ON "UserMemberships"
                    FOR EACH ROW EXECUTE FUNCTION iam_authorization_change('UserAuthorizationChanged', 'UserId');
                CREATE TRIGGER auth_change AFTER INSERT OR UPDATE OR DELETE ON "Organizations"
                    FOR EACH ROW EXECUTE FUNCTION iam_authorization_change('OrganizationChanged', 'Id');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER auth_change ON "Organizations";
                DROP TRIGGER auth_change ON "UserMemberships";
                DROP TRIGGER auth_change ON "PermissionManifests";
                DROP TRIGGER auth_change ON "Applications";
                DROP TRIGGER auth_change ON "AbpPermissionGrants";
                DROP TRIGGER auth_change ON "AbpRoles";
                DROP TRIGGER auth_status ON "AbpUsers";
                DROP TRIGGER auth_change ON "AbpUsers";
                DROP TRIGGER auth_change ON "AbpUserRoles";
                DROP FUNCTION iam_authorization_change();
                DROP TABLE iam_authorization_versions;
                """);
        }
    }
}
