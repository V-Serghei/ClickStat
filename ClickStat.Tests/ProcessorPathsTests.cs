using ClickStat.Infrastructure.Data;
using ClickStat.Tests.Helpers;

namespace ClickStat.Tests;

public sealed class ProcessorPathsTests
{
    [Fact]
    public async Task Templates_UseTheDatabaseProvidedByAppPaths()
    {
        using var first = new TestDatabase();
        using var second = new TestDatabase();
        var writer = new InputTemplateProcessor(first.Paths);

        await writer.SaveAsync("A template in the selected database.");

        // A new processor must read the same database, while another stays empty.
        var saved = Assert.Single(await new InputTemplateProcessor(first.Paths).SearchAsync());
        Assert.Equal("A template in the selected database.", saved.Text);
        Assert.Empty(await new InputTemplateProcessor(second.Paths).SearchAsync());
    }

    [Fact]
    public async Task Training_UsesTheDatabaseProvidedByAppPaths()
    {
        using var first = new TestDatabase();
        using var second = new TestDatabase();
        var writer = new TypingTrainingProcessor(first.Paths);

        await writer.SaveResultAsync("EN", 100, 95, 5, 95, 100, 20, 60);

        var saved = Assert.Single(await new TypingTrainingProcessor(first.Paths).GetRecentAsync());
        Assert.Equal("EN", saved.Language);
        Assert.Equal(95, saved.CorrectChars);
        Assert.Empty(await new TypingTrainingProcessor(second.Paths).GetRecentAsync());
    }
}
