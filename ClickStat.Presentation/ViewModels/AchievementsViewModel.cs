using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Threading;
using ClickStat.Infrastructure.Diagnostics;
using ClickStat.Presentation.Services;
using ClickStat.Presentation.Services.Abstractions;
using ClickStat.Presentation.Views;

namespace ClickStat.Presentation.ViewModels;

public sealed record AchievementCard
{
    public string Id { get; init; } = "";
    public string Icon { get; init; } = "";
    public string Category { get; init; } = "";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public string Detail { get; init; } = "";
    public string Status { get; init; } = "";
    public long Current { get; init; }
    public long Target { get; init; }
    public double Percent { get; init; }
    public bool IsUnlocked { get; init; }
    public string UnlockedDate { get; init; } = "";
    public string Counter => $"{Math.Min(Current, Target):N0} / {Target:N0}";
}

public sealed record AchievementRow(IReadOnlyList<AchievementCard> Cards);

public sealed class AchievementsViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IAchievementService _service;
    private readonly TimeProvider _time;
    private DateTimeOffset _loadedAt = DateTimeOffset.MinValue;
    private string _loadedLanguage = "";
    private bool _disposed;
    public bool IsActive { get; set; } = true;
    public ObservableCollection<AchievementRow> Rows { get; } = new();
    private bool _isLoading;
    private string _error = "";
    private int _unlockedCount;
    private Task _loadTask = Task.CompletedTask;
    private readonly Dictionary<string, AchievementDetailWindow> _detailWindows = new();
    public ObservableCollection<AchievementCard> Items { get; } = new();
    public ICommand RefreshCommand { get; }
    public bool IsLoading { get => _isLoading; private set { _isLoading = value; OnPropertyChanged(); } }
    public string Error { get => _error; private set { _error = value; OnPropertyChanged(); } }
    public int UnlockedCount { get => _unlockedCount; private set { _unlockedCount = value; OnPropertyChanged(); } }
    public int TotalCount => Items.Count;

    public AchievementsViewModel(IAchievementService service, TimeProvider? timeProvider = null)
    {
        _service = service;
        _time = timeProvider ?? TimeProvider.System;
        RefreshCommand = new RelayCommand(_ => _ = LoadAsync(force: true));
        LocalizationService.Instance.PropertyChanged += OnLanguageChanged;
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (IsActive && args.PropertyName == nameof(LocalizationService.CurrentLanguage))
            _ = LoadAsync(force: true);
    }

    public Task LoadAsync(bool force = false) => LoadWithFlushAsync(null, force);

    public Task LoadWithFlushAsync(Func<Task>? flush, bool force = false)
    {
        if (_disposed || !IsActive) return Task.CompletedTask;
        if (!_loadTask.IsCompleted) return _loadTask;
        if (!force && Items.Count > 0 && _loadedLanguage == LocalizationService.Instance.CurrentLanguage
            && _time.GetUtcNow() - _loadedAt < TimeSpan.FromSeconds(10))
            return Task.CompletedTask;
        _loadTask = LoadCoreAsync(flush);
        return _loadTask;
    }

    private async Task LoadCoreAsync(Func<Task>? flush)
    {
        using var timing = PerformanceLog.Measure("achievements.load_view");
        IsLoading = true;
        Error = "";
        try
        {
            await Dispatcher.Yield(DispatcherPriority.Background);
            if (!IsActive || _disposed) return;
            if (flush is not null) await Task.Run(flush);
            var result = await _service.RefreshAsync();
            if (!IsActive || _disposed) return;
            var loc = LocalizationService.Instance;
            using var cardsTiming = PerformanceLog.Measure("achievements.build_cards");
            var cards = result.OrderByDescending(x => x.IsUnlocked).ThenBy(x => x.Category)
                .ThenBy(x => x.Target).Select(item => new AchievementCard
                {
                    Id = item.Id, Icon = item.Icon, Category = loc["Achievements." + item.Category],
                    Title = loc[item.TitleKey], Description = loc[item.DescriptionKey],
                    Detail = loc["Achievement." + item.Id + ".Detail"],
                    Status = item.IsUnlocked ? loc["Achievements.Earned"] : loc["Achievements.Locked"],
                    Current = item.Current, Target = item.Target, Percent = item.Percent,
                    IsUnlocked = item.IsUnlocked, UnlockedDate = item.UnlockedAt?.LocalDateTime.ToString("d") ?? ""
                }).ToList();

            var oldCount = Items.Count;
            for (var i = 0; i < cards.Count; i++)
            {
                var existingIndex = -1;
                for (var j = i; j < Items.Count; j++)
                    if (Items[j].Id == cards[i].Id) { existingIndex = j; break; }
                if (existingIndex < 0) Items.Insert(i, cards[i]);
                else
                {
                    if (existingIndex != i) Items.Move(existingIndex, i);
                    if (Items[i] != cards[i]) Items[i] = cards[i];
                }
            }
            while (Items.Count > cards.Count) Items.RemoveAt(Items.Count - 1);

            // Virtualize rows while preserving the existing three-card layout.
            var rowCount = (Items.Count + 2) / 3;
            for (var i = 0; i < rowCount; i++)
            {
                var rowCards = Items.Skip(i * 3).Take(3).ToArray();
                if (i >= Rows.Count) Rows.Add(new AchievementRow(rowCards));
                else if (!Rows[i].Cards.SequenceEqual(rowCards)) Rows[i] = new AchievementRow(rowCards);
            }
            while (Rows.Count > rowCount) Rows.RemoveAt(Rows.Count - 1);
            UnlockedCount = Items.Count(x => x.IsUnlocked);
            if (oldCount != Items.Count) OnPropertyChanged(nameof(TotalCount));
            _loadedAt = _time.GetUtcNow();
            _loadedLanguage = loc.CurrentLanguage;
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { IsLoading = false; }
    }

    public void Dispose()
    {
        _disposed = true;
        IsActive = false;
        LocalizationService.Instance.PropertyChanged -= OnLanguageChanged;
        foreach (var window in _detailWindows.Values.ToArray()) window.Close();
        _detailWindows.Clear();
    }

    public async Task OpenDetailAsync(string id, bool refresh = false)
    {
        if (refresh || Items.Count == 0 || !_loadTask.IsCompleted)
            await LoadAsync(force: refresh);
        var card = Items.FirstOrDefault(item => item.Id == id);
        if (card == null) return;
        if (_detailWindows.TryGetValue(id, out var existing) && existing.IsVisible)
        {
            existing.Activate();
            return;
        }
        var window = new AchievementDetailWindow
        {
            Owner = System.Windows.Application.Current.MainWindow,
            DataContext = card
        };
        window.Closed += (_, _) => _detailWindows.Remove(id);
        _detailWindows[id] = window;
        window.Show();
        window.Activate();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
