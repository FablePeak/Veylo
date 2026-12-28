using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Veylo.Crypto;
using static Veylo.Vault.Tests.TestCrypto;

namespace Veylo.Vault.Tests;

/// <summary>Files, as tests make them, and upstream's sample files (made-up data only).</summary>
internal static class ImportFiles
{
    public static byte[] Sample(string name)
    {
        using var stream = typeof(ImportFiles).Assembly.GetManifestResourceStream("Import." + name)
            ?? throw new InvalidOperationException(name);
        var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    public static ImportPreview Preview(string text, string? password = null, SymmetricKeyPair? accountKey = null) =>
        VaultImport.Preview(Utf8(text), password, accountKey);

    public static ImportError Refusal(byte[] file, string? password = null, SymmetricKeyPair? accountKey = null) =>
        Assert.Throws<ImportException>(() => VaultImport.Preview(file, password, accountKey)).Error;

    public static ImportError Refusal(string text) => Refusal(Utf8(text));

    public static ExportedVault Vault(IReadOnlyList<JsonObject> groups, IReadOnlyList<JsonObject> items, bool organization = false) =>
        new(groups, items, organization, unreadable: 0);

    /// <summary>A zip file with these entries, compressed.</summary>
    public static byte[] Zip(params (string Name, byte[] Contents)[] entries)
    {
        var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, contents) in entries)
            {
                using var entry = zip.CreateEntry(name, CompressionLevel.SmallestSize).Open();
                entry.Write(contents);
            }
        }

        return buffer.ToArray();
    }

    public static JsonObject Login(ImportedItem item) => item.Json["login"] as JsonObject ?? [];

    public static byte[] Sync(JsonObject[] ciphers, params JsonObject[] folders) => Utf8(new JsonObject
    {
        ["profile"] = new JsonObject
        {
            ["id"] = "u", ["email"] = "usagi@example.test", ["key"] = "2.x|y|z", ["organizations"] = new JsonArray(),
        },
        ["folders"] = new JsonArray([.. folders]),
        ["ciphers"] = new JsonArray([.. ciphers]),
    }.ToJsonString());
}

/// <summary>Upstream <c>ImportExportTests</c>.</summary>
public class ImportExportTests
{
    private static SymmetricKeyPair OtherKey() =>
        SymmetricKeyPair.FromCombined([.. Enumerable.Range(0, 64).Select(index => (byte)(255 - index))]);

    [Fact]
    public void Csv_handles_quotes_line_breaks_and_commas()
    {
        var rows = Csv.Parse("a,b,c\r\n\"x, y\",\"say \"\"hi\"\"\",\"line1\nline2\"\n,,\n");

        Assert.Equal([["a", "b", "c"], ["x, y", "say \"hi\"", "line1\nline2"], ["", "", ""]], rows);
        var written = new System.Buffers.ArrayBufferWriter<byte>();
        foreach (var row in rows) Csv.Write(row, written);
        Assert.Equal(rows, Csv.Parse(Encoding.UTF8.GetString(written.WrittenSpan)));
    }

    [Fact]
    public void Detects_the_formats_of_browsers()
    {
        var chrome = ImportFiles.Preview("name,url,username,password,note\nGitHub,https://github.com/login,usagi,pw1,hello\n");
        var safari = ImportFiles.Preview(
            "Title,URL,Username,Password,Notes,OTPAuth\nGitHub,https://github.com,usagi,pw2,,otpauth://totp/x?secret=ABC\n");
        var firefox = ImportFiles.Preview(
            "\"url\",\"username\",\"password\",\"httpRealm\",\"formActionOrigin\",\"guid\"\n\"https://www.github.com\",\"usagi\",\"pw3\",,\"\",\"{1}\"\n");

        Assert.Equal(ImportFormat.ChromeCsv, chrome.Format);
        Assert.Equal(("GitHub", "hello"), (chrome.Items[0].Name, (string?)chrome.Items[0].Json["notes"]));
        Assert.Equal(ImportFormat.SafariCsv, safari.Format);
        Assert.Equal("otpauth://totp/x?secret=ABC", (string?)ImportFiles.Login(safari.Items[0])["totp"]);
        Assert.Equal(ImportFormat.FirefoxCsv, firefox.Format);
        Assert.Equal("github.com", firefox.Items[0].Name);
        Assert.Equal("github.com", VaultImport.Host(firefox.Items[0].Website!));
        Assert.Equal(ImportError.Unsupported, ImportFiles.Refusal("foo,bar\n1,2\n"));
    }

