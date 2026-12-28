using AwAUI;
using AwAUI.Desktop;
using AwAUI.UI;
using Veylo.Services;

return AwAppBuilder.Create().Run<StorageCheck>(args);

/// <summary>Opt-in Windows integration test. Only the new, randomly named test entry is touched.</summary>
sealed class StorageCheck : Application
{
    protected override Node? CreateMainView() => null;

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        _ = RunAsync();
    }

    async Task RunAsync()
    {
        var exitCode = 1;
        try
        {
            var store = new PlatformSecretStore(Platform.SecureStorage);
            var key = $"veylo.check.{Guid.NewGuid():N}";
            if (await store.GetAsync(key) is not null) throw new InvalidOperationException("Test entry already exists.");
            try
            {
                // A long value spans multiple Windows credentials. A short replacement must read back without a tail.
                foreach (var value in new[] { new string('x', 20_000), "replacement" })
                {
                    await store.SetAsync(key, value);
                    var reader = new PlatformSecretStore(Platform.SecureStorage);
                    if (await reader.GetAsync(key) != value) throw new InvalidDataException("Round trip failed.");
                }
            }
            finally
            {
                await store.RemoveAsync(key);
            }

            if (await store.GetAsync(key) is not null) throw new InvalidDataException("Removal failed.");
            Console.WriteLine("Windows credential storage passed for a long value, replacement and removal.");
            exitCode = 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Windows credential storage failed ({error.GetType().Name}).");
        }
        finally
        {
            ((DesktopApplicationLifetime)Lifetime!).Shutdown(exitCode);
        }
    }
}
