using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class VersionDescription : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "FileVersions",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Description",
                table: "FileVersions");
        }
    }
}
