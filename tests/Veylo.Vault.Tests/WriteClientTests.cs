using System.Text;
using System.Text.Json.Nodes;
using static Veylo.Vault.Tests.TestCrypto;

namespace Veylo.Vault.Tests;

/// <summary>The "Done when" tests of the plan's Phase 4 and the writing calls, against a fake server.</summary>
public class WriteClientTests
{
    private const string Owner = "account-1";

    [Fact]
    public async Task Closing_a_staged_file_removes_its_ciphertext()
    {
        string path;
        using (var file = await StagedFile.CreateAsync(new MemoryStream(Utf8("synthetic"))))
        {
            path = Assert.IsType<FileStream>(file.Ciphertext).Name;
            Assert.True(File.Exists(path));
        }
        Assert.False(File.Exists(path));
    }

    private static readonly Dictionary<string, string> Extra = new() { ["CF-Access-Client-Secret"] = "cf-secret" };

    /// <summary>An access token whose subject is <see cref="Owner"/>.</summary>
    private static readonly string Token =
        $"h.{System.Buffers.Text.Base64Url.EncodeToString(Utf8($$"""{"sub":"{{Owner}}"}"""))}.s";

    private static async Task<VaultClient> SignedIn(FakeServer server, string address = "https://vault.example.org")
    {
        var client = new VaultClient(new ServerEnvironment.SelfHosted(new Uri(address)), "device-1", Extra, server);
        client.Restore("REFRESH");
        await client.RefreshAccessTokenAsync();
        server.Requests.Clear();
        return client;
    }

    private static FakeServer Server(Func<Received, Reply?> answer) => new(request =>
        request.Url.AbsolutePath.EndsWith("/connect/token", StringComparison.Ordinal)
            ? new Reply(200, $$"""{"access_token":"{{Token}}","expires_in":3600}""")
            : answer(request) ?? new Reply(200, "{}"));

    /// <summary>Plan: "read, then write back unchanged" covers all 8 item types and keeps unknown fields.</summary>
    [Theory]
    [InlineData(CipherKind.Login, "login")]
    [InlineData(CipherKind.SecureNote, "secureNote")]
    [InlineData(CipherKind.Card, "card")]
    [InlineData(CipherKind.Identity, "identity")]
    [InlineData(CipherKind.SshKey, "sshKey")]
    [InlineData(CipherKind.BankAccount, "bankAccount")]
    [InlineData(CipherKind.DriversLicense, "driversLicense")]
    [InlineData(CipherKind.Passport, "passport")]
    public async Task An_unchanged_item_goes_back_as_it_came(CipherKind kind, string property)
    {
        using var key = TestCrypto.Key();
        var item = new JsonObject
        {
            ["id"] = "item-1",
            ["type"] = (int)kind,
            ["name"] = Enc("Name", key),
            ["notes"] = Enc("Notes", key),
            ["favorite"] = true,
            ["reprompt"] = 1,
            ["folderId"] = "folder-1",
            ["organizationId"] = null,
            ["key"] = null,
            ["revisionDate"] = "2026-11-01T00:00:00Z",
            [property] = new JsonObject
            {
                ["username"] = Enc("u", key), ["password"] = Enc("p", key), ["futureInside"] = new JsonArray(1, "two", null),
                ["uris"] = new JsonArray(new JsonObject { ["uri"] = Enc("https://a.example", key), ["match"] = 4, ["uriChecksum"] = "c" }),
                ["fido2Credentials"] = new JsonArray(new JsonObject { ["counter"] = Enc("3", key), ["future"] = true }),
            },
            ["fields"] = new JsonArray(new JsonObject { ["name"] = Enc("f", key), ["type"] = 3, ["linkedId"] = 100 }),
            ["passwordHistory"] = new JsonArray(new JsonObject { ["password"] = Enc("old", key) }),
            ["attachments"] = new JsonArray(new JsonObject { ["id"] = "a1", ["fileName"] = Enc("file", key), ["future"] = 1 }),
            ["futureField"] = new JsonObject { ["nested"] = "測試" },
        };
        var server = Server(_ => null);
        using var client = await SignedIn(server);

        var sync = new JsonObject { ["ciphers"] = new JsonArray(item.DeepClone()) };
        var raw = CipherEditor.RawCiphers(Utf8(sync.ToJsonString()))["item-1"];
        await client.UpdateCipherAsync("item-1", CipherEditor.UpdatedCipher(raw, new CipherEdit(), key, Now));

        var request = Assert.Single(server.Requests);
        Assert.Equal(("PUT", "/api/ciphers/item-1"), (request.Method, request.Url.AbsolutePath));
        var expected = (JsonObject)item.DeepClone();
        expected["lastKnownRevisionDate"] = "2026-11-01T00:00:00Z";
        expected["encryptedFor"] = Owner;
        Assert.True(JsonNode.DeepEquals(expected, request.Json), request.Body);
    }

    /// <summary>Plan: a batch with an unknown item makes no request at all.</summary>
    [Fact]
    public async Task A_batch_with_an_unknown_item_makes_no_request()
    {
        var ciphers = SyncResponse.Decode(Utf8("""
            {"profile":{"id":"u","email":"u@example.com","key":""},"ciphers":[
              {"id":"a","type":1,"name":"x","login":{}},{"id":"b","type":99,"name":"x"},{"id":"c","type":2,"name":"x"}]}
            """)).Ciphers;
        var server = Server(_ => null);
        using var client = await SignedIn(server);
        Func<CipherBatch, Task>[] actions =
        [
            batch => client.MoveCiphersAsync(batch, null),
            batch => client.TrashCiphersAsync(batch),
            batch => client.RestoreCiphersAsync(batch),
            batch => client.DeleteCiphersAsync(batch),
            batch => client.ArchiveCiphersAsync(batch),
        ];

        foreach (var action in actions)
        {
            var error = await Assert.ThrowsAsync<CompatibilityException>(() => action(CipherBatch.Require(ciphers)));
            Assert.Equal(new CompatibilityError.UnsupportedType(99), error.Error);
        }

        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task A_bulk_action_sends_the_ids()
    {
        var ciphers = SyncResponse.Decode(Utf8("""
            {"profile":{"id":"u","email":"u@example.com","key":""},"ciphers":[
              {"id":"a","type":1,"name":"x","login":{}},{"id":"b","type":2,"name":"x"}]}
            """)).Ciphers;
        var server = Server(_ => null);
        using var client = await SignedIn(server);

        await client.TrashCiphersAsync(CipherBatch.Require(ciphers));

        var request = Assert.Single(server.Requests);
        Assert.Equal(("PUT", "/api/ciphers/delete"), (request.Method, request.Url.AbsolutePath));
        Assert.Equal("""{"ids":["a","b"]}""", request.Body);
    }

    [Fact]
    public async Task Single_item_actions_use_their_own_routes()
    {
        var server = Server(_ => null);
        using var client = await SignedIn(server);

        await client.TrashCipherAsync("c1");
        await client.RestoreCipherAsync("c1");
        await client.ArchiveCipherAsync("c1");
        await client.UnarchiveCipherAsync("c1");
        await client.DeleteCipherAsync("c1");
        await client.DeleteFolderAsync("f/1");
        await client.DeleteAttachmentAsync("c1", "a1");
        await client.RemoveSendPasswordAsync("s1");

        Assert.Equal(
            [
                "PUT /api/ciphers/c1/delete", "PUT /api/ciphers/c1/restore", "PUT /api/ciphers/c1/archive",
                "PUT /api/ciphers/c1/unarchive", "DELETE /api/ciphers/c1", "DELETE /api/folders/f%2F1",
                "DELETE /api/ciphers/c1/attachment/a1", "PUT /api/sends/s1/remove-password",
            ],
            server.Requests.Select(request => $"{request.Method} {request.Url.AbsolutePath}"));
    }

    [Fact]
    public async Task A_new_item_names_its_owner_in_the_nested_body_too()
    {
        var server = Server(_ => new Reply(200, """{"id":"new-1"}"""));
        using var client = await SignedIn(server);
        var body = Utf8("""{"type":2,"name":"2.a|b|c"}""");

        Assert.Equal("new-1", await client.CreateCipherAsync(body));
        Assert.Equal("new-1", await client.CreateOrganizationCipherAsync(body, ["col-1"]));
        await client.ShareCipherAsync("c1", Json("""{"type":2,"name":"x"}"""), ["col-1"]);

        Assert.Equal(Owner, (string?)server.Requests[0].Json["encryptedFor"]);
        Assert.Equal("/api/ciphers/create", server.Requests[1].Url.AbsolutePath);
        Assert.Equal(Owner, (string?)server.Requests[1].Json["cipher"]!["encryptedFor"]);
        Assert.Equal("/api/ciphers/c1/share", server.Requests[2].Url.AbsolutePath);
        Assert.Equal(Owner, (string?)server.Requests[2].Json["cipher"]!["encryptedFor"]);
    }

    [Fact]
    public async Task An_attachment_goes_to_blob_storage_without_our_headers()
    {
        var server = Server(request => request.Url.AbsolutePath.EndsWith("/attachment/v2", StringComparison.Ordinal)
            ? new Reply(200, """{"attachmentId":"a1","url":"https://blobs.example.net/x?sig=1","fileUploadType":1}""")
            : null);
        using var client = await SignedIn(server);

        Assert.Equal("a1", await client.UploadAttachmentAsync("c1", "2.name", "2.key", Utf8("ENCRYPTED")));

        var storage = server.Requests[^1];
        Assert.Equal(("PUT", "blobs.example.net"), (storage.Method, storage.Url.Host));
        Assert.Equal("BlockBlob", storage.Header("x-ms-blob-type"));
        Assert.Equal("ENCRYPTED", storage.Body);
        Assert.Null(storage.Header("Authorization"));
        Assert.Null(storage.Header("CF-Access-Client-Secret"));
    }

    [Fact]
    public async Task An_attachment_goes_to_the_server_as_multipart()
    {
        var server = Server(request => request.Url.AbsolutePath.EndsWith("/attachment/v2", StringComparison.Ordinal)
            ? new Reply(200, """{"attachmentId":"a1","fileUploadType":0}""")
            : null);
        using var client = await SignedIn(server);

        await client.UploadAttachmentAsync("c1", "2.name", "2.key", Utf8("ENCRYPTED"));

        var upload = server.Requests[^1];
        Assert.Equal("/api/ciphers/c1/attachment/a1", upload.Url.AbsolutePath);
        Assert.StartsWith("multipart/form-data; boundary=veylo-", upload.ContentType);
        Assert.Contains("filename=\"2.name\"", upload.Body);
        Assert.Contains("ENCRYPTED", upload.Body);
        Assert.DoesNotContain("name=\"key\"", upload.Body);
    }

    [Theory]
    [InlineData(307, "POST")]
    [InlineData(308, "POST")]
    [InlineData(303, "GET")]
    public async Task A_redirect_replays_the_whole_multipart_body_only_when_preserving_the_method(int status, string method)
    {
        var server = Server(request => request.Url.AbsolutePath switch
        {
            "/api/ciphers/c1/attachment/v2" => new Reply(200, """{"attachmentId":"a1","fileUploadType":0}"""),
            "/api/ciphers/c1/attachment/a1" => new Reply(status, Location: "/upload"),
            _ => null,
        });
        using var client = await SignedIn(server);
        await client.UploadAttachmentAsync("c1", "2.name", "2.key", Utf8("sample\r\nbytes"));

        var first = server.Requests[^2];
        var next = server.Requests[^1];
        var boundary = first.ContentType!.Split("boundary=")[1];
        Assert.EndsWith($"\r\n\r\nsample\r\nbytes\r\n--{boundary}--\r\n", first.Body);
        Assert.Equal(method, next.Method);
        Assert.Equal(method == "GET" ? "" : first.Body, next.Body);
        Assert.Equal(method == "GET" ? null : first.ContentType, next.ContentType);
    }

    [Theory]
    [InlineData(404)]
    [InlineData(405)]
    public async Task An_old_server_gets_the_legacy_attachment_request(int status)
    {
        var server = Server(request => request.Url.AbsolutePath.EndsWith("/attachment/v2", StringComparison.Ordinal)
            ? new Reply(status)
            : new Reply(200, """{"attachments":[{"id":"older"},{"id":"a2"}]}"""));
        using var client = await SignedIn(server);

        Assert.Equal("a2", await client.UploadAttachmentAsync("c1", "2.name", "2.key", Utf8("ENCRYPTED")));

        var upload = server.Requests[^1];
        Assert.Equal("/api/ciphers/c1/attachment", upload.Url.AbsolutePath);
        Assert.Contains("name=\"key\"\r\n\r\n2.key\r\n", upload.Body);
    }

    [Fact]
    public async Task A_file_name_cannot_shape_the_multipart_request()
    {
        var server = Server(_ => new Reply(200, """{"attachmentId":"a1","fileUploadType":0}"""));
        using var client = await SignedIn(server);

        await Assert.ThrowsAsync<ApiException>(() => client.UploadAttachmentAsync("c1", "a\"\r\nX: y", "2.key", [1]));

        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task A_download_link_on_the_own_server_keeps_the_access_headers()
    {
        var server = Server(request => request.Url.AbsolutePath == "/api/ciphers/c1/attachment/a1"
            ? new Reply(200, """{"url":"https://vault.example.org/attachments/c1/a1?token=t"}""")
            : new Reply(200, "FILE"));
        using var client = await SignedIn(server);

        Assert.Equal("FILE", Encoding.UTF8.GetString(await client.DownloadAttachmentAsync("c1", "a1", null)));

        Assert.Equal("cf-secret", server.Requests[^1].Header("CF-Access-Client-Secret"));
        Assert.Null(server.Requests[^1].Header("Authorization"));
    }

    [Fact]
    public async Task A_download_link_elsewhere_gets_no_headers_and_is_retried_on_the_own_server()
    {
        var server = Server(request => request.Url.Host switch
        {
            "vault.internal" => new Reply(502),
            _ when request.Url.AbsolutePath == "/warden/api/ciphers/c1/attachment/a1" =>
                new Reply(200, """{"url":"https://vault.internal/warden/attachments/c1/a1?token=t"}"""),
            _ => new Reply(200, "FILE"),
        });
        using var client = await SignedIn(server, "https://vault.example.org/warden");

        using var destination = new MemoryStream();
        await client.DownloadAttachmentAsync("c1", "a1", null, destination: destination);
        Assert.Equal("FILE", Encoding.UTF8.GetString(destination.ToArray()));

        Assert.Null(server.Requests[1].Header("CF-Access-Client-Secret"));
        Assert.Equal("https://vault.example.org/warden/attachments/c1/a1?token=t", server.Requests[2].Url.AbsoluteUri);
        Assert.Equal("cf-secret", server.Requests[2].Header("CF-Access-Client-Secret"));
    }

    [Fact]
    public async Task A_file_send_is_created_then_uploaded()
    {
        var server = Server(request => request.Url.AbsolutePath == "/api/sends/file/v2"
            ? new Reply(200, """
                {"url":"/x","fileUploadType":0,"sendResponse":{"id":"s1","accessId":"acc","type":1,"file":{"id":"f1","fileName":"2.n"}}}
                """)
            : null);
        using var client = await SignedIn(server);
        using var userKey = TestCrypto.Key();
        var sealedSend = new SendDraft("n", new SendContent.FileSend("n.txt", "secret"u8.ToArray()), Now.AddDays(1)).Seal(userKey);

        var send = await client.CreateSendAsync(sealedSend);

        Assert.Equal("s1", send.Id);
        Assert.Equal("/api/sends/s1/file/f1", server.Requests[^1].Url.AbsolutePath);
        Assert.DoesNotContain("secret", server.Requests[^1].Body);
    }

    [Fact]
    public async Task A_recipient_of_a_newer_server_exchanges_the_access_id_for_a_token()
    {
        var server = new FakeServer(request => request.Url.AbsolutePath switch
        {
            "/api/sends/access/acc" => new Reply(404),
            "/identity/connect/token" => new Reply(200, """{"access_token":"SEND-TOKEN","expires_in":300}"""),
            _ => new Reply(200, """{"id":"s1","type":0}"""),
        });
        using var client = new VaultClient(new ServerEnvironment.SelfHosted(new Uri("https://vault.example.org")), "d", null, server);

        Assert.Equal("s1", (await client.AccessSendAsync("acc", "HASH")).Id);

        Assert.Equal("send_access", server.Requests[1].Form["grant_type"]);
        Assert.Equal("acc", server.Requests[1].Form["send_id"]);
        Assert.Equal("HASH", server.Requests[1].Form["password_hash_b64"]);
        Assert.Equal("Bearer SEND-TOKEN", server.Requests[2].Header("Authorization"));
    }

    [Fact]
    public async Task An_old_server_without_that_grant_reports_the_old_routes_error()
    {
        var server = new FakeServer(request => request.Url.AbsolutePath == "/identity/connect/token"
            ? new Reply(400, """{"error":"unsupported_grant_type"}""")
            : new Reply(404));
        using var client = new VaultClient(new ServerEnvironment.SelfHosted(new Uri("https://vault.example.org")), "d", null, server);

        var error = await Assert.ThrowsAsync<ApiException>(() => client.AccessSendAsync("acc"));

        Assert.Equal(404, Assert.IsType<ApiError.Http>(error.Error).Status);
    }

    [Fact]
    public async Task Changing_the_master_password_sends_hashes_and_the_wrapped_key_only()
    {
        using var userKey = TestCrypto.Key();
        var change = MasterPasswordChange.Create(
            "u@example.com", "new password", new Crypto.KdfConfig.Pbkdf2(600_000), userKey, null);
        var server = Server(_ => null);
        using var client = await SignedIn(server);

        await client.ChangeMasterPasswordAsync("CURRENT", change, null);

        var request = Assert.Single(server.Requests);
        Assert.Equal("/api/accounts/password", request.Url.AbsolutePath);
        Assert.Equal("CURRENT", (string?)request.Json["masterPasswordHash"]);
        Assert.Equal(change.NewHash, (string?)request.Json["newMasterPasswordHash"]);
        Assert.DoesNotContain("new password", request.Body);
    }
}
