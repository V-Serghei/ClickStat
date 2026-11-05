using ClickStat.Infrastructure.Data;
using ClickStat.Infrastructure.Data.Context;
using ClickStat.Infrastructure.Data.Model;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ClickStat.Tests;

public sealed class DatabaseInitializerTests : IDisposable
{
    private const string InitialMigration = "20261104124431_InitialSchema";
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(), $"ClickStat-migrations-{Guid.NewGuid():N}");
    private string DbPath => Path.Combine(_directory, "key_statistics.db");

    public DatabaseInitializerTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public async Task FirstRun_AppliesAllMigrations_AndCreatesCurrentSchema()
    {
        var result = await DatabaseInitializer.InitializeAsync(DbPath);

        await using var db = new DataContext(DbPath);
        var expected = db.Database.GetMigrations().ToArray();
        Assert.Equal(expected, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
        Assert.Equal(expected.Length, result.AppliedMigrations);
        Assert.Null(result.BackupPath);

        // Include tables previously created manually by different processors.
        Assert.True(await TableExistsAsync(db, "CursorHeatmapCells"));
        Assert.True(await TableExistsAsync(db, "AchievementUnlocks"));
        Assert.True(await TableExistsAsync(db, "AchievementChallenges"));
        Assert.True(await TableExistsAsync(db, "GamepadButtonStatistics"));
        Assert.True(await TableExistsAsync(db, "GamepadDeviceStatistics"));
        Assert.True(await TableExistsAsync(db, "TypingTrainingResults"));
        Assert.False(await TableExistsAsync(db, "KeyBigrams"));
        Assert.Empty(await db.WordStatistics.ToListAsync());
    }

    [Fact]
    public async Task RemoveWordRecognitionFlag_PreservesWordsAndCounts()
    {
        await using (var previous = new DataContext(DbPath))
        {
            await previous.GetService<IMigrator>().MigrateAsync("20261104130337_RemoveLegacyKeyBigrams");
            await previous.Database.ExecuteSqlRawAsync("""
                INSERT INTO WordStatistics (Word, LanguageCode, Count, LastTyped, IsKnown)
                VALUES ('hello', 'EN', 15, '2026-11-04 12:00:00', 1);
                """);
        }

        var result = await DatabaseInitializer.InitializeAsync(DbPath);

        Assert.Equal(1, result.AppliedMigrations);
        Assert.NotNull(result.BackupPath);
        await using var current = new DataContext(DbPath);
        var word = Assert.Single(await current.WordStatistics.ToListAsync());
        Assert.Equal("hello", word.Word);
        Assert.Equal("EN", word.LanguageCode);
        Assert.Equal(15, word.Count);
        Assert.Equal(new DateTime(2026, 11, 4, 12, 0, 0), word.LastTyped);

        await current.Database.OpenConnectionAsync();
        using var query = current.Database.GetDbConnection().CreateCommand();
        query.CommandText = "SELECT COUNT(*) FROM pragma_table_info('WordStatistics') WHERE name = 'IsKnown'";
        Assert.Equal(0L, Convert.ToInt64(await query.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task RepeatedRun_PreservesData_AndDoesNotCreateAnotherBackup()
    {
        await DatabaseInitializer.InitializeAsync(DbPath);
        await using (var db = new DataContext(DbPath))
        {
            db.WordStatistics.Add(new WordStatistics
            {
                Word = "hello", LanguageCode = "EN", Count = 8, LastTyped = DateTime.Now
            });
            await db.SaveChangesAsync();
        }

        var result = await DatabaseInitializer.InitializeAsync(DbPath);

        Assert.Equal(0, result.AppliedMigrations);
        Assert.Null(result.BackupPath);
        Assert.False(Directory.Exists(Path.Combine(_directory, "backups")));
        await using var check = new DataContext(DbPath);
        Assert.Equal(8, Assert.Single(await check.WordStatistics.ToListAsync()).Count);
    }

    [Fact]
    public async Task OlderManagedDatabase_IsBackedUpBeforeApplyingPendingMigration()
    {
        await CreateInitialDatabaseAsync();
        await using (var db = new DataContext(DbPath))
        {
            db.WordStatistics.Add(new WordStatistics
            {
                Word = "hello", LanguageCode = "EN", Count = 12, LastTyped = DateTime.Now
            });
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO KeyBigrams (Pair, Count) VALUES ('H|E', 7)");
        }

        var result = await DatabaseInitializer.InitializeAsync(DbPath);

        await using var migrated = new DataContext(DbPath);
        Assert.Equal(migrated.Database.GetMigrations().Count() - 1, result.AppliedMigrations);
        Assert.NotNull(result.BackupPath);
        Assert.True(File.Exists(result.BackupPath));
        await using var current = new DataContext(DbPath);
        Assert.False(await TableExistsAsync(current, "KeyBigrams"));
        Assert.Equal(12, Assert.Single(await current.WordStatistics.ToListAsync()).Count);

        // The backup must contain the pre-migration schema, data and history, including WAL writes.
        await using var backup = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = result.BackupPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false
        }.ToString());
        await backup.OpenAsync();
        using var query = backup.CreateCommand();
        query.CommandText = "SELECT Count FROM KeyBigrams WHERE Pair = 'H|E'";
        Assert.Equal(7L, Convert.ToInt64(await query.ExecuteScalarAsync()));
        query.CommandText = "SELECT COUNT(*) FROM __EFMigrationsHistory";
        Assert.Equal(1L, Convert.ToInt64(await query.ExecuteScalarAsync()));
        query.CommandText = "SELECT Count FROM WordStatistics WHERE Word = 'hello' AND LanguageCode = 'EN'";
        Assert.Equal(12L, Convert.ToInt64(await query.ExecuteScalarAsync()));
        query.CommandText = "PRAGMA integrity_check";
        Assert.Equal("ok", await query.ExecuteScalarAsync());
    }

    [Fact]
    public async Task LegacyDatabase_IsRejectedWithoutChangingItsSchemaOrData()
    {
        await using (var db = new DataContext(DbPath))
        {
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE LegacyStatistics (Id INTEGER PRIMARY KEY, Count INTEGER NOT NULL);
                INSERT INTO LegacyStatistics VALUES (1, 42);
                """);
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DatabaseInitializer.InitializeAsync(DbPath));

        Assert.Contains("before migrations", error.Message);
        await using var check = new DataContext(DbPath);
        Assert.False(await TableExistsAsync(check, "__EFMigrationsHistory"));
        Assert.False(await TableExistsAsync(check, "WordStatistics"));
        await check.Database.OpenConnectionAsync();
        using var query = check.Database.GetDbConnection().CreateCommand();
        query.CommandText = "SELECT Count FROM LegacyStatistics WHERE Id = 1";
        Assert.Equal(42L, Convert.ToInt64(await query.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task UnknownMigration_IsRejectedToAvoidDowngradingANewerDatabase()
    {
        await DatabaseInitializer.InitializeAsync(DbPath);
        await using (var db = new DataContext(DbPath))
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO __EFMigrationsHistory VALUES ('20990101000000_FutureVersion', '99.0.0');
                """);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DatabaseInitializer.InitializeAsync(DbPath));

        Assert.Contains("another version", error.Message);
        await using var check = new DataContext(DbPath);
        Assert.Contains("20990101000000_FutureVersion", await check.Database.GetAppliedMigrationsAsync());
    }

    [Fact]
    public async Task BackupFailure_StopsUpdateBeforeAnyPendingMigrationIsApplied()
    {
        await CreateInitialDatabaseAsync();
        // A file at this path prevents creating the backup directory.
        File.WriteAllText(Path.Combine(_directory, "backups"), "block backup directory");

        await Assert.ThrowsAsync<IOException>(() => DatabaseInitializer.InitializeAsync(DbPath));

        await using var check = new DataContext(DbPath);
        Assert.True(await TableExistsAsync(check, "KeyBigrams"));
        Assert.Equal(InitialMigration, Assert.Single(await check.Database.GetAppliedMigrationsAsync()));
    }

    [Fact]
    public async Task ConcurrentInitialization_AppliesMigrationsOnce()
    {
        var results = await Task.WhenAll(
            DatabaseInitializer.InitializeAsync(DbPath),
            DatabaseInitializer.InitializeAsync(DbPath));

        await using var db = new DataContext(DbPath);
        Assert.Equal(db.Database.GetMigrations().Count(), results.Sum(result => result.AppliedMigrations));
        Assert.Contains(results, result => result.AppliedMigrations == 0);
    }

    private async Task CreateInitialDatabaseAsync()
    {
        await using var db = new DataContext(DbPath);
        await db.GetService<IMigrator>().MigrateAsync(InitialMigration);
    }

    private static async Task<bool> TableExistsAsync(DataContext db, string table)
    {
        await db.Database.OpenConnectionAsync();
        using var query = db.Database.GetDbConnection().CreateCommand();
        query.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name";
        var parameter = query.CreateParameter();
        parameter.ParameterName = "$name";
        parameter.Value = table;
        query.Parameters.Add(parameter);
        return Convert.ToInt64(await query.ExecuteScalarAsync()) == 1;
    }

    public void Dispose()
    {
        using var db = new DataContext(DbPath);
        using var connection = new SqliteConnection(db.Database.GetConnectionString());
        SqliteConnection.ClearPool(connection);
        Directory.Delete(_directory, recursive: true);
    }
}
