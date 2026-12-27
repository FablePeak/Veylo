using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Veylo.Vault;

/// <summary>
/// The writing calls: folders, items, attachments and Sends. Bodies come from <see cref="CipherEditor"/> and
/// <see cref="SendDraft"/>, already encrypted.
/// </summary>
public sealed partial class VaultClient
{
    /// <summary>File transfers may take far longer than other calls.</summary>
    private static readonly TimeSpan s_transferTimeout = TimeSpan.FromMinutes(10);

    // Folders

    /// <summary>Creates a folder (the name already encrypted) and returns its id.</summary>
    public Task<string> CreateFolderAsync(string encryptedName, CancellationToken cancel = default) => SendAsync(
        Authorized(PostJson(Environment.ApiUrl, "folders", new JsonObject { ["name"] = encryptedName })),
        static json => json.RequiredString("id"), cancel);

    public Task RenameFolderAsync(string id, string encryptedName, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Put, $"folders/{Segment(id)}", new JsonObject { ["name"] = encryptedName }, cancel);

    public Task DeleteFolderAsync(string id, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Delete, $"folders/{Segment(id)}", null, cancel);

    // Items

    /// <summary>
    /// The account a cipher write belongs to: the access token's <c>sub</c>, which servers since web-v2025.6.0
    /// compare <c>encryptedFor</c> against.
    /// </summary>
    private string? CipherOwner => _accessToken is { } token ? Tokens.Claim("sub", token) : null;

    /// <summary>
    /// A cipher body with <c>encryptedFor</c> named. Servers since web-v2025.6.0 refuse a body without it (422, before
    /// the request is handled); older ones ignore the field. Left alone when the token carries no subject.
    /// </summary>
    internal static byte[] CipherBody(byte[] body, string? owner)
    {
        if (owner is null || WireJson.ParseObject(body) is not { } item)
        {
            return body;
        }

        item["encryptedFor"] = owner;
        return WireJson.Bytes(item);
    }

    /// <summary>An import body: the server checks every entry of <c>ciphers</c> before it imports any.</summary>
    internal static byte[] ImportBody(byte[] body, string? owner)
    {
        if (owner is null || WireJson.ParseObject(body) is not { } root
            || root["ciphers"] is not JsonArray ciphers || ciphers.Any(cipher => cipher is not JsonObject))
        {
            return body;
        }

        foreach (var cipher in ciphers)
        {
            cipher!["encryptedFor"] = owner;
        }

        return WireJson.Bytes(root);
    }

    /// <summary>Creates a personal item from <see cref="CipherEditor.NewCipher"/>. Returns the new id.</summary>
    public Task<string> CreateCipherAsync(byte[] body, CancellationToken cancel = default) => SendAsync(
        Authorized(PostBytes("ciphers", CipherBody(body, CipherOwner))), static json => json.RequiredString("id"), cancel);

    /// <summary>Creates an item owned by collections directly, without saving a personal copy first.</summary>
    public Task<string> CreateOrganizationCipherAsync(
        byte[] body, IReadOnlyList<string> collectionIds, CancellationToken cancel = default)
    {
        var cipher = WireJson.ParseObject(CipherBody(body, CipherOwner))
            ?? throw new ApiException(new ApiError.UnexpectedResponse(-1, "malformed organization cipher"));
        var wrapped = new JsonObject { ["cipher"] = cipher, ["collectionIds"] = WireJson.Strings(collectionIds) };
        return SendAsync(
            Authorized(PostJson(Environment.ApiUrl, "ciphers/create", wrapped)), static json => json.RequiredString("id"), cancel);
    }

    /// <summary>Imports many personal items at once: ciphers, folders, and which folder each cipher goes in.</summary>
    public Task ImportCiphersAsync(byte[] body, CancellationToken cancel = default) =>
        SendRawAsync(Authorized(PostBytes("ciphers/import", ImportBody(body, CipherOwner))), cancel);

    /// <summary>Imports into an organization: ciphers and collections, encrypted with the organization key.</summary>
    public Task ImportOrganizationCiphersAsync(byte[] body, string organizationId, CancellationToken cancel = default) =>
        SendRawAsync(
            Authorized(PostBytes($"ciphers/import-organization?organizationId={Segment(organizationId)}", ImportBody(body, CipherOwner))),
            cancel);

    /// <summary>Replaces an item with a body from <see cref="CipherEditor.UpdatedCipher"/>.</summary>
    public Task UpdateCipherAsync(string id, byte[] body, CancellationToken cancel = default)
    {
        var request = PostBytes($"ciphers/{Segment(id)}", CipherBody(body, CipherOwner));
        request.Method = HttpMethod.Put;
        return SendRawAsync(Authorized(request), cancel);
    }

