using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class RecycleFiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid[]>(
                name: "ManualDirectories",
                table: "Files",
                type: "uuid[]",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Deleting",
                table: "Blobs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "UnreferencedAt",
                table: "Blobs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Files_DeletionTime_Id",
                table: "Files",
                columns: new[] { "DeletionTime", "Id" },
                filter: "\"IsDeleted\"");

            migrationBuilder.CreateIndex(
                name: "IX_Blobs_UnreferencedAt",
                table: "Blobs",
                column: "UnreferencedAt",
                filter: "\"UnreferencedAt\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Files_DeletionTime_Id",
                table: "Files");

            migrationBuilder.DropIndex(
                name: "IX_Blobs_UnreferencedAt",
                table: "Blobs");

            migrationBuilder.DropColumn(
                name: "ManualDirectories",
                table: "Files");

            migrationBuilder.DropColumn(
                name: "Deleting",
                table: "Blobs");

            migrationBuilder.DropColumn(
                name: "UnreferencedAt",
                table: "Blobs");
        }
    }
}
