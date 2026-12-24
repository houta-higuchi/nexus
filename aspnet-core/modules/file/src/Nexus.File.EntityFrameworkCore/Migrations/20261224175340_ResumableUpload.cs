using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class ResumableUpload : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExpectedSha256",
                table: "UploadSessions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ExpiresAt",
                table: "UploadSessions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MergedSha256",
                table: "UploadSessions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "MultipartSize",
                table: "UploadSessions",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Result",
                table: "UploadSessions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ObjectKey",
                table: "UploadParts",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_UploadSessions_Status_ExpiresAt",
                table: "UploadSessions",
                columns: new[] { "Status", "ExpiresAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_UploadSessions_Status_ExpiresAt",
                table: "UploadSessions");

            migrationBuilder.DropColumn(
                name: "ExpectedSha256",
                table: "UploadSessions");

            migrationBuilder.DropColumn(
                name: "ExpiresAt",
                table: "UploadSessions");

            migrationBuilder.DropColumn(
                name: "MergedSha256",
                table: "UploadSessions");

            migrationBuilder.DropColumn(
                name: "MultipartSize",
                table: "UploadSessions");

            migrationBuilder.DropColumn(
                name: "Result",
                table: "UploadSessions");

            migrationBuilder.DropColumn(
                name: "ObjectKey",
                table: "UploadParts");
        }
    }
}