    /// <summary>
    /// Archives an item: kept in the vault, left out of search (Bitwarden 2026.2+, Vaultwarden 1.36+; on Bitwarden's
    /// cloud a paid plan).
    /// </summary>
    public Task ArchiveCipherAsync(string id, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Put, $"ciphers/{Segment(id)}/archive", null, cancel);

    public Task UnarchiveCipherAsync(string id, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Put, $"ciphers/{Segment(id)}/unarchive", null, cancel);

    /// <summary>Moves to the trash, from where it can be restored.</summary>
    public Task TrashCipherAsync(string id, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Put, $"ciphers/{Segment(id)}/delete", null, cancel);

    public Task RestoreCipherAsync(string id, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Put, $"ciphers/{Segment(id)}/restore", null, cancel);

    /// <summary>Deletes for good.</summary>
    public Task DeleteCipherAsync(string id, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Delete, $"ciphers/{Segment(id)}", null, cancel);

    // Attachments

    /// <summary>
    /// The encrypted bytes of an attachment. The server is asked for a fresh URL (cloud URLs are short-lived signed
    /// links), falling back to the one from the sync on servers without that endpoint.
    /// </summary>
    public async Task<byte[]> DownloadAttachmentAsync(
        string cipherId, string attachmentId, string? syncedUrl, CancellationToken cancel = default, Stream? destination = null)
    {
        var location = syncedUrl;
        try
        {
            var fresh = await SendAsync(
                Authorized(CreateRequest(Environment.ApiUrl, $"ciphers/{Segment(cipherId)}/attachment/{Segment(attachmentId)}")),
                static json => json.OptionalString("url"), cancel);
            location = fresh ?? location;
        }
        catch (ApiException)
        {
            // An older server: the synced link stays.
        }

        return location is null
            ? throw new ApiException(new ApiError.Http(404, null))
            : await FetchLinkAsync(location, cancel, destination);
    }

    /// <summary>
    /// Downloads a file link the server issued. The user's access headers go only to the server itself. Vaultwarden
    /// builds links from its DOMAIN setting, which can differ from the address it is reached by (LAN address, VPN
    /// name), so a failing self-hosted link is retried on the server in use.
    /// </summary>
    internal async Task<byte[]> FetchLinkAsync(string location, CancellationToken cancel, Stream? destination = null)
    {
        var api = Environment.ApiUrl.WithTrailingSlash();
        if (!Uri.TryCreate(api, location, out var url))
        {
            throw new ApiException(new ApiError.InvalidServerUrl());
        }

        Task<byte[]> Fetch(Uri target)
        {
            var request = BareRequest(HttpMethod.Get, target);
            request.Download = destination;
            if (SameOrigin(api, target))
            {
                foreach (var (name, value) in _extraHeaders)
                {
                    request.ExtraHeaders[name] = value;
                }
            }

            return SendRawAsync(request, cancel);
        }

        try
        {
            return await Fetch(url);
        }
        catch (ApiException) when (!Environment.IsOfficialCloud && !string.Equals(url.Host, api.Host, StringComparison.OrdinalIgnoreCase))
        {
            // The server's own address: the API URL without its last segment.
            var basePath = new Uri(api, "..").AbsolutePath.TrimEnd('/');
            var linkPath = url.AbsolutePath;
            var path = linkPath.StartsWith(basePath, StringComparison.Ordinal) ? linkPath : basePath + linkPath;
            return await Fetch(new Uri(api.GetLeftPart(UriPartial.Authority) + path + url.Query));
        }
    }

    /// <summary>
    /// Uploads an already encrypted file. The name and the key are encrypted under the item key. Returns the new
    /// attachment's id, which is empty when an old server did not say it.
    /// </summary>
    public Task<string> UploadAttachmentAsync(
        string cipherId, string fileName, string key, byte[] encrypted, CancellationToken cancel = default) =>
        UploadAttachmentStreamAsync(cipherId, fileName, key, new MemoryStream(encrypted, writable: false), cancel);

