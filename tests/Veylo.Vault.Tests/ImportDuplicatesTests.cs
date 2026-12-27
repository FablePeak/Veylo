using System.Text.Json.Nodes;

namespace Veylo.Vault.Tests;

/// <summary>Which items of a file count as held already, and so are left out unless asked for.</summary>
public sealed class ImportDuplicatesTests
{
    private static VaultItem Existing(ItemKind kind = ItemKind.Login, bool deleted = false) => new()
    {
        Id = "c1",
        AccountId = "a",
        Kind = kind,
        Name = "Mail",
        Username = kind == ItemKind.Login ? "alex" : null,
        Uris = kind == ItemKind.Login ? ["https://www.example.com/login"] : [],
        IsDeleted = deleted,
    };

    private static ImportedItem Imported(string name, string? username, string? uri, params string[] passkeys)
    {
        var login = new JsonObject { ["username"] = username };
        if (uri is not null) login["uris"] = new JsonArray(new JsonObject { ["uri"] = uri });
        if (passkeys.Length > 0)
        {
            login["fido2Credentials"] = new JsonArray([.. passkeys.Select(id => (JsonNode)new JsonObject { ["credentialId"] = id })]);
        }

        return new ImportedItem(new JsonObject { ["type"] = 1, ["name"] = name, ["login"] = login });
    }

    [Theory]
    [InlineData("MAIL", "alex", "example.com", true)]
    [InlineData("Mail", "alex", "https://example.com/elsewhere", true)]
    [InlineData("Mail", "sam", "https://example.com/", false)]
    [InlineData("Mail", "alex", "https://other.example.com/", false)]
    [InlineData("Mail", "alex", "https://exawww.mple.com/", false)]
    [InlineData("Post", "alex", "https://example.com/", false)]
    public void A_login_needs_the_same_name_username_and_host(string name, string username, string uri, bool duplicate) =>
        Assert.Equal(duplicate, VaultImport.DuplicateOf([Existing()])(Imported(name, username, uri)));

    [Fact]
    public void Another_type_of_the_same_name_is_not_a_duplicate()
    {
        var note = new ImportedItem(new JsonObject { ["type"] = 2, ["name"] = "Mail" });

        Assert.False(VaultImport.DuplicateOf([Existing(ItemKind.Card)])(note));
        Assert.True(VaultImport.DuplicateOf([Existing(ItemKind.Note)])(note));
    }

    [Fact]
    public void What_is_in_the_trash_does_not_count() =>
        Assert.False(VaultImport.DuplicateOf([Existing(deleted: true)])(Imported("Mail", "alex", "https://example.com/")));

    [Fact]
    public void A_passkey_login_is_a_duplicate_only_by_its_passkeys()
    {
        var held = Existing() with
        {
            Passkeys = [new Veylo.Crypto.PasskeyCredential
            {
                CredentialId = "b64.AQID",
                KeyValue = "",
                RpId = "example.com",
                CreationDate = TestCrypto.Now,
            }],
        };
        var isDuplicate = VaultImport.DuplicateOf([held]);

        Assert.True(isDuplicate(Imported("Other name", "sam", null, "b64.AQID")));
        Assert.False(isDuplicate(Imported("Mail", "alex", "https://example.com/", "b64.BAUG")));
    }
}
