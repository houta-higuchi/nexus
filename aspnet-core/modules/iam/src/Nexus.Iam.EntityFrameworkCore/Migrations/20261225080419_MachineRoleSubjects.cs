using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Iam.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class MachineRoleSubjects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string[]>(
                name: "MachineSubjects",
                table: "RoleFeatures",
                type: "text[]",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MachineSubjects",
                table: "RoleFeatures");
        }
    }
}
