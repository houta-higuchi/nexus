using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class DirectorySources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FileDirectories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    DirectoryId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FileDirectories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FileDirectories_Directories_DirectoryId",
                        column: x => x.DirectoryId,
                        principalTable: "Directories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FileDirectories_Files_FileId",
                        column: x => x.FileId,
                        principalTable: "Files",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FileDirectorySources",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FileDirectoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceType = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FileDirectorySources", x => x.Id);
                    table.CheckConstraint("CK_FileDirectorySources_Source", "(\"RuleId\" IS NULL AND \"SourceType\" = 'Manual') OR (\"RuleId\" IS NOT NULL AND \"SourceType\" = 'ArchiveRule')");
                    table.ForeignKey(
                        name: "FK_FileDirectorySources_FileDirectories_FileDirectoryId",
                        column: x => x.FileDirectoryId,
                        principalTable: "FileDirectories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FileDirectories_DirectoryId_FileId",
                table: "FileDirectories",
                columns: new[] { "DirectoryId", "FileId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FileDirectories_FileId",
                table: "FileDirectories",
                column: "FileId");

            migrationBuilder.CreateIndex(
                name: "IX_FileDirectorySources_FileDirectoryId_RuleId",
                table: "FileDirectorySources",
                columns: new[] { "FileDirectoryId", "RuleId" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_FileDirectorySources_RuleId",
                table: "FileDirectorySources",
                column: "RuleId",
                filter: "\"RuleId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FileDirectorySources");

            migrationBuilder.DropTable(
                name: "FileDirectories");
        }
    }
}
