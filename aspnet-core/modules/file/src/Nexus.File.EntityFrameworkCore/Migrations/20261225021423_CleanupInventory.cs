using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class CleanupInventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "InventoryCursor",
                table: "StorageInstances",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ManuallyConfigured",
                table: "Directories",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // 旧库没有人工调整标记。对升级时已脱离维护、来源无法核实的旧目录保守保留。
            migrationBuilder.Sql("""
                UPDATE "Directories" d SET "ManuallyConfigured" = true
                WHERE "CreationSource" = 'ArchiveRule' AND NOT EXISTS
                    (SELECT FROM "ArchiveRuleDirectories" WHERE "DirectoryId" = d."Id");
                """);

            migrationBuilder.UpdateData(
                table: "StorageInstances",
                keyColumn: "Id",
                keyValue: new Guid("019e3b68-62a1-7890-a231-123456789abc"),
                column: "InventoryCursor",
                value: null);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "InventoryCursor",
                table: "StorageInstances");

            migrationBuilder.DropColumn(
                name: "ManuallyConfigured",
                table: "Directories");
        }
    }
}
