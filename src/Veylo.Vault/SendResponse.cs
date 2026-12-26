using System.Globalization;
using System.Text.Json;

namespace Veylo.Vault;

/// <summary>A Send as the server lists it. Creating and opening Sends is not ported yet.</summary>
public sealed record SendResponse(
    string Id,
    string? AccessId,
    int Type,
    string? Name,
    string? Notes,
    string? Key,
    SendResponse.TextContent? Text,
    SendResponse.FileContent? File,
    SendResponse.ItemData? Data,
    int? MaxAccessCount,
    int? AccessCount,
    string? Password,
    /// <summary>Vaultwarden 1.38: 0 email, 1 password, 2 none. Older servers omit it.</summary>
    int? AuthType,
    bool? Disabled,
    bool? HideEmail,
    string? RevisionDate,
    string? DeletionDate,
    string? ExpirationDate)
{
    public sealed record TextContent(string? Text, bool? Hidden);

    public sealed record FileContent(string? Id, string? FileName, string? Size, string? SizeName);

    /// <summary>Item Send payload (type 2): <c>Data</c> holds a sealed blob under the Send key.</summary>
    public sealed record ItemData(int? EncryptionVersion, string? Data);

    internal static SendResponse Read(WireObject json) => new(
        json.RequiredString("id"),
        json.OptionalString("accessId"),
        json.RequiredInt("type"),
        json.OptionalString("name"),
        json.OptionalString("notes"),
        json.OptionalString("key"),
        json.Optional("text", static text => new TextContent(text.OptionalString("text"), text.OptionalBool("hidden"))),
        json.Optional("file", static file => new FileContent(
            file.OptionalString("id"), file.OptionalString("fileName"), ReadSize(file), file.OptionalString("sizeName"))),
        ReadData(json),
        json.OptionalInt("maxAccessCount"),
        json.OptionalInt("accessCount"),
        json.OptionalString("password"),
        json.OptionalInt("authType"),
        json.OptionalBool("disabled"),
        json.OptionalBool("hideEmail"),
        json.OptionalString("revisionDate"),
        json.OptionalString("deletionDate"),
        json.OptionalString("expirationDate"));

    /// <summary>A malformed item payload drops only itself, not the Send.</summary>
    private static ItemData? ReadData(WireObject json)
    {
        try
        {
            return json.Optional("data", static data => new ItemData(data.OptionalInt("encryptionVersion"), data.OptionalString("data")));
        }
        catch (WireFormatException)
        {
            return null;
        }
    }

    /// <summary>A size arrives as a string or a number depending on server version.</summary>
    internal static string? ReadSize(WireObject json) => json.Raw("size") is { ValueKind: JsonValueKind.Number } size && size.TryGetInt64(out var number)
        ? number.ToString(CultureInfo.InvariantCulture)
        : json.OptionalString("size");
}
