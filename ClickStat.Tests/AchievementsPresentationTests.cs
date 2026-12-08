using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using ClickStat.Presentation.Services;
using ClickStat.Presentation.Services.Abstractions;
using ClickStat.Presentation.ViewModels;
using ClickStat.Presentation.Views;
using ClickStat.Tests.Helpers;

namespace ClickStat.Tests;

public sealed class AchievementsPresentationTests
{
    [Fact]
    public Task Reopening_ReusesCardsAndRows_WhileExplicitRefreshBypassesCache() =>
        StaDispatcher.RunAsync(async _ =>
        {
            var service = new FakeAchievements { Result = CreateProgress(9) };
            var time = new TestTime();
            using var vm = new AchievementsViewModel(service, time);
            await vm.LoadAsync();
            var card = vm.Items[0];
            var row = vm.Rows[0];
            var resets = 0;
            vm.Items.CollectionChanged += (_, args) =>
            {
                if (args.Action == NotifyCollectionChangedAction.Reset) resets++;
            };

            await vm.LoadAsync();
            Assert.Equal(1, service.Calls);
            await vm.LoadAsync(force: true);
            Assert.Equal(2, service.Calls);
            Assert.Same(card, vm.Items[0]);
            Assert.Same(row, vm.Rows[0]);
            Assert.Equal(0, resets);

            time.Now += TimeSpan.FromSeconds(11);
            await vm.LoadAsync();
            Assert.Equal(3, service.Calls);
        });

    [Fact]
    public Task ChangedProgress_ReplacesOnlyTheAffectedRow() => StaDispatcher.RunAsync(async _ =>
    {
        var service = new FakeAchievements { Result = CreateProgress(9) };
        using var vm = new AchievementsViewModel(service);
        await vm.LoadAsync();
        var firstRow = vm.Rows[0];
        var secondRow = vm.Rows[1];
        var unchangedCard = vm.Items[1];
        service.Result = service.Result.Select((item, i) => i == 0 ? item with { Current = 5 } : item).ToArray();

        await vm.LoadAsync(force: true);

        Assert.NotSame(firstRow, vm.Rows[0]);
        Assert.Same(secondRow, vm.Rows[1]);
        Assert.Same(unchangedCard, vm.Items[1]);
        Assert.Equal(5, vm.Items[0].Current);
        Assert.Equal(9, vm.TotalCount);
    });

    [Fact]
    public Task LeavingTab_DoesNotBuildCardsFromAnInFlightLoad() => StaDispatcher.RunAsync(async _ =>
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var result = new TaskCompletionSource<IReadOnlyList<AchievementProgress>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new FakeAchievements { Behavior = () => { started.TrySetResult(); return result.Task; } };
        using var vm = new AchievementsViewModel(service);
        var loading = vm.LoadAsync();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        vm.IsActive = false;
        result.TrySetResult(CreateProgress(60));
        await loading;

        Assert.Empty(vm.Items);
        Assert.Empty(vm.Rows);
        Assert.False(vm.IsLoading);
        await vm.LoadAsync(force: true);
        Assert.Equal(1, service.Calls);

        vm.IsActive = true;
        await vm.LoadAsync();
        Assert.Equal(2, service.Calls);
        Assert.Equal(60, vm.Items.Count);
    });

    [Fact]
    public Task ConcurrentLoads_ShareOneQuery_AndFailureCanBeRetried() => StaDispatcher.RunAsync(async _ =>
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var result = new TaskCompletionSource<IReadOnlyList<AchievementProgress>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new FakeAchievements { Behavior = () => { started.TrySetResult(); return result.Task; } };
        using var vm = new AchievementsViewModel(service);
        var first = vm.LoadAsync();
        var second = vm.LoadAsync(force: true);
        Assert.Same(first, second);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        result.SetException(new IOException("Simulated read failure."));
        await first;
        Assert.NotEmpty(vm.Error);
        Assert.False(vm.IsLoading);

        service.Behavior = null;
        service.Result = CreateProgress(2);
        await vm.LoadAsync();
        Assert.Equal(2, service.Calls);
        Assert.Empty(vm.Error);
        Assert.Equal(2, vm.Items.Count);
    });

    [Fact]
    public Task VirtualizedView_CreatesOnlyVisibleRows() => StaDispatcher.RunAsync(async dispatcher =>
    {
        var service = new FakeAchievements { Result = CreateProgress(300) };
        using var vm = new AchievementsViewModel(service);
        await vm.LoadAsync();
        var view = new AchievementsView { DataContext = vm };
        view.Measure(new Size(1000, 500));
        view.Arrange(new Rect(0, 0, 1000, 500));
        view.UpdateLayout();
        await StaDispatcher.FlushAsync(dispatcher);
        var list = Assert.IsType<ListBox>(view.FindName("AchievementList"));

        Assert.True(VirtualizingPanel.GetIsVirtualizing(list));
        Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(list));
        Assert.Equal(100, list.Items.Count);
        Assert.NotNull(list.ItemContainerGenerator.ContainerFromIndex(0));
        Assert.Null(list.ItemContainerGenerator.ContainerFromIndex(99));
    });

    private static IReadOnlyList<AchievementProgress> CreateProgress(int count) => Enumerable.Range(0, count)
        .Select(i => new AchievementProgress($"test-{i}", "A", "Keyboard", "title", "description", 0, i + 10, null))
        .ToArray();

    private sealed class FakeAchievements : IAchievementService
    {
        public IReadOnlyList<AchievementProgress> Result { get; set; } = [];
        public Func<Task<IReadOnlyList<AchievementProgress>>>? Behavior { get; set; }
        public int Calls { get; private set; }
        public Task<IReadOnlyList<AchievementProgress>> RefreshAsync()
        {
            Calls++;
            return Behavior?.Invoke() ?? Task.FromResult(Result);
        }
    }

    private sealed class TestTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 11, 12, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
