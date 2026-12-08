using ClickStat.Infrastructure.Data.Model;
using ClickStat.Infrastructure.Data.Words;
using ClickStat.Tests.Helpers;

namespace ClickStat.Tests.Words;

public sealed class DefaultWordExclusionsTests
{
    private static string RulesDirectory =>
        Path.Combine(AppContext.BaseDirectory, "word-exclusions");

    [Theory]
    [InlineData("RU", "ГДЕ", "что", "куда", "зачем", "кассса")]
    [InlineData("EN", "WHERE", "what", "which", "why", "hellooo")]
    public async Task DefaultRules_ExcludeStopWordsFromCaptureAndExistingStatistics(
        string language, string first, string second, string third, string fourth, string retained)
    {
        using var test = new TestDatabase();
        Directory.CreateDirectory(test.Paths.WordExclusionsDirectory);
        foreach (var file in Directory.EnumerateFiles(RulesDirectory, "*.json"))
            File.Copy(file, Path.Combine(test.Paths.WordExclusionsDirectory, Path.GetFileName(file)));

        // Stop words saved by an older version must also disappear from the displayed list.
        await using (var db = test.CreateContext())
        {
            db.WordStatistics.Add(new WordStatistics
            {
                Word = first.ToLowerInvariant(), LanguageCode = language, Count = 10,
                LastTyped = DateTime.Now
            });
            await db.SaveChangesAsync();
        }

        using var processor = test.CreateProcessor();
        foreach (var word in new[] { first, second, third, fourth, retained })
            for (var i = 0; i < 6; i++)
                processor.RecordWord(CapturedWord.Create(word, language));

        await processor.FlushAsync();
        var rows = await test.ReadWordsAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal(10, Assert.Single(rows.Where(row => row.Word == first.ToLowerInvariant())).Count);

        var visible = Assert.Single(await processor.GetTopWords());
        Assert.Equal(retained, visible.Word);
        Assert.Equal(6, visible.Count);

        var statistics = await processor.GetStatisticsAsync(language);
        Assert.Equal(retained, Assert.Single(statistics.Words).Word);
        Assert.Equal(1, statistics.UniqueCount);
        Assert.Equal(6L, statistics.TotalTyped);
    }

    [Fact]
    public void DefaultRules_ApplyOnlyToTheirLanguage_AndKeepContentWords()
    {
        var catalog = new WordExclusionCatalog(RulesDirectory);
        Assert.Null(catalog.Reload());

        Assert.True(catalog.IsWordExcluded("как", "RU"));
        Assert.True(catalog.IsWordExcluded("the", "EN"));
        Assert.False(catalog.IsWordExcluded("как", "EN"));
        Assert.False(catalog.IsWordExcluded("the", "RU"));
        Assert.False(catalog.IsWordExcluded("программа", "RU"));
        Assert.False(catalog.IsWordExcluded("keyboard", "EN"));
    }
}
