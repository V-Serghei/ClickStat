using ClickStat.Infrastructure.Data.Model;
using ClickStat.Infrastructure.Data.Abstractions;

namespace ClickStat.Tests.Helpers;

internal sealed class RecordingWordStatisticsRepository
    : IWordStatisticsRepository
{
    public List<Dictionary<CapturedWord, int>> SavedBatches { get; } = [];
    public List<WordStatistics> WordsToRead { get; } = [];
    public int DeleteHistoryCallCount { get; private set; }
    public int DeleteInvalidWordsCallCount { get; private set; }
    public Func<Task>? SaveBehavior { get; set; }
    public Func<string, Task<WordStatisticsSummary>>? StatisticsBehavior { get; set; }

    
    public async Task SaveBatchAsync(
        IReadOnlyDictionary<CapturedWord, int> words)
    {
        // Record the attempted batch before running the simulated save.
        SavedBatches.Add(
            words.ToDictionary(pair => pair.Key, pair => pair.Value));

        if (SaveBehavior is not null)
            await SaveBehavior();
    }

    public async IAsyncEnumerable<WordStatistics> ReadWordAsync(int minimumCount)
    {
        await Task.CompletedTask;

        foreach (var word in WordsToRead
                     .Where(word => word.Count >= minimumCount)
                     .OrderByDescending(word => word.Count))
        {
            yield return word;
        }
    }

    public Task<WordStatisticsSummary> GetStatisticsAsync(
        string languageCode, int minimumCount, int limit,
        IReadOnlyCollection<string> excludedWords)
    {
        if (StatisticsBehavior is not null)
            return StatisticsBehavior(languageCode);

        var exclusions = new HashSet<string>(excludedWords, StringComparer.OrdinalIgnoreCase);
        var words = WordsToRead
            .Where(word => word.LanguageCode == languageCode && word.Count >= minimumCount)
            .Where(word => !exclusions.Contains(word.Word.Trim()))
            .OrderByDescending(word => word.Count)
            .ThenBy(word => word.Word, StringComparer.Ordinal)
            .ToList();

        return Task.FromResult(new WordStatisticsSummary(
            words.Take(Math.Max(0, limit)).ToList(), words.Count, words.Sum(word => (long)word.Count)));
    }

    public Task DeleteHistoryAsync()
    {
        DeleteHistoryCallCount++;
        WordsToRead.Clear();
        
        return Task.CompletedTask;
    }

    public Task DeleteInvalidWordsAsync()
    {
        DeleteInvalidWordsCallCount++;

        return Task.CompletedTask;
    }
}
