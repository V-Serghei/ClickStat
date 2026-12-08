using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Media;
using ClickStat.Infrastructure.Data;
using ClickStat.Infrastructure.Data.Model;
using ClickStat.Presentation.Model;
using ClickStat.Presentation.Services;
using ClickStat.Presentation.ViewModels;
using ClickStat.Presentation.Views;
using ClickStat.Tests.Helpers;

namespace ClickStat.Tests;

public sealed class LiveFeedbackViewModelTests
{
    [Theory]
    [InlineData((int)MouseButtons.Left, "LeftMouseSurface")]
    [InlineData((int)MouseButtons.Right, "RightMouseSurface")]
    [InlineData((int)MouseButtons.Middle, "MouseWheelSurface")]
    [InlineData((int)MouseButtons.XButton1, "BackMouseSurface")]
    [InlineData((int)MouseButtons.XButton2, "ForwardMouseSurface")]
    public Task MouseDiagram_AllButtonsHighlightAndCountImmediately(int code, string surfaceName) =>
        StaDispatcher.RunAsync(async dispatcher =>
        {
            var bus = new LiveEventBus(dispatcher);
            var vm = new MouseViewModel(new FakeMouseStatisticsService(), bus) { IsLiveActive = true };
            var view = new MouseView { DataContext = vm };
            view.Measure(new Size(1100, 700));
            view.Arrange(new Rect(0, 0, 1100, 700));
            await StaDispatcher.FlushAsync(dispatcher);

            bus.PublishMouseButton(code);
            await StaDispatcher.FlushAsync(dispatcher);

            var stat = GetButton(vm, code);
            Assert.Equal(1, stat.Count);
            Assert.True(stat.IsActive);
            var surface = Assert.IsType<Border>(view.FindName(surfaceName));
            Assert.Equal(Color.FromRgb(0xAA, 0x70, 0xFF), Assert.IsType<SolidColorBrush>(surface.Background).Color);

            vm.IsLiveActive = false;
            await StaDispatcher.FlushAsync(dispatcher);
            Assert.False(stat.IsActive);
            Assert.NotEqual(Color.FromRgb(0xAA, 0x70, 0xFF), Assert.IsType<SolidColorBrush>(surface.Background).Color);
        });

    [Fact]
    public Task MouseScroll_PreservesBothDirections_AndFlashesWheel() =>
        StaDispatcher.RunAsync(async dispatcher =>
        {
            var bus = new LiveEventBus(dispatcher);
            var vm = new MouseViewModel(new FakeMouseStatisticsService(), bus) { IsLiveActive = true };
            bus.PublishMouseScroll(3);
            bus.PublishMouseScroll(-2);
            await StaDispatcher.FlushAsync(dispatcher);
            Assert.Equal(3L, vm.ScrollUpNotches);
            Assert.Equal(2L, vm.ScrollDownNotches);
            Assert.True(vm.IsWheelActive);
            Assert.True(vm.IsScrollUpActive);
            Assert.True(vm.IsScrollDownActive);
            vm.IsLiveActive = false;
            Assert.False(vm.IsWheelActive);
        });

