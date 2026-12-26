using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Iam.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class ScopedRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ScopedRoleAssignments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    GrantedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    GrantedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScopedRoleAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ScopedRoleAssignments_AbpRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "AbpRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ScopedRoleAssignments_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ScopedRoleAssignments_UserMemberships_UserId",
                        column: x => x.UserId,
                        principalTable: "UserMemberships",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ScopedRoleAssignments_OrganizationId",
                table: "ScopedRoleAssignments",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_ScopedRoleAssignments_RoleId",
                table: "ScopedRoleAssignments",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_ScopedRoleAssignments_UserId_OrganizationId_RoleId",
                table: "ScopedRoleAssignments",
                columns: new[] { "UserId", "OrganizationId", "RoleId" },
                unique: true,
                filter: "\"RevokedAt\" IS NULL");

            migrationBuilder.Sql("""
                CREATE TRIGGER auth_change AFTER INSERT OR UPDATE OR DELETE ON "ScopedRoleAssignments"
                    FOR EACH ROW EXECUTE FUNCTION iam_authorization_change('UserAuthorizationChanged', 'UserId');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ScopedRoleAssignments");
        }
    }
}
