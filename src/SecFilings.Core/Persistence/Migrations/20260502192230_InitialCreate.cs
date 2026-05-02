using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SecFilings.Core.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WatchlistCompanies",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Cik = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    Ticker = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WatchlistCompanies", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FilingRecords",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    WatchlistCompanyId = table.Column<int>(type: "INTEGER", nullable: false),
                    AccessionNumber = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    FilingDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    ReportDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    AcceptedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Form = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    PrimaryDocument = table.Column<string>(type: "TEXT", maxLength: 512, nullable: true),
                    PrimaryDocDescription = table.Column<string>(type: "TEXT", maxLength: 512, nullable: true),
                    ViewerUrl = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                    SyncedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FilingRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FilingRecords_WatchlistCompanies_WatchlistCompanyId",
                        column: x => x.WatchlistCompanyId,
                        principalTable: "WatchlistCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FilingRecords_WatchlistCompanyId_AccessionNumber",
                table: "FilingRecords",
                columns: new[] { "WatchlistCompanyId", "AccessionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WatchlistCompanies_Cik",
                table: "WatchlistCompanies",
                column: "Cik",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FilingRecords");

            migrationBuilder.DropTable(
                name: "WatchlistCompanies");
        }
    }
}
