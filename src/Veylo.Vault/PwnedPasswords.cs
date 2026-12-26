using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Veylo.Vault;

/// <summary>
/// Have I Been Pwned's range API with k-anonymity: only the first 5 hex characters of a password's SHA-1 leave the
/// computer, and the answers are padded so that their size does not hint at the result.
/// </summary>
public static class PwnedPasswords
{
    private static readonly Uri s_endpoint = new("https://api.pwnedpasswords.com/range/");

    private const int Parallel = 6;

    /// <summary>How often each password appears in known breaches; 0 when it was not found.</summary>
    /// <exception cref="ApiException">The service did not answer.</exception>
    public static async Task<IReadOnlyDictionary<string, int>> CheckAsync(
        IEnumerable<string> passwords, HttpMessageHandler? handler = null, CancellationToken cancel = default)
    {
        var byPrefix = new Dictionary<string, List<(string Password, string Suffix)>>(StringComparer.Ordinal);
        foreach (var password in passwords.Distinct(StringComparer.Ordinal))
        {
            var bytes = Encoding.UTF8.GetBytes(password);
            // SHA-1 is the service's own format: a lookup key, not a protection of the password.
            var hex = Convert.ToHexString(SHA1.HashData(bytes));
            CryptographicOperations.ZeroMemory(bytes);
            if (!byPrefix.TryGetValue(hex[..5], out var entries))
            {
                byPrefix[hex[..5]] = entries = [];
            }

            entries.Add((password, hex[5..]));
        }

        using var http = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false }, disposeHandler: handler is null)
        {
            Timeout = TimeSpan.FromSeconds(30),
        };
        using var limit = new SemaphoreSlim(Parallel);
        var answers = await Task.WhenAll(byPrefix.Select(async group =>
        {
            await limit.WaitAsync(cancel);
            try
            {
                var counts = Parse(await DownloadAsync(http, group.Key, cancel));
                return group.Value.Select(entry => (entry.Password, Count: counts.GetValueOrDefault(entry.Suffix)));
            }
            finally
            {
                limit.Release();
            }
        }));

        return answers.SelectMany(answer => answer).ToDictionary(entry => entry.Password, entry => entry.Count, StringComparer.Ordinal);
    }

    /// <summary>Lines of "SUFFIX:COUNT"; the padding entries have count 0.</summary>
    internal static IReadOnlyDictionary<string, int> Parse(string body)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in body.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(':');
            if (parts.Length == 2
                && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) && count > 0)
            {
                result[parts[0].ToUpperInvariant()] = count;
            }
        }

        return result;
    }

    private static async Task<string> DownloadAsync(HttpClient http, string prefix, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(s_endpoint, prefix));
        request.Headers.TryAddWithoutValidation("Add-Padding", "true");
        request.Headers.TryAddWithoutValidation("User-Agent", "Veylo");
        try
        {
            using var response = await http.SendAsync(request, cancel);
            return response.IsSuccessStatusCode
                ? await response.Content.ReadAsStringAsync(cancel)
                : throw new ApiException(new ApiError.Http((int)response.StatusCode, null));
        }
        catch (Exception error) when (error is HttpRequestException or IOException
            || (error is OperationCanceledException && !cancel.IsCancellationRequested))
        {
            throw new ApiException(new ApiError.Http(-1, (error.InnerException ?? error).Message), error);
        }
    }
}
