using ClickStat.Core.Interfaces;
using ClickStat.Infrastructure.Data.Model;

namespace ClickStat.Tests.Helpers;

internal sealed class FakeMouseStatisticsService : IMouseStatisticsService
{
    public Func<Task<List<MouseStatistics>>>? ReadButtonsAsync { get; set; }
    public MouseScrollStatistics? ScrollResult { get; set; }
    public bool IsRegistered(int buttonCode) => true;
    public void TrackButtonClick(int buttonCode, string buttonName) { }
    public void TrackScroll(int notches) { }
    public void TrackClickPosition() { }
    public void TrackMovement(long distanceUnits, int x, int y) { }
    public Task RegisterCustomButton(int buttonCode, string buttonName) => Task.CompletedTask;
    public Task<List<MouseStatistics>> GetButtonStatistics() =>
        ReadButtonsAsync?.Invoke() ?? Task.FromResult(new List<MouseStatistics>());
    public Task<MouseScrollStatistics?> GetScrollStatistics() => Task.FromResult(ScrollResult);
    public Task<CursorHeatmap> GetCursorHeatmapAsync() =>
        Task.FromResult(new CursorHeatmap(0, 0, 1920, 1080, 96, 54, [], []));
    public Task FlushAsync() => Task.CompletedTask;
    public Task OnApplicationExitAsync() => Task.CompletedTask;
}

internal sealed class FakeKeyStatisticsService : IGetDataClick
{
    public Task<List<KeyStatistics>> GetKeyStatistics() => Task.FromResult(new List<KeyStatistics>());
    public Task<List<KeyStatistics>> GetKeyStatisticsByKeyCode(int keyCode) => GetKeyStatistics();
    public Task<List<KeyStatistics>> GetKeyStatisticsByKeyName(string keyName) => GetKeyStatistics();
    public Task<List<KeyStatisticsForTheDay>> GetKeyStatisticsForTheDay(DateTime date) =>
        Task.FromResult(new List<KeyStatisticsForTheDay>());
    public Task<int> GetKeyStatisticsForTheAllTime() => Task.FromResult(0);
    public Task<Dictionary<DateTime, int>> GetDailyClickCounts(DateTime from, DateTime to) =>
        Task.FromResult(new Dictionary<DateTime, int>());
}

internal sealed class FakeTypingTrainerWindowService : ClickStat.Presentation.Services.ITypingTrainerWindowService
{
    public int ShowCount { get; private set; }

    public event EventHandler? TrainerClosed;

    public void Show() => ShowCount++;

    public void RaiseClosed() => TrainerClosed?.Invoke(this, EventArgs.Empty);
}
