using System.Text;
using System.Text.Json.Nodes;
using Veylo.Crypto;
using static Veylo.Vault.Tests.TestCrypto;

namespace Veylo.Vault.Tests;

/// <summary>
/// Upstream <c>ImportExportCoverageTests</c>: a file encrypted by an independent implementation, every item type, the
/// parts that are easy to lose, Argon2id files and damaged or foreign files. Also the export tests of other upstream
/// files that waited for this phase.
/// </summary>
public class ImportExportCoverageTests
{
    private static SymmetricKeyPair Key() =>
        SymmetricKeyPair.FromCombined([.. Enumerable.Range(0, 64).Select(index => (byte)((index * 7) + 3))]);

    /// <summary>
    /// Written by upstream's Python seed script, independent of both apps, the way Bitwarden's clients write one.
    /// Password "fixture-pass", PBKDF2 100,000.
    /// </summary>
    private static byte[] IndependentFile() => ImportFiles.Sample("independent-export.json");

    private static ImportPreview Fixture() => VaultImport.Preview(IndependentFile(), "fixture-pass");

    [Fact]
    public void Reads_a_file_of_an_independent_implementation()
    {
        Assert.Equal(ImportError.PasswordRequired, ImportFiles.Refusal(IndependentFile()));
        Assert.Equal(ImportError.WrongPassword, ImportFiles.Refusal(IndependentFile(), "Fixture-pass"));

        var preview = Fixture();

        Assert.Equal(ImportFormat.BitwardenPasswordProtected, preview.Format);
        Assert.Equal(["Work/Dev"], preview.Folders);
        Assert.Equal([1, 3, 4, 2, 5], preview.Items.Select(item => item.Type));
        Assert.Empty(preview.Problems);
    }

    [Fact]
    public void Keeps_everything_an_item_carries()
    {
        var items = Fixture().Items;
        var login = items[0];
        Assert.Equal((0, true, 0), (login.Folder, (bool)login.Json["favorite"]!, (int)login.Json["reprompt"]!));
        var properties = ImportFiles.Login(login);
        Assert.Equal([null, 1], properties["uris"]!.AsArray().Select(uri => (int?)uri!["match"]));
        var passkey = properties["fido2Credentials"]![0]!;
        Assert.Equal("cloudflare.com", (string?)passkey["rpId"]);
        Assert.Equal("MIGHAgEA", (string?)passkey["keyValue"]);
        Assert.Equal("0", (string?)passkey["counter"]);
        Assert.Equal("2026-01-02T03:04:05.000Z", (string?)passkey["creationDate"]);
        Assert.Equal([1, 0, 2], login.Json["fields"]!.AsArray().Select(field => (int)field!["type"]!));
        Assert.Equal("old-pass", (string?)login.Json["passwordHistory"]![0]!["password"]);
        Assert.Equal(1, (int)items[1].Json["reprompt"]!);
        Assert.Equal("4111111111116411", (string?)items[1].Json["card"]!["number"]);
        Assert.Equal("X1234", (string?)items[2].Json["identity"]!["passportNumber"]);
        Assert.Equal("hunter2", (string?)items[3].Json["notes"]);
        Assert.Equal("ssh-ed25519 AAAAC3 homelab", (string?)items[4].Json["sshKey"]!["publicKey"]);
    }

