using System.Net;
using System.Net.Http.Headers;

namespace Veylo.Vault;

/// <summary>
/// One request before it is sent. A message cannot be sent twice, so a followed redirect builds a new one. The
/// user's own headers are kept apart: they never leave the server they were added for.
/// </summary>
internal sealed class VaultRequest(HttpMethod method, Uri url)
{
    /// <summary>Headers of ours that prove who is asking; they stay on the original origin.</summary>
    private static readonly string[] Credentials = ["Authorization", "Auth-Email"];

    public HttpMethod Method { get; set; } = method;

    public Uri Url { get; } = url;

    public byte[]? Body { get; set; }

    public Stream? Upload { get; set; }

    public Stream? Download { get; set; }

    public (byte[] Head, byte[] Tail)? Multipart { get; set; }

    public bool FileDownload { get; init; }

    public string? ContentType { get; set; }

    /// <summary>How long the whole exchange may take.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60);

    public Dictionary<string, string> Headers { get; } = [with(StringComparer.OrdinalIgnoreCase)];

    public Dictionary<string, string> ExtraHeaders { get; } = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>A header as it goes to the original server: the user's value wins over ours.</summary>
    public string? Header(string name) =>
        ExtraHeaders.TryGetValue(name, out var extra) ? extra : Headers.GetValueOrDefault(name);

    public HttpRequestMessage ToMessage(Uri url, HttpMethod method, bool includeBody, bool ownOrigin)
    {
        var message = new HttpRequestMessage(method, url);
        if (includeBody)
        {
            message.Content = Upload is { } file
                ? new FileContent(Multipart?.Head ?? [], file, Multipart?.Tail ?? [])
                : new ByteArrayContent(Body!);
            if (ContentType is not null)
            {
                message.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(ContentType);
            }
        }

        foreach (var (name, value) in Headers)
        {
            if (ownOrigin || !Credentials.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                message.Headers.TryAddWithoutValidation(name, value);
            }
        }

        if (ownOrigin)
        {
            foreach (var (name, value) in ExtraHeaders)
            {
                message.Headers.Remove(name);
                message.Headers.TryAddWithoutValidation(name, value);
            }
        }

        return message;
    }

    // The caller owns the encrypted stream across redirects and retries.
    private sealed class FileContent(byte[] head, Stream file, byte[] tail) : HttpContent
    {
        protected override bool TryComputeLength(out long length)
        {
            length = head.LongLength + file.Length + tail.Length;
            return true;
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancel)
        {
            file.Position = 0;
            if (head.Length > 0) await stream.WriteAsync(head, cancel).ConfigureAwait(false);
            await file.CopyToAsync(stream, Crypto.EncryptedFile.Chunk, cancel).ConfigureAwait(false);
            if (tail.Length > 0) await stream.WriteAsync(tail, cancel).ConfigureAwait(false);
        }
    }
}
