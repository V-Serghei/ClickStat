using ClickStat.Infrastructure.Data.Model;

namespace ClickStat.Infrastructure.Data.Repositories;

public interface IWordStatisticsRepository
{
   Task SaveBatchAsync(IReadOnlyDictionary<CapturedWord, int> words);
   IAsyncEnumerable<WordStatistics> ReadWordAsync(int minimumCount);
   Task DeleteHistoryAsync();
   
}
