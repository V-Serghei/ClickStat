using ClickStat.Infrastructure.Data.Model;

namespace ClickStat.Infrastructure.Data.Abstractions;

public interface IWordStatisticsRepository
{
    Task SaveBatchAsync(IReadOnlyDictionary<CapturedWord, int> words);
    IAsyncEnumerable<WordStatistics> ReadWordAsync(int minimumCount);
    Task<WordStatisticsSummary> GetStatisticsAsync(
        string languageCode, int minimumCount, int limit,
        IReadOnlyCollection<string> excludedWords);
    Task DeleteHistoryAsync();
    Task DeleteInvalidWordsAsync();

}