    [Fact]
    public Task MouseHighlight_ExpiresWithoutLosingTheCounter() =>
        StaDispatcher.RunAsync(async dispatcher =>
        {
            var bus = new LiveEventBus(dispatcher);
            var vm = new MouseViewModel(new FakeMouseStatisticsService(), bus) { IsLiveActive = true };
            var expired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            vm.LeftButton.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(MouseButtonStat.IsActive) && !vm.LeftButton.IsActive)
                    expired.TrySetResult();
            };
            bus.PublishMouseButton((int)MouseButtons.Left);
            await StaDispatcher.FlushAsync(dispatcher);
            Assert.True(vm.LeftButton.IsActive);
            await expired.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(1L, vm.LeftButton.Count);
            vm.IsLiveActive = false;
        });

    [Fact]
    public Task HiddenMouseTab_DoesNotRaiseCounterNotifications_ButRetainsCounts() =>
        StaDispatcher.RunAsync(async dispatcher =>
        {
            var bus = new LiveEventBus(dispatcher);
            var vm = new MouseViewModel(new FakeMouseStatisticsService(), bus);
            var notifications = 0;
            vm.LeftButton.PropertyChanged += (_, _) => notifications++;
            for (var i = 0; i < 1000; i++) bus.PublishMouseButton((int)MouseButtons.Left);
            bus.PublishMouseScroll(12);
            await StaDispatcher.FlushAsync(dispatcher);
            Assert.Equal(1000L, vm.LeftButton.Count);
            Assert.Equal(0, notifications);
            Assert.False(vm.LeftButton.IsActive);

            vm.IsLiveActive = true;
            Assert.Equal(1000L, vm.LeftButton.Count);
            Assert.Equal(12L, vm.ScrollUpNotches);
            Assert.False(vm.LeftButton.IsActive);
            vm.IsLiveActive = false;
        });

    [Fact]
    public async Task Keyboard_CountsEveryPress_FlashesOnlyWhenVisible_AndNotifiesOncePerBatch()
    {
        using var db = new TestDatabase();
        await StaDispatcher.RunAsync(async dispatcher =>
        {
            var bus = new LiveEventBus(dispatcher);
            var vm = new KeyboardViewModel(new FakeKeyStatisticsService(), bus,
                new InputTemplateProcessor(db.Paths), new TypingTrainingProcessor(db.Paths));
            var countNotifications = 0;
            vm.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(KeyboardViewModel.KeyCounts)) countNotifications++;
            };
            for (var i = 0; i < 10; i++) bus.PublishKey("A");
            await StaDispatcher.FlushAsync(dispatcher);
            Assert.Equal(10, vm.KeyCounts["A"]);
            Assert.Empty(vm.FlashingKeys);
            Assert.Equal(0, countNotifications);

            vm.IsLiveActive = true;
            countNotifications = 0;
            bus.PublishKey("A");
            bus.PublishKey("A");
            bus.PublishKey("B");
            await StaDispatcher.FlushAsync(dispatcher);
            Assert.Equal(12, vm.KeyCounts["A"]);
            Assert.Equal(1, vm.KeyCounts["B"]);
            Assert.Contains("A", vm.FlashingKeys);
            Assert.Contains("B", vm.FlashingKeys);
            Assert.Equal(1, countNotifications);
            vm.IsLiveActive = false;
            Assert.Empty(vm.FlashingKeys);
        });
    }

    [Fact]
    public Task MouseReload_DoesNotRollBackEventsDeliveredDuringTheRead() =>
        StaDispatcher.RunAsync(async dispatcher =>
        {
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var result = new TaskCompletionSource<List<MouseStatistics>>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var service = new FakeMouseStatisticsService
            {
                ReadButtonsAsync = () => { started.TrySetResult(); return result.Task; },
                ScrollResult = new MouseScrollStatistics { Id = 1, ScrollUpNotches = 10 }
            };
            var bus = new LiveEventBus(dispatcher);
            var vm = new MouseViewModel(service, bus) { IsLiveActive = true };
            vm.LeftButton.Count = 100;
            bus.PublishMouseScroll(10);
            await StaDispatcher.FlushAsync(dispatcher);
            var loading = vm.LoadDataAsync();
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            bus.PublishMouseButton((int)MouseButtons.Left);
            bus.PublishMouseScroll(2);
            await StaDispatcher.FlushAsync(dispatcher);
            result.SetResult([new MouseStatistics
            {
                ButtonCode = (int)MouseButtons.Left, ButtonName = "Left", Count = 100, IsRegistered = true
            }]);
            await loading;
            Assert.Equal(101L, vm.LeftButton.Count);
            Assert.Equal(12L, vm.ScrollUpNotches);
            vm.IsLiveActive = false;
        });

    [Fact]
    public Task ThemeBrushes_AreReusedAndFrozen() => StaDispatcher.RunAsync(_ =>
    {
        var theme = ThemeService.Instance;
        Assert.Same(theme.CardBackground, theme.CardBackground);
        Assert.Same(theme.PrimaryText, theme.PrimaryText);
        Assert.True(theme.CardBackground.IsFrozen);
        Assert.True(theme.PrimaryText.IsFrozen);
        return Task.CompletedTask;
    });

    private static MouseButtonStat GetButton(MouseViewModel vm, int code) => (MouseButtons)code switch
    {
        MouseButtons.Left => vm.LeftButton,
        MouseButtons.Right => vm.RightButton,
        MouseButtons.Middle => vm.MiddleButton,
        MouseButtons.XButton1 => vm.BackButton,
        MouseButtons.XButton2 => vm.ForwardButton,
        _ => throw new ArgumentOutOfRangeException(nameof(code))
    };
}