    internal async Task<string> UploadAttachmentStreamAsync(
        string cipherId, string fileName, string key, Stream encrypted, CancellationToken cancel)
    {
        var body = new JsonObject
        {
            ["key"] = key, ["fileName"] = fileName, ["fileSize"] = encrypted.Length, ["adminRequest"] = false,
        };
        (string AttachmentId, string? Url, int? UploadType) slot;
        try
        {
            slot = await SendAsync(
                Authorized(PostJson(Environment.ApiUrl, $"ciphers/{Segment(cipherId)}/attachment/v2", body)),
                static json => (json.RequiredString("attachmentId"), json.OptionalString("url"), json.OptionalInt("fileUploadType")),
                cancel);
        }
        catch (ApiException error) when (error.Error is ApiError.Http { Status: 404 or 405 })
        {
            // A server without the second version: one multipart request with the key alongside.
            var request = Multipart($"ciphers/{Segment(cipherId)}/attachment", fileName, key, encrypted);
            var ids = await SendAsync(
                Authorized(request),
                static json => json.OptionalObjects("attachments", static attachment => attachment.RequiredString("id")),
                cancel);
            return ids is { Count: > 0 } ? ids[^1] : "";
        }

        if (slot.UploadType == 1 && Uri.TryCreate(slot.Url, UriKind.Absolute, out var storage))
        {
            await PutBlobAsync(storage, encrypted, cancel);
        }
        else
        {
            var request = Multipart(
                $"ciphers/{Segment(cipherId)}/attachment/{Segment(slot.AttachmentId)}", fileName, key: null, encrypted);
            await SendRawAsync(Authorized(request), cancel);
        }

        return slot.AttachmentId;
    }

    public Task DeleteAttachmentAsync(string cipherId, string attachmentId, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Delete, $"ciphers/{Segment(cipherId)}/attachment/{Segment(attachmentId)}", null, cancel);

    // Sends

    /// <summary>Creates a Send from <see cref="SendDraft.Seal"/>. A file Send uploads its encrypted file too.</summary>
    public async Task<SendResponse> CreateSendAsync(SealedSend sealedSend, CancellationToken cancel = default)
    {
        var file = sealedSend.Staged?.Ciphertext ??
            (sealedSend.EncryptedFile is { } bytes ? new MemoryStream(bytes, writable: false) : null);
        if (file is null)
        {
            return await SendAsync(Authorized(PostBytes("sends", sealedSend.Body)), SendResponse.Read, cancel);
        }

        var slot = await SendAsync(
            Authorized(PostBytes("sends/file/v2", sealedSend.Body)),
            static json => (
                Url: json.OptionalString("url"),
                UploadType: json.OptionalInt("fileUploadType"),
                Send: SendResponse.Read(json.RequiredObject("sendResponse"))),
            cancel);
        var send = slot.Send;
        var fileId = send.File?.Id ?? throw new ApiException(new ApiError.UnexpectedResponse(200, "missing file id"));
        if (slot.UploadType == 1 && Uri.TryCreate(slot.Url, UriKind.Absolute, out var storage))
        {
            await PutBlobAsync(storage, file, cancel);
        }
        else
        {
            var request = Multipart(
                $"sends/{Segment(send.Id)}/file/{Segment(fileId)}", send.File.FileName ?? "file", key: null, file);
            await SendRawAsync(Authorized(request), cancel);
        }

        return send;
    }

    /// <summary>
    /// Changes a Send, with a body sealed with its own key material. A file Send's file stays as it is, and a body
    /// without a password keeps the current one.
    /// </summary>
    public Task UpdateSendAsync(string id, byte[] body, CancellationToken cancel = default)
    {
        var request = PostBytes($"sends/{Segment(id)}", body);
        request.Method = HttpMethod.Put;
        return SendRawAsync(Authorized(request), cancel);
    }

    public Task RemoveSendPasswordAsync(string id, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Put, $"sends/{Segment(id)}/remove-password", null, cancel);

    public Task DeleteSendAsync(string id, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Delete, $"sends/{Segment(id)}", null, cancel);

    /// <summary>Opens a Send the way a recipient does, without an account.</summary>
    public async Task<SendResponse> AccessSendAsync(string accessId, string? passwordHash = null, CancellationToken cancel = default)
    {
        try
        {
            return await SendAsync(
                PostJson(Environment.ApiUrl, $"sends/access/{Segment(accessId)}", SendAccessBody(passwordHash)), SendResponse.Read, cancel);
        }
        catch (ApiException error) when (error.Error is ApiError.Http { Status: 404 })
        {
            var token = await SendAccessTokenAsync(accessId, passwordHash, error, cancel);
            var request = PostJson(Environment.ApiUrl, "sends/access", new JsonObject());
            request.Headers["Authorization"] = "Bearer " + token;
            return await SendAsync(request, SendResponse.Read, cancel);
        }
    }

