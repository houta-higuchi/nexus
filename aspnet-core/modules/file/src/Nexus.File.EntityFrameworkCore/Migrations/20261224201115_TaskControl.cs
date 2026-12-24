using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class TaskControl : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 保留已部署的归档函数，仅更新删除任务的保护状态。
            migrationBuilder.Sql("""
                DO $migration$
                DECLARE original text := pg_get_functiondef('file_archive_replace(uuid,uuid,bigint,jsonb)'::regprocedure);
                BEGIN
                    original := replace(original, $old$"Progress" = 'DeleteDirectory'$old$, $new$"Progress" LIKE 'DeleteDirectory%'$new$);
                    EXECUTE replace(original, $old$"Status" IN ('Pending', 'Running')$old$, $new$"Status" IN ('Pending', 'Running', 'Paused', 'Failed')$new$);
                END $migration$;
                """);

            migrationBuilder.AddColumn<DateTime>(
                name: "FinishedAt",
                table: "FileTasks",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StartedAt",
                table: "FileTasks",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_FileTasks_CreationTime_Id",
                table: "FileTasks",
                columns: new[] { "CreationTime", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // 保留已部署的归档函数，仅更新删除任务的保护状态。
            migrationBuilder.Sql("""
                DO $migration$
                DECLARE original text := pg_get_functiondef('file_archive_replace(uuid,uuid,bigint,jsonb)'::regprocedure);
                BEGIN
                    original := replace(original, $old$"Progress" LIKE 'DeleteDirectory%'$old$, $new$"Progress" = 'DeleteDirectory'$new$);
                    EXECUTE replace(original, $old$"Status" IN ('Pending', 'Running', 'Paused', 'Failed')$old$, $new$"Status" IN ('Pending', 'Running')$new$);
                END $migration$;
                """);

            migrationBuilder.DropIndex(
                name: "IX_FileTasks_CreationTime_Id",
                table: "FileTasks");

            migrationBuilder.DropColumn(
                name: "FinishedAt",
                table: "FileTasks");

            migrationBuilder.DropColumn(
                name: "StartedAt",
                table: "FileTasks");
        }
    }
}