    /// <summary>The request: every secret encrypted, ids and dates in the clear, and decrypting gives the file back.</summary>
    [Fact]
    public void The_import_request_encrypts_everything_and_loses_nothing()
    {
        using var key = Key();
        var preview = Fixture();

        var body = VaultImport.RequestBody(preview.Items, preview.Folders, key);

        var text = Encoding.UTF8.GetString(body);
        foreach (var secret in (string[])["hunter2", "4111111111116411", "old-pass", "MIGHAgEA", "c!F-9x", "X1234",
            "ops@momonga.dev", "Work/Dev", "apac"])
        {
            Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        }

        Assert.Contains("2026-01-02T03:04:05.000Z", text, StringComparison.Ordinal);
        var root = Json(body);
        var sent = root["ciphers"]!.AsArray();
        Assert.Equal(preview.Items.Count, sent.Count);
        foreach (var (original, cipher) in preview.Items.Zip(sent))
        {
            var back = (JsonObject)CipherFields.Decrypt(cipher, key)!;
            // The request places items itself (folderRelationships), so these two are always null in it.
            Assert.True(back.Remove("folderId", out var folder) && folder is null);
            Assert.True(back.Remove("organizationId", out var organization) && organization is null);
            Assert.True(JsonNode.DeepEquals(original.Json, back), $"{original.Name} changed on the way");
        }

        Assert.Equal("""[{"key":0,"value":0}]""", root["folderRelationships"]!.ToJsonString());
    }

    public static TheoryData<string> Kdfs => new("pbkdf2", "argon2id");

    /// <summary>Our own export of the same vault reads back the same, plain and password-protected.</summary>
    [Theory]
    [MemberData(nameof(Kdfs))]
    public void Our_export_reads_back_the_same(string kind)
    {
        KdfConfig kdf = kind == "pbkdf2" ? new KdfConfig.Pbkdf2(100_000) : new KdfConfig.Argon2Id(3, 64, 4);
        var source = Fixture();
        JsonObject[] folders = [.. source.Folders.Select((name, index) => new JsonObject { ["id"] = $"f{index}", ["name"] = name })];
        JsonObject[] items = [.. source.Items.Select(item =>
        {
            var json = (JsonObject)item.Json.DeepClone();
            json["folderId"] = item.Folder is { } folder ? $"f{folder}" : null;
            return json;
        })];

        var plain = VaultExport.Json(ImportFiles.Vault(folders, items));
        var protectedFile = VaultExport.PasswordProtected(plain, "pw", kdf);

        Assert.Equal(ImportError.WrongPassword, ImportFiles.Refusal(protectedFile, "nope"));
        foreach (var preview in (ImportPreview[])[VaultImport.Preview(plain), VaultImport.Preview(protectedFile, "pw")])
        {
            Assert.Equal(source.Folders, preview.Folders);
            Assert.Equal(source.Items.Count, preview.Items.Count);
            foreach (var (read, written) in preview.Items.Zip(source.Items))
            {
                Assert.Equal(written.Folder, read.Folder);
                Assert.True(JsonNode.DeepEquals(written.Json, read.Json), $"{read.Name} changed");
            }
        }
    }

    [Fact]
    public void Refuses_what_it_cannot_read()
    {
        var noise = new byte[512];
        new Random(5).NextBytes(noise);
        Assert.Throws<ImportException>(() => VaultImport.Preview(noise));
        Assert.Equal(ImportError.Empty, ImportFiles.Refusal([]));
        Assert.Equal(ImportError.Empty, ImportFiles.Refusal("""{"encrypted":false,"folders":[],"items":[]}"""));
        Assert.Equal(ImportError.Empty, ImportFiles.Refusal("name,url,username,password,note\n"));
        Assert.Equal(ImportError.Unsupported, ImportFiles.Refusal("""{"encrypted":false,"folders":[],"items":[{"type":9,"name":"x"}]}"""));
        Assert.Equal(ImportError.Unsupported, ImportFiles.Refusal("<html><body>not a vault</body></html>"));
    }

    [Fact]
    public void A_damaged_protected_file_is_refused_not_misread()
    {
        var document = Json(IndependentFile());
        var data = (string)document["data"]!;
        // One changed character of the ciphertext: the MAC must catch it.
        var chars = data.ToCharArray();
        var at = chars.Length / 2;
        chars[at] = chars[at] == 'A' ? 'B' : 'A';
        document["data"] = new string(chars);
        Assert.Equal(ImportError.WrongPassword, ImportFiles.Refusal(Utf8(document.ToJsonString()), "fixture-pass"));
        document["data"] = data[..40];
        Assert.Equal(ImportError.WrongPassword, ImportFiles.Refusal(Utf8(document.ToJsonString()), "fixture-pass"));
    }

