using System.Windows.Threading;
using ClickStat.Infrastructure.Diagnostics;

namespace ClickStat.Infrastructure.InputMonitoring;

/// <summary>Owns a hook and its Windows message loop independently of the UI dispatcher.</summary>
internal sealed class HookMessageLoop(Action install, Action uninstall) : IDisposable
{
    private readonly object _lifecycle = new();
    private Thread? _thread;
    private Dispatcher? _dispatcher;
    private bool _disposed;

    public void Start()
    {
        lock (_lifecycle)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_thread?.IsAlive == true) return;

            var ready = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
            _thread = new Thread(() => Run(ready))
            {
                IsBackground = true,
                Name = "ClickStat mouse hook"
            };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
            try { _dispatcher = ready.Task.GetAwaiter().GetResult(); }
            catch
            {
                _thread.Join();
                _thread = null;
                throw;
            }
        }
    }

    private void Run(TaskCompletionSource<Dispatcher> ready)
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        try
        {
            install();
            // Signal readiness from inside the running message loop.
            dispatcher.BeginInvoke((Action)(() => ready.TrySetResult(dispatcher)), DispatcherPriority.Send);
            Dispatcher.Run();
        }
        catch (Exception ex)
        {
            ready.TrySetException(ex);
            PerformanceLog.Record("error", "mouse.hook_thread." + ex.GetType().Name);
        }
        finally
        {
            try { uninstall(); }
            catch (Exception ex)
            {
                PerformanceLog.Record("error", "mouse.hook_cleanup." + ex.GetType().Name);
            }
            dispatcher.InvokeShutdown();
        }
    }

    public void Stop()
    {
        lock (_lifecycle)
        {
            if (_thread == null) return;
            if (Thread.CurrentThread == _thread)
                throw new InvalidOperationException("Stop the mouse monitor from outside its hook thread.");

            if (_thread.IsAlive)
            {
                _dispatcher!.BeginInvokeShutdown(DispatcherPriority.Send);
                if (!_thread.Join(TimeSpan.FromSeconds(5)))
                    throw new TimeoutException("The mouse hook thread did not stop.");
            }
            _thread = null;
            _dispatcher = null;
        }
    }

    public void Dispose()
    {
        lock (_lifecycle)
        {
            if (_disposed) return;
            Stop();
            _disposed = true;
        }
    }
}
