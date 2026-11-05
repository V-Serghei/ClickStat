using ClickStat.Infrastructure.Data.Model;

namespace ClickStat.Infrastructure.Data.Abstractions;

public interface IWordStatisticsRepository
{
    Task SaveBatchAsync(IReadOnlyDictionary<CapturedWord, int> words);
    IAsyncEnumerable<WordStatistics> ReadWordAsync(int minimumCount);
    Task DeleteHistoryAsync();
    Task DeleteInvalidWordsAsync();

}
