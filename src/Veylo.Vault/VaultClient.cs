using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>
/// A Bitwarden-protocol client for Vaultwarden or the official cloud. Every failure is an
/// <see cref="ApiException"/>; cancelling gives <see cref="OperationCanceledException"/>.
/// </summary>
public sealed partial class VaultClient : IDisposable
{
    /// <summary>Identifies us to the server. The official cloud gates features on known client names.</summary>
    internal const string ClientName = "desktop";

    internal const string ClientVersion = "2026.10.2";

    /// <summary>Bitwarden's device type for the Windows desktop client.</summary>
    internal const string DeviceType = "6";

    internal const string DeviceName = "veylo";

    private const int MaxRedirects = 10;

    private readonly HttpClient _http;
    private readonly string _deviceIdentifier;
    private readonly IReadOnlyDictionary<string, string> _extraHeaders;
    private volatile string? _accessToken;
    private volatile string? _refreshToken;
    private readonly TimeProvider _time;
    private volatile ServerClock? _clock;

    /// <param name="extraHeaders">Sent on every request to the account's server, such as Cloudflare Access tokens.</param>
    /// <param name="handler">
    /// How requests travel; the default is <see cref="CreateHandler"/>. It must not follow redirects itself, or the
    /// extra headers would follow them to another host. The caller keeps owning it.
    /// </param>
    /// <param name="trust">Added CA certificates, for the default handler.</param>
    /// <param name="time">The computer's clock, which <see cref="Clock"/> compares with the server's.</param>
    public VaultClient(
        ServerEnvironment environment,
        string deviceIdentifier,
        IReadOnlyDictionary<string, string>? extraHeaders = null,
        HttpMessageHandler? handler = null,
        ServerTrust? trust = null,
        TimeProvider? time = null)
    {
        if (handler is not null && trust is not null)
        {
            throw new ArgumentException("A handler of your own checks certificates itself.", nameof(trust));
        }

        if (handler is SocketsHttpHandler { AllowAutoRedirect: true } or HttpClientHandler { AllowAutoRedirect: true })
        {
            throw new ArgumentException("The handler must not follow redirects.", nameof(handler));
        }

        extraHeaders ??= new Dictionary<string, string>();
        foreach (var (name, value) in extraHeaders)
        {
            if (!Connection.IsValidHeader(name, value))
            {
                // Without the value, which is often a credential.
                throw new ArgumentException($"'{name}' cannot be sent as a header.", nameof(extraHeaders));
            }
        }

        Environment = environment;
        _deviceIdentifier = deviceIdentifier;
        _extraHeaders = extraHeaders;
        _time = time ?? TimeProvider.System;
        // Each request has its own time limit (VaultRequest.Timeout): a file transfer needs more than a sync.
        _http = new HttpClient(handler ?? CreateHandler(trust), disposeHandler: handler is null) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
    }

    public ServerEnvironment Environment { get; }

    /// <summary>The current bearer token, for the live-update hub.</summary>
    public string? CurrentAccessToken => _accessToken;

    /// <summary>The server's time, from its latest answer that told it; null before that.</summary>
    public ServerClock? Clock => _clock;

