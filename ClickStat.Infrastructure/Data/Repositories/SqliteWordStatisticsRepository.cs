using ClickStat.Infrastructure.Data.Context;
using ClickStat.Infrastructure.Data.Model;
using Microsoft.EntityFrameworkCore;

namespace ClickStat.Infrastructure.Data.Repositories;

public sealed class SqliteWordStatisticsRepository(string dbPath)
    : IWordStatisticsRepository
{
    private readonly string _dbPath = dbPath;

    public async Task SaveBatchAsync(
        IReadOnlyDictionary<CapturedWord, int> words)
    {
        await using var db = new DataContext(_dbPath);
        await using var transaction =
            await db.Database.BeginTransactionAsync();

        foreach (var (word, count) in words)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                                                           INSERT INTO WordStatistics
                                                               (Word, LanguageCode, Count, LastTyped, IsKnown)
                                                           VALUES
                                                               ({word.Text}, {word.LanguageCode}, {count}, {DateTime.Now}, {false})
                                                           ON CONFLICT(Word, LanguageCode) DO UPDATE SET
                                                               Count = Count + excluded.Count,
                                                               LastTyped = excluded.LastTyped
                                                           """);
        }

        await transaction.CommitAsync();
    }

    public async IAsyncEnumerable<WordStatistics> ReadWordAsync(int minimumCount)
    {
        await using var db = new DataContext(_dbPath);
        
        var query = db.WordStatistics
            .AsNoTracking()
            .Where(word => word.Count >= minimumCount)
            .OrderByDescending(word => word.Count);

        await foreach (var word in query.AsAsyncEnumerable())
        {
            yield return word;
        }
    }

    public async Task DeleteHistoryAsync()
    {
        await using var db = new DataContext(_dbPath);
        await using var transaction =
            await db.Database.BeginTransactionAsync();

        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM WordStatistics");

        await transaction.CommitAsync();
    }
}
