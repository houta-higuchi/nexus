using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.File.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class BatchFiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ManualRetries",
                table: "FileTasks",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Payload",
                table: "FileTasks",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TaskFailures",
                columns: table => new
                {
                    TaskId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    Error = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskFailures", x => new { x.TaskId, x.FileId });
                    table.ForeignKey(
                        name: "FK_TaskFailures_FileTasks_TaskId",
                        column: x => x.TaskId,
                        principalTable: "FileTasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TaskFailures");

            migrationBuilder.DropColumn(
                name: "ManualRetries",
                table: "FileTasks");

            migrationBuilder.DropColumn(
                name: "Payload",
                table: "FileTasks");
        }
    }
}
