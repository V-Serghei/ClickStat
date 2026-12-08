using System.Windows.Threading;
using ClickStat.Infrastructure.InputMonitoring;

namespace ClickStat.Tests;

public class HookMessageLoopTests
{
    [Fact]
    public void MessageLoop_ProcessesMessagesWhileUiThreadIsBlocked()
    {
        using var uiBlocked = new ManualResetEventSlim();
        using var releaseUi = new ManualResetEventSlim();
        Dispatcher? hookDispatcher = null;
        Exception? uiError = null;
        int uiThreadId = 0;
        int hookThreadId = 0;
        int callbackThreadId = 0;
        using var loop = new HookMessageLoop(() =>
        {
            hookDispatcher = Dispatcher.CurrentDispatcher;
            hookThreadId = Environment.CurrentManagedThreadId;
        }, () => { });

        var ui = new Thread(() =>
        {
            try
            {
                uiThreadId = Environment.CurrentManagedThreadId;
                _ = Dispatcher.CurrentDispatcher;
                loop.Start();
                uiBlocked.Set();
                releaseUi.Wait(); // Deliberately do not pump the UI dispatcher.
            }
            catch (Exception ex) { uiError = ex; uiBlocked.Set(); }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true };
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        try
        {
            Assert.True(uiBlocked.Wait(TimeSpan.FromSeconds(5)));
            Assert.Null(uiError);
            var operation = hookDispatcher!.InvokeAsync(() =>
                callbackThreadId = Environment.CurrentManagedThreadId);
            Assert.True(operation.Task.Wait(TimeSpan.FromSeconds(2)),
                "The hook must process messages without help from the UI dispatcher.");
            Assert.Equal(hookThreadId, callbackThreadId);
            Assert.NotEqual(uiThreadId, callbackThreadId);
        }
        finally
        {
            releaseUi.Set();
            Assert.True(ui.Join(TimeSpan.FromSeconds(5)));
        }
    }

    [Fact]
    public void StartStop_IsIdempotentAndCanRestart_WithCleanupOnOwnerThread()
    {
        var installed = new List<int>();
        var removed = new List<int>();
        using var loop = new HookMessageLoop(
            () => installed.Add(Environment.CurrentManagedThreadId),
            () => removed.Add(Environment.CurrentManagedThreadId));

        loop.Start();
        loop.Start();
        loop.Stop();
        loop.Stop();
        loop.Start();
        loop.Stop();

        Assert.Equal(2, installed.Count);
        Assert.Equal(installed, removed);
        Assert.NotEqual(installed[0], installed[1]);
        Assert.DoesNotContain(Environment.CurrentManagedThreadId, installed);
    }

    [Fact]
    public void FailedInstallation_IsCleanedUp_AndCanRetry()
    {
        int attempts = 0;
        int cleanups = 0;
        using var loop = new HookMessageLoop(() =>
        {
            if (++attempts == 1) throw new InvalidOperationException("Installation failed");
        }, () => cleanups++);

        Assert.Throws<InvalidOperationException>(loop.Start);
        Assert.Equal(1, cleanups);
        loop.Start();
        loop.Stop();
        Assert.Equal(2, cleanups);
    }

    [Fact]
    public void Dispose_StopsTheThread_AndPreventsRestart()
    {
        int cleanups = 0;
        var loop = new HookMessageLoop(() => { }, () => cleanups++);
        loop.Start();
        loop.Dispose();
        loop.Dispose();
        loop.Stop();

        Assert.Equal(1, cleanups);
        Assert.Throws<ObjectDisposedException>(loop.Start);
    }
}
