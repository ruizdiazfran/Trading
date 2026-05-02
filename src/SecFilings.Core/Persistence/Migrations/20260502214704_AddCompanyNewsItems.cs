using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SecFilings.Core.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyNewsItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CompanyNewsItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    WatchlistCompanyId = table.Column<int>(type: "INTEGER", nullable: false),
                    NewsDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                    Summary = table.Column<string>(type: "TEXT", maxLength: 4096, nullable: true),
                    Url = table.Column<string>(type: "TEXT", maxLength: 2048, nullable: false),
                    ApiSource = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    DedupKey = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    FetchedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanyNewsItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CompanyNewsItems_WatchlistCompanies_WatchlistCompanyId",
                        column: x => x.WatchlistCompanyId,
                        principalTable: "WatchlistCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CompanyNewsItems_WatchlistCompanyId_DedupKey",
                table: "CompanyNewsItems",
                columns: new[] { "WatchlistCompanyId", "DedupKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CompanyNewsItems");
        }
    }
}
