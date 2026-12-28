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

    private static ImportedItem Imported(string name, string? username, string? uri, params string[] passkeys) =>
        WithPassword(null, name, username, uri, passkeys);

    private static ImportedItem WithPassword(string? password, string name, string? username, string? uri, params string[] passkeys)
    {
        var login = new JsonObject { ["username"] = username, ["password"] = password };
        if (uri is not null) login["uris"] = new JsonArray(new JsonObject { ["uri"] = uri });
        if (passkeys.Length > 0)
        {
            login["fido2Credentials"] = new JsonArray([.. passkeys.Select(id => (JsonNode)new JsonObject { ["credentialId"] = id })]);
        }

        return new ImportedItem(new JsonObject { ["type"] = 1, ["name"] = name, ["login"] = login });
    }

    private static bool IsHeld(VaultItem existing, ImportedItem item) => VaultImport.MatchIn([existing])(item) == ImportMatch.Held;

    [Theory]
    [InlineData("MAIL", "alex", "example.com", true)]
    [InlineData("Mail", "alex", "https://example.com/elsewhere", true)]
    [InlineData("Mail", "sam", "https://example.com/", false)]
    [InlineData("Mail", "alex", "https://other.example.com/", false)]
    [InlineData("Mail", "alex", "https://exawww.mple.com/", false)]
    [InlineData("Post", "alex", "https://example.com/", false)]
    public void A_login_needs_the_same_name_username_and_host(string name, string username, string uri, bool duplicate) =>
        Assert.Equal(duplicate, IsHeld(Existing(), Imported(name, username, uri)));

    [Fact]
    public void Another_type_of_the_same_name_is_not_a_duplicate()
    {
        var note = new ImportedItem(new JsonObject { ["type"] = 2, ["name"] = "Mail" });

        Assert.False(IsHeld(Existing(ItemKind.Card), note));
        Assert.True(IsHeld(Existing(ItemKind.Note), note));
    }

    /// <summary>Two logins that only look alike may hold two passwords: neither is left out.</summary>
    [Fact]
    public void Only_an_exact_copy_in_the_same_file_and_folder_is_repeated()
    {
        static ImportedItem Mail(string password, int? folder = null) => new(new JsonObject
        {
            ["type"] = 1,
            ["name"] = "Mail",
            ["login"] = new JsonObject { ["username"] = "alex", ["password"] = password },
        }, folder);
        ImportedItem[] items = [Mail("made-up-1"), Mail("made-up-2"), Mail("made-up-1"), Mail("made-up-1", 0), Mail("made-up-1", 1), Mail("made-up-1")];

        // The two folders have the same name, so they are one.
        Assert.Equal([items[2], items[4], items[5]], VaultImport.Repeated(items, ["Work", "Work"]));
    }

    [Fact]
    public void Items_go_into_the_folder_of_the_same_name_that_is_there()
    {
        using var key = TestCrypto.Key();
        ImportedItem[] items = [.. Enumerable.Range(0, 4).Select(folder => new ImportedItem(new JsonObject { ["type"] = 2, ["name"] = "Note" }, folder))];

        var body = JsonNode.Parse(VaultImport.RequestBody(
            items, ["New", "Work", "New", "work"], key, [new Grouping("f1", "Work"), new Grouping("f2", "Work"), new Grouping("f3", "Home")]))!;

        var folders = body["folders"]!.AsArray();
        Assert.Equal([null, "f1", null], folders.Select(folder => (string?)folder!["id"]));
        Assert.Equal(["New", "Work", "work"], folders.Select(folder => TestCrypto.Dec(folder!["name"], key)));
        Assert.Equal([0, 1, 0, 2], body["folderRelationships"]!.AsArray().Select(placed => (int)placed!["value"]!));
    }

    [Fact]
    public void What_is_in_the_trash_does_not_count() =>
        Assert.False(IsHeld(Existing(deleted: true), Imported("Mail", "alex", "https://example.com/")));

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

        Assert.True(IsHeld(held, Imported("Other name", "sam", null, "b64.AQID")));
        Assert.False(IsHeld(held, Imported("Mail", "alex", "https://example.com/", "b64.BAUG")));

        var other = WithPassword("made-up-2", "Mail", "alex", null, "b64.AQID");
        Assert.Equal(ImportMatch.OtherPassword, VaultImport.MatchIn([held with { Password = "made-up-1" }])(other));
    }

    /// <summary>A newer password in the file must not be lost without a word.</summary>
    [Theory]
    [InlineData("made-up-1", ImportMatch.Held)]
    [InlineData("made-up-2", ImportMatch.Held)]
    [InlineData("made-up-3", ImportMatch.OtherPassword)]
    [InlineData("", ImportMatch.Held)]
    [InlineData(null, ImportMatch.Held)]
    public void A_login_with_another_password_is_not_a_duplicate(string? password, ImportMatch match)
    {
        var item = WithPassword(password, "Mail", "alex", "https://example.com/");

        Assert.Equal(match, VaultImport.MatchIn([
            Existing() with { Password = "made-up-1" }, Existing() with { Id = "c2", Password = "made-up-2" }])(item));
    }

    [Fact]
    public void Items_go_into_the_collection_of_the_same_name_that_is_there()
    {
        using var key = TestCrypto.OrganizationKey();
        ImportedItem[] items = [.. Enumerable.Range(0, 2).Select(folder => new ImportedItem(new JsonObject { ["type"] = 2, ["name"] = "Note" }, folder))];

        var body = JsonNode.Parse(VaultImport.OrganizationRequestBody(items, ["Shared", "New"], "team", key, [new Grouping("k1", "Shared")]))!;

        Assert.Equal(["k1", null], body["collections"]!.AsArray().Select(collection => (string?)collection!["id"]));
        Assert.Equal([0, 1], body["collectionRelationships"]!.AsArray().Select(placed => (int)placed!["value"]!));
    }
}
