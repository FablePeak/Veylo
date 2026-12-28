using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Veylo.Crypto;
using Veylo.Services;
using Veylo.Sessions;
using Veylo.Vault;
using Veylo.Vault.Tests;

namespace Veylo.Tests;

/// <summary>Import and export through a session: what is asked of the server, and what never is twice.</summary>
public sealed class TransferSessionTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private readonly MemorySecretStore _secrets = new();
    private readonly ManualTime _time = new();
    private readonly SavedAccount _account = TestAccounts.Saved();
    private readonly AccountStore _store;

    private Func<Received, int?> _refuse = static _ => null;
    private string? _sync;

    public TransferSessionTests()
    {
        _store = new AccountStore(_folder.Path, _secrets, new FakeProtector());
        _store.Save(_account);
    }

    public void Dispose() => _folder.Dispose();

    private Reply Answer(Received request)
    {
        if (_refuse(request) is { } status) return new Reply(status, """{"message":"refused"}""");

        var path = request.Url.AbsolutePath;
        if (path.EndsWith("/connect/token", StringComparison.Ordinal))
        {
            return new Reply(200, """{"access_token":"ACCESS","refresh_token":"ROTATED","expires_in":3600}""");
        }

        if (path.EndsWith("/sync", StringComparison.Ordinal))
        {
            if (_sync is not null) return new Reply(200, _sync);
            using var key = TestCrypto.Key();
            var payload = SampleVault.Payload(key, [SampleVault.Login(key, "c1", "Stored login", "made-up-password")]);
            return new Reply(200, Encoding.UTF8.GetString(payload));
        }

        return new Reply(200, "{}");
    }

    private async Task<(AccountSession Session, FakeServer Server)> Resumed()
    {
        await _store.SetRefreshTokenAsync("REFRESH", _account.Id, TestCrypto.Key());
        var server = new FakeServer(Answer);
        var session = new AccountSession(_account, TestCrypto.Key(), new SessionServices
        {
            Store = _store,
            MakeClient = (environment, headers) =>
                new VaultClient(environment, "device", headers.ToDictionary(header => header.Name, header => header.Value), server),
            MakeSocket = null,
            Time = _time,
        });
        await session.ResumeAsync();
        server.Requests.Clear();
        return (session, server);
    }

    private static ImportPreview Preview() => VaultImport.Preview(Encoding.UTF8.GetBytes(
        "name,url,username,password\nImported login,https://example.com/,alex,made-up-import\n"));

    private static int Imports(FakeServer server) =>
        server.Requests.Count(request => request.Url.AbsolutePath.EndsWith("/ciphers/import", StringComparison.Ordinal));

    [Fact]
    public void An_import_is_sent_encrypted_once_and_then_synced() => UiThread.Run(async () =>
    {
        var (session, server) = await Resumed();
        var preview = Preview();

        Assert.True(await session.ImportAsync(preview.Items, preview.Folders));

        var request = server.Requests[0];
        Assert.Equal(("POST", "/api/ciphers/import"), (request.Method, request.Url.AbsolutePath));
        Assert.DoesNotContain("Imported login", request.Body);
        Assert.DoesNotContain("made-up-import", request.Body);
        Assert.Equal(1, Imports(server));
        Assert.Contains(server.Requests, r => r.Url.AbsolutePath.EndsWith("/sync", StringComparison.Ordinal));
        await session.DisposeAsync();
    });

    /// <summary>The folder is there already: its id goes along, so that the server makes no second one.</summary>
    [Fact]
    public void An_import_uses_the_folder_that_the_vault_has() => UiThread.Run(async () =>
    {
        using (var key = TestCrypto.Key())
        {
            _sync = Encoding.UTF8.GetString(SampleVault.Payload(
                key, [], [new JsonObject { ["id"] = "f1", ["name"] = TestCrypto.Enc("Work", key) }]));
        }

        var (session, server) = await Resumed();
        var preview = VaultImport.Preview("""
            {"encrypted":false,"folders":[{"id":"x","name":"Work"},{"id":"y","name":"Home"}],"items":[
              {"type":2,"name":"One","folderId":"x"},{"type":2,"name":"Two","folderId":"y"}]}
            """u8.ToArray());

        Assert.True(await session.ImportAsync(preview.Items, preview.Folders));

        var folders = JsonNode.Parse(server.Requests[0].Body)!["folders"]!.AsArray();
        Assert.Equal(["f1", null], folders.Select(folder => (string?)folder!["id"]));
        await session.DisposeAsync();
    });

    [Fact]
    public void The_demo_uses_the_folder_that_it_has() => UiThread.Run(async () =>
    {
        var demo = new SampleVaultSource(new ManualTime());
        var preview = VaultImport.Preview("""
            {"encrypted":false,"folders":[{"id":"x","name":"Made-up"}],"items":[{"type":2,"name":"Imported","folderId":"x"}]}
            """u8.ToArray());

        await demo.ImportAsync(preview.Items, preview.Folders);
        await demo.ImportAsync(preview.Items, preview.Folders);

        var folder = Assert.Single(demo.Folders, folder => folder.Name == "Made-up");
        Assert.Equal(2, demo.Items.Count(item => item.Name == "Imported" && item.FolderId == folder.Id));
    });

    [Fact]
    public void A_refused_import_is_not_sent_again() => UiThread.Run(async () =>
    {
        var (session, server) = await Resumed();
        _refuse = request => request.Url.AbsolutePath.EndsWith("/ciphers/import", StringComparison.Ordinal) ? 500 : null;
        var preview = Preview();

        var stopped = await Assert.ThrowsAsync<ImportDeliveryException>(() => session.ImportAsync(preview.Items, preview.Folders));

        Assert.Equal((0, 1, 0), (stopped.Confirmed, stopped.Uncertain, stopped.NotSent));
        Assert.Equal(1, Imports(server));
        await session.DisposeAsync();
    });

    [Fact]
    public void A_failed_sync_after_a_good_import_is_not_a_failed_import() => UiThread.Run(async () =>
    {
        var (session, server) = await Resumed();
        _refuse = request => request.Url.AbsolutePath.EndsWith("/sync", StringComparison.Ordinal) ? 500 : null;
        var preview = Preview();

        Assert.False(await session.ImportAsync(preview.Items, preview.Folders));

        Assert.Equal(1, Imports(server));
        await session.DisposeAsync();
    });

    [Fact]
    public void Transfers_check_the_current_organization_permission_even_when_the_key_is_available() => UiThread.Run(async () =>
    {
        using var user = TestCrypto.Key();
        using var team = TestCrypto.OrganizationKey();
        using var rsa = RSA.Create(2048);
        var payload = TestCrypto.Json(SampleVault.Payload(user, []));
        var organization = new JsonObject
        {
            ["id"] = "team", ["name"] = "Team", ["type"] = 4,
            ["permissions"] = new JsonObject { ["accessImportExport"] = true },
            ["key"] = "4." + Convert.ToBase64String(rsa.Encrypt(team.Combined(), RSAEncryptionPadding.OaepSHA1)),
        };
        payload["profile"]!["privateKey"] = EncString.EncryptBytes(rsa.ExportPkcs8PrivateKey(), user).ToString();
        payload["profile"]!["organizations"] = new JsonArray(organization);
        _sync = payload.ToJsonString();
        var (session, server) = await Resumed();
        await using var lifetime = session;
        var preview = Preview();
        Assert.Single(session.TransferOrganizations);
        Assert.True(await session.ImportAsync(preview.Items, preview.Folders, "team"));
        Assert.Equal(0, (await session.ExportAsync(ExportFormat.Json, organizationId: "team")).Count);

        organization["permissions"]!["accessImportExport"] = false;
        _sync = payload.ToJsonString();
        await session.RefreshAsync();
        server.Requests.Clear();
        Assert.Single(session.Organizations);
        Assert.Empty(session.TransferOrganizations);
        var export = await Assert.ThrowsAsync<SessionException>(() => session.ExportAsync(ExportFormat.Json, organizationId: "team"));
        var import = await Assert.ThrowsAsync<SessionException>(() => session.ImportAsync(preview.Items, preview.Folders, "team"));
        Assert.Equal(SessionError.NotAllowed, export.Error);
        Assert.Equal(SessionError.NotAllowed, import.Error);
        Assert.Empty(server.Requests);
    });

    /// <summary>A server refuses the whole import when one of its collections is not managed by the user.</summary>
    [Fact]
    public void An_organization_import_uses_only_the_collections_that_the_user_manages() => UiThread.Run(async () =>
    {
        using var user = TestCrypto.Key();
        using var team = TestCrypto.OrganizationKey();
        using var rsa = RSA.Create(2048);
        var payload = TestCrypto.Json(SampleVault.Payload(user, []));
        payload["profile"]!["privateKey"] = EncString.EncryptBytes(rsa.ExportPkcs8PrivateKey(), user).ToString();
        payload["profile"]!["organizations"] = new JsonArray(new JsonObject
        {
            ["id"] = "team", ["name"] = "Team", ["type"] = 4,
            ["permissions"] = new JsonObject { ["accessImportExport"] = true },
            ["key"] = "4." + Convert.ToBase64String(rsa.Encrypt(team.Combined(), RSAEncryptionPadding.OaepSHA1)),
        });
        JsonObject Collection(string id, string name, bool manage) => new()
        {
            ["id"] = id, ["organizationId"] = "team", ["name"] = TestCrypto.Enc(name, team), ["readOnly"] = false, ["manage"] = manage,
        };
        payload["collections"] = new JsonArray(Collection("k1", "Work", true), Collection("k2", "Home", false));
        _sync = payload.ToJsonString();
        var (session, server) = await Resumed();
        await using var lifetime = session;
        var preview = VaultImport.Preview("""
            {"encrypted":false,"folders":[{"id":"x","name":"Work"},{"id":"y","name":"Home"}],"items":[
              {"type":2,"name":"One","folderId":"x"},{"type":2,"name":"Two","folderId":"y"}]}
            """u8.ToArray());

        Assert.True(await session.ImportAsync(preview.Items, preview.Folders, "team"));

        var collections = JsonNode.Parse(server.Requests[0].Body)!["collections"]!.AsArray();
        Assert.Equal(["k1", null], collections.Select(collection => (string?)collection!["id"]));
    });

    [Fact]
    public void Locking_while_building_an_export_discards_it() => UiThread.Run(async () =>
    {
        var (session, server) = await Resumed();
        var pending = session.ExportAsync(ExportFormat.EncryptedJson, "test-only");
        await session.DisposeAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.Empty(server.Requests);
    });

    [Fact]
    public void An_organization_without_a_key_takes_no_import() => UiThread.Run(async () =>
    {
        var (session, server) = await Resumed();
        var preview = Preview();

        await Assert.ThrowsAsync<SessionException>(() => session.ImportAsync(preview.Items, preview.Folders, "elsewhere"));

        Assert.Empty(server.Requests);
        await session.DisposeAsync();
    });

    [Fact]
    public void An_export_is_made_from_the_synced_vault_without_a_request() => UiThread.Run(async () =>
    {
        var (session, server) = await Resumed();

        var plain = await session.ExportAsync(ExportFormat.Json);
        var protectedFile = await session.ExportAsync(ExportFormat.EncryptedJson, "made-up file password");

        Assert.Empty(server.Requests);
        Assert.Equal((1, 0, 0), (plain.Count, plain.Skipped, plain.Unreadable));
        Assert.Contains("Stored login", Encoding.UTF8.GetString(plain.Data));
        Assert.DoesNotContain("Stored login", Encoding.UTF8.GetString(protectedFile.Data));
        var read = VaultImport.Preview(protectedFile.Data, "made-up file password");
        Assert.Equal("Stored login", Assert.Single(read.Items).Name);
        await session.DisposeAsync();
    });

    [Fact]
    public void A_locked_session_exports_nothing() => UiThread.Run(async () =>
    {
        var (session, _) = await Resumed();
        await session.DisposeAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.ExportAsync(ExportFormat.Json));
    });
}
