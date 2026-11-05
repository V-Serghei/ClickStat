using ClickStat.Infrastructure.Data.Abstractions;
using ClickStat.Infrastructure.Data.Context;
using ClickStat.Infrastructure.Data.Model;
using ClickStat.Infrastructure.Data.Words;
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
                                                               (Word, LanguageCode, Count, LastTyped)
                                                           VALUES
                                                               ({word.Text}, {word.LanguageCode}, {count}, {DateTime.Now})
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

    public async Task DeleteInvalidWordsAsync()
    {
        const int batchSize = 500;
        var processedValidCount = 0;

        await using var db = new DataContext(_dbPath);

        while (true)
        {
            var batch = await db.WordStatistics
                .OrderBy(word => word.Word)
                .ThenBy(word => word.LanguageCode)
                .Skip(processedValidCount)
                .Take(batchSize)
                .ToListAsync();

            if (batch.Count == 0)
                break;

            var invalidWords = batch
                .Where(word =>
                    !WordCandidateFilter.IsWordCandidate(word.Word))
                .ToList();

            if (invalidWords.Count > 0)
            {
                db.WordStatistics.RemoveRange(invalidWords);
                await db.SaveChangesAsync();
            }

            // Deleted rows disappear; skip only the valid rows already checked.
            processedValidCount += batch.Count - invalidWords.Count;

            // Release tracked entities before reading another batch.
            db.ChangeTracker.Clear();
        }
    }
}
