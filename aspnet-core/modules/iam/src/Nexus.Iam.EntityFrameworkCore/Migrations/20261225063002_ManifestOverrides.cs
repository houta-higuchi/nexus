using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Iam.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class ManifestOverrides : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PermissionManifests_Application_Module_ModuleVersion",
                table: "PermissionManifests");

            migrationBuilder.AddColumn<bool>(
                name: "Administrative",
                table: "PermissionManifests",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Overrides",
                table: "PermissionManifests",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string[]>(
                name: "Retired",
                table: "PermissionManifests",
                type: "text[]",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PermissionManifests_Application_Module_ModuleVersion",
                table: "PermissionManifests",
                columns: new[] { "Application", "Module", "ModuleVersion" },
                unique: true,
                filter: "\"Administrative\" = FALSE");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PermissionManifests_Application_Module_ModuleVersion",
                table: "PermissionManifests");

            migrationBuilder.DropColumn(
                name: "Administrative",
                table: "PermissionManifests");

            migrationBuilder.DropColumn(
                name: "Overrides",
                table: "PermissionManifests");

            migrationBuilder.DropColumn(
                name: "Retired",
                table: "PermissionManifests");

            migrationBuilder.CreateIndex(
                name: "IX_PermissionManifests_Application_Module_ModuleVersion",
                table: "PermissionManifests",
                columns: new[] { "Application", "Module", "ModuleVersion" },
                unique: true);
        }
    }
}
