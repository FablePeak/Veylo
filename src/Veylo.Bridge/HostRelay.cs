using System.Text.Json;
using System.Text.Json.Nodes;

namespace Veylo.Bridge;

/// <summary>
/// What the browser host does: reads each message of the browser, adds which extension and which program it came from,
/// asks the app, and writes the answer back. Nothing but answers goes to the output.
/// </summary>
public static class HostRelay
{
    /// <param name="send">Asks the app; null when it does not listen.</param>
    public static async Task RunAsync(
        Stream input, Stream output, string? origin, string? browser,
        Func<byte[], CancellationToken, Task<byte[]?>> send, CancellationToken cancellationToken = default)
    {
        while (await Frames.ReadAsync(input, bigEndian: false, Frames.BrowserReplyLimit, cancellationToken) is { } message)
        {
            var reply = Read(message) is { } request
                ? await AskAsync(request, origin, browser, send, cancellationToken)
                : Encode(BridgeReply.Failure("Unreadable request."));
            await Frames.WriteAsync(output, bigEndian: false, reply, cancellationToken);
        }
    }

    static async Task<byte[]> AskAsync(
        JsonObject request, string? origin, string? browser,
        Func<byte[], CancellationToken, Task<byte[]?>> send, CancellationToken cancellationToken)
    {
        // What the message itself says about where it came from does not count.
        request.Remove("origin");
        request.Remove("browser");
        if (origin is not null) request["origin"] = origin;
        if (browser is not null) request["browser"] = browser;

        var reply = await send(JsonSerializer.SerializeToUtf8Bytes(request, HostJson.Default.JsonObject), cancellationToken);
        return reply is null
            ? Encode(BridgeReply.Failure("Veylo isn't running.", BridgeCodes.AppNotRunning))
            : Fit(reply);
    }

    /// <summary>A reply over the browser's limit loses its icons.</summary>
    internal static byte[] Fit(byte[] reply)
    {
        if (reply.Length <= Frames.BrowserReplyLimit) return reply;

        if (Read(reply) is { } answer && answer["rows"] is JsonArray rows)
        {
            foreach (var row in rows) (row as JsonObject)?.Remove("icon");
            var smaller = JsonSerializer.SerializeToUtf8Bytes(answer, HostJson.Default.JsonObject);
            if (smaller.Length <= Frames.BrowserReplyLimit) return smaller;
        }

        return Encode(BridgeReply.Failure("The answer is too large."));
    }

    static JsonObject? Read(byte[] message)
    {
        try
        {
            return JsonNode.Parse(message) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    static byte[] Encode(BridgeReply reply) => JsonSerializer.SerializeToUtf8Bytes(reply, BridgeJson.Default.BridgeReply);
}

[System.Text.Json.Serialization.JsonSerializable(typeof(JsonObject))]
sealed partial class HostJson : System.Text.Json.Serialization.JsonSerializerContext;
