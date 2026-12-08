using System.Windows.Forms;
using ClickStat.Infrastructure.Data;
using ClickStat.Infrastructure.Data.Abstractions;
using ClickStat.Presentation.Services;
using ClickStat.Presentation.ViewModels;
using ClickStat.Tests.Helpers;

namespace ClickStat.Tests;

// Uses only Space, Tab and Enter: other keys depend on the keyboard layout of the machine.
public sealed class TypingTrainerViewModelTests
{
    [Fact]
    public async Task Trainer_CountsMistakesOnSessionKeyboard_AndSavesTheFinishedTextOnce()
    {
        using var db = new TestDatabase();
        var processor = new TypingTrainingProcessor(db.Paths);
        await StaDispatcher.RunAsync(async dispatcher =>
        {
            var bus = new LiveEventBus(dispatcher);
            var time = new ManualTimeProvider();
            using var vm = new TypingTrainerViewModel(bus, processor, time);
            var finished = 0;
            vm.SessionFinished += _ => finished++;
            vm.SourceText = " \r\n";

            vm.StartCommand.Execute(null);
            bus.PublishKeyInput(Keys.Tab, shift: false);    // wrong: a space is expected
            bus.PublishKeyInput(Keys.Space, shift: false);
            await StaDispatcher.FlushAsync(dispatcher);
            Assert.Equal(1, vm.Errors);
            Assert.Equal(1, vm.CorrectChars);
            Assert.Equal(1, vm.SessionKeyCounts["Tab"]);
            Assert.Equal(1, vm.SessionKeyCounts["Space"]);

            time.Advance(TimeSpan.FromSeconds(30));
            bus.PublishKeyInput(Keys.Enter, shift: false);  // last character finishes the text
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (finished == 0 && DateTime.UtcNow < deadline)
                await StaDispatcher.FlushAsync(dispatcher);

            Assert.Equal(1, finished);
            Assert.False(vm.IsRunning);
            Assert.Equal(30, vm.ElapsedSeconds);
            Assert.Equal(3, vm.SessionKeyCounts.Values.Sum());

            // Pressing Save after the automatic save must not store a second result.
            vm.FinishCommand.Execute(null);
            await StaDispatcher.FlushAsync(dispatcher);
            Assert.Equal(1, finished);
        });

        var saved = Assert.Single(await processor.GetRecentAsync());
        Assert.Equal(2, saved.CorrectChars);
        Assert.Equal(1, saved.Errors);
    }

    [Fact]
    public async Task Trainer_PauseStopsTheClock_AndSaveWhilePausedKeepsTheActiveTime()
    {
        using var db = new TestDatabase();
        var processor = new TypingTrainingProcessor(db.Paths);
        await StaDispatcher.RunAsync(async dispatcher =>
        {
            var bus = new LiveEventBus(dispatcher);
            var time = new ManualTimeProvider();
            using var vm = new TypingTrainerViewModel(bus, processor, time);
            var finished = 0;
            vm.SessionFinished += _ => finished++;
            vm.SourceText = "  ";

            vm.StartCommand.Execute(null);
            bus.PublishKeyInput(Keys.Space, shift: false);
            await StaDispatcher.FlushAsync(dispatcher);
            time.Advance(TimeSpan.FromSeconds(12));
            vm.PauseCommand.Execute(null);
            Assert.True(vm.IsTextLocked);

            time.Advance(TimeSpan.FromMinutes(10));
            vm.FinishCommand.Execute(null);
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (finished == 0 && DateTime.UtcNow < deadline)
                await StaDispatcher.FlushAsync(dispatcher);

            Assert.Equal(1, finished);
            Assert.Equal(12, vm.ElapsedSeconds);
            Assert.False(vm.IsTextLocked);
        });

        var saved = Assert.Single(await processor.GetRecentAsync());
        Assert.Equal(12, saved.DurationSeconds);
    }

    [Fact]
    public async Task Trainer_BlocksStartResetAndTextEdits_WhileSaving_AndReportsTheSavedAttempt()
    {
        var store = new BlockingResultStore();
        await StaDispatcher.RunAsync(async dispatcher =>
        {
            var bus = new LiveEventBus(dispatcher);
            using var vm = new TypingTrainerViewModel(bus, store, new ManualTimeProvider());
            var results = new List<TrainingSessionResult>();
            vm.SessionFinished += results.Add;
            vm.SourceText = " ";

            vm.StartCommand.Execute(null);
            bus.PublishKeyInput(Keys.Space, shift: false);   // finishes the text, save starts and waits
            await StaDispatcher.FlushAsync(dispatcher);
            Assert.Equal(1, store.Calls);
            Assert.False(vm.CanStart);
            Assert.True(vm.IsTextLocked);

            vm.StartCommand.Execute(null);
            vm.ResetCommand.Execute(null);
            Assert.False(vm.IsRunning);
            Assert.Equal(1, vm.CorrectChars);

            store.Complete();
            await StaDispatcher.FlushAsync(dispatcher);

            var result = Assert.Single(results);
            Assert.True(result.IsSaved);
            Assert.Equal(1, result.CorrectChars);
            Assert.True(vm.CanStart);
            Assert.False(vm.IsTextLocked);

            // The next attempt starts clean and can be saved again.
            vm.StartCommand.Execute(null);
            bus.PublishKeyInput(Keys.Space, shift: false);
            await StaDispatcher.FlushAsync(dispatcher);
            store.Complete();
            await StaDispatcher.FlushAsync(dispatcher);
            Assert.Equal(2, store.Calls);
            Assert.Equal(2, results.Count);
        });
    }

    private sealed class BlockingResultStore : ITypingTrainingResultStore
    {
        private TaskCompletionSource _pending = new();

        public int Calls { get; private set; }

        public Task SaveResultAsync(string language, int textLength, int correctChars, int errors,
            double accuracy, double cpm, double wpm, int durationSeconds)
        {
            Calls++;
            _pending = new TaskCompletionSource();
            return _pending.Task;
        }

        public void Complete() => _pending.TrySetResult();
    }
}
