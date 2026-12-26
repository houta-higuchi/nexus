using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Iam.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class PermissionManifests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PermissionManifests",
                columns: table => new
                {
                    Application = table.Column<string>(type: "text", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Module = table.Column<string>(type: "text", nullable: false),
                    ModuleVersion = table.Column<string>(type: "text", nullable: false),
                    Content = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PermissionManifests", x => new { x.Application, x.Revision });
                    table.ForeignKey(
                        name: "FK_PermissionManifests_Applications_Application",
                        column: x => x.Application,
                        principalTable: "Applications",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PermissionManifests_Application_Module_ModuleVersion",
                table: "PermissionManifests",
                columns: new[] { "Application", "Module", "ModuleVersion" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PermissionManifests");
        }
    }
}
