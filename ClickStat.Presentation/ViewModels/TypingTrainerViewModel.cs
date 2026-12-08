using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Threading;
using ClickStat.Infrastructure.Data.Abstractions;
using ClickStat.Infrastructure.Services;
using ClickStat.Presentation.Model;
using ClickStat.Presentation.Services;

namespace ClickStat.Presentation.ViewModels;

public sealed class TrainingKeyStat : INotifyPropertyChanged
{
    public string KeyName { get; init; } = "";

    private int _count;
    public int Count
    {
        get => _count;
        set
        {
            if (_count == value) return;
            _count = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class TypingTrainerViewModel : INotifyPropertyChanged, IDisposable
{
    private const int PreviewPageLength = 48;
    private readonly LiveEventBus _liveBus;
    private readonly ITypingTrainingResultStore _resultStore;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _keyFlashTimer;
    private readonly DispatcherTimer _layoutTimer;
    private readonly Dictionary<string, TrainingKeyStat> _keyStats = new(StringComparer.OrdinalIgnoreCase);
    private readonly TypingTrainingSession _session;
    private bool _disposed;
    private bool _resultSaved;
    private bool _isFinishing;
    // Changes on every reset, so a save that finishes late cannot mark a newer attempt as saved.
    private int _attempt;

    public event Action<TrainingSessionResult>? SessionFinished;

    public TypingTrainerViewModel(LiveEventBus liveBus, ITypingTrainingResultStore resultStore, TimeProvider? time = null)
    {
        _liveBus = liveBus;
        _resultStore = resultStore;
        _session = new TypingTrainingSession(time);
        StartCommand = new RelayCommand(_ => Start());
        PauseCommand = new RelayCommand(_ => TogglePause());
        ResetCommand = new RelayCommand(_ => Reset());
        FinishCommand = new RelayCommand(async _ => await FinishAsync());

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => RefreshTiming();
        _keyFlashTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        _keyFlashTimer.Tick += (_, _) =>
        {
            _keyFlashTimer.Stop();
            ActiveKeyName = "";
            ActiveKeyIsError = false;
        };
        _layoutTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _layoutTimer.Tick += (_, _) => UpdateLayoutInfo();
        _layoutTimer.Start();
        UpdateLayoutInfo(force: true);
        _liveBus.KeyInput += OnKeyInput;
        UpdatePreview();
    }

    public string SourceText
    {
        get => _session.SourceText;
        set
        {
            if (_session.SourceText == value) return;
            _session.SourceText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanStart));
            if (!IsRunning && !IsPaused)
                ResetProgressOnly();
        }
    }

    private string _typedPrefix = "";
    public string TypedPrefix
    {
        get => _typedPrefix;
        private set { _typedPrefix = value; OnPropertyChanged(); }
    }

    private string _currentCharacter = "";
    public string CurrentCharacter
    {
        get => _currentCharacter;
        private set { _currentCharacter = value; OnPropertyChanged(); }
    }

    private string _currentSpace = "";
    public string CurrentSpace
    {
        get => _currentSpace;
        private set { _currentSpace = value; OnPropertyChanged(); }
    }

    private string _upcomingText = "";
    public string UpcomingText
    {
        get => _upcomingText;
        private set { _upcomingText = value; OnPropertyChanged(); }
    }

    private string _status = "";
    public string Status
    {
        get => _status;
        private set { _status = value; OnPropertyChanged(); }
    }

    private string _lastError = "";
    public string LastError
    {
        get => _lastError;
        private set { _lastError = value; OnPropertyChanged(); }
    }

    public bool IsRunning => _session.IsRunning;
    public bool IsPaused => _session.IsPaused;
    public int Position => _session.Position;
    public int CorrectChars => _session.CorrectChars;
    public int Errors => _session.Errors;

    private double _cpm;
    public double Cpm
    {
        get => _cpm;
        private set { if (Math.Abs(_cpm - value) < 0.01) return; _cpm = value; OnPropertyChanged(); }
    }

    private double _wpm;
    public double Wpm
    {
        get => _wpm;
        private set { if (Math.Abs(_wpm - value) < 0.01) return; _wpm = value; OnPropertyChanged(); }
    }

    private int _elapsedSeconds;
    public int ElapsedSeconds
    {
        get => _elapsedSeconds;
        private set { if (_elapsedSeconds == value) return; _elapsedSeconds = value; OnPropertyChanged(); }
    }

    public int TotalCharacters => _session.TotalCharacters;
    public int RemainingCharacters => _session.RemainingCharacters;
    public double ProgressPercent => _session.ProgressPercent;
    public double Accuracy => _session.Accuracy;
    public bool CanStart => !IsRunning && !_isFinishing && !string.IsNullOrEmpty(SourceText);
    public bool IsTextLocked => IsRunning || IsPaused || _isFinishing;
    public string DetectedLanguage => _session.DetectedLanguage;
    public ObservableCollection<TrainingKeyStat> KeyStats { get; } = new();
    public Dictionary<string, int> SessionKeyCounts { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    private string _layoutCode = "EN";
    public string LayoutCode
    {
        get => _layoutCode;
        private set { if (_layoutCode == value) return; _layoutCode = value; OnPropertyChanged(); }
    }

    private string _activeKeyName = "";
    public string ActiveKeyName
    {
        get => _activeKeyName;
        private set { if (_activeKeyName == value) return; _activeKeyName = value; OnPropertyChanged(); }
    }

    private bool _activeKeyIsError;
    public bool ActiveKeyIsError
    {
        get => _activeKeyIsError;
        private set { if (_activeKeyIsError == value) return; _activeKeyIsError = value; OnPropertyChanged(); }
    }

    public ICommand StartCommand { get; }
    public ICommand PauseCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand FinishCommand { get; }

    private void Start()
    {
        if (!CanStart) return;

        ResetProgressOnly();
        _session.Start();
        NotifyRunStateChanged();
        Status = Loc("Training.StartedStatus");
        _timer.Start();
    }

    private void TogglePause()
    {
        if (!IsRunning && !IsPaused) return;

        if (IsRunning)
        {
            _session.Pause();
            RefreshTiming();
            _timer.Stop();
            Status = Loc("Training.PausedStatus");
        }
        else
        {
            _session.Resume();
            _timer.Start();
            Status = Loc("Training.ResumedStatus");
        }
        NotifyRunStateChanged();
    }

    private void Reset()
    {
        if (_isFinishing) return;
        _timer.Stop();
        ResetProgressOnly();
        Status = "";
    }

    private async Task FinishAsync()
    {
        if (Position == 0 || _resultSaved || _isFinishing)
            return;

        // Start, Reset and text edits stay blocked until the save completes.
        _isFinishing = true;
        var attempt = _attempt;

        try
        {
            _session.Stop();
            RefreshTiming();
            NotifyRunStateChanged();
            _timer.Stop();

            // Capture the result before awaiting, so it describes this attempt only.
            var language = DetectedLanguage;
            var textLength = TotalCharacters;
            var correctChars = CorrectChars;
            var errors = Errors;
            var accuracy = Accuracy;
            var cpm = Cpm;
            var wpm = Wpm;
            var duration = Math.Max(ElapsedSeconds, 1);

            var saved = false;
            string saveError = "";
            try
            {
                await _resultStore.SaveResultAsync(
                    language, textLength, correctChars, errors, accuracy, cpm, wpm, duration);
                saved = true;
            }
            catch (Exception ex)
            {
                saveError = ex.Message;
            }

            if (attempt == _attempt)
            {
                _resultSaved = saved;
                Status = Loc(saved ? "Training.ResultSavedStatus" : "Training.SaveFailedStatus");
            }

            SessionFinished?.Invoke(new TrainingSessionResult(language, textLength,
                correctChars, errors, accuracy, cpm, wpm, duration, saved, saveError));
        }
        finally
        {
            _isFinishing = false;
            NotifyRunStateChanged();
        }
    }

    private async void OnKeyInput(Keys key, bool shift)
    {
        if (!IsRunning || _disposed || _session.IsComplete)
            return;

        if (IsIgnoredKey(key))
            return;

        var actual = ResolveInputCharacter(key, shift);
        if (!actual.HasValue)
            return;

        var keyName = key.ToString();
        var result = _session.Accept(actual.Value, out var expected);
        if (result == TypingTrainingInputResult.Ignored)
            return;

        // The session keyboard counts every accepted press, mistakes included.
        AddKeyStat(keyName);
        if (result == TypingTrainingInputResult.Correct)
        {
            FlashKey(keyName, isError: false);
            LastError = "";
            NotifyProgressChanged();
            UpdatePreview();
            RefreshTiming();

            if (_session.IsComplete)
                await FinishAsync();
        }
        else
        {
            FlashKey(keyName, isError: true);
            NotifyProgressChanged();
            LastError = string.Format(
                Loc("Training.ExpectedGot"),
                TypingTrainingSession.DisplayChar(expected),
                TypingTrainingSession.DisplayChar(actual.Value));
        }
    }

    private static char? ResolveInputCharacter(Keys key, bool shift)
    {
        if (key is Keys.Enter or Keys.Return) return '\n';
        if (key == Keys.Tab) return '\t';
        if (key == Keys.Space) return ' ';
        return KeyTextResolver.ResolveChar(key, shift);
    }

    private void AddKeyStat(string keyName)
    {
        if (!_keyStats.TryGetValue(keyName, out var stat))
        {
            stat = new TrainingKeyStat { KeyName = keyName };
            _keyStats[keyName] = stat;
            KeyStats.Add(stat);
        }

        stat.Count++;
        SessionKeyCounts[keyName] = stat.Count;
        OnPropertyChanged(nameof(SessionKeyCounts));
    }

    private void FlashKey(string keyName, bool isError)
    {
        ActiveKeyName = keyName;
        ActiveKeyIsError = isError;
        _keyFlashTimer.Stop();
        _keyFlashTimer.Start();
    }

    private void RefreshTiming()
    {
        ElapsedSeconds = _session.ElapsedSeconds;
        (Cpm, Wpm) = TypingTrainingSession.CalculateSpeed(CorrectChars, ElapsedSeconds);
    }

    private void ResetProgressOnly()
    {
        _attempt++;
        _resultSaved = false;
        _keyStats.Clear();
        SessionKeyCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        KeyStats.Clear();
        _session.ResetProgress();
        Cpm = 0;
        Wpm = 0;
        ElapsedSeconds = 0;
        LastError = "";
        NotifyRunStateChanged();
        NotifyProgressChanged();
        OnPropertyChanged(nameof(SessionKeyCounts));
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        var preview = _session.GetPreview(PreviewPageLength);
        TypedPrefix = preview.TypedPrefix;
        CurrentCharacter = preview.CurrentCharacter;
        CurrentSpace = preview.CurrentSpace;
        UpcomingText = preview.UpcomingText;
    }

    private static bool IsIgnoredKey(Keys key) =>
        key is Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey
            or Keys.ControlKey or Keys.LControlKey or Keys.RControlKey
            or Keys.Menu or Keys.LMenu or Keys.RMenu
            or Keys.Capital;

    private static string Loc(string key) => LocalizationService.Instance[key];

    private void NotifyRunStateChanged()
    {
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(IsPaused));
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(IsTextLocked));
    }

    private void NotifyProgressChanged()
    {
        OnPropertyChanged(nameof(Position));
        OnPropertyChanged(nameof(CorrectChars));
        OnPropertyChanged(nameof(Errors));
        OnPropertyChanged(nameof(TotalCharacters));
        OnPropertyChanged(nameof(RemainingCharacters));
        OnPropertyChanged(nameof(ProgressPercent));
        OnPropertyChanged(nameof(Accuracy));
        OnPropertyChanged(nameof(DetectedLanguage));
    }

    private void UpdateLayoutInfo(bool force = false)
    {
        var (code, _) = LayoutService.GetCurrent();
        if (!force && code == LayoutCode) return;
        LayoutCode = code;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _keyFlashTimer.Stop();
        _layoutTimer.Stop();
        _liveBus.KeyInput -= OnKeyInput;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