    [Theory]
    [InlineData("""{"kdfType":0,"kdfIterations":10}""")]
    [InlineData("""{"kdfType":1,"kdfIterations":3,"kdfMemory":1000000,"kdfParallelism":4}""")]
    public void A_file_with_key_settings_outside_the_limits_is_refused(string settings)
    {
        var document = Json(IndependentFile());
        foreach (var (name, value) in Json(settings))
        {
            document[name] = value?.DeepClone();
        }

        Assert.Equal(ImportError.Unsupported, ImportFiles.Refusal(Utf8(document.ToJsonString()), "fixture-pass"));
    }

    [Fact]
    public void Unknown_items_are_reported_and_the_rest_is_imported()
    {
        var preview = ImportFiles.Preview("""
            {"encrypted":false,"folders":[],"items":[{"type":9,"name":"future"},{"type":2,"name":"Note","notes":"n","secureNote":{"type":0}}]}
            """);

        Assert.Equal(["Note"], preview.Items.Select(item => item.Name));
        Assert.Equal([new ImportProblem.UnknownType(1)], preview.Problems);
    }

    /// <summary>A value written as a number would not be encrypted, so it is sent as a text.</summary>
    [Fact]
    public void A_number_where_a_text_belongs_is_not_sent_in_the_clear()
    {
        using var key = Key();
        var preview = ImportFiles.Preview("""
            {"items":[{"type":3,"name":"Card","card":{"number":4111111111116411,"expMonth":12},
              "fields":[{"name":"PIN","value":8520,"type":1}]}]}
            """);

        var body = Encoding.UTF8.GetString(VaultImport.RequestBody(preview.Items, preview.Folders, key));

        Assert.DoesNotContain("4111111111116411", body, StringComparison.Ordinal);
        Assert.DoesNotContain("8520", body, StringComparison.Ordinal);
    }

    /// <summary>Upstream <c>CipherBlobTests.importsAccountEncryptedJSONWithSealedBlobItems</c>.</summary>
    [Fact]
    public void An_account_encrypted_export_with_sealed_blob_items_is_read()
    {
        using var userKey = SymmetricKeyPair.FromCombined(Convert.FromBase64String(CipherBlobVectors.V2UserKey));
        var file = Utf8(new JsonObject
        {
            ["encrypted"] = true,
            ["encKeyValidation_DO_NOT_EDIT"] = Enc("validation", userKey),
            ["folders"] = new JsonArray(),
            ["items"] = new JsonArray(new JsonObject
            {
                ["id"] = "bc020600-0000-4000-8000-000000000000", ["type"] = 1, ["name"] = null,
                ["key"] = CipherBlobVectors.V2WrappedCipherKey, ["data"] = CipherBlobVectors.V2SealedData, ["favorite"] = true,
            }),
        }.ToJsonString());

        var preview = VaultImport.Preview(file, accountKey: userKey);

        Assert.Equal(ImportFormat.BitwardenAccountEncrypted, preview.Format);
        var item = Assert.Single(preview.Items);
        Assert.Equal("Keyed Login", item.Name);
        Assert.Equal("keyed@example.com", item.Username);
        Assert.Equal("keyed-password", (string?)ImportFiles.Login(item)["password"]);
    }

    [Fact]
    public void A_sealed_blob_item_is_exported_with_its_fields()
    {
        using var key = TestCrypto.Key();
        var raw = new byte[64];
        new Random(11).NextBytes(raw);
        using var itemKey = SymmetricKeyPair.FromCombined(raw);
        var blob = CipherBlob.Create(
            CipherKind.Login, new CipherEdit { Name = "Sealed", Username = "u", Password = "p", Uri = "https://example.com" }, Now)
            .Seal(itemKey);
        var sync = ImportFiles.Sync([new JsonObject
        {
            ["id"] = "c1", ["type"] = 1, ["name"] = null, ["key"] = EncString.Wrap(raw, key).ToString(), ["data"] = blob,
        }]);

        var vault = VaultExport.Personal(sync, key);

        var item = Assert.Single(vault.Items);
        Assert.Equal(("Sealed", "p"), ((string?)item["name"], (string?)item["login"]!["password"]));
        Assert.Equal(0, vault.Unreadable);
    }

