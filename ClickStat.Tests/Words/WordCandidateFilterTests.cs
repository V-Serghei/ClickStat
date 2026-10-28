using ClickStat.Infrastructure.Data.Words;

namespace ClickStat.Tests.Words;

public class WordCandidateFilterTests
{
    [Theory]
    [InlineData("hello", true)]
    [InlineData("привет", true)]
    [InlineData("café", true)]
    [InlineData("niño", true)]
    [InlineData("straße", true)]
    [InlineData(null, false)]
    [InlineData("   ", false)]
    [InlineData("hello123", false)]
    [InlineData("hellooo", false)]
    public void IsWordCandidate_ReturnsExpectedResult(
        string? input, bool expected)
    {
        var actual = WordCandidateFilter.IsWordCandidate(input);

        Assert.Equal(expected, actual);
    }

}