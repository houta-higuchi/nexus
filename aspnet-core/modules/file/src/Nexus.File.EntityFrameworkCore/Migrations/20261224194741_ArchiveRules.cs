using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class ArchiveRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ArchiveRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    RootDirectoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Deleting = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArchiveRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ArchiveRules_Directories_RootDirectoryId",
                        column: x => x.RootDirectoryId,
                        principalTable: "Directories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ArchiveRuleItems",
                columns: table => new
                {
                    RuleId = table.Column<Guid>(type: "uuid", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    TagId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArchiveRuleItems", x => new { x.RuleId, x.SortOrder });
                    table.ForeignKey(
                        name: "FK_ArchiveRuleItems_ArchiveRules_RuleId",
                        column: x => x.RuleId,
                        principalTable: "ArchiveRules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ArchiveRuleItems_Tags_TagId",
                        column: x => x.TagId,
                        principalTable: "Tags",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveRuleItems_RuleId_TagId",
                table: "ArchiveRuleItems",
                columns: new[] { "RuleId", "TagId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveRuleItems_TagId",
                table: "ArchiveRuleItems",
                column: "TagId");

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveRules_RootDirectoryId",
                table: "ArchiveRules",
                column: "RootDirectoryId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ArchiveRuleItems");

            migrationBuilder.DropTable(
                name: "ArchiveRules");
        }
    }
}
