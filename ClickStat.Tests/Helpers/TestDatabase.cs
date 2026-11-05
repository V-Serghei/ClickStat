using ClickStat.Infrastructure.Configuration;
using ClickStat.Infrastructure.Data;
using ClickStat.Infrastructure.Data.Context;
using ClickStat.Infrastructure.Data.Model;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ClickStat.Infrastructure.Data.Repositories;

namespace ClickStat.Tests.Helpers;

internal sealed class TestDatabase : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(), $"ClickStat-tests-{Guid.NewGuid():N}");
    private readonly string _connectionString;
    private string DbPath => Path.Combine(_directory, "key_statistics.db");
    public AppPaths Paths => new(_directory, _directory);

    public TestDatabase()
    {
        Directory.CreateDirectory(_directory);
        DatabaseInitializer.InitializeAsync(DbPath).GetAwaiter().GetResult();
        using var db = CreateContext();
        _connectionString = db.Database.GetConnectionString()!;
    }

    public WordProcessor CreateProcessor(
        IWordStatisticsRepository? repository = null) => new(
        paths: Paths,
        autoFlushEnabled: false,
        repository: repository);
    
    public DataContext CreateContext() => new(DbPath);

    public async Task<List<WordStatistics>> ReadWordsAsync()
    {
        await using var db = CreateContext();
        return await db.WordStatistics.AsNoTracking().ToListAsync();
    }

    public void Dispose()
    {
        // Clear only this temporary database's pool, not those of other tests.
        using var connection = new SqliteConnection(_connectionString);
        SqliteConnection.ClearPool(connection);
        Directory.Delete(_directory, recursive: true);
    }
}
