using System.Buffers;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Veylo.Vault;

/// <summary>Edits a cached sync payload in place of downloading it again: one item at a time.</summary>
public static class SyncPayload
{
    /// <summary>
    /// The payload with these items replaced (or added), and those mapped to null removed. Everything else stays byte
    /// for byte as the server sent it. Null when the payload cannot be read.
    /// </summary>
    /// <remarks>The payload is read once and never made into objects: it can be megabytes long for one changed item.</remarks>
    public static byte[]? ReplacingCiphers(ReadOnlySpan<byte> payload, IReadOnlyDictionary<string, byte[]?> changes)
    {
        try
        {
            return Replace(payload, changes);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static byte[]? Replace(ReadOnlySpan<byte> payload, IReadOnlyDictionary<string, byte[]?> changes)
    {
        var output = new ArrayBufferWriter<byte>(payload.Length + changes.Values.Sum(change => (change?.Length ?? 0) + 1) + 32);
        var remaining = new Dictionary<string, byte[]?>(changes, StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var replaced = false;
        // Up to here the payload is in the output.
        var copied = 0;

        var reader = new Utf8JsonReader(payload);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            return null;
        }

        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var name = reader.GetString()!;
            if (!names.Add(name))
            {
                return null;
            }

            reader.Read();
            var start = (int)reader.TokenStartIndex;
            if (replaced || !string.Equals(name, "ciphers", StringComparison.OrdinalIgnoreCase))
            {
                reader.Skip();
                continue;
            }

            replaced = true;
            output.Write(payload[copied..start]);
            WriteCiphers(ref reader, payload, remaining, output);
            copied = (int)reader.BytesConsumed;
        }

        var end = (int)reader.TokenStartIndex;
        // Nothing but white space may follow.
        while (reader.Read())
        {
        }

        output.Write(payload[copied..end]);
        if (!replaced)
        {
            output.Write(names.Count == 0 ? "\"ciphers\":["u8 : ",\"ciphers\":["u8);
            WriteAdded(remaining, output, first: true);
            output.Write("]"u8);
        }

        output.Write(payload[end..]);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Writes the list the reader is at, with the changes made, and leaves the reader at its end.</summary>
    private static void WriteCiphers(
        ref Utf8JsonReader reader, ReadOnlySpan<byte> payload, Dictionary<string, byte[]?> remaining, ArrayBufferWriter<byte> output)
    {
        output.Write("["u8);
        var first = true;
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            // Not a list: it becomes one.
            reader.Skip();
        }
        else
        {
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                var start = (int)reader.TokenStartIndex;
                var id = reader.TokenType == JsonTokenType.StartObject ? ReadId(ref reader) : null;
                var cipher = payload[start..(int)reader.BytesConsumed];
                if (id is null || !remaining.Remove(id, out var change))
                {
                    Write(cipher, output, ref first);
                }
                else if (change is not null)
                {
                    WriteObject(change, output, ref first);
                }
            }
        }

        WriteAdded(remaining, output, first);
        output.Write("]"u8);
    }

    private static void WriteAdded(Dictionary<string, byte[]?> added, ArrayBufferWriter<byte> output, bool first)
    {
        foreach (var (_, change) in added.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            if (change is not null)
            {
                WriteObject(change, output, ref first);
            }
        }
    }

    /// <summary>Writes what the server sent for one item; nothing when that is not an object.</summary>
    private static void WriteObject(byte[] json, ArrayBufferWriter<byte> output, ref bool first)
    {
        using var document = WireJson.ParseDocument(json);
        if (document is not null)
        {
            Write(JsonMarshal.GetRawUtf8Value(document.RootElement), output, ref first);
        }
    }

    private static void Write(ReadOnlySpan<byte> element, ArrayBufferWriter<byte> output, ref bool first)
    {
        if (!first)
        {
            output.Write(","u8);
        }

        first = false;
        output.Write(element);
    }

    /// <summary>Reads the object to its end and returns its id, in either casing.</summary>
    private static string? ReadId(ref Utf8JsonReader reader)
    {
        string? id = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var isId = id is null && (reader.ValueTextEquals("id"u8) || reader.ValueTextEquals("Id"u8));
            reader.Read();
            if (isId && reader.TokenType == JsonTokenType.String)
            {
                id = reader.GetString();
            }
            else
            {
                reader.Skip();
            }
        }

        return id;
    }
}
