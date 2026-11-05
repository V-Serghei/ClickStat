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
