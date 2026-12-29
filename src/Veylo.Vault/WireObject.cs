using System.Collections.Frozen;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Veylo.Vault;

/// <summary>The server sent JSON of another shape than expected. The message names fields, never their values.</summary>
internal sealed class WireFormatException(string message) : Exception(message);

/// <summary>
/// A JSON object from the server, read by camelCase name whatever case the server used: Vaultwarden answers in
/// camelCase on newer versions and in PascalCase on older ones. Keys that contain "_" stay as they are.
/// </summary>
internal readonly struct WireObject
{
    private readonly Dictionary<string, JsonElement> _fields;

    private WireObject(Dictionary<string, JsonElement> fields) => _fields = fields;

    /// <summary>Parses <paramref name="utf8"/> and hands the root to <paramref name="read"/>.</summary>
    /// <exception cref="WireFormatException">The text is not JSON, or not of the expected shape.</exception>
    public static T Parse<T>(ReadOnlyMemory<byte> utf8, Func<WireObject, T> read)
    {
        if (utf8.Span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            utf8 = utf8[3..];
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(utf8);
        }
        catch (JsonException)
        {
            // Not the inner exception: its message can quote the text.
            throw new WireFormatException("not JSON");
        }

        using (document)
        {
            return read(From(document.RootElement, "the answer"));
        }
    }

    public static WireObject From(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new WireFormatException($"'{name}' is not an object");
        }

        Dictionary<string, JsonElement> fields = [with(capacity: element.GetPropertyCount(), comparer: StringComparer.Ordinal)];
        foreach (var property in element.EnumerateObject())
        {
            fields.TryAdd(Name(property), property.Value);
        }

        return new WireObject(fields);
    }

    /// <summary>
    /// The names most items have. A large vault repeats them hundreds of thousands of times, so these are not made anew.
    /// Any other name is read just as well.
    /// </summary>
    private static readonly FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> s_common = FrozenSet.Create(
        StringComparer.Ordinal,
        "archivedDate", "attachments", "autofillOnPageLoad", "card", "collectionIds", "creationDate", "data", "deletedDate",
        "edit", "favorite", "fido2Credentials", "fields", "folderId", "id", "identity", "key", "lastUsedDate", "linkedId",
        "login", "match", "name", "notes", "object", "organizationId", "organizationUseTotp", "password", "passwordHistory",
        "passwordRevisionDate", "permissions", "reprompt", "revisionDate", "secureNote", "sshKey", "totp", "type", "uri",
        "uriChecksum", "uris", "username", "value", "viewPassword").GetAlternateLookup<ReadOnlySpan<char>>();

    private const int LongestCommon = 32;

    private static string Name(JsonProperty property)
    {
        var utf8 = JsonMarshal.GetRawUtf8PropertyName(property);
        if (utf8.Length is > 0 and <= LongestCommon)
        {
            Span<char> name = stackalloc char[LongestCommon];
            if (Encoding.ASCII.TryGetChars(utf8, name, out var length))
            {
                name[0] = char.ToLowerInvariant(name[0]);
                if (s_common.TryGetValue(name[..length], out var common)) return common;
            }
        }

        return Normalize(property.Name);
    }

    public static string Normalize(string key)
    {
        if (key.Length == 0 || char.ToLowerInvariant(key[0]) == key[0] || key.Contains('_')) return key;
        return string.Create(key.Length, key, static (destination, source) =>
        {
            destination[0] = char.ToLowerInvariant(source[0]);
            source.AsSpan(1).CopyTo(destination[1..]);
        });
    }

    public IEnumerable<KeyValuePair<string, JsonElement>> Fields => _fields;

    /// <summary>The value, or null when the field is absent or null.</summary>
    public JsonElement? Raw(string name) =>
        _fields.TryGetValue(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : null;

    public string? OptionalString(string name) => Raw(name) is { } value ? ReadString(value, name) : null;

    public string RequiredString(string name) => ReadString(Required(name), name);

    public int? OptionalInt(string name) => Raw(name) is { } value ? ReadInt(value, name) : null;

    public int RequiredInt(string name) => ReadInt(Required(name), name);

    public bool? OptionalBool(string name) => Raw(name) is not { } value ? null : value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw new WireFormatException($"'{name}' is not a boolean"),
    };

    public WireObject? OptionalObject(string name) => Raw(name) is { } value ? From(value, name) : null;

    public WireObject RequiredObject(string name) => From(Required(name), name);

    public T? Optional<T>(string name, Func<WireObject, T> read)
        where T : class => OptionalObject(name) is { } value ? read(value) : null;

    public IReadOnlyList<T>? OptionalList<T>(string name, Func<JsonElement, string, T> read) =>
        Raw(name) is { } value ? ReadList(value, name, read) : null;

    public IReadOnlyList<T>? OptionalObjects<T>(string name, Func<WireObject, T> read) =>
        Raw(name) is { } value ? ReadObjects(value, name, read) : null;

    public IReadOnlyList<T> RequiredObjects<T>(string name, Func<WireObject, T> read) => ReadObjects(Required(name), name, read);

    /// <summary>
    /// The entries of a list that can be thousands long, each in its own text: every core takes a part.
    /// <paramref name="read"/> must not depend on the order.
    /// </summary>
    public static IReadOnlyList<T> ParseObjects<T>(IReadOnlyList<ReadOnlyMemory<byte>> entries, string name, Func<WireObject, T> read)
    {
        var items = new T[entries.Count];
        if (entries.Count >= 64)
        {
            try
            {
                Parallel.For(0, entries.Count, Parse);
                return items;
            }
            catch (AggregateException)
            {
                // Once more in order, so that the first entry of another shape is the one that is reported.
            }
        }

        for (var index = 0; index < entries.Count; index++) Parse(index);
        return items;

        void Parse(int index)
        {
            using var document = JsonDocument.Parse(entries[index]);
            items[index] = read(From(document.RootElement, name));
        }
    }

    /// <summary>The entries of a list that is read one by one.</summary>
    public JsonElement.ArrayEnumerator RequiredElements(string name) => Required(name) is { ValueKind: JsonValueKind.Array } list
        ? list.EnumerateArray()
        : throw new WireFormatException($"'{name}' is not a list");

    private static IReadOnlyList<T> ReadObjects<T>(JsonElement value, string name, Func<WireObject, T> read)
    {
        if (value.ValueKind != JsonValueKind.Array) throw new WireFormatException($"'{name}' is not a list");
        if (value.GetArrayLength() == 0) return [];
        var items = new T[value.GetArrayLength()];
        var index = 0;
        foreach (var element in value.EnumerateArray()) items[index++] = read(From(element, name));
        return items;
    }

    public IReadOnlyList<string>? OptionalStrings(string name) => OptionalList(name, ReadString);

    public static string ReadString(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : throw new WireFormatException($"'{name}' is not a string");

    public static int ReadInt(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : throw new WireFormatException($"'{name}' is not a whole number");

    public static IReadOnlyList<T> ReadList<T>(JsonElement value, string name, Func<JsonElement, string, T> read)
    {
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new WireFormatException($"'{name}' is not a list");
        }

        List<T> items = [with(capacity: value.GetArrayLength())];
        foreach (var element in value.EnumerateArray())
        {
            items.Add(read(element, name));
        }

        return items;
    }

    private JsonElement Required(string name) => Raw(name) ?? throw new WireFormatException($"missing '{name}'");
}
