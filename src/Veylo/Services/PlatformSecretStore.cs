using AwAUI.Platform;
using Veylo.Vault;

namespace Veylo.Services;

/// <summary>Keeps secrets where the operating system does: the Windows Credential Manager on Windows.</summary>
public sealed class PlatformSecretStore(SecureStorage storage) : ISecretStore
{
    public async Task<string?> GetAsync(string key, CancellationToken cancel = default) => await storage.GetAsync(key, cancel);

    public Task SetAsync(string key, string value, CancellationToken cancel = default) => storage.SetAsync(key, value, cancel);

    public async Task RemoveAsync(string key, CancellationToken cancel = default) => await storage.RemoveAsync(key, cancel);
}
