using System.IO;
using ClickStat.Infrastructure.Data.Context;
using ClickStat.Infrastructure.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ClickStat.Infrastructure.Data;

public sealed record DatabaseInitializationResult(int AppliedMigrations, string? BackupPath);

/// <summary>Applies shipped migrations before any input processors are created.</summary>
public static class DatabaseInitializer
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<DatabaseInitializationResult> InitializeAsync(string dbPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dbPath);
        await Gate.WaitAsync();
        try
        {
            // Microsoft.Data.Sqlite executes database I/O synchronously even through async APIs.
            return await Task.Run(() => InitializeCoreAsync(Path.GetFullPath(dbPath)));
        }
        finally { Gate.Release(); }
    }

    private static async Task<DatabaseInitializationResult> InitializeCoreAsync(string dbPath)
    {
        using var timing = PerformanceLog.Measure("database.initialize");
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        await using var db = new DataContext(dbPath);

        var known = db.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        if (applied.Any(id => !known.Contains(id)))
            throw new InvalidOperationException(
                "This database was updated by another version of ClickStat. Use that version or a newer one.");

        await db.Database.OpenConnectionAsync();
        var source = (SqliteConnection)db.Database.GetDbConnection();
        await using (var command = source.CreateCommand())
        {
            command.CommandText = """
                SELECT COUNT(*) FROM sqlite_master
                WHERE type = 'table' AND name NOT LIKE 'sqlite_%'
                  AND name NOT IN ('__EFMigrationsHistory', '__EFMigrationsLock');
                """;
            var tableCount = Convert.ToInt64(await command.ExecuteScalarAsync());
            if (applied.Length == 0 && tableCount > 0)
                throw new InvalidOperationException(
                    "This database was created before migrations were introduced. " +
                    "It must be checked and registered before automatic updates can be applied. " +
                    "The existing tables have not been changed.");
        }

        var pending = (await db.Database.GetPendingMigrationsAsync()).ToArray();
        if (pending.Length == 0)
            return new DatabaseInitializationResult(0, null);

        string? backupPath = null;
        if (applied.Length > 0)
        {
            var backupDirectory = Path.Combine(Path.GetDirectoryName(dbPath)!, "backups");
            Directory.CreateDirectory(backupDirectory);
            backupPath = Path.Combine(backupDirectory,
                $"{Path.GetFileNameWithoutExtension(dbPath)}-before-migration-{DateTime.UtcNow:yyyyMMdd-HHmmssfff}-{Guid.NewGuid():N}.db");
            using var backup = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = backupPath,
                Pooling = false
            }.ToString());
            backup.Open();
            // SQLite's backup API includes committed WAL contents in a consistent snapshot.
            source.BackupDatabase(backup);
            using var check = backup.CreateCommand();
            check.CommandText = "PRAGMA integrity_check;";
            if (!string.Equals(check.ExecuteScalar() as string, "ok", StringComparison.Ordinal))
                throw new InvalidOperationException($"The database backup failed its integrity check: {backupPath}");
            PerformanceLog.Record("event", "database.backup_created");
        }

        try
        {
            await db.Database.MigrateAsync();
            PerformanceLog.Record("event", "database.migrations_applied");
            return new DatabaseInitializationResult(pending.Length, backupPath);
        }
        catch (Exception ex)
        {
            PerformanceLog.Record("error", "database.migration." + ex.GetType().Name);
            throw new InvalidOperationException(
                backupPath == null
                    ? "The database could not be initialized. " + ex.Message
                    : $"The database could not be updated. A backup is available at: {backupPath}. " + ex.Message,
                ex);
        }
    }
}
