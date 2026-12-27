using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class SchemeVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "CurrentRevision",
                table: "SchemeDrafts",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "SelectionRevision",
                table: "SchemeDrafts",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "SchemeTrials",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SchemeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    Filename = table.Column<string>(type: "text", nullable: false),
                    MaterialRevision = table.Column<long>(type: "bigint", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: false),
                    Fields = table.Column<string>(type: "jsonb", nullable: false),
                    CandidateCount = table.Column<int>(type: "integer", nullable: false),
                    RejectedCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchemeTrials", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SchemeTrials_SchemeDrafts_SchemeId",
                        column: x => x.SchemeId,
                        principalTable: "SchemeDrafts",
                        principalColumn: "SchemeId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SchemeVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SchemeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    PublishedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    PublishedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchemeVersions", x => x.Id);
                    table.UniqueConstraint("AK_SchemeVersions_SchemeId_Revision", x => new { x.SchemeId, x.Revision });
                    table.ForeignKey(
                        name: "FK_SchemeVersions_SchemeDrafts_SchemeId",
                        column: x => x.SchemeId,
                        principalTable: "SchemeDrafts",
                        principalColumn: "SchemeId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SchemeDrafts_SchemeId_CurrentRevision",
                table: "SchemeDrafts",
                columns: new[] { "SchemeId", "CurrentRevision" });

            migrationBuilder.CreateIndex(
                name: "IX_SchemeTrials_SchemeId",
                table: "SchemeTrials",
                column: "SchemeId");

            migrationBuilder.AddForeignKey(
                name: "FK_SchemeDrafts_SchemeVersions_SchemeId_CurrentRevision",
                table: "SchemeDrafts",
                columns: new[] { "SchemeId", "CurrentRevision" },
                principalTable: "SchemeVersions",
                principalColumns: new[] { "SchemeId", "Revision" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SchemeDrafts_SchemeVersions_SchemeId_CurrentRevision",
                table: "SchemeDrafts");

            migrationBuilder.DropTable(
                name: "SchemeTrials");

            migrationBuilder.DropTable(
                name: "SchemeVersions");

            migrationBuilder.DropIndex(
                name: "IX_SchemeDrafts_SchemeId_CurrentRevision",
                table: "SchemeDrafts");

            migrationBuilder.DropColumn(
                name: "CurrentRevision",
                table: "SchemeDrafts");

            migrationBuilder.DropColumn(
                name: "SelectionRevision",
                table: "SchemeDrafts");
        }
    }
}
