using System.Buffers;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Veylo.Vault;

/// <summary>
/// The JSON that goes back to the server. Every write patches what the server sent, so a node keeps the names, order
/// and values that are not edited.
/// </summary>
internal static class WireJson
{
    private static readonly JsonDocumentOptions s_strict = new() { AllowDuplicateProperties = false };

    private static readonly JsonWriterOptions s_writer = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The object in <paramref name="utf8"/>, or null when it is not a JSON object.</summary>
    public static JsonObject? ParseObject(ReadOnlySpan<byte> utf8)
    {
        try
        {
            return JsonNode.Parse(utf8.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? utf8[3..] : utf8, documentOptions: s_strict)
                as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static byte[] Bytes(JsonNode node)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, s_writer))
        {
            node.WriteTo(writer);
        }

        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>
    /// The same value with every object key starting in lower case: older Vaultwarden answers in PascalCase, and all
    /// servers accept camelCase. Of two keys that differ only there, the first wins.
    /// </summary>
    public static JsonNode? Normalized(JsonNode? node) => node switch
    {
        JsonObject value => NormalizedObject(value),
        JsonArray value => new JsonArray([.. value.Select(Normalized)]),
        _ => node?.DeepClone(),
    };

    public static JsonObject NormalizedObject(JsonObject value)
    {
        var result = new JsonObject();
        foreach (var (key, child) in value)
        {
            var name = key.Length == 0 ? key : char.ToLowerInvariant(key[0]) + key[1..];
            if (!result.ContainsKey(name))
            {
                result[name] = Normalized(child);
            }
        }

        return result;
    }

    public static string? Text(this JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    public static int? Number(this JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.Number && value.TryGetValue<int>(out var number)
            ? number
            : null;

    public static bool? Boolean(this JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : null;

    /// <summary>The items when the node is a list of objects and nothing else; otherwise none.</summary>
    public static IReadOnlyList<JsonObject> Objects(this JsonNode? node) =>
        node is JsonArray array && array.All(item => item is JsonObject) ? [.. array.Cast<JsonObject>()] : [];

    public static JsonArray Strings(IEnumerable<string> values) => new([.. values.Select(value => (JsonNode?)JsonValue.Create(value))]);
}
