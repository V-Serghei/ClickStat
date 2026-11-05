namespace ClickStat.Infrastructure.Data.Model;

public sealed record WordStatisticsSummary(
    IReadOnlyList<WordStatistics> Words,
    int UniqueCount,
    long TotalTyped);
