using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClickStat.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveWordRecognitionFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsKnown",
                table: "WordStatistics");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsKnown",
                table: "WordStatistics",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }
    }
}