    [Fact]
    public void An_item_whose_key_does_not_open_is_counted_and_left_out()
    {
        using var key = TestCrypto.Key();
        using var other = Key();
        var sync = ImportFiles.Sync([
            new JsonObject { ["id"] = "c1", ["type"] = 2, ["name"] = Enc("lost", key), ["key"] = EncString.Wrap(new byte[64], other).ToString() },
            new JsonObject { ["id"] = "c2", ["type"] = 2, ["name"] = Enc("kept", key) },
        ]);

        var vault = VaultExport.Personal(sync, key);

        Assert.Equal(["kept"], vault.Items.Select(item => (string?)item["name"]));
        Assert.Equal(1, vault.Unreadable);
    }

    /// <summary>Upstream <c>CipherCompatibilityTests.unknownTypeCannotBecomeAPartialExport</c>.</summary>
    [Fact]
    public void An_unknown_type_cannot_become_a_partial_export()
    {
        using var key = TestCrypto.Key();
        var sync = ImportFiles.Sync([new JsonObject
        {
            ["id"] = "future", ["type"] = 99, ["name"] = Enc("Future item", key), ["futurePayload"] = new JsonObject { ["token"] = "opaque" },
        }]);

        var error = Assert.Throws<CompatibilityException>(() => VaultExport.Personal(sync, key));

        Assert.Equal(new CompatibilityError.UnsupportedType(99), error.Error);
    }

    /// <summary>The export half of upstream <c>nullableCipherNameDoesNotBlockOtherItems</c>.</summary>
    [Fact]
    public void An_item_with_no_readable_field_stops_the_export()
    {
        using var key = TestCrypto.Key();
        var sync = Utf8("""
            {"profile":{"id":"u","email":"u@example.com","key":""},"ciphers":[
              {"id":"opaque","type":1,"name":null,"data":"{\"format_version\":1}","login":{"username":"unavailable"}},
              {"id":"other","type":1,"name":"encrypted","login":{"username":"usable"}}]}
            """);

        var error = Assert.Throws<CompatibilityException>(() => VaultExport.Personal(sync, key));

        Assert.Equal(new CompatibilityError.UnavailableFields(), error.Error);
    }

    /// <summary>Upstream <c>DocumentTypesTests.exportAndImportRoundTripTheDocument</c>.</summary>
    [Fact]
    public void A_document_survives_export_and_import()
    {
        using var key = TestCrypto.Key();
        var sync = ImportFiles.Sync([new JsonObject
        {
            ["id"] = "d", ["type"] = 7, ["name"] = Enc("Licence", key), ["reprompt"] = 1,
            ["driversLicense"] = new JsonObject
            {
                ["licenseNumber"] = Enc("D123", key), ["licenseClass"] = Enc("B", key), ["endorsements"] = Enc("Motorcycle", key),
            },
        }]);

        var vault = VaultExport.Personal(sync, key);

        var licence = vault.Items[0]["driversLicense"]!;
        Assert.Equal(("D123", "Motorcycle"), ((string?)licence["licenseNumber"], (string?)licence["endorsements"]));
        var preview = VaultImport.Preview(VaultExport.Json(vault));
        Assert.Empty(preview.Problems);
        var imported = preview.Items[0];
        Assert.Equal((7, 1), (imported.Type, (int)imported.Json["reprompt"]!));
        Assert.Equal("B", (string?)imported.Json["driversLicense"]!["licenseClass"]);
        Assert.Equal("Motorcycle", (string?)imported.Json["driversLicense"]!["endorsements"]);
        // CSV has no columns for documents: they are counted as skipped, never written half empty.
        Assert.Equal(1, VaultExport.Csv(vault).Skipped);
    }

