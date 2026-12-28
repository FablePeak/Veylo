using System.Security.Cryptography;
using System.Text;
using Veylo.Vault;

namespace Veylo.Icons;

/// <summary>
/// Website icons from the account's own icon service. Kept in memory up to a budget, and on disk encrypted,
/// under keyed hashes of the host names. Used from the UI thread.
/// </summary>
public sealed class IconStore(
    string cacheFolder,
    byte[] key,
    Func<Uri, CancellationToken, Task<byte[]?>> fetch,
    Func<bool> isEnabled,
    int memoryBudget = IconStore.DefaultMemoryBudget) : IDisposable
{
    /// <summary>The name of the cache's key in the secret store.</summary>
    public const string KeyName = "icon-cache-key";

    public const int DefaultMemoryBudget = 6 * 1024 * 1024;
    internal const int MaxRowLoads = 6;

    const string NoIconHost = "veylo-no-icon.invalid";
    const int SmallestIcon = 8;
    const int LargestIcon = 1024;
    const int NonceBytes = 12;
    const int TagBytes = 16;

    readonly Dictionary<string, Entry> _images = [with(comparer: StringComparer.Ordinal)];
    readonly Dictionary<string, Task> _requests = [with(comparer: StringComparer.Ordinal)];
    readonly HashSet<string> _missing = [with(comparer: StringComparer.Ordinal)];
    readonly Dictionary<string, Task<byte[]?>> _placeholders = [with(comparer: StringComparer.Ordinal)];
    readonly SemaphoreSlim _rowLoads = new(MaxRowLoads, MaxRowLoads);
    CancellationTokenSource _generation = new();
    long _clock;

    /// <summary>The host whose icon arrived, or null when all of them went away.</summary>
    public event Action<string?>? Changed;

    public int MemoryBudget { get; } = Math.Max(0, memoryBudget);

    public int MemoryCost { get; private set; }

    public int Count => _images.Count;

    // Rows still waiting to subscribe must also abandon work when the vault locks.
    internal CancellationToken Generation => _generation.Token;

    /// <summary>The icon in memory, or null.</summary>
    public byte[]? Get(string host)
    {
        if (!isEnabled() || !_images.TryGetValue(host, out var entry)) return null;
        entry.Used = ++_clock;
        return entry.Data;
    }

    // Rows for the same host can all listen for Changed without scheduling another load.
    internal bool NeedsRequest(string host) =>
        isEnabled() && !_images.ContainsKey(host) && !_missing.Contains(host) && !_requests.ContainsKey(host);

    // Only a mounted row should wait for a slot. Once started, a request can be shared with
    // other rows or the details pane and belongs to the store until it finishes or the vault locks.
    internal async Task RequestForRowAsync(string host, ServerEnvironment environment, CancellationToken removed)
    {
        if (!NeedsRequest(host)) return;
        var generation = _generation.Token;
        try
        {
            await _rowLoads.WaitAsync(removed);
        }
        catch (OperationCanceledException) when (removed.IsCancellationRequested)
        {
            return;
        }

        try
        {
            if (!removed.IsCancellationRequested && !generation.IsCancellationRequested)
                await RequestAsync(host, environment);
        }
        finally
        {
            _rowLoads.Release();
        }
    }

    /// <summary>Loads the icon from disk or from the server, once. Failures are silent.</summary>
    public Task RequestAsync(string host, ServerEnvironment environment)
    {
        if (!isEnabled() || _images.ContainsKey(host) || _missing.Contains(host)) return Task.CompletedTask;
        if (_requests.TryGetValue(host, out var running)) return running;
        if (Url(host, environment) is not { } source) return Task.CompletedTask;

        var request = LoadAsync(host, source, environment, _generation.Token);
        if (!request.IsCompleted) _requests[host] = request;
        return request;
    }

    public void ClearMemory()
    {
        _generation.Cancel();
        _generation.Dispose();
        _generation = new CancellationTokenSource();
        _images.Clear();
        _requests.Clear();
        _placeholders.Clear();
        _missing.Clear();
        MemoryCost = 0;
        Changed?.Invoke(null);
    }

    /// <summary>Forgets every icon, on disk too.</summary>
    public void Clear()
    {
        ClearMemory();
        try
        {
            if (Directory.Exists(cacheFolder)) Directory.Delete(cacheFolder, recursive: true);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // What stays is encrypted and is overwritten when the icon is asked for again.
        }
    }

    public void Dispose()
    {
        _generation.Cancel();
        _generation.Dispose();
    }

    public static Uri? Url(string host, ServerEnvironment environment)
    {
        var safe = new string([.. host.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c is '.' or '-')]);
        return safe.Length == 0 || safe.Trim('.').Length == 0 || environment.IconsUrl is not { } root
            ? null
            : new Uri(root, safe + "/icon.png");
    }

    internal string FileFor(string host) =>
        Path.Combine(cacheFolder, Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(host))));

    async Task LoadAsync(string host, Uri source, ServerEnvironment environment, CancellationToken cancel)
    {
        // Lets the caller, which may be drawing, finish first.
        await Task.Yield();
        if (cancel.IsCancellationRequested) return;
        try
        {
            if (ReadCache(host) is { } cached && Usable(cached))
            {
                Insert(host, cached);
                return;
            }

            var placeholder = PlaceholderAsync(environment, cancel);
            var data = await TryFetchAsync(source, cancel);
            var noIcon = await placeholder;
            if (cancel.IsCancellationRequested || !isEnabled()) return;

            if (data is null || !Usable(data) || (noIcon is not null && SHA256.HashData(data).AsSpan().SequenceEqual(noIcon)))
            {
                _missing.Add(host);
                return;
            }

            WriteCache(host, data);
            Insert(host, data);
        }
        finally
        {
            if (!cancel.IsCancellationRequested) _requests.Remove(host);
        }
    }

    /// <summary>The hash of what the service answers for a host that has no icon.</summary>
    Task<byte[]?> PlaceholderAsync(ServerEnvironment environment, CancellationToken cancel)
    {
        if (Url(NoIconHost, environment) is not { } probe) return Task.FromResult<byte[]?>(null);
        if (_placeholders.TryGetValue(probe.AbsoluteUri, out var known)) return known;

        var hash = HashAsync();
        _placeholders[probe.AbsoluteUri] = hash;
        return hash;

        async Task<byte[]?> HashAsync() =>
            await TryFetchAsync(probe, cancel) is { } data ? SHA256.HashData(data) : null;
    }

    async Task<byte[]?> TryFetchAsync(Uri source, CancellationToken cancel)
    {
        try
        {
            return await fetch(source, cancel);
        }
        catch (Exception failure) when (failure is HttpRequestException or IOException or OperationCanceledException)
        {
            return null;
        }
    }

    static bool Usable(byte[] data) =>
        ImageSize.Read(data) is { Width: >= SmallestIcon and <= LargestIcon, Height: >= SmallestIcon and <= LargestIcon };

    void Insert(string host, byte[] data)
    {
        if (ImageSize.Read(data) is not var (width, height)) return;

        // What the decoded bitmap takes, which is more than the file.
        var cost = width * height * 4;
        if (cost > MemoryBudget) return;

        while (MemoryCost + cost > MemoryBudget && _images.Count > 0)
        {
            var oldest = _images.MinBy(pair => pair.Value.Used).Key;
            MemoryCost -= _images[oldest].Cost;
            _images.Remove(oldest);
        }

        if (_images.TryGetValue(host, out var old)) MemoryCost -= old.Cost;
        _images[host] = new Entry(data, cost) { Used = ++_clock };
        MemoryCost += cost;
        Changed?.Invoke(host);
    }

    byte[]? ReadCache(string host)
    {
        try
        {
            var path = FileFor(host);
            if (!File.Exists(path)) return null;
            var file = File.ReadAllBytes(path);
            if (file.Length < NonceBytes + TagBytes) return null;

            var data = new byte[file.Length - NonceBytes - TagBytes];
            using var aes = new AesGcm(key, TagBytes);
            aes.Decrypt(file.AsSpan(0, NonceBytes), file.AsSpan(NonceBytes, data.Length), file.AsSpan(^TagBytes..), data);
            return data;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return null;
        }
    }

    void WriteCache(string host, byte[] data)
    {
        try
        {
            var file = new byte[NonceBytes + data.Length + TagBytes];
            RandomNumberGenerator.Fill(file.AsSpan(0, NonceBytes));
            using var aes = new AesGcm(key, TagBytes);
            aes.Encrypt(file.AsSpan(0, NonceBytes), data, file.AsSpan(NonceBytes, data.Length), file.AsSpan(^TagBytes..));
            Directory.CreateDirectory(cacheFolder);
            File.WriteAllBytes(FileFor(host), file);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // The icon is downloaded again next time.
        }
    }

    sealed class Entry(byte[] data, int cost)
    {
        public byte[] Data { get; } = data;
        public int Cost { get; } = cost;
        public long Used { get; set; }
    }
}