    [Fact]
    public void A_bitwarden_csv_reads_back()
    {
        var vault = ImportFiles.Vault(
            [new() { ["id"] = "f1", ["name"] = "Work" }],
            [
                Json("""
                    {"type":1,"name":"GitHub","folderId":"f1","favorite":true,"notes":"a, \"b\"\nc",
                     "fields":[{"name":"PIN","value":"0420","type":1}],
                     "login":{"username":"usagi","password":"p,w\"1","totp":"JBSW","uris":[{"uri":"https://github.com"}]}}
                    """),
                Json("""{"type":2,"name":"Note","notes":"secret"}"""),
                Json("""{"type":3,"name":"Card"}"""),
            ]);

        var (data, skipped) = VaultExport.Csv(vault);
        var preview = VaultImport.Preview(data);

        Assert.Equal(1, skipped);
        Assert.Equal(ImportFormat.BitwardenCsv, preview.Format);
        Assert.Equal(["Work"], preview.Folders);
        var login = preview.Items[0];
        Assert.Equal((0, true, "a, \"b\"\nc"), (login.Folder, (bool)login.Json["favorite"]!, (string?)login.Json["notes"]));
        Assert.Equal("p,w\"1", (string?)ImportFiles.Login(login)["password"]);
        Assert.Equal("JBSW", (string?)ImportFiles.Login(login)["totp"]);
        Assert.Equal("0420", (string?)login.Json["fields"]![0]!["value"]);
        Assert.Equal((2, "secret"), (preview.Items[1].Type, (string?)preview.Items[1].Json["notes"]));
    }

    private static byte[] SampleExport() => VaultExport.Json(ImportFiles.Vault(
        [new() { ["id"] = "f1", ["name"] = "Work" }],
        [
            Json("""
                {"id":"i1","type":1,"name":"GitHub","folderId":"f1","favorite":false,"reprompt":0,
                 "login":{"username":"usagi","password":"m7Kq#vR2","uris":[{"uri":"https://github.com","match":null}]}}
                """),
            Json("""
                {"id":"i2","type":5,"name":"homelab",
                 "sshKey":{"privateKey":"-----BEGIN…","publicKey":"ssh-ed25519 AAA","keyFingerprint":"SHA256:x"}}
                """),
        ]));

    [Fact]
    public void A_password_protected_export_reads_back_with_its_password_only()
    {
        var file = VaultExport.PasswordProtected(SampleExport(), "file-pass", new KdfConfig.Pbkdf2(600_000));

        Assert.Equal(ImportError.PasswordRequired, ImportFiles.Refusal(file));
        Assert.Equal(ImportError.WrongPassword, ImportFiles.Refusal(file, "nope"));
        var preview = VaultImport.Preview(file, "file-pass");
        Assert.Equal(ImportFormat.BitwardenPasswordProtected, preview.Format);
        Assert.Equal(["Work"], preview.Folders);
        Assert.Equal(["GitHub", "homelab"], preview.Items.Select(item => item.Name));
        Assert.Equal((0, "usagi"), (preview.Items[0].Folder, preview.Items[0].Username));
        Assert.Equal("github.com", VaultImport.Host(preview.Items[0].Website!));
        Assert.Equal("ssh-ed25519 AAA", (string?)preview.Items[1].Json["sshKey"]!["publicKey"]);
        // The clear parts of the file hold nothing of the vault.
        Assert.DoesNotContain("GitHub", Encoding.UTF8.GetString(file), StringComparison.Ordinal);
    }

    [Fact]
    public void An_account_encrypted_export_needs_the_same_account()
    {
        using var key = TestCrypto.Key();
        using var other = OtherKey();
        var item = CipherFields.Encrypt(Json("""{"type":2,"name":"Note","notes":"secret","secureNote":{"type":0}}"""), key);
        var file = Utf8(new JsonObject
        {
            ["encrypted"] = true,
            ["encKeyValidation_DO_NOT_EDIT"] = Enc("check", key),
            ["folders"] = new JsonArray(),
            ["items"] = new JsonArray(item),
        }.ToJsonString());

        Assert.Equal(ImportError.OtherAccount, ImportFiles.Refusal(file, accountKey: other));
        Assert.Equal(ImportError.OtherAccount, ImportFiles.Refusal(file));
        var preview = VaultImport.Preview(file, accountKey: key);
        Assert.Equal(ImportFormat.BitwardenAccountEncrypted, preview.Format);
        Assert.Equal("secret", (string?)preview.Items[0].Json["notes"]);
    }

