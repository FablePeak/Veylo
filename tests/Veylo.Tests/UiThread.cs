namespace Veylo.Tests;

/// <summary>
/// Runs a test without a page as the app runs: everything that is awaited goes on on one thread. xUnit's own context
/// goes on on any thread, so code meant for the UI thread would race with itself.
/// </summary>
static class UiThread
{
    public static void Run(Func<Task> test)
    {
        var previous = SynchronizationContext.Current;
        var queue = new PageHost.Queue();
        SynchronizationContext.SetSynchronizationContext(queue);
        try
        {
            var task = test();
            var done = SpinWait.SpinUntil(
                () =>
                {
                    queue.Run();
                    return task.IsCompleted;
                },
                TimeSpan.FromSeconds(60));
            Assert.True(done, "The test did not finish.");
            task.GetAwaiter().GetResult();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }
}
