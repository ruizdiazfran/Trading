using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SecFilings.Core.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUserOwnedEventsAndNewsSummary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "GeneratedSummaryAtUtc",
                table: "CompanyNewsItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GeneratedSummarySpanish",
                table: "CompanyNewsItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsUserOwned",
                table: "CompanyImportantDates",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "SourceUrl",
                table: "CompanyImportantDates",
                type: "TEXT",
                maxLength: 2048,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GeneratedSummaryAtUtc",
                table: "CompanyNewsItems");

            migrationBuilder.DropColumn(
                name: "GeneratedSummarySpanish",
                table: "CompanyNewsItems");

            migrationBuilder.DropColumn(
                name: "IsUserOwned",
                table: "CompanyImportantDates");

            migrationBuilder.DropColumn(
                name: "SourceUrl",
                table: "CompanyImportantDates");
        }
    }
}
