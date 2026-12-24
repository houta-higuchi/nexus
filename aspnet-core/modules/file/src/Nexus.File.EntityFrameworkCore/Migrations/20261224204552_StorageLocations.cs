using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class StorageLocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BoundLocation",
                table: "StorageInstances",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "StorageInstances",
                type: "text",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "StorageInstances",
                keyColumn: "Id",
                keyValue: new Guid("019e3b68-62a1-7890-a231-123456789abc"),
                columns: new[] { "BoundLocation", "Name" },
                values: new object[] { null, null });

            migrationBuilder.CreateIndex(
                name: "IX_StorageInstances_BoundLocation",
                table: "StorageInstances",
                column: "BoundLocation",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_StorageInstances_BoundLocation",
                table: "StorageInstances");

            migrationBuilder.DropColumn(
                name: "BoundLocation",
                table: "StorageInstances");

            migrationBuilder.DropColumn(
                name: "Name",
                table: "StorageInstances");
        }
    }
}
