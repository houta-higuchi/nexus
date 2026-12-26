using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Nexus.File.EntityFrameworkCore.Migrations;

[DbContext(typeof(FileDbContext))]
[Migration("20261226154501_SourceNotifications")]
public sealed class SourceNotifications : Migration
{
    // One isolated catalog per database. No subscription is provisioned by migration.
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE source_subscription (
              scope uuid PRIMARY KEY, tenant text NOT NULL, client text NOT NULL,
              revision bigint NOT NULL DEFAULT 0 CHECK (revision BETWEEN 0 AND 9007199254740991),
              enabled boolean NOT NULL DEFAULT false
            );
            CREATE TABLE source_notice (
              id uuid PRIMARY KEY DEFAULT gen_random_uuid(), scope uuid NOT NULL REFERENCES source_subscription,
              tenant text NOT NULL, client text NOT NULL, kind text NOT NULL, revision bigint NOT NULL,
              UNIQUE (scope, revision)
            );
            CREATE FUNCTION file_source_changed() RETURNS trigger LANGUAGE plpgsql AS $$
            DECLARE change text := TG_ARGV[0];
            BEGIN
              IF TG_TABLE_NAME = 'Files' THEN
                IF TG_OP = 'INSERT' THEN change := 'create';
                ELSIF TG_OP = 'DELETE' THEN change := 'delete';
                ELSIF NEW."IsDeleted" <> OLD."IsDeleted" THEN
                  change := CASE WHEN NEW."IsDeleted" THEN 'delete' ELSE 'restore' END;
                ELSIF NEW."CurrentVersionId" <> OLD."CurrentVersionId" THEN change := 'version';
                ELSIF NEW."Name" <> OLD."Name" THEN change := 'rename';
                ELSE RETURN NULL;
                END IF;
              END IF;
              WITH changed AS (
                UPDATE source_subscription SET revision = revision + 1 WHERE enabled
                RETURNING scope, tenant, client, revision
              )
              INSERT INTO source_notice (scope,tenant,client,kind,revision)
              SELECT scope,tenant,client,change,revision FROM changed;
              RETURN NULL;
            END $$;
            CREATE TRIGGER source_files AFTER INSERT OR UPDATE OR DELETE ON "Files"
              FOR EACH ROW EXECUTE FUNCTION file_source_changed('create');
            CREATE TRIGGER source_versions AFTER DELETE OR UPDATE OF "ContentType" ON "FileVersions"
              FOR EACH ROW EXECUTE FUNCTION file_source_changed('version');
            CREATE TRIGGER source_tags AFTER INSERT OR UPDATE OR DELETE ON "FileTags"
              FOR EACH ROW EXECUTE FUNCTION file_source_changed('tags');
            CREATE TRIGGER source_directories AFTER INSERT OR UPDATE OR DELETE ON "FileDirectories"
              FOR EACH ROW EXECUTE FUNCTION file_source_changed('directory');
            CREATE TRIGGER source_subtrees AFTER INSERT OR UPDATE OR DELETE ON "Directories"
              FOR EACH ROW EXECUTE FUNCTION file_source_changed('subtree');
            CREATE TRIGGER source_permissions AFTER INSERT OR UPDATE OR DELETE ON "VersionGrants"
              FOR EACH ROW EXECUTE FUNCTION file_source_changed('permission');
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $$ BEGIN
              IF EXISTS(SELECT FROM source_notice) OR EXISTS(SELECT FROM source_subscription WHERE enabled) THEN
                RAISE EXCEPTION 'Drain source notices and retire subscriptions first';
              END IF;
            END $$;
            DROP FUNCTION file_source_changed() CASCADE;
            DROP TABLE source_notice, source_subscription;
            """);
    }
}
