using ClickStat.Infrastructure.Data.Model;
using ClickStat.Infrastructure.Data.Repositories;
using ClickStat.Tests.Helpers;

namespace ClickStat.Tests.Words;

public sealed class WordStatisticsSummaryTests
{
    [Fact]
    public async Task Statistics_SelectsLanguageBeforeLimit_AndCountsAllEligibleWords()
    {
        using var test = new TestDatabase();
        await using (var db = test.CreateContext())
        {
            // Other languages must not crowd the selected language out of a global top list.
            for (var i = 0; i < 1100; i++)
                db.WordStatistics.Add(CreateWord(WordName(i), "RU", 10000));
            for (var i = 0; i < 250; i++)
                db.WordStatistics.Add(CreateWord(WordName(i), "EN", 6 + i));
            db.WordStatistics.Add(CreateWord("rare", "EN", 5));
            await db.SaveChangesAsync();
        }

        using var processor = test.CreateProcessor();
        var result = await processor.GetStatisticsAsync("en-US");

        Assert.Equal(200, result.Words.Count);
        Assert.All(result.Words, word => Assert.Equal("EN", word.LanguageCode));
        Assert.Equal(250, result.UniqueCount);
        Assert.Equal(Enumerable.Range(0, 250).Sum(i => (long)(6 + i)), result.TotalTyped);
        Assert.Equal(255, result.Words[0].Count);
        Assert.Equal(56, result.Words[^1].Count);
        Assert.DoesNotContain(result.Words, word => word.Word == "rare");
    }

    [Theory]
    [InlineData("RU", "ГдЕ", "где")]
    [InlineData("EN", "WhErE", "where")]
    public async Task Statistics_ExcludesStopWordsBeforeLimitAndTotals(
        string language, string savedWord, string excludedWord)
    {
        using var test = new TestDatabase();
        await using (var db = test.CreateContext())
        {
            db.WordStatistics.AddRange(
                CreateWord(savedWord, language, 100),
                CreateWord("keyboard", language, 6));
            await db.SaveChangesAsync();
        }

        var repository = new SqliteWordStatisticsRepository(test.Paths.DatabasePath);
        var result = await repository.GetStatisticsAsync(language, 6, 1, [excludedWord]);

        Assert.Equal("keyboard", Assert.Single(result.Words).Word);
        Assert.Equal(1, result.UniqueCount);
        Assert.Equal(6L, result.TotalTyped);
    }

    [Fact]
    public async Task Statistics_EmptyLanguage_ReturnsZeroTotals()
    {
        using var test = new TestDatabase();
        using var processor = test.CreateProcessor();

        var result = await processor.GetStatisticsAsync("FR");

        Assert.Empty(result.Words);
        Assert.Equal(0, result.UniqueCount);
        Assert.Equal(0L, result.TotalTyped);
    }

    [Fact]
    public async Task Statistics_LimitsDisplayedRowsTo200_AndUsesLongTotals()
    {
        using var test = new TestDatabase();
        await using (var db = test.CreateContext())
        {
            for (var i = 0; i < 201; i++)
                db.WordStatistics.Add(CreateWord(WordName(i), "EN", int.MaxValue));
            await db.SaveChangesAsync();
        }

        using var processor = test.CreateProcessor();
        var result = await processor.GetStatisticsAsync("EN", 1000);

        Assert.Equal(200, result.Words.Count);
        Assert.Equal(201, result.UniqueCount);
        Assert.Equal(201L * int.MaxValue, result.TotalTyped);
        Assert.Equal(result.Words.OrderBy(word => word.Word, StringComparer.Ordinal), result.Words);
    }

    private static string WordName(int index) =>
        $"term{(char)('a' + index / 676 % 26)}x{(char)('a' + index / 26 % 26)}y{(char)('a' + index % 26)}";

    private static WordStatistics CreateWord(string word, string language, int count) => new()
    {
        Word = word, LanguageCode = language, Count = count,
        LastTyped = new DateTime(2026, 11, 5)
    };
}
