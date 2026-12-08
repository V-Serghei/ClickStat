using ClickStat.Infrastructure.Lifecycle;

namespace ClickStat.Tests;

public sealed class ShutdownCoordinatorTests
{
    [Fact]
    public async Task CompleteAsync_StopsAllProducersBeforeSaving_AndDoesNotRepeatSuccess()
    {
        var calls = new List<string>();
        Task Record(string name) { calls.Add(name); return Task.CompletedTask; }
        var coordinator = new ShutdownCoordinator(
            [new("input", () => Record("stop-input")), new("mouse", () => Record("stop-mouse"))],
            [new("words", () => Record("save-words")), new("keys", () => Record("save-keys"))]);

        await coordinator.CompleteAsync();
        await coordinator.CompleteAsync();

        Assert.Equal(["stop-input", "stop-mouse", "save-words", "save-keys"], calls);
    }

    [Fact]
    public async Task CompleteAsync_SaveFailureStillSavesOtherSources_AndRetriesOnlyFailure()
    {
        var attempts = 0;
        var savedKeys = 0;
        var coordinator = new ShutdownCoordinator([], [
            new("words", () => ++attempts == 1
                ? Task.FromException(new IOException("Disk unavailable."))
                : Task.CompletedTask),
            new("keys", () => { savedKeys++; return Task.CompletedTask; })]);

        var error = await Assert.ThrowsAsync<AggregateException>(() => coordinator.CompleteAsync());
        Assert.Contains("words", Assert.Single(error.InnerExceptions).Message);
        Assert.Equal(1, savedKeys);

        await coordinator.CompleteAsync();
        await coordinator.CompleteAsync();

        Assert.Equal(2, attempts);
        Assert.Equal(1, savedKeys);
    }

    [Fact]
    public async Task CompleteAsync_StopFailurePreventsSaving_AndRetriesOnlyUnstoppedProducer()
    {
        var failedStops = 0;
        var successfulStops = 0;
        var saves = 0;
        var coordinator = new ShutdownCoordinator([
            new("input", () => ++failedStops == 1
                ? Task.FromException(new IOException("Stop failed.")) : Task.CompletedTask),
            new("mouse", () => { successfulStops++; return Task.CompletedTask; })],
            [new("words", () => { saves++; return Task.CompletedTask; })]);

        await Assert.ThrowsAsync<AggregateException>(() => coordinator.CompleteAsync());
        Assert.Equal(0, saves);
        await coordinator.CompleteAsync();

        Assert.Equal(2, failedStops);
        Assert.Equal(1, successfulStops);
        Assert.Equal(1, saves);
    }

    [Fact]
    public async Task CompleteAsync_ConcurrentRequestsShareTheCompletedWork()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var saves = 0;
        var coordinator = new ShutdownCoordinator([], [new("words", async () =>
        {
            saves++;
            started.TrySetResult();
            await release.Task;
        })]);

        var first = coordinator.CompleteAsync();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = coordinator.CompleteAsync();
        Assert.False(second.IsCompleted);
        release.TrySetResult();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, saves);
    }
}
