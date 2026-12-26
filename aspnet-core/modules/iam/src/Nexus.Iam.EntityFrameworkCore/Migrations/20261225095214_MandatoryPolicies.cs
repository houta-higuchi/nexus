using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Iam.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class MandatoryPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MandatoryPolicies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Application = table.Column<string>(type: "text", nullable: false),
                    Module = table.Column<string>(type: "text", nullable: false),
                    Resource = table.Column<string>(type: "text", nullable: false),
                    Executor = table.Column<string>(type: "text", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    MaximumLevel = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MandatoryPolicies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MandatoryPolicies_Applications_Application",
                        column: x => x.Application,
                        principalTable: "Applications",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MandatoryPolicies_Application_Module_Resource",
                table: "MandatoryPolicies",
                columns: new[] { "Application", "Module", "Resource" },
                unique: true);

            migrationBuilder.Sql("""
                CREATE TRIGGER auth_change AFTER INSERT OR UPDATE OR DELETE ON "MandatoryPolicies"
                    FOR EACH ROW EXECUTE FUNCTION iam_authorization_change('DataPolicyChanged', 'Id');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MandatoryPolicies");
        }
    }
}
