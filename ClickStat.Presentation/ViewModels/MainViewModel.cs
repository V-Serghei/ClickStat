using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Input;
using ClickStat.Core.Helpers;
using ClickStat.Core.Interfaces;
using ClickStat.Core.Services;
using ClickStat.Infrastructure.Data;
using ClickStat.Presentation.Services;
using ClickStat.Presentation.Views;
using System.Windows.Forms;

namespace ClickStat.Presentation.ViewModels
{
    public enum AppPage
    {
        Overview, Keyboard, Mouse, Activity, Words, Apps, Gamepads, Training, Achievements, Settings
    }

    public class NavItem
    {
        public string  Icon  { get; init; } = "";
        public string  LabelKey { get; init; } = "";
        public string  Label => LocalizationService.Instance[LabelKey];
        public AppPage Page  { get; init; }
    }

    public class MainViewModel : INotifyPropertyChanged
    {
        // ── Services ────────────────────────────────────────────────────────
        private readonly IInputMonitorService    _inputMonitorService;
        private readonly IMouseMonitorService    _mouseMonitorService;
        private readonly ISavingClick            _savingClickService;
        private readonly IMouseStatisticsService _mouseStatisticsService;
        private readonly IStartupService         _startupService;
        private readonly LiveEventBus            _liveBus;
        private readonly WordProcessor           _wordProcessor;
        private readonly HourlyActivityProcessor _hourlyProcessor;
        private readonly AppUsageProcessor       _appUsageProcessor;
        private readonly InputTemplateProcessor  _inputTemplateProcessor;
        private readonly BreakReminderService    _breakReminder;
        private readonly ITrayService _trayService;
        private bool _isTemplatePickerOpen;
        private InputTemplatePickerDialog? _templatePickerDialog;
        private bool _isSelectionCaptureInProgress;

        // ── ViewModels ──────────────────────────────────────────────────────
        public OverviewViewModel  OverviewVm  { get; }
        public KeyboardViewModel  KeyboardVm  { get; }
        public MouseViewModel     MouseVm     { get; }
        public ActivityViewModel  ActivityVm  { get; }
        public WordsViewModel     WordsVm     { get; }
        public AppsViewModel      AppsVm      { get; }
        public GamepadsViewModel  GamepadsVm  { get; }
        public TrainingProgressViewModel TrainingVm { get; }
        public AchievementsViewModel AchievementsVm { get; }
        public SettingsViewModel  SettingsVm  { get; }
        public LocalizationService Loc => LocalizationService.Instance;
        public ICommand SetUiLanguageCommand { get; } = new SetUiLanguageCommand();

        // ── Navigation ──────────────────────────────────────────────────────
        public ObservableCollection<NavItem> NavItems { get; } = new()
        {
            new NavItem { Icon = "\U0001F4CA", LabelKey = "Nav.Overview", Page = AppPage.Overview },
            new NavItem { Icon = "\u2328", LabelKey = "Nav.Keyboard", Page = AppPage.Keyboard },
            new NavItem { Icon = "\U0001F5B1", LabelKey = "Nav.Mouse", Page = AppPage.Mouse },
            new NavItem { Icon = "\U0001F4C8", LabelKey = "Nav.Activity", Page = AppPage.Activity },
            new NavItem { Icon = "\U0001F4BB", LabelKey = "Nav.Apps", Page = AppPage.Apps },
            new NavItem { Icon = "\U0001F3AE", LabelKey = "Nav.Gamepads", Page = AppPage.Gamepads },
            new NavItem { Icon = "★", LabelKey = "Nav.Achievements", Page = AppPage.Achievements },
            new NavItem { Icon = "\u2699", LabelKey = "Nav.Settings", Page = AppPage.Settings },
        };

