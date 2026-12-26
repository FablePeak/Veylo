namespace Veylo.Vault.Tests;

/// <summary>The secret store of tests: the real one is the Windows Credential Manager.</summary>
internal sealed class MemorySecretStore : ISecretStore
{
    public Dictionary<string, string> Entries { get; } = [with(StringComparer.Ordinal)];

    public Task<string?> GetAsync(string key, CancellationToken cancel = default) => Task.FromResult(Entries.GetValueOrDefault(key));

    /// <summary>While true, nothing can be written, as when the Credential Manager refuses.</summary>
    public bool RefusesWrites { get; set; }

    /// <summary>Runs while a value is being written, before it is there.</summary>
    public Func<Task>? Writing { get; set; }

    public async Task SetAsync(string key, string value, CancellationToken cancel = default)
    {
        if (RefusesWrites) throw new IOException("made-up refusal");
        if (Writing is { } writing) await writing();
        Entries[key] = value;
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