    /// <summary>A synced, encrypted vault, its plain export, the import request and that decrypted: the same values.</summary>
    [Fact]
    public void A_synced_vault_exports_and_imports_with_the_same_values()
    {
        using var key = TestCrypto.Key();
        using var other = OtherKey();
        var cipher = Json(CipherEditor.NewCipher(
            CipherKind.Login,
            new CipherEdit { Name = "GitHub", Notes = "n", Username = "usagi", Password = "pw", Totp = "JBSW", Uri = "https://github.com" },
            key, Now));
        cipher["id"] = "c1";
        cipher["folderId"] = "f1";
        cipher["organizationId"] = null;
        var trashed = (JsonObject)cipher.DeepClone();
        trashed["id"] = "c2";
        trashed["deletedDate"] = "2026-01-01T00:00:00Z";
        var sync = ImportFiles.Sync([cipher, trashed], new JsonObject { ["id"] = "f1", ["name"] = Enc("Work", key) });

        var vault = VaultExport.Personal(sync, key);

        Assert.Single(vault.Items); // The Trash is not exported.
        Assert.Equal("Work", (string?)vault.Groups[0]["name"]);
        var preview = VaultImport.Preview(VaultExport.Json(vault));
        var body = VaultImport.RequestBody(preview.Items, preview.Folders, other);
        Assert.DoesNotContain("usagi", Encoding.UTF8.GetString(body), StringComparison.Ordinal);
        var root = Json(body);
        var back = (JsonObject)CipherFields.Decrypt(root["ciphers"]![0], other)!;
        Assert.Equal(("GitHub", "n"), ((string?)back["name"], (string?)back["notes"]));
        Assert.Equal("usagi", (string?)back["login"]!["username"]);
        Assert.Equal("pw", (string?)back["login"]!["password"]);
        Assert.Equal("JBSW", (string?)back["login"]!["totp"]);
        Assert.Equal("""[{"key":0,"value":0}]""", root["folderRelationships"]!.ToJsonString());
        Assert.Equal("Work", Dec(root["folders"]![0]!["name"], other));
    }

    private static readonly string Collections = """
        [{"id":"c1","organizationId":"o1","name":"Family"},{"id":"c2","organizationId":"o1","name":"Shared"}]
        """;

    [Fact]
    public void An_organization_export_imports_by_collection()
    {
        var vault = ImportFiles.Vault(
            [.. JsonNode.Parse(Collections)!.AsArray().Select(node => (JsonObject)node!.DeepClone())],
            [
                Json("""
                    {"type":1,"name":"Netflix","organizationId":"o1","collectionIds":["c2","c1"],
                     "login":{"username":"family@x.com","password":"pw","uris":[{"uri":"https://netflix.com"}]}}
                    """),
                Json("""{"type":2,"name":"Router","organizationId":"o1","collectionIds":[],"notes":"admin/admin"}"""),
            ],
            organization: true);

        var json = VaultImport.Preview(VaultExport.Json(vault));
        Assert.Equal(["Family", "Shared"], json.Folders);
        Assert.Equal((1, (int?)null), (json.Items[0].Folder, json.Items[1].Folder));

        var (csv, _) = VaultExport.Csv(vault);
        Assert.StartsWith("collections,type,name,notes,fields,reprompt,login_uri", Encoding.UTF8.GetString(csv), StringComparison.Ordinal);
        var preview = VaultImport.Preview(csv);
        Assert.Equal(ImportFormat.BitwardenCsv, preview.Format);
        Assert.Equal(["Shared"], preview.Folders);
        Assert.Equal(0, preview.Items[0].Folder);
    }

    [Fact]
    public void An_organization_request_uses_the_organization_key()
    {
        using var key = TestCrypto.Key();
        using var organizationKey = TestCrypto.OrganizationKey();
        var preview = ImportFiles.Preview("name,url,username,password,note\nGitHub,https://github.com,usagi,pw,\n");
        preview.Items[0].Folder = 0;

        var root = Json(VaultImport.OrganizationRequestBody(preview.Items, ["Shared"], "o1", organizationKey));

        var cipher = root["ciphers"]![0]!;
        Assert.Equal("o1", (string?)cipher["organizationId"]);
        Assert.Equal("GitHub", Dec(cipher["name"], organizationKey));
        Assert.Null(Dec(cipher["name"], key));
        Assert.Equal("Shared", Dec(root["collections"]![0]!["name"], organizationKey));
        Assert.Equal("o1", (string?)root["collections"]![0]!["organizationId"]);
        Assert.Empty(root["collections"]![0]!["groups"]!.AsArray());
        Assert.Empty(root["collections"]![0]!["users"]!.AsArray());
        Assert.Equal("""[{"key":0,"value":0}]""", root["collectionRelationships"]!.ToJsonString());
    }

