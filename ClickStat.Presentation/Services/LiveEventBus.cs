using System.Diagnostics;
using System.Windows.Forms;
using System.Windows.Threading;
using ClickStat.Infrastructure.Diagnostics;

namespace ClickStat.Presentation.Services;

public sealed record LiveInputBatch(
    IReadOnlyDictionary<string, int> KeyCounts,
    IReadOnlyDictionary<int, int> MouseButtonCounts,
    long ScrollUp, long ScrollDown, bool IsReplay,
    IReadOnlyDictionary<string, int> LiveKeyCounts,
    IReadOnlySet<int> LiveButtons, bool LiveScrollUp, bool LiveScrollDown);

/// <summary>Coalesces pending visual updates without delaying the first input event.</summary>
public sealed class LiveEventBus
{
    private readonly Dispatcher _ui;
    private readonly object _gate = new();
    private Dictionary<string, int> _keys = new();
    private Dictionary<int, int> _buttons = new();
    private Dictionary<string, int> _liveKeys = new();
    private HashSet<int> _liveButtons = new();
    private bool _liveScrollUp, _liveScrollDown;
    private List<Action> _orderedInput = new();
    private long _scrollUp, _scrollDown;
    private bool _scheduled, _replay;
    private bool _uiActive = true;
    private long _queuedAt;

    public LiveEventBus(Dispatcher uiDispatcher) => _ui = uiDispatcher;

    public event Action<LiveInputBatch>? BatchReceived;
    public event Action<string>? KeyPressed;
    public event Action<Keys, bool>? KeyInput;
    public event Action<int>? MouseButtonPressed;
    public event Action<int>? MouseScrolled;

    public void SetUiActive(bool active)
    {
        lock (_gate)
        {
            if (_uiActive == active) return;
            _uiActive = active;
            if (!active)
            {
                _replay = true;
                _orderedInput.Clear();
                _liveKeys.Clear();
                _liveButtons.Clear();
                _liveScrollUp = _liveScrollDown = false;
            }
            else
            {
                if (_keys.Count == 0 && _buttons.Count == 0 && _scrollUp == 0 && _scrollDown == 0)
                    _replay = false;
                _queuedAt = Stopwatch.GetTimestamp();
                Schedule();
            }
        }
    }

    public void PublishKey(string keyName)
    {
        lock (_gate)
        {
            if (BatchReceived is null && KeyPressed is null) return;
            _keys[keyName] = _keys.GetValueOrDefault(keyName) + 1;
            if (_uiActive) _liveKeys[keyName] = _liveKeys.GetValueOrDefault(keyName) + 1;
            if (_uiActive && KeyPressed is not null)
                _orderedInput.Add(() => KeyPressed?.Invoke(keyName));
            Schedule();
        }
    }

    public void PublishKeyInput(Keys key, bool shift)
    {
        lock (_gate)
        {
            // Training consumes the original ordered key stream, never aggregated counts.
            if (!_uiActive || KeyInput is null) return;
            _orderedInput.Add(() => KeyInput?.Invoke(key, shift));
            Schedule();
        }
    }

    public void PublishMouseButton(int buttonCode)
    {
        lock (_gate)
        {
            if (BatchReceived is null && MouseButtonPressed is null) return;
            _buttons[buttonCode] = _buttons.GetValueOrDefault(buttonCode) + 1;
            if (_uiActive) _liveButtons.Add(buttonCode);
            if (_uiActive && MouseButtonPressed is not null)
                _orderedInput.Add(() => MouseButtonPressed?.Invoke(buttonCode));
            Schedule();
        }
    }

    public void PublishMouseScroll(int notches)
    {
        lock (_gate)
        {
            if (BatchReceived is null && MouseScrolled is null) return;
            if (notches > 0) _scrollUp += notches;
            else _scrollDown -= (long)notches;
            if (_uiActive)
            {
                _liveScrollUp |= notches > 0;
                _liveScrollDown |= notches < 0;
            }
            if (_uiActive && MouseScrolled is not null)
                _orderedInput.Add(() => MouseScrolled?.Invoke(notches));
            Schedule();
        }
    }

    // Called under _gate; at most one callback can be waiting in Dispatcher.
    private void Schedule()
    {
        if (!_uiActive || _scheduled || _ui.HasShutdownStarted || _ui.HasShutdownFinished) return;
        if (_keys.Count == 0 && _buttons.Count == 0 && _scrollUp == 0 && _scrollDown == 0
            && _orderedInput.Count == 0) return;
        _scheduled = true;
        _queuedAt = Stopwatch.GetTimestamp();
        PerformanceLog.CountUiDispatch();
        _ui.BeginInvoke((Action)Deliver, DispatcherPriority.Input);
    }

    private void Deliver()
    {
        LiveInputBatch batch;
        List<Action> ordered;
        long queuedAt;
        lock (_gate)
        {
            _scheduled = false;
            if (!_uiActive) return;
            batch = new LiveInputBatch(_keys, _buttons, _scrollUp, _scrollDown, _replay,
                _liveKeys, _liveButtons, _liveScrollUp, _liveScrollDown);
            ordered = _orderedInput;
            queuedAt = _queuedAt;
            _keys = new();
            _buttons = new();
            _liveKeys = new();
            _liveButtons = new();
            _liveScrollUp = _liveScrollDown = false;
            _orderedInput = new();
            _scrollUp = _scrollDown = 0;
            _replay = false;
        }

        var delay = Stopwatch.GetElapsedTime(queuedAt);
        if (delay.TotalMilliseconds >= 100)
            PerformanceLog.Record("slow", "input.ui_batch", (long)delay.TotalMilliseconds);
        foreach (var input in ordered) input();
        BatchReceived?.Invoke(batch);
    }
}
