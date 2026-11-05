using ClickStat.Infrastructure.Data.Model;
using ClickStat.Infrastructure.Data.Words;

namespace ClickStat.Tests.Words;

public sealed class WordCounterBufferTests
{
    [Fact]
    public void Take_ReturnsAccumulatedCounts_AndEmptiesBuffer()
    {
        var buffer = new WordCounterBuffer();
        var word = CapturedWord.Create("hello", "EN");

        buffer.Add(word);
        buffer.Add(word);

        var batch = buffer.Take();

        Assert.Equal(2, batch[word]);
        Assert.Empty(buffer.Take());
    }

    [Fact]
    public void Restore_MergesFailedBatchWithNewOccurrences()
    {
        var buffer = new WordCounterBuffer();
        var word = CapturedWord.Create("hello", "EN");

        buffer.Add(word);
        buffer.Add(word);

        var failedBatch = buffer.Take();

        // Another occurrence arrives while the batch is being saved.
        buffer.Add(word);

        // Saving failed, so the previous counts must be returned.
        buffer.Restore(failedBatch);

        var restoredBatch = buffer.Take();

        Assert.Single(restoredBatch);
        Assert.Equal(3, restoredBatch[word]);
    }
}