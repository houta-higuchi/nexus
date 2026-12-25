using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class DeferBlockedArchive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
            ALTER FUNCTION file_archive_replace(uuid,uuid,bigint,jsonb) RENAME TO file_archive_replace_core;

            CREATE FUNCTION file_archive_replace(job uuid, fid uuid, tr bigint, plan jsonb)
            RETURNS void LANGUAGE plpgsql AS $$
            DECLARE
                rid uuid := plan->>'RuleId';
                rev bigint := plan->>'Revision';
            BEGIN
                PERFORM file_archive_replace_core(job, fid, tr, plan);
            EXCEPTION WHEN lock_not_available THEN
                -- 子事务已回滚该文件的目录及来源变更。普通归档仍走自身的有限重试。
                IF SQLERRM <> 'Directory deletion in progress' OR NOT EXISTS
                    (SELECT FROM "FileTasks" WHERE "Id" = job AND "Type" = 'Recalculate')
                THEN RAISE; END IF;

                INSERT INTO "ArchiveExceptions" ("RuleId","FileId","Revision","TagRevision","Error","TaskId")
                VALUES (rid, fid, rev, tr, 'Nexus.File:DirectoryDeleting', job)
                ON CONFLICT ("RuleId","FileId") DO UPDATE SET "Revision" = rev, "TagRevision" = tr,
                    "Error" = excluded."Error", "TaskId" = job;

                -- 仍持有文件行锁。重放未保存游标的批次时，复用该文件已排队的归档。
                INSERT INTO "FileTasks" ("Id","FileId","Type","Status","RetryCount","ManualRetries",
                    "CreationTime","ConcurrencyStamp","ExtraProperties")
                SELECT gen_random_uuid(), fid, 'Archive', 'Pending', 0, 0, clock_timestamp(), gen_random_uuid()::text, '{}'
                WHERE NOT EXISTS (SELECT FROM "FileTasks" WHERE "Type" = 'Archive' AND "FileId" = fid AND "Status" = 'Pending');
            END $$;
            """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
            DROP FUNCTION file_archive_replace(uuid,uuid,bigint,jsonb);
            ALTER FUNCTION file_archive_replace_core(uuid,uuid,bigint,jsonb) RENAME TO file_archive_replace;
            """);
        }
    }
}
