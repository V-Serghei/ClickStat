using System;
using System.Windows.Forms;
using ClickStat.Core.Interfaces;
using ClickStat.Infrastructure.InputMonitoring;

namespace ClickStat.Core.Services;

public class MouseMonitorService : IMouseMonitorService, IDisposable
{
    private readonly MouseMonitor _monitor = new();

    public event Action<MouseButtons, int>? OnButtonPressed;
    public event Action<int>? OnScroll;
    public event Action<long, int, int>? OnMoved;

    public MouseMonitorService()
    {
        _monitor.ButtonPressed += (btn, code) => OnButtonPressed?.Invoke(btn, code);
        _monitor.Scrolled      += notches => OnScroll?.Invoke(notches);
        _monitor.Moved         += (units, x, y) => OnMoved?.Invoke(units, x, y);
    }

    public void StartMonitoring() => _monitor.Subscribe();
    public void StopMonitoring()  => _monitor.Unsubscribe();
    public Task StopMonitoringAsync() => _monitor.StopAsync();

    public void Dispose() => _monitor.Dispose();
}
