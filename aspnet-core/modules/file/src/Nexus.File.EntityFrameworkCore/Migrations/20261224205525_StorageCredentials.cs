using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class StorageCredentials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ProtectedCredentials",
                table: "StorageInstances",
                type: "text",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "StorageInstances",
                keyColumn: "Id",
                keyValue: new Guid("019e3b68-62a1-7890-a231-123456789abc"),
                column: "ProtectedCredentials",
                value: null);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ProtectedCredentials",
                table: "StorageInstances");
        }
    }
}
