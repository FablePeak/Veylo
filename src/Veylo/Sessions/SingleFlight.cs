namespace Veylo.Sessions;

/// <summary>
/// Runs one piece of async work at a time. A call made while a run is in progress waits for that run and shares its
/// result instead of starting another, so a slow sync cannot pile up copies of itself on a slow connection. Use it from
/// one thread.
/// </summary>
public sealed class SingleFlight
{
    private Task? _running;
    private CancellationTokenSource? _cancel;

    /// <summary>Tells a finished run apart from a newer one started after <see cref="Cancel"/>.</summary>
    private int _generation;

    public bool IsRunning => _running is not null;

    public Task RunAsync(Func<CancellationToken, Task> work)
    {
        if (_running is { } running)
        {
            return running;
        }

        var cancel = new CancellationTokenSource();
        _cancel = cancel;
        var task = ExecuteAsync(work, ++_generation, cancel);
        if (!task.IsCompleted)
        {
            _running = task;
        }

        return task;
    }

    /// <summary>Waits for the run in progress, if any, ignoring how it ended.</summary>
    public async Task WaitAsync()
    {
        if (_running is { } running)
        {
            await running.ContinueWith(
                static _ => { }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    public void Cancel()
    {
        _cancel?.Cancel();
        _cancel = null;
        _running = null;
        _generation++;
    }

    private async Task ExecuteAsync(Func<CancellationToken, Task> work, int generation, CancellationTokenSource cancel)
    {
        try
        {
            await work(cancel.Token);
        }
        finally
        {
            cancel.Dispose();
            if (_generation == generation)
            {
                _running = null;
                _cancel = null;
            }
        }
    }
}