    /// <summary>The encrypted file of a file Send, as a recipient.</summary>
    public async Task<byte[]> AccessSendFileAsync(
        string sendId, string fileId, string? passwordHash = null, CancellationToken cancel = default, Stream? destination = null)
    {
        static string Url(WireObject json) => json.RequiredString("url");

        string located;
        try
        {
            located = await SendAsync(
                PostJson(Environment.ApiUrl, $"sends/{Segment(sendId)}/access/file/{Segment(fileId)}", SendAccessBody(passwordHash)),
                Url, cancel);
        }
        catch (ApiException error) when (error.Error is ApiError.Http { Status: 404 })
        {
            // A recipient's Send id is already the access id; an owner's UUID becomes one as its base64url bytes.
            var accessId = Guid.TryParseExact(sendId, "D", out var guid)
                ? Crypto.Base64Text.EncodeUrl(guid.ToByteArray(bigEndian: true))
                : sendId;
            var token = await SendAccessTokenAsync(accessId, passwordHash, error, cancel);
            var request = PostJson(Environment.ApiUrl, $"sends/access/file/{Segment(fileId)}", new JsonObject());
            request.Headers["Authorization"] = "Bearer " + token;
            located = await SendAsync(request, Url, cancel);
        }

        return await FetchLinkAsync(located, cancel, destination);
    }

    // Plumbing

    private static JsonObject SendAccessBody(string? passwordHash) =>
        passwordHash is null ? [] : new JsonObject { ["password"] = passwordHash };

    /// <summary>
    /// Vaultwarden 1.37.5 removed the per-Send access routes: a recipient first exchanges the access id (and the
    /// password hash) for a short-lived token. A server without that grant gives <paramref name="otherwise"/>, the old
    /// route's own error.
    /// </summary>
    private async Task<string> SendAccessTokenAsync(
        string accessId, string? passwordHash, ApiException otherwise, CancellationToken cancel)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "send_access", ["client_id"] = "send", ["send_id"] = accessId,
        };
        if (passwordHash is not null)
        {
            form["password_hash_b64"] = passwordHash;
        }

        int status;
        byte[] body;
        try
        {
            (status, body) = await ExchangeAsync(PostForm(Environment.IdentityUrl, "connect/token", form), cancel);
        }
        catch (ApiException)
        {
            throw otherwise;
        }

        if (status is < 200 or >= 300)
        {
            // Only a server that speaks this grant labels its errors this way (wrong or missing password, expired).
            throw Encoding.UTF8.GetString(body).Contains("send_access_error_type", StringComparison.Ordinal)
                ? new ApiException(ApiErrors.From(status, body))
                : otherwise;
        }

        return WireJson.ParseObject(body)?["access_token"].Text() ?? throw otherwise;
    }

    private VaultRequest PostBytes(string path, byte[] json)
    {
        var request = CreateRequest(Environment.ApiUrl, path, HttpMethod.Post);
        request.ContentType = "application/json";
        request.Body = json;
        return request;
    }

    /// <summary>A request to a link the server gave, without any of our headers.</summary>
    private static VaultRequest BareRequest(HttpMethod method, Uri url) =>
        new(method, url) { Timeout = s_transferTimeout, FileDownload = method == HttpMethod.Get };

    /// <summary>Azure blob storage, which the cloud uses for files.</summary>
    private Task<byte[]> PutBlobAsync(Uri url, Stream data, CancellationToken cancel)
    {
        var request = BareRequest(HttpMethod.Put, url);
        request.Headers["x-ms-blob-type"] = "BlockBlob";
        request.Headers["x-ms-version"] = "2020-04-08";
        request.Upload = data;
        return SendRawAsync(request, cancel);
    }

    private VaultRequest Multipart(string path, string fileName, string? key, Stream data)
    {
        // Both are encrypted strings. A server that sent something else must not shape the request.
        if (fileName.AsSpan().IndexOfAny('"', '\r', '\n') >= 0 || (key is not null && key.AsSpan().IndexOfAny('\r', '\n') >= 0))
        {
            throw new ApiException(new ApiError.UnexpectedResponse(-1, "a file name or key with a line break"));
        }

        var boundary = $"veylo-{Guid.NewGuid():N}";
        var head = new StringBuilder();
        if (key is not null)
        {
            head.Append("--").Append(boundary).Append("\r\nContent-Disposition: form-data; name=\"key\"\r\n\r\n")
                .Append(key).Append("\r\n");
        }

        head.Append("--").Append(boundary).Append("\r\nContent-Disposition: form-data; name=\"data\"; filename=\"")
            .Append(fileName).Append("\"\r\nContent-Type: application/octet-stream\r\n\r\n");

        var request = CreateRequest(Environment.ApiUrl, path, HttpMethod.Post);
        request.ContentType = $"multipart/form-data; boundary={boundary}";
        request.Upload = data;
        request.Multipart = (Encoding.UTF8.GetBytes(head.ToString()), Encoding.UTF8.GetBytes($"\r\n--{boundary}--\r\n"));
        request.Timeout = s_transferTimeout;
        return request;
    }

    private static string Segment(string value) => Uri.EscapeDataString(value);
}
