using System.Collections.Frozen;
using System.Text.Json;

namespace Veylo.Vault;

/// <summary>
/// The sites that offer one-time codes, from 2fa.directory. The whole list is downloaded, so nothing about the vault
/// is sent, and it is kept for a week.
/// </summary>
public sealed class TwoFactorDirectory(string cacheFile, HttpMessageHandler handler, TimeProvider time)
{
    public static readonly Uri Source = new("https://api.2fa.directory/v3/totp.json");

    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    /// <summary>After a failed download, the next try waits this long.</summary>
    private static readonly TimeSpan RetryAfter = TimeSpan.FromHours(1);

    private const int LargestList = 20 * 1024 * 1024;

    private readonly Lock _gate = new();
    private Task<IReadOnlyDictionary<string, Uri>>? _loading;
    private DateTimeOffset? _failed;

    /// <summary>
    /// Domain to setup guide. Downloads the list when the kept copy is a week old; a download that fails leaves the
    /// kept copy in use. Never throws.
    /// </summary>
    public Task<IReadOnlyDictionary<string, Uri>> LoadAsync()
    {
        lock (_gate)
        {
            // Two pages opened at once share one download.
            return _loading is { IsCompleted: false } ? _loading : _loading = Task.Run(RefreshAsync);
        }
    }

    private async Task<IReadOnlyDictionary<string, Uri>> RefreshAsync()
    {
        var now = time.GetUtcNow();
        if (!IsFresh(now) && !(_failed is { } failed && now - failed < RetryAfter))
        {
            _failed = await DownloadAsync(now) ? null : now;
        }

        try
        {
            return File.Exists(cacheFile) ? Parse(await File.ReadAllBytesAsync(cacheFile)) : FrozenDictionary<string, Uri>.Empty;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return FrozenDictionary<string, Uri>.Empty;
        }
    }

    private bool IsFresh(DateTimeOffset now) =>
        File.Exists(cacheFile) && now - File.GetLastWriteTimeUtc(cacheFile) < Lifetime;

    private async Task<bool> DownloadAsync(DateTimeOffset now)
    {
        try
        {
            using var http = new HttpClient(handler, disposeHandler: false)
            {
                Timeout = TimeSpan.FromSeconds(30),
                MaxResponseContentBufferSize = LargestList,
            };
            using var request = new HttpRequestMessage(HttpMethod.Get, Source);
            request.Headers.TryAddWithoutValidation("User-Agent", "Veylo");
            using var response = await http.SendAsync(request);
            if (!response.IsSuccessStatusCode) return false;

            var data = await response.Content.ReadAsByteArrayAsync();
            // An answer that is no list, such as a sign-in page of a hotel network, does not replace a good copy.
            if (Parse(data).Count == 0) return false;

            Directory.CreateDirectory(Path.GetDirectoryName(cacheFile)!);
            AtomicFile.Write(cacheFile, data);
            // The age is counted by the same clock that reads it.
            File.SetLastWriteTimeUtc(cacheFile, now.UtcDateTime);
            return true;
        }
        catch (Exception error) when (error is HttpRequestException or IOException or UnauthorizedAccessException
            or OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary><c>[[name, {domain, additional-domains, documentation}], …]</c>: domain to its guide, or the site.</summary>
    internal static IReadOnlyDictionary<string, Uri> Parse(byte[] data)
    {
        var sites = new Dictionary<string, Uri>(StringComparer.Ordinal);
        try
        {
            using var document = JsonDocument.Parse(data);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return sites;

            foreach (var entry in document.RootElement.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Array || entry.GetArrayLength() < 2) continue;
                var info = entry[1];
                if (info.ValueKind != JsonValueKind.Object || Text(info, "domain") is not { Length: > 0 } domain) continue;

                // Only a web page is ever opened, whatever the list says.
                if (Web(Text(info, "documentation")) is not { } guide && (guide = Web("https://" + domain)) is null) continue;

                sites[domain.ToLowerInvariant()] = guide;
                if (info.TryGetProperty("additional-domains", out var more) && more.ValueKind == JsonValueKind.Array)
                {
                    foreach (var other in more.EnumerateArray())
                    {
                        if (other.ValueKind == JsonValueKind.String && other.GetString() is { Length: > 0 } name)
                        {
                            sites[name.ToLowerInvariant()] = guide;
                        }
                    }
                }
            }
        }
        catch (JsonException)
        {
            sites.Clear();
        }

        return sites;

        static string? Text(JsonElement info, string name) =>
            info.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        static Uri? Web(string? address) =>
            Uri.TryCreate(address, UriKind.Absolute, out var url) && ServerAddress.IsWeb(url) ? url : null;
    }
}
