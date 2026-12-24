using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class FileTaskLeases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AvailableAt",
                table: "FileTasks",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastError",
                table: "FileTasks",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LeaseId",
                table: "FileTasks",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Progress",
                table: "FileTasks",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RetryCount",
                table: "FileTasks",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_FileTasks_Type_AvailableAt_CreationTime_Id",
                table: "FileTasks",
                columns: new[] { "Type", "AvailableAt", "CreationTime", "Id" },
                filter: "\"Status\" IN ('Pending', 'Running')");

            migrationBuilder.CreateIndex(
                name: "IX_FileTasks_Type_FileId",
                table: "FileTasks",
                columns: new[] { "Type", "FileId" },
                unique: true,
                filter: "\"Type\" = 'UploadMerge' AND \"Status\" IN ('Pending', 'Running')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FileTasks_Type_AvailableAt_CreationTime_Id",
                table: "FileTasks");

            migrationBuilder.DropIndex(
                name: "IX_FileTasks_Type_FileId",
                table: "FileTasks");

            migrationBuilder.DropColumn(
                name: "AvailableAt",
                table: "FileTasks");

            migrationBuilder.DropColumn(
                name: "LastError",
                table: "FileTasks");

            migrationBuilder.DropColumn(
                name: "LeaseId",
                table: "FileTasks");

            migrationBuilder.DropColumn(
                name: "Progress",
                table: "FileTasks");

            migrationBuilder.DropColumn(
                name: "RetryCount",
                table: "FileTasks");
        }
    }
}
