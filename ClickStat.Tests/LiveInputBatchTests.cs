using System.Windows.Forms;
using ClickStat.Presentation.Services;
using ClickStat.Tests.Helpers;

namespace ClickStat.Tests;

public sealed class LiveInputBatchTests
{
    [Fact]
    public Task Burst_UsesOneUiBatch_PreservesEveryCountAndBothScrollDirections() =>
        StaDispatcher.RunAsync(async dispatcher =>
        {
            var bus = new LiveEventBus(dispatcher);
            var batches = new List<LiveInputBatch>();
            bus.BatchReceived += batches.Add;
            for (var i = 0; i < 10000; i++)
            {
                bus.PublishKey("A");
                bus.PublishMouseButton((int)MouseButtons.Left);
                bus.PublishMouseScroll(i % 2 == 0 ? 2 : -3);
            }
            Assert.Empty(batches);
            await StaDispatcher.FlushAsync(dispatcher);

            var batch = Assert.Single(batches);
            Assert.Equal(10000, batch.KeyCounts["A"]);
            Assert.Equal(10000, batch.MouseButtonCounts[(int)MouseButtons.Left]);
            Assert.Equal(10000L, batch.ScrollUp);
            Assert.Equal(15000L, batch.ScrollDown);
            Assert.False(batch.IsReplay);
        });

    [Fact]
    public Task HiddenWindow_KeepsCountsWithoutDispatch_AndRestoresWithoutOldAnimations() =>
        StaDispatcher.RunAsync(async dispatcher =>
        {
            var bus = new LiveEventBus(dispatcher);
            var batches = new List<LiveInputBatch>();
            bus.BatchReceived += batches.Add;
            bus.SetUiActive(false);
            for (var i = 0; i < 1000; i++) bus.PublishMouseButton((int)MouseButtons.Right);
            await StaDispatcher.FlushAsync(dispatcher);
            Assert.Empty(batches);

            bus.SetUiActive(true);
            await StaDispatcher.FlushAsync(dispatcher);
            Assert.True(Assert.Single(batches).IsReplay);
            Assert.Equal(1000, batches[0].MouseButtonCounts[(int)MouseButtons.Right]);

            bus.PublishMouseButton((int)MouseButtons.Left);
            await StaDispatcher.FlushAsync(dispatcher);
            Assert.False(batches[1].IsReplay);
            Assert.Equal(1, batches[1].MouseButtonCounts[(int)MouseButtons.Left]);
        });

    [Fact]
    public Task EmptyHideShowCycle_DoesNotSuppressNextLiveAnimation() =>
        StaDispatcher.RunAsync(async dispatcher =>
        {
            var bus = new LiveEventBus(dispatcher);
            LiveInputBatch? received = null;
            bus.BatchReceived += batch => received = batch;
            bus.SetUiActive(false);
            bus.SetUiActive(true);
            bus.PublishKey("A");
            await StaDispatcher.FlushAsync(dispatcher);
            Assert.False(Assert.IsType<LiveInputBatch>(received).IsReplay);
        });

    [Fact]
    public Task FreshInputDuringRestore_KeepsItsAnimation_WithoutFlashingOldInput() =>
        StaDispatcher.RunAsync(async dispatcher =>
        {
            var bus = new LiveEventBus(dispatcher);
            LiveInputBatch? received = null;
            bus.BatchReceived += batch => received = batch;
            bus.SetUiActive(false);
            bus.PublishKey("A");
            bus.PublishMouseButton((int)MouseButtons.Left);
            bus.PublishMouseScroll(-3);
            bus.SetUiActive(true);
            bus.PublishKey("B");
            bus.PublishMouseButton((int)MouseButtons.Right);
            bus.PublishMouseScroll(2);
            await StaDispatcher.FlushAsync(dispatcher);

            var batch = Assert.IsType<LiveInputBatch>(received);
            Assert.True(batch.IsReplay);
            Assert.Equal(2, batch.KeyCounts.Count);
            Assert.Equal("B", Assert.Single(batch.LiveKeyCounts).Key);
            Assert.Equal((int)MouseButtons.Right, Assert.Single(batch.LiveButtons));
            Assert.True(batch.LiveScrollUp);
            Assert.False(batch.LiveScrollDown);
        });

    [Fact]
    public Task TrainingInput_PreservesOrderModifiersAndRepeatedKeys() =>
        StaDispatcher.RunAsync(async dispatcher =>
        {
            var bus = new LiveEventBus(dispatcher);
            var received = new List<(Keys, bool)>();
            bus.KeyInput += (key, shift) => received.Add((key, shift));
            bus.PublishKeyInput(Keys.A, false);
            bus.PublishKeyInput(Keys.B, true);
            bus.PublishKeyInput(Keys.Back, false);
            bus.PublishKeyInput(Keys.A, false);
            await StaDispatcher.FlushAsync(dispatcher);
            Assert.Equal(new[] { (Keys.A, false), (Keys.B, true), (Keys.Back, false), (Keys.A, false) }, received);
        });

    [Fact]
    public Task InputPublishedDuringDelivery_IsDeliveredInTheNextBatch() =>
        StaDispatcher.RunAsync(async dispatcher =>
        {
            var bus = new LiveEventBus(dispatcher);
            var batches = new List<LiveInputBatch>();
            bus.BatchReceived += batch =>
            {
                batches.Add(batch);
                if (batches.Count == 1) bus.PublishKey("B");
            };
            bus.PublishKey("A");
            await StaDispatcher.FlushAsync(dispatcher);
            Assert.Equal(2, batches.Count);
            Assert.Equal("A", Assert.Single(batches[0].KeyCounts).Key);
            Assert.Equal("B", Assert.Single(batches[1].KeyCounts).Key);
        });

    [Fact]
    public Task KeyboardFeedback_IsNotStarvedByContinuousInput() =>
        StaDispatcher.RunAsync(async dispatcher =>
        {
            var bus = new LiveEventBus(dispatcher);
            var delivered = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var steps = 0;
            bus.BatchReceived += _ => delivered.TrySetResult(steps);
            void InputStep()
            {
                if (++steps < 200)
                    dispatcher.BeginInvoke((Action)InputStep, System.Windows.Threading.DispatcherPriority.Input);
            }
            dispatcher.BeginInvoke((Action)InputStep, System.Windows.Threading.DispatcherPriority.Input);
            Task.Run(() => bus.PublishKey("A")).GetAwaiter().GetResult();
            Assert.InRange(await delivered.Task.WaitAsync(TimeSpan.FromSeconds(5)), 0, 2);
        });

    [Fact]
    public Task ConcurrentPublishers_DoNotLoseCounts() => StaDispatcher.RunAsync(async dispatcher =>
    {
        var bus = new LiveEventBus(dispatcher);
        var sum = 0;
        bus.BatchReceived += batch => sum += batch.KeyCounts.GetValueOrDefault("A");
        // Keep Dispatcher paused while workers publish a burst concurrently.
        Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 1000; i++) bus.PublishKey("A");
        }))).GetAwaiter().GetResult();
        await StaDispatcher.FlushAsync(dispatcher);
        Assert.Equal(8000, sum);
    });
}