    [Fact]
    public void A_large_import_goes_in_batches_that_keep_folders_whole()
    {
        ImportedItem[] items = [.. Enumerable.Range(0, 12_000).Select(index => new ImportedItem(
            new JsonObject { ["type"] = 2, ["name"] = $"n{index}" }, index < 4_000 ? 0 : index < 9_000 ? 1 : null))];

        var batches = VaultImport.Batches(items, 5_000);

        Assert.All(batches, batch => Assert.True(batch.Count <= 5_000));
        Assert.Equal(12_000, batches.Sum(batch => batch.Count));
        Assert.Single(batches, batch => batch.Any(item => item.Folder == 0));
        Assert.Single(VaultImport.Batches([.. items.Take(10)], 5_000));
    }

    /// <summary>In two requests the server would make the folder twice.</summary>
    [Fact]
    public void Folders_of_one_name_are_sent_together()
    {
        ImportedItem[] items = [.. Enumerable.Range(0, 9).Select(index => new ImportedItem(
            new JsonObject { ["type"] = 2, ["name"] = $"n{index}" }, index % 3))];

        var batches = VaultImport.Batches(items, 6, ["Work", "Home", "Work"]);

        Assert.Equal([6, 3], batches.Select(batch => batch.Count).OrderDescending());
        Assert.Single(batches, batch => batch.Any(item => item.Folder is 0 or 2));
    }

    /// <summary>The writer of whole files and the one of a decoded vault must not drift apart.</summary>
    [Fact]
    public void A_password_protected_file_opens_to_the_plain_one()
    {
        var plain = Encoding.UTF8.GetBytes("""{"encrypted":false,"folders":[],"items":[{"type":2,"name":"Note \u00e9"}]}""");
        var locked = VaultExport.PasswordProtected(plain, "made-up", new KdfConfig.Pbkdf2(5_000));

        Assert.Equal(["Note \u00e9"], VaultImport.Preview(locked, "made-up").Items.Select(item => item.Name));
        Assert.Equal(
            ImportError.WrongPassword, Assert.Throws<ImportException>(() => VaultImport.Preview(locked, "other")).Error);
        // Some programs write a slash as an escape.
        var escaped = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(locked).Replace("/", "\\/", StringComparison.Ordinal));
        Assert.Single(VaultImport.Preview(escaped, "made-up").Items);
    }

    /// <summary>Upstream <c>ImportDeliveryTests</c>.</summary>
    [Fact]
    public async Task Delivery_stops_after_a_batch_that_may_have_arrived_and_does_not_send_it_again()
    {
        var requests = 0;

        var error = await Assert.ThrowsAsync<ImportDeliveryException>(() => ImportDelivery.SendAsync(
            [([1], 5), ([2], 3), ([3], 2)],
            _ => ++requests == 2 ? Task.FromException(new ApiException(new ApiError.Http(-1, "timed out"))) : Task.CompletedTask));

        Assert.Equal(2, requests);
        Assert.Equal((5, 3, 2), (error.Confirmed, error.Uncertain, error.NotSent));
    }

    [Fact]
    public async Task Stopping_before_the_next_request_preserves_the_confirmed_count()
    {
        var requests = 0;
        var error = await Assert.ThrowsAsync<ImportDeliveryException>(() => ImportDelivery.SendAsync(
            [([1], 5), ([2], 3), ([3], 2)],
            _ =>
            {
                requests++;
                return Task.CompletedTask;
            },
            beforeSend: () =>
            {
                if (requests > 0) throw new UnauthorizedAccessException();
            }));

        Assert.Equal(1, requests);
        Assert.Equal((5, 0, 5), (error.Confirmed, error.Uncertain, error.NotSent));
    }

    [Fact]
    public async Task Delivery_sends_each_batch_once_in_order()
    {
        List<byte[]> bodies = [];

        await ImportDelivery.SendAsync([([1], 5), ([2], 3)], body =>
        {
            bodies.Add(body);
            return Task.CompletedTask;
        });

        Assert.Equal([[1], [2]], bodies);
    }
}
