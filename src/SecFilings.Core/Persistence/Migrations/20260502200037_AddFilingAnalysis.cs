using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SecFilings.Core.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFilingAnalysis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FilingAnalyses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    FilingRecordId = table.Column<int>(type: "INTEGER", nullable: false),
                    Lens = table.Column<int>(type: "INTEGER", nullable: false),
                    ResultText = table.Column<string>(type: "TEXT", nullable: false),
                    Model = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FilingAnalyses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FilingAnalyses_FilingRecords_FilingRecordId",
                        column: x => x.FilingRecordId,
                        principalTable: "FilingRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FilingAnalyses_FilingRecordId_CreatedAtUtc",
                table: "FilingAnalyses",
                columns: new[] { "FilingRecordId", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FilingAnalyses");
        }
    }
}
