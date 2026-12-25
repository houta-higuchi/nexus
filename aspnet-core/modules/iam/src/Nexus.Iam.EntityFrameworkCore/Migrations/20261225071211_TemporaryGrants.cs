using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Iam.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class TemporaryGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ScopedRoleAssignments_UserId_OrganizationId_RoleId",
                table: "ScopedRoleAssignments");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EndsAt",
                table: "ScopedRoleAssignments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StartsAt",
                table: "ScopedRoleAssignments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ScopedRoleAssignments_UserId_OrganizationId_RoleId",
                table: "ScopedRoleAssignments",
                columns: new[] { "UserId", "OrganizationId", "RoleId" },
                unique: true,
                filter: "\"RevokedAt\" IS NULL AND \"EndsAt\" IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ScopedRole_Window",
                table: "ScopedRoleAssignments",
                sql: "(\"StartsAt\" IS NULL AND \"EndsAt\" IS NULL)\nOR (\"StartsAt\" IS NOT NULL AND \"EndsAt\" IS NOT NULL AND \"StartsAt\" < \"EndsAt\")");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ScopedRoleAssignments_UserId_OrganizationId_RoleId",
                table: "ScopedRoleAssignments");

            // Never turn a future or expired temporary grant into a permanent one on rollback.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM "ScopedRoleAssignments" WHERE "EndsAt" IS NOT NULL) THEN
                        RAISE EXCEPTION 'Archive temporary role assignments before reverting TemporaryGrants';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "CK_ScopedRole_Window",
                table: "ScopedRoleAssignments");

            migrationBuilder.DropColumn(
                name: "EndsAt",
                table: "ScopedRoleAssignments");

            migrationBuilder.DropColumn(
                name: "StartsAt",
                table: "ScopedRoleAssignments");

            migrationBuilder.CreateIndex(
                name: "IX_ScopedRoleAssignments_UserId_OrganizationId_RoleId",
                table: "ScopedRoleAssignments",
                columns: new[] { "UserId", "OrganizationId", "RoleId" },
                unique: true,
                filter: "\"RevokedAt\" IS NULL");
        }
    }
}
