using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class FileTags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Tags",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    NormalizedName = table.Column<string>(type: "text", nullable: false, collation: "C"),
                    Type = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tags", x => x.Id);
                    table.UniqueConstraint("AK_Tags_Id_Type", x => new { x.Id, x.Type });
                    table.CheckConstraint("CK_Tags_Type", "(\"Type\" IN ('Normal', 'Category'))");
                });

            migrationBuilder.CreateTable(
                name: "TagValues",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    Type = table.Column<string>(type: "text", nullable: false),
                    TagId = table.Column<Guid>(type: "uuid", nullable: false),
                    Value = table.Column<string>(type: "text", nullable: false, collation: "C")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TagValues", x => x.Id);
                    table.UniqueConstraint("AK_TagValues_TagId_Id", x => new { x.TagId, x.Id });
                    table.CheckConstraint("CK_TagValues_Type", "(\"Type\" = 'Category')");
                    table.ForeignKey(
                        name: "FK_TagValues_Tags_TagId_Type",
                        columns: x => new { x.TagId, x.Type },
                        principalTable: "Tags",
                        principalColumns: new[] { "Id", "Type" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FileTags",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    TagId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "text", nullable: false),
                    TagValueId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FileTags", x => x.Id);
                    table.CheckConstraint("CK_FileTags_Type", "(\"Type\" = 'Normal') = (\"TagValueId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_FileTags_Files_FileId",
                        column: x => x.FileId,
                        principalTable: "Files",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FileTags_TagValues_TagId_TagValueId",
                        columns: x => new { x.TagId, x.TagValueId },
                        principalTable: "TagValues",
                        principalColumns: new[] { "TagId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FileTags_Tags_TagId_Type",
                        columns: x => new { x.TagId, x.Type },
                        principalTable: "Tags",
                        principalColumns: new[] { "Id", "Type" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FileTags_FileId_TagId_TagValueId",
                table: "FileTags",
                columns: new[] { "FileId", "TagId", "TagValueId" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_FileTags_TagId_TagValueId",
                table: "FileTags",
                columns: new[] { "TagId", "TagValueId" });

            migrationBuilder.CreateIndex(
                name: "IX_FileTags_TagId_Type",
                table: "FileTags",
                columns: new[] { "TagId", "Type" });

            migrationBuilder.CreateIndex(
                name: "IX_Tags_NormalizedName",
                table: "Tags",
                column: "NormalizedName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TagValues_TagId_Type",
                table: "TagValues",
                columns: new[] { "TagId", "Type" });

            migrationBuilder.CreateIndex(
                name: "IX_TagValues_TagId_Value",
                table: "TagValues",
                columns: new[] { "TagId", "Value" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FileTags");

            migrationBuilder.DropTable(
                name: "TagValues");

            migrationBuilder.DropTable(
                name: "Tags");
        }
    }
}
