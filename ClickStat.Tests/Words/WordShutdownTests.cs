using ClickStat.Infrastructure.Data.Model;
using ClickStat.Infrastructure.Lifecycle;
using ClickStat.Tests.Helpers;
using Microsoft.EntityFrameworkCore;

namespace ClickStat.Tests.Words;

public sealed class WordShutdownTests
{
    [Fact]
    public async Task FinalSave_DatabaseFailureIsReported_AndRetryDoesNotDuplicateCounts()
    {
        using var test = new TestDatabase();
        using var processor = test.CreateProcessor();
        await using var db = test.CreateContext();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER FailFinalWordSave BEFORE INSERT ON WordStatistics
            BEGIN SELECT RAISE(ABORT, 'Simulated disk failure'); END;
            """);
        var word = CapturedWord.Create("hello", "EN");
        processor.RecordWord(word);
        processor.RecordWord(word);
        var coordinator = new ShutdownCoordinator([], [new("words", processor.OnApplicationExitAsync)]);

        await Assert.ThrowsAsync<AggregateException>(() => coordinator.CompleteAsync());
        await Assert.ThrowsAsync<AggregateException>(() => coordinator.CompleteAsync());
        Assert.Empty(await test.ReadWordsAsync());

        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER FailFinalWordSave");
        await coordinator.CompleteAsync();
        await coordinator.CompleteAsync();

        var saved = Assert.Single(await test.ReadWordsAsync());
        Assert.Equal("hello", saved.Word);
        Assert.Equal(2, saved.Count);
    }

    [Fact]
    public async Task FinalSave_WaitsForExistingSave_ThenPersistsTheRemainingBuffer()
    {
        using var test = new TestDatabase();
        var repository = new RecordingWordStatisticsRepository();
        using var processor = test.CreateProcessor(repository);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = 0;
        repository.SaveBehavior = async () =>
        {
            if (++attempts != 1) return;
            started.TrySetResult();
            await release.Task;
        };

        processor.RecordWord(CapturedWord.Create("hello", "EN"));
        var saving = processor.FlushAsync();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        processor.RecordWord(CapturedWord.Create("world", "EN"));
        var stopping = processor.OnApplicationExitAsync();
        try { Assert.False(stopping.IsCompleted); }
        finally
        {
            release.TrySetResult();
            await Task.WhenAll(saving, stopping).WaitAsync(TimeSpan.FromSeconds(5));
        }

        Assert.Equal(2, repository.SavedBatches.Count);
        Assert.Equal("hello", Assert.Single(repository.SavedBatches[0]).Key.Text);
        Assert.Equal("world", Assert.Single(repository.SavedBatches[1]).Key.Text);
    }
}
