using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Iam.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class MachineFactory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OrganizationId",
                table: "Machines",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Machines_OrganizationId",
                table: "Machines",
                column: "OrganizationId");

            migrationBuilder.AddForeignKey(
                name: "FK_Machines_Organizations_OrganizationId",
                table: "Machines",
                column: "OrganizationId",
                principalTable: "Organizations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Machines_Organizations_OrganizationId",
                table: "Machines");

            migrationBuilder.DropIndex(
                name: "IX_Machines_OrganizationId",
                table: "Machines");

            migrationBuilder.DropColumn(
                name: "OrganizationId",
                table: "Machines");
        }
    }
}
