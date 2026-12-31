using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Iam.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class RowPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RowPolicies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Application = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Condition = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RowPolicies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RowPolicies_Applications_Application",
                        column: x => x.Application,
                        principalTable: "Applications",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RowPolicies_Application_Name",
                table: "RowPolicies",
                columns: new[] { "Application", "Name" },
                unique: true);

            migrationBuilder.Sql("""
                CREATE TRIGGER auth_change AFTER INSERT OR UPDATE OR DELETE ON "RowPolicies"
                    FOR EACH ROW EXECUTE FUNCTION iam_authorization_change('DataPolicyChanged', 'Id');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RowPolicies");
        }
    }
}
