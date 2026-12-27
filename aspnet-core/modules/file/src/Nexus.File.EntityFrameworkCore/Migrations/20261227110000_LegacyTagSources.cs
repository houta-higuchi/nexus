using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Nexus.File.EntityFrameworkCore.Migrations;

[DbContext(typeof(FileDbContext))]
[Migration("20261227110000_LegacyTagSources")]
public sealed class LegacyTagSources : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            LOCK TABLE "Tags", "FileTags" IN SHARE ROW EXCLUSIVE MODE;
            -- 已转空的合并可以完成收尾。仍待移除的源关联一旦回填，旧任务将无法转移它。
            DO $$ BEGIN
                IF EXISTS (SELECT FROM "Tags" t JOIN "FileTags" f ON t."Id" = f."TagId"
                           WHERE t."MergeSource" AND t."MergeTaskId" IS NOT NULL)
                THEN RAISE EXCEPTION 'Drain pending tag transfers before migration';
                END IF;
            END $$;
            CREATE TABLE "LegacyTagSources" (
                "FileTagId" uuid PRIMARY KEY,
                "FileId" uuid NOT NULL REFERENCES "Files" ("Id") ON DELETE CASCADE,
                "TagId" uuid NOT NULL,
                "TagValueId" uuid,
                "TagRevision" bigint NOT NULL,
                "MigratedAt" timestamptz NOT NULL DEFAULT transaction_timestamp(),
                "WithdrawnAt" timestamptz,
                "WithdrawnBy" uuid,
                CHECK (("WithdrawnAt" IS NULL) = ("WithdrawnBy" IS NULL))
            );
            INSERT INTO "LegacyTagSources" ("FileTagId", "FileId", "TagId", "TagValueId", "TagRevision")
            SELECT t."Id", t."FileId", t."TagId", t."TagValueId", f."TagRevision"
            FROM "FileTags" t JOIN "Files" f ON f."Id" = t."FileId";
            CREATE INDEX "IX_LegacyTagSources_FileId" ON "LegacyTagSources" ("FileId");

            CREATE INDEX "IX_LegacyTagSources_ActiveTag" ON "LegacyTagSources" ("TagId") WHERE "WithdrawnAt" IS NULL;

            CREATE FUNCTION protect_legacy_file_tag() RETURNS trigger LANGUAGE plpgsql AS $$
            DECLARE
                actor uuid := NULLIF(current_setting('file.actor', true), '');
            BEGIN
                IF NOT EXISTS (SELECT FROM "LegacyTagSources" WHERE "FileTagId" = OLD."Id" AND "WithdrawnAt" IS NULL)
                THEN
                    IF TG_OP = 'UPDATE' THEN RETURN NEW; END IF;
                    RETURN OLD;
                END IF;
                -- 文件物理删除由外键统一清理，不能伪造人工撤回。
                IF TG_OP = 'DELETE' AND NOT EXISTS (SELECT FROM "Files" WHERE "Id" = OLD."FileId")
                THEN RETURN OLD; END IF;
                IF TG_OP <> 'DELETE' OR actor IS NULL OR actor = '00000000-0000-0000-0000-000000000000'
                    OR current_setting('file.manual_tag_edit', true) IS DISTINCT FROM 'true'
                THEN RAISE EXCEPTION 'protected legacy file tag' USING ERRCODE = '23514'; END IF;
                UPDATE "LegacyTagSources" SET "WithdrawnAt" = clock_timestamp(), "WithdrawnBy" = actor
                    WHERE "FileTagId" = OLD."Id";
                RETURN OLD;
            END $$;
            CREATE TRIGGER protect_legacy_file_tag BEFORE UPDATE OR DELETE ON "FileTags"
                FOR EACH ROW EXECUTE FUNCTION protect_legacy_file_tag();
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        throw new NotSupportedException("回退须保留历史标签来源与撤回记录。");
    }
}
