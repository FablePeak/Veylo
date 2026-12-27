using System.Text;
using System.Text.Json.Nodes;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>
/// How a recipient proves they may open a Send. Vaultwarden 1.38 requires this number on create and edit; 1.37.5 and
/// 1.30.5 ignore it.
/// </summary>
public static class SendAuthType
{
    public const int Email = 0;
    public const int Password = 1;
    public const int None = 2;

    /// <summary>What to remember. A missing field is inferred from whether the server still holds a password hash.</summary>
    public static int Stored(int? reported, bool hasPassword) => reported ?? (hasPassword ? Password : None);

    /// <summary>
    /// The value for a create or edit body. An edit never sends none or password in place of email or an unknown
    /// restriction.
    /// </summary>
    /// <exception cref="CompatibilityException">The edit would lower the Send's protection.</exception>
    public static int RequestValue(bool isNew, bool settingPassword, int? existing)
    {
        if (isNew)
        {
            return settingPassword ? Password : None;
        }

        if (existing is { } current && current != Password && current != None)
        {
            throw new CompatibilityException(new CompatibilityError.ProtectedRestriction(current));
        }

        return settingPassword ? Password : existing ?? Password;
    }
}

/// <summary>What a Send carries.</summary>
public closed record SendContent
{
    public sealed record TextSend(string Value, bool Hidden) : SendContent
    {
        protected override bool PrintMembers(StringBuilder builder) => false;
    }

    public sealed record FileSend(string Name, byte[] Contents) : SendContent
    {
        public StagedFile? Staged { get; init; }

        protected override bool PrintMembers(StringBuilder builder) => false;
    }
}

/// <summary>The create or update body of a Send, and what is needed afterwards.</summary>
public sealed record SealedSend(
    byte[] Body,
    /// <summary>Goes into the link; the server never sees it.</summary>
    byte[] KeyMaterial,
    /// <summary>The file of a file Send, ready to upload.</summary>
    byte[]? EncryptedFile)
{
    public StagedFile? Staged { get; init; }

    private bool PrintMembers(StringBuilder builder) => false;
}

/// <summary>What the user fills in for a Send.</summary>
public sealed record SendDraft(string Name, SendContent Content, DateTimeOffset DeletionDate)
{
    public string Notes { get; init; } = "";

    public DateTimeOffset? ExpirationDate { get; init; }

    public int? MaxAccessCount { get; init; }

    public string? Password { get; init; }

    public bool HideEmail { get; init; }

    /// <summary>A disabled Send stays in the list, but its link does not open.</summary>
    public bool Disabled { get; init; }

    /// <summary>Encrypts the Send.</summary>
    /// <param name="keyMaterial">
    /// The existing Send's when editing it, so that its link keeps working; null makes a new one.
    /// </param>
    /// <param name="existingAuthType">The restriction already on that Send, so that an edit does not drop it.</param>
    /// <exception cref="CompatibilityException">The edit would lower the Send's protection.</exception>
    public SealedSend Seal(SymmetricKeyPair userKey, byte[]? keyMaterial = null, int? existingAuthType = null)
    {
        var staged = (Content as SendContent.FileSend)?.Staged;
        if (staged is not null && keyMaterial is not null) throw new InvalidOperationException();
        var material = keyMaterial ?? staged?.Material.ToArray() ?? SendCrypto.NewKeyMaterial();
        using var key = SendCrypto.Key(material);
        JsonNode? Encrypt(string value) =>
            value.Length == 0 ? null : JsonValue.Create(EncString.Encrypt(Encoding.UTF8.GetBytes(value), key).ToString());

        var settingPassword = !string.IsNullOrEmpty(Password);
        var body = new JsonObject
        {
            ["name"] = Encrypt(Name),
            ["notes"] = Encrypt(Notes),
            ["key"] = EncString.EncryptBytes(material, userKey).ToString(),
            ["deletionDate"] = CipherEditor.PreciseTimestamp(DeletionDate),
            ["expirationDate"] = ExpirationDate is { } expiration ? CipherEditor.PreciseTimestamp(expiration) : null,
            ["maxAccessCount"] = MaxAccessCount,
            ["hideEmail"] = HideEmail,
            ["disabled"] = Disabled,
            ["authType"] = SendAuthType.RequestValue(keyMaterial is null, settingPassword, existingAuthType),
        };

        // The server holds only a one-way hash of the passphrase, so an edit can never show it again. Sending null would
        // wipe that hash and leave the link open to anyone holding it. So when editing, a blank password means "leave
        // it as it is" and the field is left out; `remove-password` is how it goes away. A new Send has no password to
        // keep, so null is right there. The matching `authType` must stay password through that update: 1.38 treats
        // none as clearing the hash, even when the field is omitted.
        if (settingPassword)
        {
            body["password"] = SendCrypto.PasswordHash(Password!, material);
        }
        else if (keyMaterial is null)
        {
            body["password"] = null;
        }

        byte[]? encryptedFile = null;
        switch (Content)
        {
            case SendContent.TextSend(var text, var hidden):
                body["type"] = 0;
                body["text"] = new JsonObject { ["text"] = Encrypt(text), ["hidden"] = hidden };
                break;
            case SendContent.FileSend(var fileName, var contents):
                if (staged is null) encryptedFile = EncArrayBuffer.Encrypt(contents, key);
                body["type"] = 1;
                body["file"] = new JsonObject { ["fileName"] = Encrypt(fileName) };
                body["fileLength"] = staged?.Ciphertext.Length ?? encryptedFile!.Length;
                break;
        }

        return new SealedSend(WireJson.Bytes(body), material, encryptedFile) { Staged = staged };
    }

    private bool PrintMembers(StringBuilder builder) => false;
}

public static class SendLinks
{
    /// <summary>The share link. The key material lives in the fragment, so the server never sees it.</summary>
    public static Uri? SendLink(this ServerEnvironment environment, string accessId, ReadOnlySpan<byte> keyMaterial)
    {
        var tail = $"{accessId}/{Base64Text.EncodeUrl(keyMaterial)}";
        var link = environment switch
        {
            ServerEnvironment.BitwardenUs => $"https://send.bitwarden.com/#{tail}",
            ServerEnvironment.BitwardenEu => $"https://vault.bitwarden.eu/#/send/{tail}",
            ServerEnvironment.SelfHosted server => $"{server.Base.WithTrailingSlash().AbsoluteUri}#/send/{tail}",
            ServerEnvironment.Custom custom => (custom.Urls.WebVault ?? custom.Urls.Base) is { } root
                ? $"{root.WithTrailingSlash().AbsoluteUri}#/send/{tail}"
                : null,
        };
        return link is null ? null : new Uri(link);
    }
}