    /// <summary>Plan, "Done when": exporting and importing again gives the same fields, for all eight types.</summary>
    [Fact]
    public void Every_item_type_comes_back_with_the_same_fields()
    {
        using var key = TestCrypto.Key();
        using var organizationKey = TestCrypto.OrganizationKey();
        var originals = Enum.GetValues<CipherKind>().Select((kind, index) =>
        {
            var edit = new CipherEdit
            {
                Name = $"{kind} name",
                Notes = "Điện thoại\n\"quoted\", with a comma",
                Username = kind == CipherKind.Login ? "usagi" : null,
                Password = kind == CipherKind.Login ? " p@ss word " : null,
                Totp = kind == CipherKind.Login ? "otpauth://totp/x?secret=ABC" : null,
                Uri = kind == CipherKind.Login ? "https://example.com/a?b=1" : null,
                CustomFields = [new CustomField("hidden", "value", CustomFieldKind.Hidden)],
                Properties = kind.PropertyObject() is null ? [] : new Dictionary<string, string> { ["firstName"] = "F", ["future"] = "G" },
                Favorite = index % 2 == 0,
            };
            var cipher = Json(CipherEditor.NewCipher(kind, edit, key, Now));
            cipher["id"] = $"c{index}";
            return cipher;
        }).ToArray();
        var sync = ImportFiles.Sync([.. originals.Select(cipher => (JsonObject)cipher.DeepClone())]);
        var vault = VaultExport.Personal(sync, key);

        var preview = VaultImport.Preview(VaultExport.PasswordProtected(VaultExport.Json(vault), "pw"), "pw");
        var root = Json(VaultImport.RequestBody(preview.Items, preview.Folders, organizationKey));

        Assert.Equal(8, preview.Items.Count);
        foreach (var (original, sent) in originals.Zip(root["ciphers"]!.AsArray()))
        {
            var before = (JsonObject)CipherFields.Decrypt(original, key)!;
            var after = (JsonObject)CipherFields.Decrypt(sent, organizationKey)!;
            foreach (var name in (string[])["type", "name", "notes", "favorite", "fields", "login", "card", "identity",
                "sshKey", "bankAccount", "driversLicense", "passport"])
            {
                Assert.True(JsonNode.DeepEquals(before[name], after[name]), $"{original["type"]} {name}: {before[name]?.ToJsonString()} / {after[name]?.ToJsonString()}");
            }
        }
    }
}

/// <summary>Upstream <c>ShareCipherTests</c>, of the same file.</summary>
public class ShareCipherTests
{
    private static JsonObject NewLogin(SymmetricKeyPair key, CipherEdit edit) => Json(CipherEditor.NewCipher(CipherKind.Login, edit, key, Now));

    [Fact]
    public void A_shared_item_is_encrypted_again_for_the_organization()
    {
        using var userKey = TestCrypto.Key();
        using var organizationKey = OrganizationKey();
        var raw = NewLogin(userKey, new CipherEdit
        {
            Name = "GitHub", Notes = "n", Username = "usagi", Password = "pw", Totp = "JBSW", Uri = "https://github.com",
            CustomFields = [new CustomField("PIN", "0420", CustomFieldKind.Hidden)],
        });
        raw["id"] = "c1";
        raw["revisionDate"] = "2026-01-01T00:00:00Z";
        raw["folderId"] = "f1";

        var shared = CipherEditor.SharedCipher(Utf8(raw.ToJsonString()), userKey, organizationKey, "o1");

        Assert.Equal("o1", (string?)shared["organizationId"]);
        Assert.True(shared.ContainsKey("key"));
        Assert.Null(shared["key"]);
        Assert.Equal("2026-01-01T00:00:00Z", (string?)shared["lastKnownRevisionDate"]);
        var back = (JsonObject)CipherFields.Decrypt(shared, organizationKey)!;
        Assert.Equal("GitHub", (string?)back["name"]);
        Assert.Equal(("pw", "JBSW"), ((string?)back["login"]!["password"], (string?)back["login"]!["totp"]));
        Assert.Equal("0420", (string?)back["fields"]![0]!["value"]);
        Assert.NotEqual("GitHub", (string?)CipherFields.Decrypt(shared, userKey)!["name"]);
    }