        private AppPage _activePage = AppPage.Overview;
        public AppPage ActivePage
        {
            get => _activePage;
            set
            {
                if (value == AppPage.Words && !_wordProcessor.CaptureEnabled) return;
                if (_activePage == value) return;
                _activePage = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CurrentPageVm));
                UpdateLiveMode(value);
            }
        }

        public object CurrentPageVm => ActivePage switch
        {
            AppPage.Overview  => OverviewVm,
            AppPage.Keyboard  => KeyboardVm,
            AppPage.Mouse     => MouseVm,
            AppPage.Activity  => ActivityVm,
            AppPage.Words     => WordsVm,
            AppPage.Apps      => AppsVm,
            AppPage.Gamepads  => GamepadsVm,
            AppPage.Training  => TrainingVm,
            AppPage.Achievements => AchievementsVm,
            AppPage.Settings  => SettingsVm,
            _                 => OverviewVm
        };

        // ── Startup ─────────────────────────────────────────────────────────
        private bool _isInStartup;
        public bool IsInStartup
        {
            get => _isInStartup;
            set
            {
                if (_isInStartup == value) return;
                _isInStartup = value;
                OnPropertyChanged();
                if (_isInStartup) _startupService.AddToStartup();
                else _startupService.RemoveFromStartup();
            }
        }

        public ICommand RefreshCommand  { get; }
        public ICommand NavigateCommand { get; }

        // ── Constructor ─────────────────────────────────────────────────────
        public MainViewModel(
            IInputMonitorService    inputMonitorService,
            IMouseMonitorService    mouseMonitorService,
            ISavingClick            savingClickService,
            IMouseStatisticsService mouseStatisticsService,
            IStartupService         startupService,
            LiveEventBus            liveBus,
            WordProcessor           wordProcessor,
            HourlyActivityProcessor hourlyProcessor,
            AppUsageProcessor       appUsageProcessor,
            InputTemplateProcessor  inputTemplateProcessor,
            BreakReminderService    breakReminder,
            ITrayService            trayService,
            OverviewViewModel       overviewVm,
            KeyboardViewModel       keyboardVm,
            MouseViewModel          mouseVm,
            ActivityViewModel       activityVm,
            WordsViewModel          wordsVm,
            AppsViewModel           appsVm,
            GamepadsViewModel       gamepadsVm,
            TrainingProgressViewModel trainingVm,
            AchievementsViewModel achievementsVm,
            SettingsViewModel       settingsVm)
        {
            _inputMonitorService    = inputMonitorService;
            _mouseMonitorService    = mouseMonitorService;
            _savingClickService     = savingClickService;
            _mouseStatisticsService = mouseStatisticsService;
            _startupService         = startupService;
            _liveBus                = liveBus;
            _wordProcessor          = wordProcessor;
            _hourlyProcessor        = hourlyProcessor;
            _appUsageProcessor      = appUsageProcessor;
            _inputTemplateProcessor = inputTemplateProcessor;
            _breakReminder          = breakReminder;
            _trayService            = trayService;
            _trayService.AchievementNotificationClicked += OnAchievementNotificationClicked;

            OverviewVm = overviewVm;
            KeyboardVm = keyboardVm;
            MouseVm    = mouseVm;
            ActivityVm = activityVm;
            WordsVm    = wordsVm;
            AppsVm     = appsVm;
            GamepadsVm = gamepadsVm;
            TrainingVm = trainingVm;
            AchievementsVm = achievementsVm;
            SettingsVm = settingsVm;

            // Pass break reminder to settings so user can configure it
            SettingsVm.BreakReminder = _breakReminder;
            SettingsVm.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName != nameof(SettingsViewModel.CaptureWordsAndPhrases)) return;
                UpdateWordsNavigation();
            };
            SettingsVm.WordHistoryDeleted += WordsVm.ClearData;
            UpdateWordsNavigation();

            _inputMonitorService.OnKeyDown   += OnKeyDownReceived;
            _inputMonitorService.OnKeyAction += OnKeyReceived;
            _inputMonitorService.OnKeyUp     += OnKeyUpReceived;
            _mouseMonitorService.OnButtonPressed += OnMouseButtonPressed;
            _mouseMonitorService.OnScroll        += OnMouseScrolled;
            _mouseMonitorService.OnMoved         += (units, x, y) => _mouseStatisticsService.TrackMovement(units, x, y);
            _breakReminder.ReminderTriggered += OnBreakReminder;

            RefreshCommand  = new RelayCommand(ExecuteRefresh);
            NavigateCommand = new RelayCommand(p => { if (p is AppPage page) NavigateTo(page); });
            _isInStartup   = _startupService.IsInStartup();
        }

        public void StartMonitoring()
        {
            _inputMonitorService.StartMonitoring();
            _mouseMonitorService.StartMonitoring();
            UpdateLiveMode(_activePage);
        }

        // ── Navigation ───────────────────────────────────────────────────────

        public void NavigateTo(AppPage page) => ActivePage = page;

        private async void OnAchievementNotificationClicked(string id)
        {
            try
            {
                ActivePage = AppPage.Achievements;
                await AchievementsVm.OpenDetailAsync(id, refresh: true);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Opening achievement failed: {ex.Message}");
            }
        }

        private void UpdateWordsNavigation()
        {
            var existing = NavItems.FirstOrDefault(item => item.Page == AppPage.Words);
            if (SettingsVm.CaptureWordsAndPhrases)
            {
                if (existing == null)
                    NavItems.Insert(4, new NavItem { Icon = "\U0001F4DD", LabelKey = "Nav.Words", Page = AppPage.Words });
            }
            else
            {
                if (ActivePage == AppPage.Words) ActivePage = AppPage.Settings;
                if (existing != null) NavItems.Remove(existing);
                WordsVm.ClearData();
            }
        }

        private bool _isWindowVisible = true;

        public void SetWindowVisible(bool visible)
        {
            if (_isWindowVisible == visible) return;
            _isWindowVisible = visible;
            _liveBus.SetUiActive(visible);
            OverviewVm.IsLiveActive = visible && ActivePage == AppPage.Overview;
            KeyboardVm.IsLiveActive = visible && ActivePage == AppPage.Keyboard;
            MouseVm.IsLiveActive = visible && ActivePage == AppPage.Mouse;
            AchievementsVm.IsActive = visible && ActivePage == AppPage.Achievements;
            if (visible) UpdateLiveMode(ActivePage);
        }

        private void UpdateLiveMode(AppPage page)
        {
            using var timing = ClickStat.Infrastructure.Diagnostics.PerformanceLog.Measure("navigation." + page);
            OverviewVm.IsLiveActive = (_isWindowVisible && page == AppPage.Overview);
            KeyboardVm.IsLiveActive = (_isWindowVisible && page == AppPage.Keyboard);
            MouseVm.IsLiveActive    = (_isWindowVisible && page == AppPage.Mouse);
            AchievementsVm.IsActive = _isWindowVisible && page == AppPage.Achievements;
            if (page != AppPage.Gamepads)
                GamepadsVm.StopMonitoring();

            if (!_isWindowVisible) return;

            // Flush buffer → load fresh DB data. Order matters: flush first, then read.
            switch (page)
            {
                case AppPage.Overview:
                    _ = FlushThenLoad(_savingClickService.FlushAsync, OverviewVm.LoadStatsAsync);
                    break;
                case AppPage.Keyboard:
                    _ = FlushThenLoad(KeyboardVm.BeginLoading, _savingClickService.FlushAsync, KeyboardVm.LoadKeyCountsAsync);
                    break;
                case AppPage.Mouse:
                    _ = FlushThenLoad(MouseVm.BeginLoading, _mouseStatisticsService.FlushAsync, MouseVm.LoadDataAsync);
                    break;
                case AppPage.Activity:
                    _ = ActivityVm.LoadAsync();
                    break;
                case AppPage.Words:
                    if (_wordProcessor.CaptureEnabled) _ = WordsVm.LoadAsync();
                    break;
                case AppPage.Apps:
                    _ = AppsVm.LoadAsync();
                    break;
                case AppPage.Gamepads:
                    _ = GamepadsVm.LoadAsync();
                    break;
                case AppPage.Training:
                    _ = TrainingVm.LoadAsync();
                    break;
                case AppPage.Achievements:
                    _ = AchievementsVm.LoadWithFlushAsync(_savingClickService.FlushAsync);
                    break;
            }
        }

        private static async Task FlushThenLoad(Func<Task> flush, Func<Task> load)
        {
            try
            {
                await Task.Run(flush);
                await load();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Flush/load failed: {ex.Message}");
            }
        }

        private static async Task FlushThenLoad(Action beginLoading, Func<Task> flush, Func<Task> load)
        {
            try
            {
                beginLoading();
                await Task.Yield();
                await Task.Run(flush);
                await load();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Flush/load failed: {ex.Message}");
            }
        }

        // ── Keyboard events ──────────────────────────────────────────────────

        private readonly HashSet<Keys> _heldModifiers = new();

        private void OnKeyDownReceived(Keys key)
        {
            if (MouseButtonCodeHelper.IsModifier(key))
            {
                _heldModifiers.Add(key);
                if (_wordProcessor.CaptureEnabled && (IsCtrlHeld() || IsAltHeld()))
                    _wordProcessor.ClearBuffer();
                return;
            }

            if (!_wordProcessor.CaptureEnabled)
                return;

            if (IsCtrlHeld() || IsAltHeld())
            {
                _wordProcessor.ClearBuffer();
                return;
            }

            _wordProcessor.ProcessKey(key, IsShiftHeld());
        }

        private void OnKeyReceived(Keys key)
        {
            bool ctrl  = IsCtrlHeld();
            bool shift = IsShiftHeld();
            bool alt   = IsAltHeld();

            // Keyboard-mapped mouse button detection
            if (!MouseButtonCodeHelper.IsModifier(key))
            {
                int code = MouseButtonCodeHelper.EncodeKeyboard(key, ctrl, shift, alt);
                if (_mouseStatisticsService.IsRegistered(code))
                    _mouseStatisticsService.TrackButtonClick(code, MouseButtonCodeHelper.FormatShortcut(code));
            }

            _savingClickService.SaveClick(key);
            _liveBus.PublishKey(key.ToString());
            _liveBus.PublishKeyInput(key, shift);
            if (!MouseButtonCodeHelper.IsModifier(key) && !ctrl && !alt)
                KeyboardVm.RecordSessionKey(key, shift);
            _hourlyProcessor.Record();
            _appUsageProcessor.RecordKey();
            _breakReminder.RecordActivity();
        }

        public Task ToggleInputTemplatePickerAsync(IntPtr targetWindow) =>
            ShowInputTemplatePickerAsync(targetWindow);

        public Task CaptureSelectedTextAsTemplateFromHotkeyAsync(IntPtr targetWindow) =>
            CaptureSelectedTextAsTemplateAsync(targetWindow);

        private async Task ShowInputTemplatePickerAsync(IntPtr targetWindow)
        {
            if (_isTemplatePickerOpen)
            {
                await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                    _templatePickerDialog?.Close());
                return;
            }

            _isTemplatePickerOpen = true;
            try
            {
                string? selectedText = null;
                var shouldPaste = false;

                await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    var dialog = new InputTemplatePickerDialog(_inputTemplateProcessor);
                    _templatePickerDialog = dialog;
                    var result = dialog.ShowDialog();
                    if (result == true && dialog.ShouldPaste)
                    {
                        selectedText = dialog.SelectedText;
                        shouldPaste = true;
                    }
                });

                if (shouldPaste && !string.IsNullOrEmpty(selectedText))
                    await PasteTextIntoTargetAsync(selectedText, targetWindow);
            }
            finally
            {
                _templatePickerDialog = null;
                _isTemplatePickerOpen = false;
            }
        }

        private static async Task PasteTextIntoTargetAsync(string text, IntPtr targetWindow)
        {
            await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                System.Windows.Clipboard.SetText(text));

            await Task.Delay(120);
            if (targetWindow != IntPtr.Zero)
                SetForegroundWindow(targetWindow);

            await Task.Delay(80);
            SendKeys.SendWait("^v");
        }

        private async Task CaptureSelectedTextAsTemplateAsync(IntPtr targetWindow)
        {
            if (_isSelectionCaptureInProgress)
                return;

            _isSelectionCaptureInProgress = true;
            System.Windows.IDataObject? previousClipboard = null;

            try
            {
                await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    if (System.Windows.Clipboard.ContainsData(System.Windows.DataFormats.Text)
                        || System.Windows.Clipboard.ContainsData(System.Windows.DataFormats.UnicodeText)
                        || System.Windows.Clipboard.ContainsData(System.Windows.DataFormats.Bitmap)
                        || System.Windows.Clipboard.ContainsData(System.Windows.DataFormats.FileDrop))
                    {
                        previousClipboard = System.Windows.Clipboard.GetDataObject();
                    }
                });

                await WaitForHotkeyReleaseAsync();

                if (targetWindow != IntPtr.Zero)
                    SetForegroundWindow(targetWindow);

                await Task.Delay(80);
                SendKeys.SendWait("^c");
                await Task.Delay(180);

                string? selectedText = null;
                await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    if (System.Windows.Clipboard.ContainsText())
                        selectedText = System.Windows.Clipboard.GetText();
                });

                if (!string.IsNullOrWhiteSpace(selectedText))
                    await _inputTemplateProcessor.SaveAsync(selectedText);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Capture selected text failed: {ex.Message}");
            }
            finally
            {
                if (previousClipboard != null)
                {
                    await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                        System.Windows.Clipboard.SetDataObject(previousClipboard, true));
                }

                _isSelectionCaptureInProgress = false;
            }
        }

        private static async Task WaitForHotkeyReleaseAsync()
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(900);
            while (DateTime.UtcNow < deadline
                   && (IsPhysicalKeyDown(Keys.D)
                       || IsPhysicalKeyDown(Keys.ControlKey)
                       || IsPhysicalKeyDown(Keys.ShiftKey)
                       || IsPhysicalKeyDown(Keys.Menu)))
            {
                await Task.Delay(20);
            }
        }

        private void OnKeyUpReceived(Keys key)
        {
            if (MouseButtonCodeHelper.IsModifier(key))
                _heldModifiers.Remove(key);
        }

        private bool IsCtrlHeld() =>
            _heldModifiers.Contains(Keys.ControlKey) || _heldModifiers.Contains(Keys.LControlKey) || _heldModifiers.Contains(Keys.RControlKey);

        private bool IsShiftHeld() =>
            _heldModifiers.Contains(Keys.ShiftKey) || _heldModifiers.Contains(Keys.LShiftKey) || _heldModifiers.Contains(Keys.RShiftKey);

        private bool IsAltHeld() =>
            _heldModifiers.Contains(Keys.Menu) || _heldModifiers.Contains(Keys.LMenu) || _heldModifiers.Contains(Keys.RMenu);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        private static bool IsPhysicalKeyDown(Keys key) =>
            (GetAsyncKeyState((int)(key & Keys.KeyCode)) & 0x8000) != 0;

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        // ── Mouse events ─────────────────────────────────────────────────────

        private void OnMouseButtonPressed(MouseButtons button, int buttonCode)
        {
            // Display the click before inspecting the foreground process or recording statistics.
            _liveBus.PublishMouseButton(buttonCode);
            if (_mouseStatisticsService.IsRegistered(buttonCode))
            {
                // Stored data names, not UI text: they match the defaults seeded by MouseDataProcessor.
                var name = button switch
                {
                    MouseButtons.Left     => "Left button",
                    MouseButtons.Right    => "Right button",
                    MouseButtons.Middle   => "Middle button",
                    MouseButtons.XButton1 => "Back button",
                    MouseButtons.XButton2 => "Forward button",
                    _                     => $"Button {buttonCode}"
                };
                _mouseStatisticsService.TrackButtonClick(buttonCode, name);
                _mouseStatisticsService.TrackClickPosition();
            }
            _appUsageProcessor.RecordClick();
        }

        private void OnMouseScrolled(int notches)
        {
            _liveBus.PublishMouseScroll(notches);
            _mouseStatisticsService.TrackScroll(notches);
        }

        // ── Break reminder ────────────────────────────────────────────────────

        private void OnBreakReminder(int minutes)
        {
            System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
            {
                System.Windows.MessageBox.Show(
                    string.Format(
                        System.Globalization.CultureInfo.CurrentCulture,
                        Loc["BreakReminder.Message"],
                        minutes),
                    Loc["BreakReminder.Title"],
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Information);
            });
        }

        // ── Refresh ───────────────────────────────────────────────────────────

        private async void ExecuteRefresh(object _)
        {
            await _savingClickService.FlushAsync();
            await _mouseStatisticsService.FlushAsync();
            await OverviewVm.LoadStatsAsync();
            await KeyboardVm.LoadKeyCountsAsync();
            await MouseVm.LoadDataAsync();
        }

        // ── INotifyPropertyChanged ────────────────────────────────────────────
        public event PropertyChangedEventHandler? PropertyChanged;
        protected virtual void OnPropertyChanged([CallerMemberName] string? p = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));

        public string Title => "ClickStat";
    }

    public class RelayCommand : ICommand
    {
        private readonly Action<object> _execute;
        private readonly Func<object, bool>? _canExecute;
        public RelayCommand(Action<object> execute, Func<object, bool>? canExecute = null)
        {
            _execute    = execute ?? throw new ArgumentNullException(nameof(execute));
            _canExecute = canExecute;
        }
        public bool CanExecute(object? p)  => _canExecute?.Invoke(p!) ?? true;
        public void Execute(object? p)     => _execute(p!);
        public event EventHandler? CanExecuteChanged
        {
            add    => CommandManager.RequerySuggested += value;
            remove => CommandManager.RequerySuggested -= value;
        }
    }
}
