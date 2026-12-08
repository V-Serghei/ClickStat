using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClickStat.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveLegacyKeyBigrams : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "KeyBigrams");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "KeyBigrams",
                columns: table => new
                {
                    Pair = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    Count = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KeyBigrams", x => x.Pair);
                });
        }
    }
}
