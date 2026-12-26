using System.Runtime.ExceptionServices;

namespace Veylo.Vault;

/// <summary>
/// Runs independent accounts one after another, even when one server fails. The first failure is reported after all
/// were tried.
/// </summary>
public static class SyncBatch
{
    public static async Task RunAsync<TAccount>(IReadOnlyList<TAccount> accounts, Func<TAccount, Task> sync)
    {
        ExceptionDispatchInfo? first = null;
        foreach (var account in accounts)
        {
            try
            {
                await sync(account);
            }
            catch (Exception error)
            {
                first ??= ExceptionDispatchInfo.Capture(error);
            }
        }

        first?.Throw();
    }
}
