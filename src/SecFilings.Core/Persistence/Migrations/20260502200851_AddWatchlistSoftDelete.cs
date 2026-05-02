using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SecFilings.Core.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWatchlistSoftDelete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_WatchlistCompanies_Cik",
                table: "WatchlistCompanies");

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAtUtc",
                table: "WatchlistCompanies",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_WatchlistCompanies_Cik",
                table: "WatchlistCompanies",
                column: "Cik",
                unique: true,
                filter: "\"DeletedAtUtc\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_WatchlistCompanies_Cik",
                table: "WatchlistCompanies");

            migrationBuilder.DropColumn(
                name: "DeletedAtUtc",
                table: "WatchlistCompanies");

            migrationBuilder.CreateIndex(
                name: "IX_WatchlistCompanies_Cik",
                table: "WatchlistCompanies",
                column: "Cik",
                unique: true);
        }
    }
}
