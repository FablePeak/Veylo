using System.Text;
using System.Text.Json.Nodes;
using Veylo.Crypto;
using Veylo.Sessions;
using Veylo.Vault;
using Veylo.Vault.Tests;

namespace Veylo.Tests;

public sealed class AccountSessionTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private readonly MemorySecretStore _secrets = new();
    private readonly ManualTime _time = new();
    private readonly List<JsonObject> _ciphers = [];
    private readonly AccountStore _store;
    private readonly SavedAccount _account = TestAccounts.Saved();

    private string _revision = "1";
    private string? _date;

    /// <summary>Returns the status to fail a request with, or null to answer it.</summary>
    private Func<Received, int?> _refuse = static _ => null;

    public AccountSessionTests()
    {
        _store = new AccountStore(_folder.Path, _secrets, new FakeProtector());
        _store.Save(_account);
        _ciphers.Add(SampleVault.Login(TestCrypto.Key(), "c1", "Mail"));
    }

    public void Dispose() => _folder.Dispose();

    private byte[] Payload() => SampleVault.Payload(TestCrypto.Key(), _ciphers.Select(cipher => (JsonObject)cipher.DeepClone()));

    private Reply Answer(Received request)
    {
        if (_refuse(request) is { } status)
        {
            return new Reply(status, """{"message":"refused"}""");
        }

        var path = request.Url.AbsolutePath;
        if (path.EndsWith("/connect/token", StringComparison.Ordinal))
        {
            return new Reply(200, """{"access_token":"ACCESS","refresh_token":"ROTATED","expires_in":3600}""");
        }

        if (path.EndsWith("/accounts/revision-date", StringComparison.Ordinal))
        {
            return new Reply(200, _revision, Date: _date);
        }

        if (path.EndsWith("/sync", StringComparison.Ordinal))
        {
            return new Reply(200, Encoding.UTF8.GetString(Payload()));
        }

        if (path.EndsWith("/details", StringComparison.Ordinal))
        {
            var id = path.Split('/')[^2];
            return new Reply(200, _ciphers.Single(cipher => (string?)cipher["id"] == id).ToJsonString());
        }

        return new Reply(200, "{}");
    }

    private (AccountSession Session, FakeServer Server) Open(SocketConnector? socket = null, SavedAccount? account = null)
    {
        var server = new FakeServer(Answer);
        var services = new SessionServices
        {
            Store = _store,
            MakeClient = (environment, headers) =>
                new VaultClient(environment, "device", headers.ToDictionary(header => header.Name, header => header.Value), server, time: _time),
            MakeSocket = socket is null ? null : (_, _, _) => socket,
            Time = _time,
        };
        return (new AccountSession(account ?? _account, TestCrypto.Key(), services), server);
    }

    private async Task<(AccountSession Session, FakeServer Server)> Resumed(SocketConnector? socket = null)
    {
        await _store.SetRefreshTokenAsync("REFRESH", _account.Id, TestCrypto.Key());
        var (session, server) = Open(socket);
        await session.ResumeAsync();
        return (session, server);
    }

    private static string[] Paths(FakeServer server, int from = 0) =>
        [.. server.Requests.Skip(from).Select(request => request.Url.AbsolutePath)];

    [Fact]
    public void The_saved_vault_opens_without_a_network() => UiThread.Run(async () =>
    {
        Assert.True(_store.SaveCache(Payload(), _account.Id, TestCrypto.Key()));
        var (session, server) = Open();

        session.OpenCache();

        Assert.Equal("Mail", Assert.Single(session.Items).Name);
        Assert.Empty(server.Requests);
        await session.DisposeAsync();
    });

    [Fact]
    public void The_session_tells_how_its_server_clock_differs_until_a_later_check_agrees() => UiThread.Run(async () =>
    {
        var (session, _) = await Resumed();
        Assert.Null(session.Clock);

        _date = _time.GetUtcNow().AddSeconds(52).ToString("R");
        await session.RefreshAsync();
        Assert.True(session.Clock!.IsOff);

        _date = _time.GetUtcNow().ToString("R");
        await session.RefreshAsync();
        Assert.False(session.Clock!.IsOff);
        await session.DisposeAsync();
    });

    [Fact]
    public void Resuming_syncs_saves_the_payload_and_keeps_the_rotated_token() => UiThread.Run(async () =>
    {
        var (session, _) = await Resumed();

        Assert.Equal("Mail", Assert.Single(session.Items).Name);
        Assert.Equal(SyncProblem.None, session.Problem);
        Assert.Equal(TestCrypto.Now, session.LastSynced);
        Assert.Equal(Payload(), _store.LoadCache(_account.Id, TestCrypto.Key()));
        Assert.Equal("ROTATED", await _store.RefreshTokenAsync(_account.Id, TestCrypto.Key()));
        await session.DisposeAsync();
    });

    [Fact]
    public void A_sync_asked_for_just_after_unlocking_waits_for_the_connection() => UiThread.Run(async () =>
    {
        await _store.SetRefreshTokenAsync("REFRESH", _account.Id, TestCrypto.Key());
        var (session, server) = Open();
        var token = new TaskCompletionSource();
        server.Hold = request => request.Url.AbsolutePath.EndsWith("/connect/token", StringComparison.Ordinal) ? token.Task : Task.CompletedTask;

        var resume = session.ResumeAsync();
        var refresh = session.RefreshAsync();
        Assert.False(refresh.IsCompleted);
        Assert.Equal(SyncProblem.None, session.Problem);
        token.SetResult();
        await refresh;
        await resume;

        Assert.Equal("Mail", Assert.Single(session.Items).Name);
        Assert.Single(Paths(server), path => path.EndsWith("/connect/token", StringComparison.Ordinal));
        Assert.All(
            server.Requests.Where(request => request.Url.AbsolutePath.EndsWith("/sync", StringComparison.Ordinal)),
            request => Assert.Equal("Bearer ACCESS", request.Header("Authorization")));
        await session.DisposeAsync();
    });

    [Fact]
    public void A_sync_asked_for_just_after_unlocking_fails_when_the_connection_does() => UiThread.Run(async () =>
    {
        await _store.SetRefreshTokenAsync("REFRESH", _account.Id, TestCrypto.Key());
        _refuse = static _ => 503;
        var (session, server) = Open();
        var token = new TaskCompletionSource();
        server.Hold = _ => token.Task;

        var resume = session.ResumeAsync();
        var refresh = session.RefreshAsync();
        token.SetResult();
        await Assert.ThrowsAsync<ApiException>(() => refresh);
        await resume;
        Assert.Equal(SyncProblem.Failed, session.Problem);
        Assert.DoesNotContain(Paths(server), path => path.EndsWith("/sync", StringComparison.Ordinal));
        await session.DisposeAsync();
    });

    [Fact]
    public void Without_a_saved_sign_in_the_account_asks_to_sign_in_again() => UiThread.Run(async () =>
    {
        var (session, server) = Open();
        await session.ResumeAsync();
        Assert.Equal(SyncProblem.SignInExpired, session.Problem);
        Assert.Empty(server.Requests);
        await session.DisposeAsync();
    });

    [Fact]
    public void Reconnecting_does_not_wait_for_a_connection_with_the_old_settings() => UiThread.Run(async () =>
    {
        await _store.SetRefreshTokenAsync("REFRESH", _account.Id, TestCrypto.Key());
        var (session, server) = Open();
        var stuck = new TaskCompletionSource();
        server.Hold = _ => stuck.Task;
        var first = session.ResumeAsync();
        while (server.Requests.Count == 0) await Task.Yield();

        server.Hold = null;
        await session.ReconnectAsync();
        Assert.Equal("Mail", Assert.Single(session.Items).Name);
        Assert.Equal(SyncProblem.None, session.Problem);

        stuck.SetResult();
        await Record.ExceptionAsync(() => first);
        await session.DisposeAsync();
    });

    [Fact]
    public void A_sync_that_brings_nothing_new_leaves_the_items_and_the_file() => UiThread.Run(async () =>
    {
        var (session, _) = await Resumed();
        var items = session.Items;
        var file = Path.Combine(_folder.Path, "Accounts", _account.Id, "vault.json");
        var saved = File.ReadAllBytes(file);
        _refuse = request => request.Url.AbsolutePath.EndsWith("/sync", StringComparison.Ordinal) ? 500 : null;
        await Assert.ThrowsAsync<ApiException>(() => session.RefreshAsync());
        _refuse = static _ => null;

        await session.RefreshAsync();

        Assert.Same(items, session.Items);
        Assert.Equal(saved, File.ReadAllBytes(file));
        Assert.Equal(SyncProblem.None, session.Problem);

        _ciphers.Add(SampleVault.Login(TestCrypto.Key(), "c2", "News"));
        await session.RefreshAsync();
        Assert.Equal(["Mail", "News"], session.Items.Select(item => item.Name));
        Assert.Equal(Payload(), _store.LoadCache(_account.Id, TestCrypto.Key()));
        await session.DisposeAsync();
    });

    [Fact]
    public void A_vault_that_could_not_be_saved_is_saved_by_the_next_sync() => UiThread.Run(async () =>
    {
        _store.SaveCache(Payload(), _account.Id, TestCrypto.Key());
        var (session, _) = await Resumed();
        var file = Path.Combine(_folder.Path, "Accounts", _account.Id, "vault.json");
        _ciphers.Add(SampleVault.Login(TestCrypto.Key(), "c2", "News"));
        using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await session.RefreshAsync();
        }

        Assert.Equal(2, session.Items.Count);
        Assert.NotEqual(Payload(), _store.LoadCache(_account.Id, TestCrypto.Key()));

        await session.RefreshAsync();

        Assert.Equal(Payload(), _store.LoadCache(_account.Id, TestCrypto.Key()));
        await session.DisposeAsync();
    });

    [Fact]
    public void An_expired_sign_in_keeps_the_saved_vault() => UiThread.Run(async () =>
    {
        _store.SaveCache(Payload(), _account.Id, TestCrypto.Key());
        await _store.SetRefreshTokenAsync("REFRESH", _account.Id, TestCrypto.Key());
        _refuse = static _ => 401;
        var (session, _) = Open();
        session.OpenCache();

        await session.ResumeAsync();

        Assert.Equal(SyncProblem.SignInExpired, session.Problem);
        Assert.Single(session.Items);
        await session.DisposeAsync();
    });

    [Fact]
    public void One_expired_account_does_not_block_another() => UiThread.Run(async () =>
    {
        var other = TestAccounts.Saved("other@example.com");
        _store.Save(other);
        var (first, _) = await Resumed();
        var (second, secondServer) = Open(account: other);
        await _store.SetRefreshTokenAsync("REFRESH", other.Id, TestCrypto.Key());
        await second.ResumeAsync();
        var requests = secondServer.Requests.Count;
        _refuse = request => request.Headers.ContainsKey("Authorization") && request.Url.AbsolutePath.EndsWith("/sync", StringComparison.Ordinal)
            && _revision == "1" ? 401 : null;

        await Assert.ThrowsAsync<ApiException>(() => SyncBatch.RunAsync([first, second], session => session.RefreshAsync()));

        Assert.Equal(SyncProblem.SignInExpired, first.Problem);
        Assert.Contains("/api/sync", Paths(secondServer, requests));
        await first.DisposeAsync();
        await second.DisposeAsync();
    });

    [Fact]
    public void Only_the_named_items_are_fetched() => UiThread.Run(async () =>
    {
        var (session, server) = await Resumed();
        var kept = session.Items[0];
        _ciphers.Add(SampleVault.Login(TestCrypto.Key(), "c2", "New", "another password"));
        var requests = server.Requests.Count;

        await session.ReloadAsync(["c2"]);

        Assert.Equal(["/api/accounts/revision-date", "/api/ciphers/c2/details"], Paths(server, requests));
        Assert.Equal(["Mail", "New"], session.Items.Select(item => item.Name));
        Assert.Equal(kept, session.Items[0]);
        await session.ReloadAsync([], ["c1"]);
        Assert.Equal("c2", Assert.Single(session.Items).Id);
        Assert.Equal("c2", Assert.Single(VaultDecoder.Decode(_store.LoadCache(_account.Id, TestCrypto.Key())!, TestCrypto.Key()).Items).Id);
        await session.DisposeAsync();
    });

    [Fact]
    public void More_than_twenty_items_are_a_full_sync() => UiThread.Run(async () =>
    {
        var (session, server) = await Resumed();
        var requests = server.Requests.Count;

        await session.ReloadAsync([.. Enumerable.Range(0, 21).Select(index => $"c{index}")]);

        Assert.Equal(["/api/accounts/revision-date", "/api/sync"], Paths(server, requests));
        await session.DisposeAsync();
    });

    [Fact]
    public void Changes_are_gathered_for_800_milliseconds() => UiThread.Run(async () =>
    {
        var (session, server) = await Resumed();
        _ciphers.Add(SampleVault.Login(TestCrypto.Key(), "c2", "Second"));
        _ciphers.Add(SampleVault.Login(TestCrypto.Key(), "c3", "Third"));
        var requests = server.Requests.Count;

        session.Received([new LiveChange.Item("c2")]);
        _time.Advance(TimeSpan.FromMilliseconds(500));
        session.Received([new LiveChange.Item("c3")]);
        _time.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal(requests, server.Requests.Count);
        _time.Advance(TimeSpan.FromMilliseconds(300));
        await session.Pending;

        Assert.Equal(
            ["/api/accounts/revision-date", "/api/ciphers/c2/details", "/api/ciphers/c3/details"],
            Paths(server, requests).Order(StringComparer.Ordinal));
        Assert.Equal(3, session.Items.Count);
        await session.DisposeAsync();
    });

    /// <summary>Lets the periodic timer fire, and waits for the check it schedules.</summary>
    private async Task TickAsync(AccountSession session)
    {
        var before = session.Pending;
        _time.Advance(TimeSpan.FromSeconds(300));
        // The timer posts to the thread of the session, so the work starts a moment later.
        while (session.Pending == before)
        {
            await Task.Yield();
        }

        _time.Advance(TimeSpan.FromMilliseconds(800));
        await session.Pending;
    }

    [Fact]
    public void The_timer_syncs_only_when_the_revision_moved() => UiThread.Run(async () =>
    {
        var (session, server) = await Resumed();
        var requests = server.Requests.Count;

        await TickAsync(session);
        Assert.Equal(["/api/accounts/revision-date"], Paths(server, requests));

        _revision = "2";
        requests = server.Requests.Count;
        await TickAsync(session);
        Assert.Contains("/api/sync", Paths(server, requests));
        await session.DisposeAsync();
    });

    [Fact]
    public void A_refused_access_token_is_renewed_and_the_work_tried_once_more() => UiThread.Run(async () =>
    {
        var (session, server) = await Resumed();
        var refusals = 1;
        _refuse = request => request.Url.AbsolutePath.EndsWith("/revision-date", StringComparison.Ordinal) && refusals-- > 0 ? 401 : null;
        var requests = server.Requests.Count;

        session.ScheduleSync();
        _time.Advance(TimeSpan.FromMilliseconds(800));
        await session.Pending;

        Assert.Equal(["/api/accounts/revision-date", "/identity/connect/token", "/api/accounts/revision-date"], Paths(server, requests));
        Assert.Equal(SyncProblem.None, session.Problem);
        await session.DisposeAsync();
    });

    [Fact]
    public void A_server_that_keeps_refusing_is_tried_only_once_more() => UiThread.Run(async () =>
    {
        var (session, server) = await Resumed();
        _refuse = request => request.Url.AbsolutePath.EndsWith("/revision-date", StringComparison.Ordinal) ? 401 : null;
        var requests = server.Requests.Count;

        session.ScheduleSync();
        _time.Advance(TimeSpan.FromMilliseconds(800));
        await session.Pending;

        Assert.Equal(3, server.Requests.Count - requests);
        Assert.Equal(SyncProblem.SignInExpired, session.Problem);
        await session.DisposeAsync();
    });

    [Fact]
    public void A_change_the_hub_reports_is_fetched() => UiThread.Run(async () =>
    {
        var socket = new FakeSocket().Acknowledging();
        var (session, _) = await Resumed((_, _) => Task.FromResult<System.Net.WebSockets.WebSocket>(socket));
        _ciphers.Add(SampleVault.Login(TestCrypto.Key(), "c2", "From elsewhere"));
        await socket.SentAsync(); // The handshake.
        var before = session.Pending;

        socket.Deliver([0x02, 0x91, 0x06]);
        socket.Deliver(Notification("c2"));
        // The notification is read on another thread, then posted to the thread of the session.
        while (session.Pending == before)
        {
            await Task.Yield();
        }

        _time.Advance(TimeSpan.FromMilliseconds(800));
        await session.Pending;
        Assert.Equal(["Mail", "From elsewhere"], session.Items.Select(item => item.Name).OrderDescending(StringComparer.Ordinal));
        await session.DisposeAsync();
    });

    /// <summary><c>[1, {}, nil, "ReceiveMessage", [{Type: 0, Payload: {Id}}]]</c></summary>
    private static byte[] Notification(string id)
    {
        static byte[] Text(string text) => [(byte)(0xa0 | text.Length), .. Encoding.UTF8.GetBytes(text)];
        byte[] body =
        [
            0x95, 0x01, 0x80, 0xc0, .. Text("ReceiveMessage"), 0x91,
            0x82, .. Text("Type"), 0x00, .. Text("Payload"), 0x81, .. Text("Id"), .. Text(id),
        ];
        return [(byte)body.Length, .. body];
    }

    [Fact]
    public void A_v2_account_is_not_saved_unless_it_proves_its_keys() => UiThread.Run(async () =>
    {
        byte[] bytes =
        [
            0xA5, 1, 4, 2, 0x50, .. Enumerable.Repeat((byte)7, 16),
            3, 0x3A, 0, 1, 0x11, 0x79, 4, 0x84, 3, 4, 5, 6, 0x20, 0x58, 32, .. Enumerable.Repeat((byte)9, 32), 1,
        ];
        await _store.SetRefreshTokenAsync("REFRESH", _account.Id, SymmetricKeyPair.FromCombined(bytes));
        var server = new FakeServer(Answer);
        var session = new AccountSession(_account, SymmetricKeyPair.FromCombined(bytes), new SessionServices
        {
            Store = _store,
            MakeClient = (environment, _) => new VaultClient(environment, "device", handler: server),
            Time = _time,
        });

        await session.ResumeAsync();

        Assert.Equal(SyncProblem.Failed, session.Problem);
        Assert.Null(_store.LoadCache(_account.Id, TestCrypto.Key()));
        Assert.Empty(session.Items);
        await session.DisposeAsync();
    });

    [Fact]
    public void A_change_is_sent_and_only_that_item_is_fetched() => UiThread.Run(async () =>
    {
        var (session, server) = await Resumed();
        var requests = server.Requests.Count;

        await session.UpdateAsync("c1", new CipherEdit { Name = "Renamed" });

        Assert.Equal(["/api/ciphers/c1", "/api/accounts/revision-date", "/api/ciphers/c1/details"], Paths(server, requests));
        await session.DisposeAsync();
    });

    [Fact]
    public void A_batch_with_an_item_that_cannot_be_written_sends_nothing() => UiThread.Run(async () =>
    {
        _ciphers.Add(new JsonObject { ["id"] = "future", ["type"] = 99, ["name"] = "2.a|b|c" });
        var (session, server) = await Resumed();
        var requests = server.Requests.Count;

        await Assert.ThrowsAsync<CompatibilityException>(() => session.TrashAsync(["c1", "future"]));
        await Assert.ThrowsAsync<SessionException>(() => session.TrashAsync(["c1", "missing"]));

        Assert.Equal(requests, server.Requests.Count);
        await session.DisposeAsync();
    });

    [Fact]
    public void Without_a_connection_nothing_is_written() => UiThread.Run(async () =>
    {
        _store.SaveCache(Payload(), _account.Id, TestCrypto.Key());
        var (session, server) = Open();
        session.OpenCache();

        var error = await Assert.ThrowsAsync<SessionException>(() => session.TrashAsync("c1"));

        Assert.Equal(SessionError.Offline, error.Error);
        Assert.Empty(server.Requests);
        await session.DisposeAsync();
    });

    [Fact]
    public void A_closed_session_holds_nothing_and_does_nothing() => UiThread.Run(async () =>
    {
        var (session, server) = await Resumed();
        var requests = server.Requests.Count;

        await session.DisposeAsync();
        session.ScheduleSync();
        _time.Advance(TimeSpan.FromSeconds(600));

        Assert.Empty(session.Items);
        Assert.Equal(requests, server.Requests.Count);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.RefreshAsync());
    });
}
