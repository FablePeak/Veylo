using System.Text.Json.Nodes;

namespace Veylo.Vault;

/// <summary>One item read from an import file, in Bitwarden's export shape with plain values. It holds secrets.</summary>
public sealed class ImportedItem
{
    public ImportedItem(JsonObject json, int? folder = null) => (Json, Folder) = (json, folder);

    public JsonObject Json { get; }

    /// <summary>Index into <see cref="ImportPreview.Folders"/>.</summary>
    public int? Folder { get; set; }

    public int Type => Json["type"].Number() ?? 0;

    public string Name => Json["name"].Text() ?? "";

    public string? Username => (Json["login"] as JsonObject)?["username"].Text();

    /// <summary>The first website, as written.</summary>
    public string? Website => (Json["login"] as JsonObject)?["uris"].Objects() is { Count: > 0 } uris ? uris[0]["uri"].Text() : null;

    public IReadOnlyList<string> PasskeyCredentialIds =>
        [.. ((Json["login"] as JsonObject)?["fido2Credentials"].Objects() ?? [])
            .Select(credential => credential["credentialId"].Text()).OfType<string>()];

    public override string ToString() => nameof(ImportedItem);
}

public enum ImportFormat
{
    BitwardenJson,
    BitwardenPasswordProtected,
    BitwardenAccountEncrypted,
    BitwardenCsv,
    ChromeCsv,
    SafariCsv,
    FirefoxCsv,
    OnePassword1Pux,
    OnePasswordCsv,
    LastPassCsv,
    ProtonPassCsv,
    DashlaneCsv,
}

/// <summary>A row or entry that could not be read, with why.</summary>
public closed record ImportProblem
{
    /// <summary>A JSON item (from 1) of a type this client does not know.</summary>
    public sealed record UnknownType(int Item) : ImportProblem;

    /// <summary>A CSV row (from 1, the header is row 1) of a type CSV cannot carry.</summary>
    public sealed record UnsupportedRow(int Row, string Type) : ImportProblem;
}

public sealed record ImportPreview(
    ImportFormat Format,
    IReadOnlyList<string> Folders,
    IReadOnlyList<ImportedItem> Items,
    IReadOnlyList<ImportProblem> Problems);

public enum ImportError
{
    /// <summary>A password-protected Bitwarden export: ask for its file password.</summary>
    PasswordRequired,
    WrongPassword,

    /// <summary>Encrypted with another account's key: export it from that account, or with a password.</summary>
    OtherAccount,

    Unsupported,
    Empty,

    /// <summary>A KeePass database or export, which is not supported yet.</summary>
    KeePass,

    /// <summary>Larger, packed or unpacked, than any password manager's export.</summary>
    TooLarge,
}

public sealed class ImportException(ImportError error) : Exception($"Refused: {error}")
{
    public ImportError Error { get; } = error;
}
