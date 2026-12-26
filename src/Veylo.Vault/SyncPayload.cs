using System.Buffers;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Veylo.Vault;

/// <summary>Edits a cached sync payload in place of downloading it again: one item at a time.</summary>
public static class SyncPayload
{
    /// <summary>
    /// The payload with these items replaced (or added), and those mapped to null removed. Everything else keeps the
    /// names, order and values the server sent. Null when the payload cannot be read.
    /// </summary>
    public static byte[]? ReplacingCiphers(ReadOnlySpan<byte> payload, IReadOnlyDictionary<string, byte[]?> changes)
    {
        if (ParseObject(payload) is not { } root)
        {
            return null;
        }

        var key = root.Select(field => field.Key)
            .FirstOrDefault(name => string.Equals(name, "ciphers", StringComparison.OrdinalIgnoreCase)) ?? "ciphers";
        var remaining = new Dictionary<string, byte[]?>(changes, StringComparer.Ordinal);
        var updated = new JsonArray();
        if (root[key] is JsonArray ciphers)
        {
            foreach (var cipher in ciphers)
            {
                if (cipher is JsonObject item && Id(item) is { } id && remaining.Remove(id, out var change))
                {
                    if (change is not null && ParseObject(change) is { } replacement)
                    {
                        updated.Add((JsonNode)replacement);
                    }
                }
                else
                {
                    updated.Add(cipher?.DeepClone());
                }
            }
        }

        foreach (var (_, change) in remaining.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            if (change is not null && ParseObject(change) is { } added)
            {
                updated.Add((JsonNode)added);
            }
        }

        root[key] = updated;

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            root.WriteTo(writer);
        }

        return buffer.WrittenSpan.ToArray();
    }

    private static JsonObject? ParseObject(ReadOnlySpan<byte> json)
    {
        try
        {
            return JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Id(JsonObject cipher) =>
        (cipher["id"] ?? cipher["Id"]) is JsonValue value && value.TryGetValue<string>(out var id) ? id : null;
}
