using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Veylo.Vault.Tests;

/// <summary>A request as it arrived at <see cref="FakeServer"/>.</summary>
internal sealed record Received(string Method, Uri Url, IReadOnlyDictionary<string, string> Headers, string Body, string? ContentType)
{
    public string? Header(string name) => Headers.GetValueOrDefault(name);

    public JsonObject Json => Body.Length == 0 ? [] : JsonNode.Parse(Body)!.AsObject();

    /// <summary>The fields of an application/x-www-form-urlencoded body, where '+' would mean a space.</summary>
    public IReadOnlyDictionary<string, string> Form => Body.Split('&').Select(pair => pair.Split('=', 2)).ToDictionary(
        parts => Uri.UnescapeDataString(parts[0]), parts => Uri.UnescapeDataString(parts[1].Replace("+", "%20")));
}

/// <param name="Date">The header as sent, which need not be a date.</param>
internal sealed record Reply(int Status, string Body = "", string? Location = null, string? Date = null, int? Age = null);

/// <summary>Stands in for the network: nothing leaves the process.</summary>
internal sealed class FakeServer(Func<Received, Reply> answer) : HttpMessageHandler
{
    public List<Received> Requests { get; } = [];

    /// <summary>A request is answered when this is done; for what must happen while the server is asked.</summary>
    public Func<Received, Task>? Hold { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var headers = request.Headers.ToDictionary(
            header => header.Key, header => string.Join(", ", header.Value), StringComparer.OrdinalIgnoreCase);
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        var received = new Received(
            request.Method.Method, request.RequestUri!, headers, body, request.Content?.Headers.ContentType?.ToString());
        Requests.Add(received);
        if (Hold is { } hold) await hold(received);

        var reply = answer(received);
        var response = new HttpResponseMessage((HttpStatusCode)reply.Status)
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes(reply.Body)),
            RequestMessage = request,
        };
        if (reply.Location is { } location)
        {
            response.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
        }

        if (reply.Date is { } date) response.Headers.TryAddWithoutValidation("Date", date);
        if (reply.Age is { } age) response.Headers.Age = TimeSpan.FromSeconds(age);

        return response;
    }
}
