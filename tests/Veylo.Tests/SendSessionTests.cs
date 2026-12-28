using System.Text;
using System.Text.Json.Nodes;
using Veylo.Crypto;
using Veylo.Sessions;
using Veylo.Vault;
using Veylo.Vault.Tests;

namespace Veylo.Tests;

/// <summary>What a session asks the server for its Sends, and what stays when the answer does not come.</summary>
public sealed class SendSessionTests : IDisposable
{
    private static readonly byte[] s_material = [.. Enumerable.Repeat((byte)7, 16)];

    private readonly TemporaryFolder _folder = new();
    private readonly MemorySecretStore _secrets = new();
    private readonly ManualTime _time = new();
    private readonly SavedAccount _account = TestAccounts.Saved();
    private readonly AccountStore _store;
    private readonly List<JsonObject> _sends = [];

    private Func<Received, int?> _refuse = static _ => null;

    public SendSessionTests()
    {
        _store = new AccountStore(_folder.Path, _secrets, new FakeProtector());
        _store.Save(_account);
        _sends.Add(Stored("s1", new SendDraft("Door", new SendContent.TextSend("made-up", false), TestCrypto.Now.AddDays(1))));
    }

    public void Dispose() => _folder.Dispose();

    private static JsonObject Stored(string id, SendDraft draft)
    {
        var send = JsonNode.Parse(draft.Seal(TestCrypto.Key(), s_material, SendAuthType.None).Body)!.AsObject();
        send["id"] = id;
        send["accessId"] = id + "-access";
        send["accessCount"] = 0;
        if (draft.Content is SendContent.FileSend)
        {
            send["file"] = new JsonObject { ["id"] = "f1", ["fileName"] = send["file"]!["fileName"]!.DeepClone() };
        }

        return send;
    }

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
            var payload = SampleVault.Payload(
                TestCrypto.Key(), [], sends: new JsonArray([.. _sends.Select(send => send.DeepClone())]));
            return new Reply(200, Encoding.UTF8.GetString(payload));
        }

        if (path.EndsWith("/access/file/f1", StringComparison.Ordinal))
        {
            return new Reply(200, """{"url":"/api/sends/s1/f1?t=token"}""");
        }

        return request.Method == "POST" && path.EndsWith("/sends", StringComparison.Ordinal)
            ? new Reply(200, """{"id":"s2","accessId":"s2-access","type":0}""")
            : new Reply(200, "{}");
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

    private static SendDraft Draft(string name = "Gate") =>
        new(name, new SendContent.TextSend("made-up-code", true), TestCrypto.Now.AddDays(7));

    [Fact]
    public void A_new_send_is_posted_sealed_and_its_link_holds_the_key() => UiThread.Run(async () =>
    {
        var (session, server) = await Resumed();

        var link = await session.CreateSendAsync(Draft());

        var request = server.Requests[0];
        Assert.Equal(("POST", "/api/sends"), (request.Method, request.Url.AbsolutePath));
        Assert.DoesNotContain("made-up-code", request.Body);
        Assert.DoesNotContain("Gate", request.Body);
        Assert.False((bool)request.Json["disabled"]!);
        Assert.Equal(SendAuthType.None, (int)request.Json["authType"]!);
        Assert.StartsWith("https://vault.example.test/#/send/s2-access/", link!.AbsoluteUri);
        await session.DisposeAsync();
    });

    [Fact]
    public void A_link_is_not_lost_when_the_sync_after_creating_fails() => UiThread.Run(async () =>
    {
        var (session, _) = await Resumed();
        _refuse = request => request.Url.AbsolutePath.EndsWith("/sync", StringComparison.Ordinal) ? 500 : null;

        var link = await session.CreateSendAsync(Draft());

        Assert.NotNull(link);
        Assert.Equal(SyncProblem.Failed, session.Problem);
        await session.DisposeAsync();
    });

    [Fact]
    public void An_edit_leaves_a_blank_password_alone_and_removes_it_only_when_asked() => UiThread.Run(async () =>
    {
        var (session, server) = await Resumed();
        var send = Assert.Single(session.Sends);

        await session.UpdateSendAsync(send, Draft() with { Disabled = true }, removePassword: false);

        var request = server.Requests[0];
        Assert.Equal(("PUT", "/api/sends/s1"), (request.Method, request.Url.AbsolutePath));
        Assert.False(request.Json.AsObject().ContainsKey("password"));
        Assert.True((bool)request.Json["disabled"]!);
        Assert.DoesNotContain(server.Requests, r => r.Url.AbsolutePath.EndsWith("/remove-password", StringComparison.Ordinal));
        server.Requests.Clear();

        await session.UpdateSendAsync(send, Draft(), removePassword: true);

        Assert.Equal(("PUT", "/api/sends/s1/remove-password"), (server.Requests[1].Method, server.Requests[1].Url.AbsolutePath));
        await session.DisposeAsync();
    });

    [Fact]
    public void A_deleted_send_leaves_the_list_even_when_the_sync_fails() => UiThread.Run(async () =>
    {
        var (session, server) = await Resumed();
        _refuse = request => request.Url.AbsolutePath.EndsWith("/sync", StringComparison.Ordinal) ? 500 : null;

        await session.DeleteSendAsync("s1");

        Assert.Equal(("DELETE", "/api/sends/s1"), (server.Requests[0].Method, server.Requests[0].Url.AbsolutePath));
        Assert.Empty(session.Sends);
        await session.DisposeAsync();
    });

    /// <summary>The fake answers in text, so the file itself cannot come back: the request for it is what counts.</summary>
    [Fact]
    public void A_self_hosted_file_is_asked_for_by_the_sends_own_id_with_the_password_hashed() => UiThread.Run(async () =>
    {
        _sends.Add(Stored("s3", new SendDraft("Map", new SendContent.FileSend("map.txt", [1]), TestCrypto.Now.AddDays(1))));
        var (session, server) = await Resumed();
        var send = session.Sends.Single(s => s.Kind == SendKind.File);

        await Assert.ThrowsAnyAsync<Exception>(() => session.OpenSendFileAsync(send, "made-up-passphrase"));

        var request = server.Requests[0];
        Assert.Equal("/api/sends/s3/access/file/f1", request.Url.AbsolutePath);
        Assert.Equal(SendCrypto.PasswordHash("made-up-passphrase", s_material), (string?)request.Json["password"]);
        Assert.DoesNotContain("made-up-passphrase", request.Body);
        await session.DisposeAsync();
    });

    [Fact]
    public void A_delete_the_server_refuses_keeps_the_send() => UiThread.Run(async () =>
    {
        var (session, _) = await Resumed();
        _refuse = request => request.Method == "DELETE" ? 400 : null;

        await Assert.ThrowsAsync<ApiException>(() => session.DeleteSendAsync("s1"));

        Assert.Single(session.Sends);
        await session.DisposeAsync();
    });
}
