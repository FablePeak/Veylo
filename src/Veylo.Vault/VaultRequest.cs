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

    public string? ContentType { get; set; }

    /// <summary>How long the whole exchange may take.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60);

    public Dictionary<string, string> Headers { get; } = [with(StringComparer.OrdinalIgnoreCase)];

    public Dictionary<string, string> ExtraHeaders { get; } = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>A header as it goes to the original server: the user's value wins over ours.</summary>
    public string? Header(string name) =>
        ExtraHeaders.TryGetValue(name, out var extra) ? extra : Headers.GetValueOrDefault(name);

    public HttpRequestMessage ToMessage(Uri url, HttpMethod method, byte[]? body, bool ownOrigin)
    {
        var message = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            message.Content = new ByteArrayContent(body);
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
}
