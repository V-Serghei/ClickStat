using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using System.Windows.Input;
using ClickStat.Infrastructure.Data;
using ClickStat.Infrastructure.Data.Model;
using ClickStat.Presentation.Services;

namespace ClickStat.Presentation.ViewModels;

public class WordsViewModel : INotifyPropertyChanged
{
    private readonly WordProcessor _wordProcessor;
    private int _loadVersion;

    private bool _isLoading;
    public bool IsLoading { get => _isLoading; private set { _isLoading = value; OnPropertyChanged(); } }
    private bool _loadFailed;
    public bool LoadFailed { get => _loadFailed; set { _loadFailed = value; OnPropertyChanged(); } }
    private string? _exclusionsError;

    public string? ExclusionsError
    {
        get => _exclusionsError;
        private set
        {
            _exclusionsError = value;
            OnPropertyChanged();
        }
    }

    public ObservableCollection<WordStatistics> TopWords { get; } = new();

    public ObservableCollection<WordLanguageOption> Languages { get; } = new();
    public LocalizationService Loc => LocalizationService.Instance;

    public long TotalTyped
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    }

    public int UniqueCount
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    }

    public WordLanguageOption? SelectedLanguage
    {
        get;
        private set
        {
            if (field == value) return;
            field = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LanguageTitle));
        }
    }

    public string LanguageTitle => SelectedLanguage?.DisplayName ?? Loc["Words.NoLayouts"];

    public ICommand SelectLanguageCommand { get; }
    public ICommand RefreshCommand { get; }

    public WordsViewModel(WordProcessor wordProcessor)
    {
        _wordProcessor = wordProcessor;
        RefreshCommand = new RelayCommand(_ => _ = LoadAsync());
        SelectLanguageCommand = new RelayCommand(p =>
        {
            if (p is WordLanguageOption option)
                SetLanguage(option);
        });
        RefreshLanguageOptions();
    }

    public Task LoadAsync()
    {
        if (IsLoading || !_wordProcessor.CaptureEnabled) return Task.CompletedTask;
        RefreshLanguageOptions();
        return LoadSelectedLanguageAsync(refreshHistory: true);
    }

    private async Task LoadSelectedLanguageAsync(bool refreshHistory)
    {
        if (!_wordProcessor.CaptureEnabled || SelectedLanguage is null) return;
        var languageCode = SelectedLanguage.Code;
        using var timing = ClickStat.Infrastructure.Diagnostics.PerformanceLog.Measure("words.load_view");
        int version = ++_loadVersion;
        IsLoading = true;
        LoadFailed = false;
        TopWords.Clear();
        TotalTyped = 0;
        UniqueCount = 0;
        await Task.Yield();
        try
        {
            var loaded = await Task.Run(async () =>
            {
                string? exclusionsError = null;
                if (refreshHistory)
                {
                    exclusionsError = _wordProcessor.ReloadExclusions();
                    await _wordProcessor.FlushAsync();
                    await _wordProcessor.AnalyzeHistoryAsync();
                }
                var statistics = await _wordProcessor.GetStatisticsAsync(languageCode);
                return (
                    Statistics: statistics,
                    ExclusionsError: exclusionsError);
            });

            if (version != _loadVersion || !_wordProcessor.CaptureEnabled) return;

            if (refreshHistory) ExclusionsError = loaded.ExclusionsError;
            foreach (var word in loaded.Statistics.Words) TopWords.Add(word);
            TotalTyped = loaded.Statistics.TotalTyped;
            UniqueCount = loaded.Statistics.UniqueCount;
        }
        catch (Exception)
        {
            if (version == _loadVersion) LoadFailed = true;
        }
        finally { if (version == _loadVersion) IsLoading = false; }
    }

    public void ClearData()
    {
        _loadVersion++;
        IsLoading = false;
        LoadFailed = false;
        TopWords.Clear();
        TotalTyped = 0;
        UniqueCount = 0;
    }

    private void SetLanguage(WordLanguageOption language)
    {
        if (SelectedLanguage?.Code == language.Code) return;
        SelectedLanguage = language;
        _ = LoadSelectedLanguageAsync(refreshHistory: false);
    }

    private void RefreshLanguageOptions()
    {
        var existing = SelectedLanguage?.Code;
        Languages.Clear();

        foreach (var culture in GetInstalledCultures())
            Languages.Add(new WordLanguageOption(culture));

        SelectedLanguage = Languages.FirstOrDefault(x => x.Code == existing)
            ?? Languages.FirstOrDefault(x => x.Code.Equals("RU", StringComparison.OrdinalIgnoreCase))
            ?? Languages.FirstOrDefault()
            ?? new WordLanguageOption(CultureInfo.GetCultureInfo("en-US"));
    }

    private static IEnumerable<CultureInfo> GetInstalledCultures()
    {
        return InputLanguage.InstalledInputLanguages
            .Cast<InputLanguage>()
            .Select(x => x.Culture)
            .GroupBy(x => x.TwoLetterISOLanguageName, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(x => x.NativeName);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? n = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

public sealed class WordLanguageOption
{
    public string Code { get; }
    public string DisplayName { get; }
    public string WordGroup { get; }

    public WordLanguageOption(CultureInfo culture)
    {
        Code = culture.TwoLetterISOLanguageName.ToUpperInvariant();
        DisplayName = culture.NativeName.Length > 0
            ? culture.NativeName[..1].ToUpper(culture) + culture.NativeName[1..]
            : Code;
        WordGroup = Code is "RU" or "UK" or "BG" or "SR" or "BE" ? "RU" : "EN";
    }

    public bool MatchesWord(WordStatistics word)
    {
        return string.Equals(
            word.LanguageCode,
            Code,
            StringComparison.OrdinalIgnoreCase);
    }
    
}
