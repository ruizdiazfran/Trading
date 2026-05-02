using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SecFilings.Core.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGridEntryFavorites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsFavorite",
                table: "FilingRecords",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsFavorite",
                table: "CompanyNewsItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsFavorite",
                table: "CompanyImportantDates",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsFavorite",
                table: "FilingRecords");

            migrationBuilder.DropColumn(
                name: "IsFavorite",
                table: "CompanyNewsItems");

            migrationBuilder.DropColumn(
                name: "IsFavorite",
                table: "CompanyImportantDates");
        }
    }
}