    /// <summary>A handler for this client: no automatic redirects, and the added CA certificates.</summary>
    public static SocketsHttpHandler CreateHandler(ServerTrust? trust = null)
    {
        trust ??= new ServerTrust([]);
        var handler = new SocketsHttpHandler { AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.All };
        handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, chain, errors) => trust.Require(certificate, chain, errors);
        return handler;
    }

    public void Dispose() => _http.Dispose();

    /// <summary>Restores a session from a stored refresh token; no password needed.</summary>
    public void Restore(string refreshToken) => _refreshToken = refreshToken;

    /// <summary>Exchanges the refresh token for a new access token.</summary>
    /// <returns>The refresh token to keep, which the server may have rotated.</returns>
    public async Task<string> RefreshAccessTokenAsync(CancellationToken cancel = default)
    {
        var refreshToken = _refreshToken ?? throw new ApiException(new ApiError.Http(401, null));
        var token = await SendAsync(
            PostForm(Environment.IdentityUrl, "connect/token",
            [
                new("grant_type", "refresh_token"),
                new("client_id", ClientName),
                new("refresh_token", refreshToken),
            ]),
            TokenResponse.Read, cancel);
        _accessToken = token.AccessToken;
        if (token.RefreshToken is { } rotated)
        {
            _refreshToken = rotated;
        }

        return _refreshToken ?? refreshToken;
    }

    public Task<ServerConfig> ConfigAsync(CancellationToken cancel = default) =>
        SendAsync(CreateRequest(Environment.ApiUrl, "config"), ServerConfig.Read, cancel);

    /// <summary>
    /// When the account's vault last changed (milliseconds since 1970, as the server counts them). A cheap way to tell
    /// whether a full sync would bring anything new.
    /// </summary>
    public async Task<string> RevisionDateAsync(CancellationToken cancel = default) =>
        Encoding.UTF8.GetString(await SendRawAsync(Authorized(CreateRequest(Environment.ApiUrl, "accounts/revision-date")), cancel)).Trim();

    /// <summary>The raw sync payload. Every secret in it is already encrypted, so it can be cached as it is.</summary>
    public Task<byte[]> SyncDataAsync(CancellationToken cancel = default) =>
        SendRawAsync(Authorized(CreateRequest(Environment.ApiUrl, "sync?excludeDomains=false")), cancel);

    public async Task<SyncResponse> SyncAsync(CancellationToken cancel = default) =>
        SyncResponse.Decode(await SyncDataAsync(cancel));

    /// <summary>
    /// One item as the sync payload lists it (with its folder, favorite and collections for this user). Fails with 404
    /// once it is gone, or no longer shared with this account.
    /// </summary>
    public Task<byte[]> CipherDataAsync(string id, CancellationToken cancel = default) =>
        SendRawAsync(Authorized(CreateRequest(Environment.ApiUrl, $"ciphers/{Uri.EscapeDataString(id)}/details")), cancel);

    // Plumbing

    internal VaultRequest CreateRequest(Uri baseUrl, string path, HttpMethod? method = null)
    {
        if (!Uri.TryCreate(baseUrl.WithTrailingSlash(), path, out var url))
        {
            throw new ApiException(new ApiError.InvalidServerUrl());
        }

        var request = new VaultRequest(method ?? HttpMethod.Get, url);
        request.Headers["Accept"] = "application/json";
        request.Headers["Bitwarden-Client-Name"] = ClientName;
        request.Headers["Bitwarden-Client-Version"] = ClientVersion;
        request.Headers["Device-Type"] = DeviceType;
        request.Headers["User-Agent"] = "Veylo/0.1 (Windows)";
        foreach (var (name, value) in _extraHeaders)
        {
            request.ExtraHeaders[name] = value;
        }

        return request;
    }

    private VaultRequest PostJson(Uri baseUrl, string path, JsonNode body) => WithJson(CreateRequest(baseUrl, path, HttpMethod.Post), body);

    private static VaultRequest WithJson(VaultRequest request, JsonNode body)
    {
        request.ContentType = "application/json";
        request.Body = Encoding.UTF8.GetBytes(body.ToJsonString());
        return request;
    }

    private VaultRequest PostForm(Uri baseUrl, string path, IEnumerable<KeyValuePair<string, string>> fields)
    {
        var request = CreateRequest(baseUrl, path, HttpMethod.Post);
        request.ContentType = "application/x-www-form-urlencoded; charset=utf-8";
        request.Body = FormBody(fields);
        return request;
    }

    /// <summary>RFC 3986: only letters, digits and <c>-._~</c> stay as they are. Fields are in name order.</summary>
    internal static byte[] FormBody(IEnumerable<KeyValuePair<string, string>> fields) => Encoding.UTF8.GetBytes(string.Join(
        "&", fields.OrderBy(field => field.Key, StringComparer.Ordinal).Select(field => $"{field.Key}={Uri.EscapeDataString(field.Value)}")));

    private VaultRequest Authorized(VaultRequest request)
    {
        if (_accessToken is { } token)
        {
            request.Headers["Authorization"] = "Bearer " + token;
        }

        return request;
    }

    private async Task<byte[]> SendRawAsync(VaultRequest request, CancellationToken cancel)
    {
        var (status, body) = await ExchangeAsync(request, cancel);
        return status is >= 200 and < 300 ? body : throw new ApiException(ApiErrors.From(status, body));
    }

    private async Task<T> SendAsync<T>(VaultRequest request, Func<WireObject, T> read, CancellationToken cancel)
    {
        var (status, body) = await ExchangeAsync(request, cancel);
        return status is >= 200 and < 300 ? Read(status, body, read) : throw new ApiException(ApiErrors.From(status, body));
    }

    private static T Read<T>(int status, byte[] body, Func<WireObject, T> read)
    {
        try
        {
            return WireObject.Parse(body, read);
        }
        catch (WireFormatException error)
        {
            throw new ApiException(new ApiError.UnexpectedResponse(status, error.Message));
        }
    }

    /// <summary>Sends the request and follows redirects, keeping the user's headers to the server they belong to.</summary>
    private async Task<(int Status, byte[] Body)> ExchangeAsync(VaultRequest request, CancellationToken cancel)
    {
        var (url, method, ownOrigin) = (request.Url, request.Method, true);
        var includeBody = request.Body is not null || request.Upload is not null;
        for (var redirects = 0; ; redirects++)
        {
            Refuse(url);
            try
            {
                using var message = request.ToMessage(url, method, includeBody, ownOrigin);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                limit.CancelAfter(request.Timeout);
                var completion = request.FileDownload ? HttpCompletionOption.ResponseHeadersRead : HttpCompletionOption.ResponseContentRead;
                var sent = _time.GetTimestamp();
                using var response = await _http.SendAsync(message, completion, limit.Token);
                ReadClock(url, response, sent);
                var status = (int)response.StatusCode;
                if (redirects < MaxRedirects && status is 301 or 302 or 303 or 307 or 308
                    && response.Headers.Location is { } location)
                {
                    var target = new Uri(url, location);
                    var same = SameOrigin(request.Url, target);
                    // Never from https down to http, and never a body with credentials to somewhere else.
                    var followed = ServerAddress.IsWeb(target)
                        && !(url.Scheme == Uri.UriSchemeHttps && target.Scheme == Uri.UriSchemeHttp)
                        && !(!same && includeBody && status is 307 or 308);
                    if (followed)
                    {
                        if (status == 303 || (status is 301 or 302 && method == HttpMethod.Post))
                        {
                            method = HttpMethod.Get;
                            includeBody = false;
                        }

                        (url, ownOrigin) = (target, same);
                        continue;
                    }
                }

                if (request.Download is { } destination && response.IsSuccessStatusCode)
                {
                    await DownloadAsync(response.Content, destination, limit.Token);
                    return (status, []);
                }

                // A known file size lets us skip HttpClient's full response buffer. Never preallocate
                // an arbitrary size from a server header. Allow for encryption overhead on a 500 MiB file.
                if (request.FileDownload && response.IsSuccessStatusCode
                    && response.Content.Headers.ContentLength is > 0 and <= 501 * 1024 * 1024 and long length)
                {
                    var stream = await response.Content.ReadAsStreamAsync(limit.Token);
                    var file = new byte[(int)length];
                    await stream.ReadExactlyAsync(file, limit.Token);
                    return (status, file);
                }

                return (status, await response.Content.ReadAsByteArrayAsync(limit.Token));
            }
            catch (Exception error) when (error is HttpRequestException or IOException or SocketException
                || (error is OperationCanceledException && !cancel.IsCancellationRequested))
            {
                // No answer at all: the system's own reason, which names the host but nothing that was sent.
                var reason = error is OperationCanceledException ? "The request timed out." : (error.InnerException ?? error).Message;
                throw new ApiException(
                    new ApiError.Http(-1, reason) { Certificate = (error.InnerException as CertificateRefusedException)?.Problem }, error);
            }
        }
    }

    /// <summary>Notes the server's time. An answer that does not tell it leaves the last one standing.</summary>
    private void ReadClock(Uri url, HttpResponseMessage response, long sent)
    {
        // File storage and redirects can be on other servers, and a stored answer has the date it was stored.
        if (!SameOrigin(Environment.ApiUrl, url) && !SameOrigin(Environment.IdentityUrl, url)) return;
        if (response.Headers.Age > TimeSpan.Zero) return;
        if (ServerClock.Read(response.Headers.Date, _time.GetElapsedTime(sent), _time) is { } clock) _clock = clock;
    }

    private static async Task DownloadAsync(HttpContent content, Stream destination, CancellationToken cancel)
    {
        const long Limit = StagedFile.MaxBytes + 1024 * 1024;
        if (content.Headers.ContentLength > Limit) throw new FileTooLargeException();
        var source = await content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
        destination.SetLength(0);
        destination.Position = 0;
        var buffer = new byte[EncryptedFile.Chunk];
        int count;
        while ((count = await source.ReadAtLeastAsync(buffer, buffer.Length, false, cancel).ConfigureAwait(false)) > 0)
        {
            if (destination.Position + count > Limit) throw new FileTooLargeException();
            await destination.WriteAsync(buffer.AsMemory(0, count), cancel).ConfigureAwait(false);
        }
        destination.Position = 0;
    }

    private static void Refuse(Uri url)
    {
        if (!ServerAddress.IsWeb(url))
        {
            throw new ApiException(new ApiError.InvalidServerUrl());
        }

        if (ServerAddress.IsPublicPlainHttp(url))
        {
            throw new ApiException(new ApiError.InsecureServerUrl());
        }
    }

    /// <summary>The same server: scheme, host and port, or the same host moving from http to https.</summary>
    private static bool SameOrigin(Uri original, Uri target) =>
        string.Equals(original.IdnHost, target.IdnHost, StringComparison.OrdinalIgnoreCase)
        && ((original.Scheme == target.Scheme && original.Port == target.Port)
            || (original.Scheme == Uri.UriSchemeHttp && target.Scheme == Uri.UriSchemeHttps
                && original.IsDefaultPort && target.IsDefaultPort));
}
