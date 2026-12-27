using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class ScopedTagValues : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TagValues_TagId_Value",
                table: "TagValues");

            migrationBuilder.AddColumn<Guid>(
                name: "ScopeId",
                table: "TagValues",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TagValues_TagId_ScopeId_Value",
                table: "TagValues",
                columns: new[] { "TagId", "ScopeId", "Value" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.AddCheckConstraint(
                name: "CK_TagValues_ScopeId",
                table: "TagValues",
                sql: "(\"ScopeId\" <> '00000000-0000-0000-0000-000000000000'::uuid)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                LOCK TABLE "TagValues" IN ACCESS EXCLUSIVE MODE;
                DO $$ BEGIN
                    IF EXISTS (SELECT FROM "TagValues" WHERE "ScopeId" IS NOT NULL) THEN
                        RAISE EXCEPTION 'Scoped tag values require a matching backup';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropIndex(
                name: "IX_TagValues_TagId_ScopeId_Value",
                table: "TagValues");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TagValues_ScopeId",
                table: "TagValues");

            migrationBuilder.DropColumn(
                name: "ScopeId",
                table: "TagValues");

            migrationBuilder.CreateIndex(
                name: "IX_TagValues_TagId_Value",
                table: "TagValues",
                columns: new[] { "TagId", "Value" },
                unique: true);
        }
    }
}
