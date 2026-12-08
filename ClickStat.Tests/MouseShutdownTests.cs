using System.Windows.Forms;
using ClickStat.Infrastructure.InputMonitoring;

namespace ClickStat.Tests;

public sealed class MouseShutdownTests
{
    [Fact]
    public async Task StopAsync_DrainsAcceptedClicks_AndRejectsNewClicks()
    {
        using var monitor = new MouseMonitor();
        using var release = new ManualResetEventSlim();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var received = new List<MouseButtons>();
        monitor.ButtonPressed += (button, _) =>
        {
            started.TrySetResult();
            if (!release.Wait(TimeSpan.FromSeconds(5))) return;
            received.Add(button);
        };

        Assert.True(monitor.QueueAction(MouseButtons.Left, 0));
        Assert.True(monitor.QueueAction(MouseButtons.Right, 0));
        Task? stopping = null;
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            stopping = monitor.StopAsync();
            Assert.False(stopping.IsCompleted);
        }
        finally
        {
            release.Set();
            if (stopping is not null) await stopping.WaitAsync(TimeSpan.FromSeconds(5));
        }

        Assert.Equal([MouseButtons.Left, MouseButtons.Right], received);
        Assert.False(monitor.QueueAction(MouseButtons.Middle, 0));
    }
}
