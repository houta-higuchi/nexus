using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Nexus.File.EntityFrameworkCore.Migrations;

[DbContext(typeof(FileDbContext))]
[Migration("20261227030000_RetiredVersions")]
public sealed class RetiredVersions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE retired_file_version (
                tenant text NOT NULL, file_id uuid NOT NULL, version_id uuid PRIMARY KEY
            );
            CREATE INDEX retired_files ON retired_file_version (file_id);
            CREATE FUNCTION prevent_retired_id_reuse() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF (TG_TABLE_NAME = 'Files' AND EXISTS (SELECT FROM retired_file_version WHERE file_id = NEW."Id"))
                  OR (TG_TABLE_NAME = 'FileVersions' AND EXISTS (SELECT FROM retired_file_version WHERE version_id = NEW."Id"))
                THEN RAISE EXCEPTION 'retired identifier'; END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER keep_file_ids AFTER INSERT OR UPDATE OF "Id" ON "Files"
                FOR EACH ROW EXECUTE FUNCTION prevent_retired_id_reuse();
            CREATE TRIGGER keep_version_ids AFTER INSERT OR UPDATE OF "Id" ON "FileVersions"
                FOR EACH ROW EXECUTE FUNCTION prevent_retired_id_reuse();
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        throw new NotSupportedException("回退必须保留永久删除凭据及标识保护。");
    }
}
