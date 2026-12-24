using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class ArchiveSources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FileDirectorySources_RuleId",
                table: "FileDirectorySources");

            migrationBuilder.AddColumn<Guid>(
                name: "FileId",
                table: "FileDirectorySources",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid[]>(
                name: "Path",
                table: "FileDirectorySources",
                type: "uuid[]",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ArchiveExceptions",
                columns: table => new
                {
                    RuleId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    TagRevision = table.Column<long>(type: "bigint", nullable: false),
                    Error = table.Column<string>(type: "text", nullable: false),
                    TaskId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArchiveExceptions", x => new { x.RuleId, x.FileId });
                    table.ForeignKey(
                        name: "FK_ArchiveExceptions_ArchiveRules_RuleId",
                        column: x => x.RuleId,
                        principalTable: "ArchiveRules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ArchiveExceptions_Files_FileId",
                        column: x => x.FileId,
                        principalTable: "Files",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ArchiveRuleDirectories",
                columns: table => new
                {
                    RuleId = table.Column<Guid>(type: "uuid", nullable: false),
                    DirectoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Uses = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArchiveRuleDirectories", x => new { x.RuleId, x.DirectoryId });
                    table.ForeignKey(
                        name: "FK_ArchiveRuleDirectories_ArchiveRules_RuleId",
                        column: x => x.RuleId,
                        principalTable: "ArchiveRules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ArchiveRuleDirectories_Directories_DirectoryId",
                        column: x => x.DirectoryId,
                        principalTable: "Directories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FileTags_TagId_FileId",
                table: "FileTags",
                columns: new[] { "TagId", "FileId" });

            migrationBuilder.CreateIndex(
                name: "IX_FileDirectorySources_RuleId_FileId",
                table: "FileDirectorySources",
                columns: new[] { "RuleId", "FileId" },
                filter: "\"RuleId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveExceptions_FileId",
                table: "ArchiveExceptions",
                column: "FileId");

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveRuleDirectories_DirectoryId",
                table: "ArchiveRuleDirectories",
                column: "DirectoryId");

            migrationBuilder.AddForeignKey(
                name: "FK_FileDirectorySources_ArchiveRules_RuleId",
                table: "FileDirectorySources",
                column: "RuleId",
                principalTable: "ArchiveRules",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
            -- 路径中的每个非根节点均受维护。来源被级联删除时也须释放对应计数。
            CREATE FUNCTION file_archive_usage() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP <> 'INSERT' AND OLD."Path" IS NOT NULL THEN
                    UPDATE "ArchiveRuleDirectories" SET "Uses" = "Uses" - 1
                    WHERE "RuleId" = OLD."RuleId" AND "DirectoryId" = ANY(OLD."Path");
                    DELETE FROM "ArchiveRuleDirectories" WHERE "RuleId" = OLD."RuleId"
                        AND "DirectoryId" = ANY(OLD."Path") AND "Uses" = 0;
                END IF;
                IF TG_OP <> 'DELETE' AND NEW."Path" IS NOT NULL THEN
                    INSERT INTO "ArchiveRuleDirectories" ("RuleId", "DirectoryId", "Uses")
                    SELECT NEW."RuleId", unnest(NEW."Path"), 1
                    ON CONFLICT ("RuleId", "DirectoryId") DO UPDATE
                        SET "Uses" = "ArchiveRuleDirectories"."Uses" + 1;
                END IF;
                RETURN NULL;
            END $$;

            CREATE TRIGGER archive_usage AFTER INSERT OR UPDATE OF "Path" OR DELETE ON "FileDirectorySources"
                FOR EACH ROW EXECUTE FUNCTION file_archive_usage();

            -- 按规则替换文件来源。文件行已锁定，同一文件上的手动和自动来源串行修改。
            CREATE FUNCTION file_archive_replace(job uuid, fid uuid, tr bigint, plan jsonb)
            RETURNS void LANGUAGE plpgsql AS $$
            DECLARE
                rid uuid := plan->>'RuleId';
                rev bigint := plan->>'Revision';
                problem text := plan->'Match'->>'Error';
                root uuid;
                parent uuid;
                node uuid;
                link uuid;
                path jsonb;
                segment text;
                nodes uuid[];
                targets uuid[] := '{}';
            BEGIN
                SELECT "RootDirectoryId" INTO root FROM "ArchiveRules"
                WHERE "Id" = rid AND "Revision" = rev AND ("IsEnabled" OR "Deleting") FOR SHARE;
                IF NOT FOUND THEN RETURN; END IF;

                FOR path IN SELECT jsonb_array_elements(plan->'Match'->'Paths') LOOP
                    parent := root;
                    nodes := '{}';
                    FOR segment IN SELECT jsonb_array_elements_text(path) LOOP
                        SELECT "Id" INTO node FROM "Directories" WHERE "ParentId" = parent AND "Name" = segment;
                        IF NOT FOUND THEN
                            INSERT INTO "Directories" ("Id", "ParentId", "Name", "CreationSource", "CreationTime")
                            VALUES (gen_random_uuid(), parent, segment, 'ArchiveRule', clock_timestamp())
                            ON CONFLICT ("ParentId", "Name") DO NOTHING RETURNING "Id" INTO node;
                            IF NOT FOUND THEN
                                SELECT "Id" INTO STRICT node FROM "Directories" WHERE "ParentId" = parent AND "Name" = segment;
                            END IF;
                        END IF;
                        parent := node;
                        nodes := array_append(nodes, node);
                    END LOOP;

                    -- 大型子树删除已排队时不可复用其中的节点。待批量删除完毕再重建。
                    IF EXISTS (SELECT FROM "FileTasks" WHERE "Type" = 'BatchFiles' AND "Progress" = 'DeleteDirectory'
                               AND "Status" IN ('Pending', 'Running') AND "FileId" = ANY(nodes)) THEN
                        RAISE EXCEPTION 'Directory deletion in progress' USING ERRCODE = '55P03';
                    END IF;
                    SELECT "Id" INTO link FROM "FileDirectories" WHERE "FileId" = fid AND "DirectoryId" = parent;
                    IF NOT FOUND THEN
                        link := gen_random_uuid();
                        INSERT INTO "FileDirectories" ("Id", "FileId", "DirectoryId") VALUES (link, fid, parent);
                    END IF;
                    targets := array_append(targets, link);
                    INSERT INTO "FileDirectorySources" ("Id", "FileDirectoryId", "SourceType", "RuleId", "FileId", "Path")
                    VALUES (gen_random_uuid(), link, 'ArchiveRule', rid, fid, nodes)
                    ON CONFLICT ("FileDirectoryId", "RuleId") DO UPDATE SET "Path" = excluded."Path"
                    WHERE "FileDirectorySources"."Path" IS DISTINCT FROM excluded."Path";
                END LOOP;

                FOR link IN DELETE FROM "FileDirectorySources" WHERE "RuleId" = rid AND "FileId" = fid
                    AND "FileDirectoryId" <> ALL(targets) RETURNING "FileDirectoryId"
                LOOP
                    DELETE FROM "FileDirectories" WHERE "Id" = link
                        AND NOT EXISTS (SELECT FROM "FileDirectorySources" WHERE "FileDirectoryId" = link);
                END LOOP;

                IF problem IS NULL THEN
                    DELETE FROM "ArchiveExceptions" WHERE "RuleId" = rid AND "FileId" = fid;
                ELSE
                    INSERT INTO "ArchiveExceptions" ("RuleId", "FileId", "Revision", "TagRevision", "Error", "TaskId")
                    VALUES (rid, fid, rev, tr, problem, job)
                    ON CONFLICT ("RuleId", "FileId") DO UPDATE SET "Revision" = rev, "TagRevision" = tr,
                        "Error" = problem, "TaskId" = job;
                END IF;
            END $$;

            -- 每页一次往返。只有在目标文件全部来源写入后仍持有有效租约才提交该文件。
            CREATE PROCEDURE file_archive_batch(job uuid, lease uuid, batch jsonb) LANGUAGE plpgsql AS $$
            DECLARE
                item jsonb;
                plan jsonb;
                fid uuid;
                tr bigint;
            BEGIN
                FOR item IN SELECT jsonb_array_elements(batch) LOOP
                    fid := item->0->>'FileId';
                    tr := item->0->>'TagRevision';
                    PERFORM pg_advisory_xact_lock_shared(7107, 1);
                    PERFORM FROM "Files" WHERE "Id" = fid AND "TagRevision" = tr AND NOT "IsDeleted" FOR UPDATE;
                    IF FOUND THEN
                        FOR plan IN SELECT jsonb_array_elements(item) LOOP
                            PERFORM file_archive_replace(job, fid, tr, plan);
                        END LOOP;
                    END IF;
                    PERFORM FROM "FileTasks" WHERE "Id" = job AND "Status" = 'Running' AND "LeaseId" = lease
                        AND "AvailableAt" > clock_timestamp() FOR SHARE;
                    IF NOT FOUND THEN RAISE EXCEPTION 'Archive lease lost'; END IF;
                    COMMIT;
                END LOOP;
            END $$;
            """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP PROCEDURE file_archive_batch(uuid, uuid, jsonb);
                DROP FUNCTION file_archive_replace(uuid, uuid, bigint, jsonb);
                DROP TRIGGER archive_usage ON "FileDirectorySources";
                DROP FUNCTION file_archive_usage();
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_FileDirectorySources_ArchiveRules_RuleId",
                table: "FileDirectorySources");

            migrationBuilder.DropTable(
                name: "ArchiveExceptions");

            migrationBuilder.DropTable(
                name: "ArchiveRuleDirectories");

            migrationBuilder.DropIndex(
                name: "IX_FileTags_TagId_FileId",
                table: "FileTags");

            migrationBuilder.DropIndex(
                name: "IX_FileDirectorySources_RuleId_FileId",
                table: "FileDirectorySources");

            migrationBuilder.DropColumn(
                name: "FileId",
                table: "FileDirectorySources");

            migrationBuilder.DropColumn(
                name: "Path",
                table: "FileDirectorySources");

            migrationBuilder.CreateIndex(
                name: "IX_FileDirectorySources_RuleId",
                table: "FileDirectorySources",
                column: "RuleId",
                filter: "\"RuleId\" IS NOT NULL");
        }
    }
}
