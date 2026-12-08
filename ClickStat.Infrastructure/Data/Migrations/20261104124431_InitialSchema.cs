using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClickStat.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AchievementChallenges",
                columns: table => new
                {
                    Id = table.Column<string>(type: "TEXT", nullable: false),
                    BaselineCount = table.Column<long>(type: "INTEGER", nullable: false),
                    StartedAt = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AchievementChallenges", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AchievementUnlocks",
                columns: table => new
                {
                    Id = table.Column<string>(type: "TEXT", nullable: false),
                    UnlockedAt = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AchievementUnlocks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AppUsageStatistics",
                columns: table => new
                {
                    ExeName = table.Column<string>(type: "TEXT", maxLength: 260, nullable: false),
                    AppName = table.Column<string>(type: "TEXT", nullable: false),
                    KeyCount = table.Column<int>(type: "INTEGER", nullable: false),
                    ClickCount = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppUsageStatistics", x => x.ExeName);
                });

            migrationBuilder.CreateTable(
                name: "CursorHeatmapCells",
                columns: table => new
                {
                    LayoutKey = table.Column<string>(type: "TEXT", nullable: false),
                    CellId = table.Column<int>(type: "INTEGER", nullable: false),
                    Seconds = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 0L),
                    Visits = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 0L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CursorHeatmapCells", x => new { x.LayoutKey, x.CellId });
                });

            migrationBuilder.CreateTable(
                name: "GamepadButtonStatistics",
                columns: table => new
                {
                    DeviceId = table.Column<string>(type: "TEXT", nullable: false),
                    ButtonName = table.Column<string>(type: "TEXT", nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT", nullable: false),
                    DeviceType = table.Column<int>(type: "INTEGER", nullable: false),
                    Count = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 0L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GamepadButtonStatistics", x => new { x.DeviceId, x.ButtonName });
                });

            migrationBuilder.CreateTable(
                name: "GamepadDeviceStatistics",
                columns: table => new
                {
                    DeviceId = table.Column<string>(type: "TEXT", nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT", nullable: false),
                    DeviceType = table.Column<int>(type: "INTEGER", nullable: false),
                    TotalStickMoves = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 0L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GamepadDeviceStatistics", x => x.DeviceId);
                });

            migrationBuilder.CreateTable(
                name: "HourlyActivities",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    DayOfWeek = table.Column<int>(type: "INTEGER", nullable: false),
                    Hour = table.Column<int>(type: "INTEGER", nullable: false),
                    Count = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HourlyActivities", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "InputTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Title = table.Column<string>(type: "TEXT", nullable: false),
                    Text = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InputTemplates", x => x.Id);
                });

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

            migrationBuilder.CreateTable(
                name: "KeyStatistics",
                columns: table => new
                {
                    KeyCode = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    KeyName = table.Column<string>(type: "TEXT", nullable: false),
                    Count = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KeyStatistics", x => x.KeyCode);
                });

            migrationBuilder.CreateTable(
                name: "KeyStatisticsForTheDay",
                columns: table => new
                {
                    DayId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Date = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ClickCount = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KeyStatisticsForTheDay", x => x.DayId);
                });

            migrationBuilder.CreateTable(
                name: "MouseClickCells",
                columns: table => new
                {
                    CellId = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    GridX = table.Column<int>(type: "INTEGER", nullable: false),
                    GridY = table.Column<int>(type: "INTEGER", nullable: false),
                    Count = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MouseClickCells", x => x.CellId);
                });

            migrationBuilder.CreateTable(
                name: "MouseDistances",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    TotalUnits = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MouseDistances", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MouseScrollStatistics",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ScrollUpNotches = table.Column<long>(type: "INTEGER", nullable: false),
                    ScrollDownNotches = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MouseScrollStatistics", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MouseStatistics",
                columns: table => new
                {
                    ButtonCode = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ButtonName = table.Column<string>(type: "TEXT", nullable: false),
                    Count = table.Column<long>(type: "INTEGER", nullable: false),
                    IsRegistered = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MouseStatistics", x => x.ButtonCode);
                });

            migrationBuilder.CreateTable(
                name: "TypingTrainingResults",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Language = table.Column<string>(type: "TEXT", nullable: false),
                    TextLength = table.Column<int>(type: "INTEGER", nullable: false),
                    CorrectChars = table.Column<int>(type: "INTEGER", nullable: false),
                    Errors = table.Column<int>(type: "INTEGER", nullable: false),
                    Accuracy = table.Column<double>(type: "REAL", nullable: false),
                    Cpm = table.Column<double>(type: "REAL", nullable: false),
                    Wpm = table.Column<double>(type: "REAL", nullable: false),
                    DurationSeconds = table.Column<int>(type: "INTEGER", nullable: false),
                    CompletedAt = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TypingTrainingResults", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "WordStatistics",
                columns: table => new
                {
                    Word = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    LanguageCode = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false, defaultValue: "UND"),
                    Count = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 0),
                    LastTyped = table.Column<DateTime>(type: "TEXT", nullable: false, defaultValueSql: "''"),
                    IsKnown = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WordStatistics", x => new { x.Word, x.LanguageCode });
                });

            migrationBuilder.CreateIndex(
                name: "IX_InputTemplates_CreatedAt",
                table: "InputTemplates",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_TypingTrainingResults_CompletedAt",
                table: "TypingTrainingResults",
                column: "CompletedAt");

            migrationBuilder.CreateIndex(
                name: "IX_TypingTrainingResults_Language",
                table: "TypingTrainingResults",
                column: "Language");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AchievementChallenges");

            migrationBuilder.DropTable(
                name: "AchievementUnlocks");

            migrationBuilder.DropTable(
                name: "AppUsageStatistics");

            migrationBuilder.DropTable(
                name: "CursorHeatmapCells");

            migrationBuilder.DropTable(
                name: "GamepadButtonStatistics");

            migrationBuilder.DropTable(
                name: "GamepadDeviceStatistics");

            migrationBuilder.DropTable(
                name: "HourlyActivities");

            migrationBuilder.DropTable(
                name: "InputTemplates");

            migrationBuilder.DropTable(
                name: "KeyBigrams");

            migrationBuilder.DropTable(
                name: "KeyStatistics");

            migrationBuilder.DropTable(
                name: "KeyStatisticsForTheDay");

            migrationBuilder.DropTable(
                name: "MouseClickCells");

            migrationBuilder.DropTable(
                name: "MouseDistances");

            migrationBuilder.DropTable(
                name: "MouseScrollStatistics");

            migrationBuilder.DropTable(
                name: "MouseStatistics");

            migrationBuilder.DropTable(
                name: "TypingTrainingResults");

            migrationBuilder.DropTable(
                name: "WordStatistics");
        }
    }
}
