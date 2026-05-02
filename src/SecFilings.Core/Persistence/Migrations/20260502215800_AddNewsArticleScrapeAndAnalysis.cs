using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SecFilings.Core.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNewsArticleScrapeAndAnalysis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ScrapeLastError",
                table: "CompanyNewsItems",
                type: "TEXT",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ScrapedAtUtc",
                table: "CompanyNewsItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ScrapedPlainText",
                table: "CompanyNewsItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "NewsAnalyses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CompanyNewsItemId = table.Column<int>(type: "INTEGER", nullable: false),
                    Lens = table.Column<int>(type: "INTEGER", nullable: false),
                    ResultText = table.Column<string>(type: "TEXT", nullable: false),
                    Model = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NewsAnalyses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NewsAnalyses_CompanyNewsItems_CompanyNewsItemId",
                        column: x => x.CompanyNewsItemId,
                        principalTable: "CompanyNewsItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "NewsAnalysisChatMessages",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CompanyNewsItemId = table.Column<int>(type: "INTEGER", nullable: false),
                    Lens = table.Column<int>(type: "INTEGER", nullable: false),
                    IsUser = table.Column<bool>(type: "INTEGER", nullable: false),
                    Content = table.Column<string>(type: "TEXT", nullable: false),
                    Model = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NewsAnalysisChatMessages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NewsAnalysisChatMessages_CompanyNewsItems_CompanyNewsItemId",
                        column: x => x.CompanyNewsItemId,
                        principalTable: "CompanyNewsItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NewsAnalyses_CompanyNewsItemId_CreatedAtUtc",
                table: "NewsAnalyses",
                columns: new[] { "CompanyNewsItemId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_NewsAnalysisChatMessages_CompanyNewsItemId_Lens_CreatedAtUtc",
                table: "NewsAnalysisChatMessages",
                columns: new[] { "CompanyNewsItemId", "Lens", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NewsAnalyses");

            migrationBuilder.DropTable(
                name: "NewsAnalysisChatMessages");

            migrationBuilder.DropColumn(
                name: "ScrapeLastError",
                table: "CompanyNewsItems");

            migrationBuilder.DropColumn(
                name: "ScrapedAtUtc",
                table: "CompanyNewsItems");

            migrationBuilder.DropColumn(
                name: "ScrapedPlainText",
                table: "CompanyNewsItems");
        }
    }
}
