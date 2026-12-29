namespace Veylo.State;

/// <summary>
/// Gives memory back while no vault is open. A locked app allocates next to nothing, so the garbage collector may not
/// run by itself, and what the vault took would stay with the process.
/// </summary>
public sealed partial class AppModel
{
    /// <summary>
    /// When memory is freed after the last vault closed. By the first time its page, windows and connections are gone.
    /// Reading a large vault also leaves buffers in the runtime's shared array pool, which on a computer
    /// with memory to spare lets go of them only in a collection well after an earlier one: the second time is for those.
    /// </summary>
    internal static readonly TimeSpan[] FreeMemoryAfter = [TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(90)];

    ITimer[] _memoryTimers = [];

    /// <summary>Starts waiting anew. Opening a vault before then calls it off.</summary>
    void FreeMemorySoon()
    {
        StopMemoryTimers();
        if (_services.FreeMemory is not { } free || _sources.Count > 0) return;
        // The timers do not run on the UI thread: a full collection is no work for it.
        _memoryTimers =
        [
            .. FreeMemoryAfter.Select(delay => _services.Time.CreateTimer(_ => free(), null, delay, Timeout.InfiniteTimeSpan)),
        ];
    }

    void StopMemoryTimers()
    {
        foreach (var timer in _memoryTimers) timer.Dispose();
        _memoryTimers = [];
    }
}