    [Fact]
    public void Attachment_keys_are_wrapped_again_for_the_organization()
    {
        using var userKey = TestCrypto.Key();
        using var organizationKey = OrganizationKey();
        var fileKey = Enumerable.Range(0, 64).Select(index => (byte)(index * 3)).ToArray();
        var raw = new JsonObject
        {
            ["id"] = "c1", ["type"] = 2, ["name"] = Enc("x", userKey),
            ["attachments"] = new JsonArray(new JsonObject
            {
                ["id"] = "a1", ["fileName"] = Enc("scan.pdf", userKey), ["key"] = EncString.Wrap(fileKey, userKey).ToString(),
            }),
        };

        var shared = CipherEditor.SharedCipher(Utf8(raw.ToJsonString()), userKey, organizationKey, "o1");

        var moved = shared["attachments2"]!["a1"]!;
        Assert.Equal(fileKey, EncString.Parse((string)moved["key"]!).Decrypt(organizationKey));
        Assert.Equal("scan.pdf", Dec(moved["fileName"], organizationKey));
    }

    [Fact]
    public void Several_websites_replace_the_list_and_an_unchanged_one_keeps_its_match()
    {
        using var userKey = TestCrypto.Key();
        var raw = NewLogin(userKey, new CipherEdit { Name = "Mail", Uris = ["https://mail.google.com", "https://accounts.google.com"] });
        var rows = raw["login"]!["uris"]!.AsArray();
        Assert.Equal(2, rows.Count);
        Assert.Equal("https://mail.google.com", Dec(rows[0]!["uri"], userKey));
        rows[0]!["match"] = 0;

        var updated = Json(CipherEditor.UpdatedCipher(
            Utf8(raw.ToJsonString()), new CipherEdit { Uris = ["https://mail.google.com", "https://gmail.com"] }, userKey, Now));

        var next = updated["login"]!["uris"]!.AsArray();
        Assert.Equal(2, next.Count);
        Assert.Equal(0, (int?)next[0]!["match"]);
        Assert.Equal("https://gmail.com", Dec(next[1]!["uri"], userKey));
        Assert.Null(next[1]!["match"]);
    }

    [Fact]
    public void An_old_attachment_without_its_own_key_cannot_be_shared()
    {
        using var userKey = TestCrypto.Key();
        using var organizationKey = OrganizationKey();
        var raw = Utf8("""{"id":"c1","type":2,"name":"x","attachments":[{"id":"a1","fileName":"f"}]}""");

        var error = Assert.Throws<CompatibilityException>(() => CipherEditor.SharedCipher(raw, userKey, organizationKey, "o1"));

        Assert.Equal(new CompatibilityError.LegacyAttachment(), error.Error);
    }

    /// <summary>The secret belongs only in <c>fields</c>, never in the name, which lists and headers show.</summary>
    [Fact]
    public void Adding_a_hidden_field_does_not_replace_the_name()
    {
        using var userKey = TestCrypto.Key();
        var raw = NewLogin(userKey, new CipherEdit { Name = "Resend", Username = "u@example.com", Password = "vault-pass" });

        var updated = Json(CipherEditor.UpdatedCipher(
            Utf8(raw.ToJsonString()),
            new CipherEdit { CustomFields = [new CustomField("API KEY", "re_test_only_not_a_real_secret", CustomFieldKind.Hidden)] },
            userKey, Now));

        var plain = CipherFields.Decrypt(updated, userKey)!;
        Assert.Equal("Resend", (string?)plain["name"]);
        var field = Assert.Single(plain["fields"]!.AsArray())!;
        Assert.Equal(("API KEY", "re_test_only_not_a_real_secret", (int)CustomFieldKind.Hidden),
            ((string?)field["name"], (string?)field["value"], (int)field["type"]!));
    }
}
