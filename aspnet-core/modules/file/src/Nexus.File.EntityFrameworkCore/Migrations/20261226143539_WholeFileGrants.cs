using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class WholeFileGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VersionGrants_FileId_VersionId_RoleId_OrganizationId_Purpose",
                table: "VersionGrants");

            migrationBuilder.AlterColumn<Guid>(
                name: "VersionId",
                table: "VersionGrants",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "Principal",
                table: "VersionGrants",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "user");

            migrationBuilder.AddColumn<string>(
                name: "VersionScope",
                table: "VersionGrants",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "fixed");

            migrationBuilder.Sql("""
                UPDATE "VersionGrants" SET "Principal" = 'index' WHERE "Purpose" = 'index';
                ALTER TABLE "VersionGrants" ALTER COLUMN "Principal" DROP DEFAULT,
                    ALTER COLUMN "VersionScope" DROP DEFAULT;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_VersionGrants_FileId_VersionScope_VersionId_Principal_RoleI~",
                table: "VersionGrants",
                columns: new[] { "FileId", "VersionScope", "VersionId", "Principal", "RoleId", "OrganizationId", "Purpose" },
                unique: true,
                filter: "\"RevokedAt\" IS NULL")
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM "VersionGrants"
                        WHERE "VersionScope" <> 'fixed' OR "Principal" NOT IN ('user','index')) THEN
                        RAISE EXCEPTION 'The previous schema cannot represent whole file or service grants.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropIndex(
                name: "IX_VersionGrants_FileId_VersionScope_VersionId_Principal_RoleI~",
                table: "VersionGrants");

            migrationBuilder.DropColumn(
                name: "Principal",
                table: "VersionGrants");

            migrationBuilder.DropColumn(
                name: "VersionScope",
                table: "VersionGrants");

            migrationBuilder.AlterColumn<Guid>(
                name: "VersionId",
                table: "VersionGrants",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_VersionGrants_FileId_VersionId_RoleId_OrganizationId_Purpose",
                table: "VersionGrants",
                columns: new[] { "FileId", "VersionId", "RoleId", "OrganizationId", "Purpose" },
                unique: true,
                filter: "\"RevokedAt\" IS NULL")
                .Annotation("Npgsql:NullsDistinct", false);
        }
    }
}
