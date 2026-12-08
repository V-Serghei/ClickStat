using ClickStat.Infrastructure.Data.Abstractions;
using ClickStat.Infrastructure.Data.Context;
using ClickStat.Infrastructure.Data.Model;
using ClickStat.Infrastructure.Data.Words;
using Microsoft.Data.Sqlite;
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

    public async Task<WordStatisticsSummary> GetStatisticsAsync(
        string languageCode, int minimumCount, int limit,
        IReadOnlyCollection<string> excludedWords)
    {
        await using var db = new DataContext(_dbPath);
        await db.Database.OpenConnectionAsync();
        var connection = (SqliteConnection)db.Database.GetDbConnection();

        // Match the in-memory exclusions, including case-insensitive Cyrillic text.
        connection.CreateCollation("WORD_EXCLUSIONS", (left, right) =>
            StringComparer.OrdinalIgnoreCase.Compare(left?.Trim(), right?.Trim()));

        var exclusions = excludedWords.ToArray();
        var query = db.WordStatistics.AsNoTracking()
            .Where(word => word.LanguageCode == languageCode && word.Count >= minimumCount);

        if (exclusions.Length > 0)
            query = query.Where(word => !exclusions.Contains(
                EF.Functions.Collate(word.Word, "WORD_EXCLUSIONS")));

        // Keep the totals and the displayed list on the same database snapshot.
        await using var transaction = await db.Database.BeginTransactionAsync();
        var totals = await query.GroupBy(word => 1)
            .Select(group => new
            {
                UniqueCount = group.Count(),
                TotalTyped = group.Sum(word => (long)word.Count)
            })
            .SingleOrDefaultAsync();

        var words = await query.OrderByDescending(word => word.Count)
            .ThenBy(word => word.Word)
            .Take(Math.Max(0, limit))
            .ToListAsync();

        await transaction.CommitAsync();
        return new WordStatisticsSummary(words, totals?.UniqueCount ?? 0, totals?.TotalTyped ?? 0);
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
