using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class FileOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FileOperationLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: true),
                    Operation = table.Column<string>(type: "text", nullable: false),
                    RelatedId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FileOperationLogs", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FileOperationLogs_FileId_OccurredAt_Id",
                table: "FileOperationLogs",
                columns: new[] { "FileId", "OccurredAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FileOperationLogs_OccurredAt",
                table: "FileOperationLogs",
                column: "OccurredAt",
                filter: "\"Operation\" = 'Purged'");

            migrationBuilder.Sql("""
                CREATE FUNCTION file_log_change() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE
                    actor uuid := NULLIF(current_setting('file.actor', true), '');
                    origin uuid;
                    related uuid;
                    fid uuid;
                    event text;
                    label text;
                BEGIN
                    IF TG_TABLE_NAME = 'FileVersions' THEN
                        fid := NEW."FileId";
                        related := NEW."Id";
                        origin := NULLIF(current_setting('file.source', true), '');
                        event := CASE WHEN NEW."VersionNumber" = 1
                            THEN CASE WHEN origin IS NULL THEN 'Created' ELSE 'Copied' END
                            ELSE CASE WHEN origin IS NULL THEN 'Appended' ELSE 'VersionRestored' END END;
                    ELSIF TG_TABLE_NAME = 'Files' THEN
                        fid := OLD."Id";
                        IF TG_OP = 'DELETE' THEN event := 'Purged'; label := OLD."Name";
                        ELSIF OLD."IsDeleted" <> NEW."IsDeleted" THEN
                            event := CASE WHEN NEW."IsDeleted" THEN 'Deleted' ELSE 'Restored' END;
                        ELSIF OLD."Name" <> NEW."Name" THEN event := 'Renamed'; label := NEW."Name";
                        ELSE RETURN NULL;
                        END IF;
                    ELSIF TG_TABLE_NAME = 'FileTags' THEN
                        fid := COALESCE(NEW."FileId", OLD."FileId");
                        IF TG_OP = 'DELETE' AND NOT EXISTS (SELECT FROM "Files" WHERE "Id" = fid) THEN
                            RETURN NULL;
                        END IF;
                        related := COALESCE(NEW."TagId", OLD."TagId");
                        origin := COALESCE(NEW."TagValueId", OLD."TagValueId");
                        event := CASE WHEN TG_OP = 'INSERT' THEN 'TagAdded' ELSE 'TagRemoved' END;
                    ELSE
                        fid := COALESCE(NEW."FileId", OLD."FileId");
                        origin := COALESCE(NEW."RuleId", OLD."RuleId");
                        SELECT "DirectoryId" INTO related FROM "FileDirectories"
                        WHERE "Id" = COALESCE(NEW."FileDirectoryId", OLD."FileDirectoryId");
                        IF origin IS NULL THEN
                            event := CASE WHEN TG_OP = 'INSERT' THEN 'Linked' ELSE 'Unlinked' END;
                        ELSE
                            event := CASE WHEN TG_OP = 'DELETE' THEN 'Unarchived' ELSE 'Archived' END;
                        END IF;
                    END IF;
                    INSERT INTO "FileOperationLogs"
                        ("Id", "FileId", "OccurredAt", "ActorId", "Operation", "RelatedId", "SourceId", "Name")
                    VALUES (gen_random_uuid(), fid, clock_timestamp(), actor, event, related, origin, label);
                    RETURN NULL;
                END $$;

                -- 在目录关联被级联删除之前解除来源，此时日志仍能取到目录 ID。
                CREATE FUNCTION file_unlink_before_delete() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    DELETE FROM "FileDirectorySources" WHERE "FileDirectoryId" = OLD."Id";
                    RETURN OLD;
                END $$;
                CREATE TRIGGER file_unlink BEFORE DELETE ON "FileDirectories"
                    FOR EACH ROW EXECUTE FUNCTION file_unlink_before_delete();
                CREATE TRIGGER log_version AFTER INSERT ON "FileVersions"
                    FOR EACH ROW EXECUTE FUNCTION file_log_change();
                CREATE TRIGGER log_file AFTER UPDATE OF "Name", "IsDeleted" OR DELETE ON "Files"
                    FOR EACH ROW EXECUTE FUNCTION file_log_change();
                CREATE TRIGGER log_tag AFTER INSERT OR DELETE ON "FileTags"
                    FOR EACH ROW EXECUTE FUNCTION file_log_change();
                CREATE TRIGGER log_source AFTER INSERT OR DELETE ON "FileDirectorySources"
                    FOR EACH ROW EXECUTE FUNCTION file_log_change();
                CREATE TRIGGER log_path AFTER UPDATE OF "Path" ON "FileDirectorySources"
                    FOR EACH ROW WHEN (OLD."Path" IS DISTINCT FROM NEW."Path") EXECUTE FUNCTION file_log_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER log_path ON "FileDirectorySources";
                DROP TRIGGER log_source ON "FileDirectorySources";
                DROP TRIGGER log_tag ON "FileTags";
                DROP TRIGGER log_file ON "Files";
                DROP TRIGGER log_version ON "FileVersions";
                DROP TRIGGER file_unlink ON "FileDirectories";
                DROP FUNCTION file_unlink_before_delete();
                DROP FUNCTION file_log_change();
                """);
            migrationBuilder.DropTable(
                name: "FileOperationLogs");
        }
    }
}
