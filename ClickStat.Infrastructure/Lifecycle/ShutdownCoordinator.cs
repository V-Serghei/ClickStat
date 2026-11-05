using ClickStat.Infrastructure.Diagnostics;

namespace ClickStat.Infrastructure.Lifecycle;

public sealed record ShutdownStep(string Name, Func<Task> ExecuteAsync);

/// <summary>Stops producers before saving, and retries only unfinished steps.</summary>
public sealed class ShutdownCoordinator
{
    private readonly ShutdownStep[] _stopSteps;
    private readonly ShutdownStep[] _saveSteps;
    private readonly bool[] _stopped;
    private readonly bool[] _saved;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public ShutdownCoordinator(IEnumerable<ShutdownStep> stopSteps, IEnumerable<ShutdownStep> saveSteps)
    {
        _stopSteps = stopSteps.ToArray();
        _saveSteps = saveSteps.ToArray();
        _stopped = new bool[_stopSteps.Length];
        _saved = new bool[_saveSteps.Length];
    }

    public async Task CompleteAsync()
    {
        await _gate.WaitAsync();
        try
        {
            // Do not save while any producer could still append new events.
            await ExecuteStepsAsync(_stopSteps, _stopped);
            await ExecuteStepsAsync(_saveSteps, _saved);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static async Task ExecuteStepsAsync(ShutdownStep[] steps, bool[] completed)
    {
        var errors = new List<Exception>();
        for (var i = 0; i < steps.Length; i++)
        {
            if (completed[i]) continue;
            try
            {
                await steps[i].ExecuteAsync();
                completed[i] = true;
            }
            catch (Exception ex)
            {
                PerformanceLog.Record("error",
                    "shutdown." + steps[i].Name + "." + ex.GetBaseException().GetType().Name);
                errors.Add(new InvalidOperationException(
                    $"Shutdown step '{steps[i].Name}' failed: {ex.GetBaseException().Message}", ex));
            }
        }

        if (errors.Count > 0)
            throw new AggregateException("Shutdown could not be completed.", errors);
    }
}
