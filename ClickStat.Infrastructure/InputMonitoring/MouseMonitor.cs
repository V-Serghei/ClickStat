using System;
using System.Threading.Channels;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using Gma.System.MouseKeyHook;
using ThreadingTimer = System.Threading.Timer;

namespace ClickStat.Infrastructure.InputMonitoring;

/// <summary>
/// Primary mouse monitor — uses WH_MOUSE_LL global hook (Gma.System.MouseKeyHook).
/// Works in background regardless of window focus or visibility.
/// Work beyond coordinate capture is handled outside the global hook.
/// The hook is installed and removed on its own thread with a Windows message loop.
/// </summary>
public class MouseMonitor : IDisposable
{
    private IKeyboardMouseEvents? _globalHook;

    // Position tracking for distance calculation (screen pixels)
    private int  _lastX = -1;
    private int  _lastY = -1;
    private long _pendingDistanceUnits;
    private long _latestPosition;
    private int _draining;
    private readonly Channel<(MouseButtons button, int notches, long queuedAt)> _actions =
        Channel.CreateUnbounded<(MouseButtons, int, long)>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
    private readonly Task _actionWorkerTask;
    private volatile bool _stopping;
    private readonly ThreadingTimer _movementTimer;
    private readonly HookMessageLoop _hookLoop;

    public event Action<MouseButtons, int>? ButtonPressed; // button, button code
    public event Action<int>?              Scrolled;       // notches (positive=up)
    public event Action<long, int, int>?   Moved;          // accumulated distance and latest screen position

    public MouseMonitor()
    {
        _movementTimer = new ThreadingTimer(_ => DrainMovement());
        _hookLoop = new HookMessageLoop(InstallHook, RemoveHook);
        _actionWorkerTask = ProcessActionsAsync();
    }

    private static readonly (MouseButtons btn, int code)[] ButtonMap =
    {
        (MouseButtons.Left,     (int)MouseButtons.Left),
        (MouseButtons.Right,    (int)MouseButtons.Right),
        (MouseButtons.Middle,   (int)MouseButtons.Middle),
        (MouseButtons.XButton1, (int)MouseButtons.XButton1),
        (MouseButtons.XButton2, (int)MouseButtons.XButton2),
    };

    public void Subscribe()
    {
        if (!_stopping) _hookLoop.Start();
    }

    public void Unsubscribe() => _hookLoop.Stop();

    private void InstallHook()
    {
        _lastX = -1;
        _lastY = -1;
        _globalHook = Hook.GlobalEvents();
        _globalHook.MouseDown  += OnMouseDown;
        _globalHook.MouseWheel += OnMouseWheel;
        _globalHook.MouseMove  += OnMouseMove;
        _movementTimer.Change(100, 100);
    }

    private void RemoveHook()
    {
        if (_globalHook == null) return;
        _movementTimer.Change(Timeout.Infinite, Timeout.Infinite);
        _globalHook.MouseDown  -= OnMouseDown;
        _globalHook.MouseWheel -= OnMouseWheel;
        _globalHook.MouseMove  -= OnMouseMove;
        _globalHook.Dispose();
        _globalHook = null;
    }

    private void OnMouseDown(object? sender, MouseEventArgs e)
    {
        QueueAction(e.Button, 0);
    }

    private void OnMouseWheel(object? sender, MouseEventArgs e)
    {
        int notches = e.Delta / 120;
        if (notches != 0) QueueAction(MouseButtons.None, notches);
    }

    internal bool QueueAction(MouseButtons button, int notches) =>
        _actions.Writer.TryWrite((button, notches, Stopwatch.GetTimestamp()));

    private async Task ProcessActionsAsync()
    {
        await foreach (var action in _actions.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            var startedAt = Stopwatch.GetTimestamp();
            var queueDelay = Stopwatch.GetElapsedTime(action.queuedAt, startedAt);
            if (queueDelay.TotalMilliseconds >= 100)
                ClickStat.Infrastructure.Diagnostics.PerformanceLog.Record(
                    "slow", "mouse.action_queue", (long)queueDelay.TotalMilliseconds);
            try
            {
                if (action.button == MouseButtons.None) Scrolled?.Invoke(action.notches);
                else ButtonPressed?.Invoke(action.button, (int)action.button);
            }
            catch (Exception ex)
            {
                ClickStat.Infrastructure.Diagnostics.PerformanceLog.Record("error", "mouse.action." + ex.GetType().Name);
            }
            finally
            {
                var duration = Stopwatch.GetElapsedTime(startedAt);
                if (duration.TotalMilliseconds >= 100)
                    ClickStat.Infrastructure.Diagnostics.PerformanceLog.Record(
                        "slow", "mouse.action_handler", (long)duration.TotalMilliseconds);
            }
        }
    }

    public async Task StopAsync()
    {
        _stopping = true;
        _hookLoop.Stop();
        await _movementTimer.DisposeAsync();
        _actions.Writer.TryComplete();
        await _actionWorkerTask;
        DrainMovement();
    }

    private void OnMouseMove(object? sender, MouseEventArgs e)
    {
        if (_lastX >= 0)
        {
            int dx = e.X - _lastX;
            int dy = e.Y - _lastY;
            if (dx != 0 || dy != 0)
            {
                ClickStat.Infrastructure.Diagnostics.PerformanceLog.CountMouseMove();
                long units = (long)(Math.Sqrt((double)dx * dx + (double)dy * dy) * 26.46);
                Interlocked.Exchange(ref _latestPosition, ((long)(uint)e.X << 32) | (uint)e.Y);
                Interlocked.Add(ref _pendingDistanceUnits, units);
            }
        }
        _lastX = e.X;
        _lastY = e.Y;
    }

    private void DrainMovement()
    {
        if (Interlocked.Exchange(ref _draining, 1) != 0) return;
        try
        {
            long units = Interlocked.Exchange(ref _pendingDistanceUnits, 0);
            if (units == 0) return;
            long packed = Interlocked.Read(ref _latestPosition);
            var watch = Stopwatch.StartNew();
            Moved?.Invoke(units, (int)(packed >> 32), (int)packed);
            if (watch.ElapsedMilliseconds >= 100)
                ClickStat.Infrastructure.Diagnostics.PerformanceLog.Record("slow", "mouse.movement_batch", watch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            ClickStat.Infrastructure.Diagnostics.PerformanceLog.Record("error", "mouse.movement." + ex.GetType().Name);
        }
        finally { Volatile.Write(ref _draining, 0); }
    }

    public void Dispose()
    {
        _stopping = true;
        _hookLoop.Dispose();
        _movementTimer.Dispose();
        _actions.Writer.TryComplete();
    }
}
