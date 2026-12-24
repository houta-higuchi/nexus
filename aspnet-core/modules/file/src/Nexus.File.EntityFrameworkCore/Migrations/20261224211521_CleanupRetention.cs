using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class CleanupRetention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Cleaned",
                table: "UploadSessions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_UploadSessions_ExpiresAt_Id",
                table: "UploadSessions",
                columns: new[] { "ExpiresAt", "Id" },
                filter: "NOT \"Cleaned\"");

            migrationBuilder.CreateIndex(
                name: "IX_FileTasks_FinishedAt",
                table: "FileTasks",
                column: "FinishedAt",
                filter: "\"FinishedAt\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_UploadSessions_ExpiresAt_Id",
                table: "UploadSessions");

            migrationBuilder.DropIndex(
                name: "IX_FileTasks_FinishedAt",
                table: "FileTasks");

            migrationBuilder.DropColumn(
                name: "Cleaned",
                table: "UploadSessions");
        }
    }
}
