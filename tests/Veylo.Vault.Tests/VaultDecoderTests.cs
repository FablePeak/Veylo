using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Veylo.Crypto;
using static Veylo.Vault.Tests.TestCrypto;

namespace Veylo.Vault.Tests;

public class VaultDecoderTests
{
    private static VaultItem Single(SymmetricKeyPair key, JsonObject cipher)
    {
        using var vault = VaultDecoder.Decode(SampleVault.Payload(key, [cipher]), key);
        return Assert.Single(vault.Items);
    }

    [Fact]
    public void A_login_is_decrypted()
    {
        using var key = Key();

        using var vault = VaultDecoder.Decode(SampleVault.Payload(key, [SampleVault.Login(key, "c1", "Mail")]), key, "account");

        var item = Assert.Single(vault.Items);
        Assert.Equal(("Mail", SampleVault.Email, "hunter2", "example.com"), (item.Name, item.Username, item.Password, item.Host));
        Assert.Equal(("account", ItemKind.Login, "https://example.com/login"), (item.AccountId, item.Kind, item.Uri));
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero).AddTicks(1234560), item.Revised);
        Assert.Equal(0, vault.HiddenCount);
    }

    [Fact]
    public void Printing_an_item_shows_no_secret()
    {
        using var key = Key();
        var item = Single(key, SampleVault.Login(key, "c1", "Mail"));

        var printed = item.ToString();

        Assert.DoesNotContain("hunter2", printed);
        Assert.DoesNotContain("Mail", printed);
        Assert.DoesNotContain(SampleVault.Email, printed);
    }

    [Fact]
    public void Names_are_sorted_without_case_and_with_numbers_as_numbers()
    {
        using var key = Key();
        JsonObject[] ciphers = [.. new[] { "item 10", "Item 2", "alpha" }.Select((name, index) => SampleVault.Login(key, $"c{index}", name))];

        using var vault = VaultDecoder.Decode(SampleVault.Payload(key, ciphers), key);

        Assert.Equal(["alpha", "Item 2", "item 10"], vault.Items.Select(item => item.Name));
    }

    [Fact]
    public void A_vault_large_enough_for_several_threads_decodes_as_a_small_one()
    {
        const int count = 600;
        using var key = Key();
        using var other = OrganizationKey();
        // Some items have the user key, some share one key of their own, and some have a key that does not open.
        var shared = EncString.Wrap(other.Combined(), key).ToString();
        var broken = EncString.Wrap(other.Combined(), other).ToString();
        JsonObject[] ciphers =
        [
            .. Enumerable.Range(0, count).Select(index =>
            {
                var cipher = SampleVault.Login(index % 3 == 1 ? other : key, $"c{index}", $"Item {index}", $"password-{index / 2}");
                if (index % 3 != 0) cipher["key"] = index % 3 == 1 ? shared : broken;
                return cipher;
            }),
        ];
        var payload = SampleVault.Payload(key, ciphers);

        using var vault = VaultDecoder.Decode(payload, key);

        int[] opened = [.. Enumerable.Range(0, count).Where(index => index % 3 != 2)];
        Assert.Equal(count / 3, vault.HiddenCount);
        Assert.Equal(opened.Select(index => ($"c{index}", $"Item {index}", (string?)$"password-{index / 2}")),
            vault.Items.Select(item => (item.Id, item.Name, item.Password)));
        Assert.Equal(count, vault.Ciphers.Count);

        // The next sync keeps every item that did not change.
        ciphers[0]["name"] = Enc("Item 0 renamed", key);
        using var next = VaultDecoder.Decode(SampleVault.Payload(key, ciphers.Select(cipher => (JsonObject)cipher.DeepClone())), key, "", vault);
        Assert.Equal("Item 0 renamed", next.Items[0].Name);
        Assert.All(vault.Items.Zip(next.Items).Skip(1), pair => Assert.Same(pair.First, pair.Second));
    }

    [Fact]
    public void Folders_and_reuse_counts_are_worked_out()
    {
        using var key = Key();
        var folders = new JsonArray(new JsonObject { ["id"] = "f1", ["name"] = Enc("Work/Servers", key) });
        JsonObject[] ciphers =
        [
            SampleVault.Login(key, "a", "A", "same", "f1"),
            SampleVault.Login(key, "b", "B", "same"),
            SampleVault.Login(key, "c", "C", "other"),
        ];

        using var vault = VaultDecoder.Decode(SampleVault.Payload(key, ciphers, folders), key);

        Assert.Equal([1, 1, 0], vault.Items.Select(item => item.ReuseCount));
        Assert.Equal("Work/Servers", vault.Items[0].FolderName);
        Assert.Null(vault.Items[1].FolderName);
        Assert.True(Assert.Single(vault.Folders).CanWrite);
    }

    [Fact]
    public void A_card_shows_its_last_four_digits_and_hides_number_and_code()
    {
        using var key = Key();
        var item = Single(key, new JsonObject
        {
            ["id"] = "card", ["type"] = 3, ["name"] = Enc("Visa", key),
            ["card"] = new JsonObject { ["number"] = Enc("4111111111111234", key), ["expYear"] = Enc("2030", key), ["code"] = Enc("123", key) },
        });

        Assert.Equal("•••• 1234", item.Username);
        Assert.Equal(
            [(FieldLabel.CardNumber, true), (FieldLabel.Expires, false), (FieldLabel.SecurityCode, true)],
            item.Fields.Select(field => (((FieldName.Known)field.Name).Label, field.Secret)));
        Assert.Equal("--/2030", item.Fields[1].Value);
    }

    [Fact]
    public void Custom_fields_follow_the_rows_of_the_item()
    {
        using var key = Key();
        var cipher = SampleVault.Login(key, "c1", "Mail");
        cipher["fields"] = new JsonArray(
            new JsonObject { ["name"] = Enc("Code", key), ["value"] = Enc("s3cret", key), ["type"] = 1 },
            new JsonObject { ["name"] = Enc("Active", key), ["value"] = Enc("true", key), ["type"] = 2 },
            new JsonObject { ["name"] = Enc("Linked", key), ["value"] = null, ["type"] = 3 });

        var item = Single(key, cipher);

        Assert.Equal(3, item.CustomFields.Count);
        Assert.Equal(["custom-0", "custom-1"], item.Fields.Select(field => field.Id));
        Assert.True(item.Fields[0].Secret);
        Assert.Equal(("true", true), (item.Fields[1].Value, item.Fields[1].IsBoolean));
    }

    [Fact]
    public void A_document_keeps_properties_a_newer_server_added_hidden_at_the_end()
    {
        using var key = Key();
        var item = Single(key, new JsonObject
        {
            ["id"] = "p", ["type"] = 8, ["name"] = Enc("Passport", key),
            ["passport"] = new JsonObject
            {
                ["visaPages"] = Enc("12", key), ["surname"] = Enc("Lee", key), ["givenName"] = Enc("Kim", key),
                ["passportNumber"] = Enc("X123", key),
            },
        });

        Assert.Equal("Kim Lee", item.Username);
        Assert.Equal(["surname", "givenName", "passportNumber", "visaPages"], item.Fields.Select(field => field.Id));
        Assert.Equal([false, false, true, true], item.Fields.Select(field => field.Secret));
        Assert.True(item.Fields[2].Monospaced);
    }

    [Fact]
    public void An_unknown_type_keeps_only_its_metadata()
    {
        using var key = Key();
        var item = Single(key, new JsonObject
        {
            ["id"] = "x", ["type"] = 99, ["name"] = Enc("Future", key), ["favorite"] = true,
            ["login"] = new JsonObject { ["password"] = Enc("never read", key) },
        });

        Assert.Equal((ItemKind.Unsupported, 99, "Future", true), (item.Kind, item.UnsupportedType, item.Name, item.Favorite));
        Assert.False(item.IsSupported);
        Assert.Null(item.Password);
        Assert.Empty(item.Fields);
    }

    [Fact]
    public void A_sealed_item_is_read_from_its_blob()
    {
        using var key = Key();
        var sealedBlob = CipherBlob.Create(CipherKind.Login, new CipherEdit { Name = "Sealed", Password = "p@ss", Uris = ["example.org"] }, Now).Seal(key);

        var item = Single(key, new JsonObject { ["id"] = "s", ["type"] = 1, ["data"] = sealedBlob });

        Assert.Equal(("Sealed", "p@ss", "example.org"), (item.Name, item.Password, item.Uri));
        Assert.Equal(["example.org"], item.Hosts);
    }

    [Fact]
    public void An_item_whose_key_does_not_open_is_counted_not_shown()
    {
        using var key = Key();
        var cipher = SampleVault.Login(key, "c1", "Mail");
        cipher["organizationId"] = "unknown";

        using var vault = VaultDecoder.Decode(SampleVault.Payload(key, [cipher]), key);

        Assert.Empty(vault.Items);
        Assert.Equal(1, vault.HiddenCount);
    }

    [Fact]
    public void An_unchanged_item_is_reused_by_the_next_decode()
    {
        using var key = Key();
        var first = SampleVault.Login(key, "a", "A");
        var second = SampleVault.Login(key, "b", "B", "changes");
        using var before = VaultDecoder.Decode(SampleVault.Payload(key, [first, second]), key);

        var changed = SampleVault.Login(key, "b", "B renamed", "changes");
        changed["revisionDate"] = "2026-12-02T00:00:00Z";
        using var after = VaultDecoder.Decode(
            SampleVault.Payload(key, [(JsonObject)first.DeepClone(), changed]), key, previous: before);

        Assert.Same(before.Items[0], after.Items[0]);
        Assert.NotSame(before.Items[1], after.Items[1]);
        Assert.Equal("B renamed", after.Items[1].Name);
    }

    /// <summary>What of a vault can differ between one that was built on the one before and one decoded afresh.</summary>
    private static IEnumerable<object?> Shown(DecodedVault vault) =>
    [
        vault.HiddenCount, .. vault.Folders.Select(folder => folder.Name),
        .. vault.Items.Select(item => (item.Id, item.Name, item.Password, item.Favorite, item.IsDeleted, item.FolderName, item.ReuseCount)),
        .. vault.Ciphers.OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(entry => (entry.Key, entry.Value.Meta, entry.Value.Item?.Name)),
    ];

    [Theory]
    [InlineData("rename")]
    [InlineData("trash")]
    [InlineData("password")]
    [InlineData("move")]
    [InlineData("folder")]
    [InlineData("add")]
    [InlineData("remove")]
    [InlineData("hide")]
    [InlineData("shuffle")]
    [InlineData("all")]
    public void A_vault_built_on_the_one_before_is_the_same_as_one_decoded_afresh(string change)
    {
        using var key = Key();
        List<JsonObject> ciphers =
        [
            .. Enumerable.Range(0, 50).Select(index => SampleVault.Login(key, $"c{index}", $"Item {index % 40}", $"password-{index / 2}", "f1")),
        ];
        var folder = "Work";
        byte[] Payload() => SampleVault.Payload(
            key, ciphers.Select(cipher => (JsonObject)cipher.DeepClone()),
            new JsonArray(new JsonObject { ["id"] = "f1", ["name"] = Enc(folder, key) }));
        using var before = VaultDecoder.Decode(Payload(), key);

        // The revision date stays the same each time: what counts is what is in the item.
        switch (change)
        {
            case "rename": ciphers[7]["name"] = Enc("Zebra", key); break;
            case "trash": ciphers[7]["deletedDate"] = "2026-12-02T00:00:00Z"; break;
            case "password": ciphers[7]["login"]!["password"] = Enc("password-0", key); break;
            case "move": ciphers[7]["folderId"] = null; break;
            case "folder": folder = "Home"; break;
            case "add": ciphers.Insert(3, SampleVault.Login(key, "new", "Item 5", "password-3")); break;
            case "remove": ciphers.RemoveAt(7); break;
            case "hide": ciphers[7]["key"] = "2.a|b|c"; break;
            case "shuffle": ciphers.Reverse(); break;
            case "all": foreach (var cipher in ciphers) cipher["favorite"] = true; break;
        }

        var payload = Payload();
        using var afresh = VaultDecoder.Decode(payload, key);
        using var after = VaultDecoder.Decode(payload, key, previous: before);

        Assert.Equal(Shown(afresh), Shown(after));
        Assert.NotEqual(change == "shuffle", !Shown(before).SequenceEqual(Shown(after)));
        // Nothing holds on to the payload before.
        Assert.All(after.Ciphers.Values, cipher =>
            Assert.True(System.Runtime.InteropServices.MemoryMarshal.TryGetArray(cipher.Raw, out var bytes) && bytes.Array == payload));
    }

    [Fact]
    public void Items_with_the_same_name_keep_their_order_when_one_is_edited()
    {
        using var key = Key();
        JsonObject[] ciphers = [.. Enumerable.Range(0, 5).Select(index => SampleVault.Login(key, $"c{index}", "Mail", $"password-{index}"))];
        using var before = VaultDecoder.Decode(SampleVault.Payload(key, ciphers), key);

        foreach (var cipher in ciphers)
        {
            cipher["favorite"] = true;
            using var after = VaultDecoder.Decode(SampleVault.Payload(key, ciphers.Select(each => (JsonObject)each.DeepClone())), key, previous: before);
            Assert.Equal(before.Items.Select(item => item.Id), after.Items.Select(item => item.Id));
        }
    }

    [Fact]
    public void Two_items_with_one_id_stay_two()
    {
        using var key = Key();
        var same = SampleVault.Login(key, "a", "A");
        JsonObject[] ciphers = [same, (JsonObject)same.DeepClone(), SampleVault.Login(key, "a", "B")];
        var payload = SampleVault.Payload(key, ciphers);

        using var before = VaultDecoder.Decode(payload, key);
        using var after = VaultDecoder.Decode(payload.ToArray(), key, previous: before);

        Assert.Equal(["A", "A", "B"], before.Items.Select(item => item.Name));
        Assert.Equal(["A", "A", "B"], after.Items.Select(item => item.Name));
        Assert.Equal("A", Assert.Single(after.Ciphers).Value.Item!.Name);
    }

    [Fact]
    public void The_own_key_of_a_kept_item_still_opens_with_the_new_keyring()
    {
        using var key = Key();
        using var own = OrganizationKey();
        var cipher = SampleVault.Login(own, "a", "A");
        cipher["key"] = EncString.Wrap(own.Combined(), key).ToString();
        var before = VaultDecoder.Decode(SampleVault.Payload(key, [cipher]), key);
        var item = Assert.Single(before.Items);

        using var after = VaultDecoder.Decode(SampleVault.Payload(key, [(JsonObject)cipher.DeepClone()]), key, previous: before);
        // The session clears the keys of the vault before once the new one is there.
        before.Dispose();

        Assert.Same(item, Assert.Single(after.Items));
        Assert.Equal(own, after.Keyring.Key(null, item.WrappedKey));
    }

    [Fact]
    public void An_item_of_an_organization_is_kept_only_while_the_organization_has_the_same_key()
    {
        using var userKey = Key();
        using var organizationKey = OrganizationKey();
        using var rsa = RSA.Create(2048);
        var cipher = SampleVault.Login(organizationKey, "c1", "Shared mail");
        cipher["organizationId"] = "o";
        var privateKey = EncString.EncryptBytes(rsa.ExportPkcs8PrivateKey(), userKey).ToString();
        string Wrapped(SymmetricKeyPair key) => "4." + Convert.ToBase64String(rsa.Encrypt(key.Combined(), RSAEncryptionPadding.OaepSHA1));
        byte[] Payload(string? wrapped) => Utf8(new JsonObject
        {
            ["profile"] = new JsonObject
            {
                ["id"] = "u", ["email"] = SampleVault.Email, ["key"] = "", ["privateKey"] = privateKey,
                ["organizations"] = wrapped is null ? new JsonArray() : new JsonArray(new JsonObject { ["id"] = "o", ["name"] = "Team", ["key"] = wrapped }),
            },
            ["ciphers"] = new JsonArray(cipher.DeepClone()),
        }.ToJsonString());
        var own = Wrapped(organizationKey);
        using var before = VaultDecoder.Decode(Payload(own), userKey);
        var item = Assert.Single(before.Items);

        using var same = VaultDecoder.Decode(Payload(own), userKey, previous: before);
        using var other = VaultDecoder.Decode(Payload(Wrapped(userKey)), userKey, previous: before);
        using var left = VaultDecoder.Decode(Payload(null), userKey, previous: before);

        Assert.Same(item, Assert.Single(same.Items));
        // With another key, what was read with the one before must not be shown.
        Assert.All([other, left], vault => Assert.Equal((0, 1), (vault.Items.Count(shown => shown.Password is not null), vault.HiddenCount + vault.Items.Count)));
        Assert.Empty(left.Items);
        using var back = VaultDecoder.Decode(Payload(own), userKey, previous: left);
        Assert.Equal("Shared mail", Assert.Single(back.Items).Name);
    }

    [Fact]
    public void Organization_items_and_collections_open_with_its_key()
    {
        using var userKey = Key();
        using var organizationKey = OrganizationKey();
        using var rsa = RSA.Create(2048);
        var cipher = SampleVault.Login(organizationKey, "c1", "Shared mail");
        cipher["organizationId"] = "o";
        cipher["collectionIds"] = new JsonArray("col");
        var payload = Utf8(new JsonObject
        {
            ["profile"] = new JsonObject
            {
                ["id"] = "u", ["email"] = SampleVault.Email, ["key"] = "",
                ["privateKey"] = EncString.EncryptBytes(rsa.ExportPkcs8PrivateKey(), userKey).ToString(),
                ["organizations"] = new JsonArray(new JsonObject
                {
                    ["id"] = "o", ["name"] = "Team", ["type"] = 2,
                    ["key"] = "4." + Convert.ToBase64String(rsa.Encrypt(organizationKey.Combined(), RSAEncryptionPadding.OaepSHA1)),
                }),
            },
            ["ciphers"] = new JsonArray(cipher),
            ["collections"] = new JsonArray(
                new JsonObject { ["id"] = "col", ["organizationId"] = "o", ["name"] = Enc("Ops", organizationKey), ["readOnly"] = false },
                new JsonObject { ["id"] = "read", ["organizationId"] = "o", ["name"] = Enc("Audit", organizationKey) }),
        }.ToJsonString());

        using var vault = VaultDecoder.Decode(payload, userKey);

        Assert.Equal("Shared mail", Assert.Single(vault.Items).Name);
        var organization = Assert.Single(vault.Organizations);
        Assert.Equal("Team", organization.Name);
        Assert.False(organization.CanManage);
        Assert.Equal(["Audit", "Ops"], organization.Children.Select(collection => collection.Name));
        Assert.Equal("col", organization.Children.SoleWritableCollection());
    }

    [Fact]
    public void A_send_is_opened_with_its_own_key_and_a_broken_one_is_skipped()
    {
        using var userKey = Key();
        var material = SendCrypto.NewKeyMaterial();
        using var sendKey = SendCrypto.Key(material);
        var sends = new JsonArray(
            new JsonObject
            {
                ["id"] = "s1", ["accessId"] = "a1", ["type"] = 0, ["name"] = Enc("Note to self", sendKey),
                ["key"] = EncString.EncryptBytes(material, userKey).ToString(),
                ["text"] = new JsonObject { ["text"] = Enc("hello", sendKey), ["hidden"] = true },
                ["deletionDate"] = "2027-01-01T00:00:00.000000Z", ["accessCount"] = 2, ["maxAccessCount"] = 2,
            },
            new JsonObject { ["id"] = "s2", ["accessId"] = "a2", ["type"] = 0, ["key"] = "2.broken" });

        using var vault = VaultDecoder.Decode(SampleVault.Payload(userKey, [], sends: sends), userKey);

        var send = Assert.Single(vault.Sends);
        Assert.Equal(("Note to self", "hello", true), (send.Name, send.Text, send.HideText));
        Assert.Equal(material, send.KeyMaterial);
        Assert.True(send.IsUsedUp);
        Assert.False(send.IsExpired(Now));
    }

    [Fact]
    public void A_legacy_account_payload_is_not_taken_for_emergency_access_when_it_carries_keys()
    {
        using var key = Key();
        var payload = SampleVault.Payload(key, [SampleVault.Login(key, "c1", "Mail")]);

        Assert.Equal("Mail", Assert.Single(VaultDecoder.EmergencyItems(payload, key)).Name);

        var json = JsonNode.Parse(payload)!.AsObject();
        json["profile"]!["privateKey"] = "2.a|b|c";
        var error = Assert.Throws<ApiException>(() => VaultDecoder.EmergencyItems(Utf8(json.ToJsonString()), key));
        Assert.IsType<ApiError.AccountVerificationFailed>(error.Error);
    }
}
