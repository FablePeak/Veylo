namespace Veylo.Vault.Tests;

/// <summary>The secret store of tests: the real one is the Windows Credential Manager.</summary>
internal sealed class MemorySecretStore : ISecretStore
{
    public Dictionary<string, string> Entries { get; } = [with(StringComparer.Ordinal)];

    public Task<string?> GetAsync(string key, CancellationToken cancel = default) => Task.FromResult(Entries.GetValueOrDefault(key));

    public Task SetAsync(string key, string value, CancellationToken cancel = default)
    {
        Entries[key] = value;
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string key, CancellationToken cancel = default)
    {
        Entries.Remove(key);
        return Task.CompletedTask;
    }
}

/// <summary>A data folder of its own, removed after the test.</summary>
internal sealed class TemporaryFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("veylo-test-").FullName;

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
