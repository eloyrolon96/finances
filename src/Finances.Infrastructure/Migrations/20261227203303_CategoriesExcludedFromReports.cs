using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Finances.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CategoriesExcludedFromReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "excluded_from_reports",
                table: "categories",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // The initial category for moving money between own accounts, for people who already have it.
            migrationBuilder.Sql("UPDATE categories SET excluded_from_reports = TRUE WHERE name_key = 'TRANSFERS'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "excluded_from_reports",
                table: "categories");
        }
    }
}
