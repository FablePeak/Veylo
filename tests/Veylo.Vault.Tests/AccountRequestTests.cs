using System.Text.Json;
using System.Text.Json.Nodes;
using Veylo.Crypto;

namespace Veylo.Vault.Tests;

/// <summary>Every account and administration request: its method, path and exact body.</summary>
public sealed class AccountRequestTests
{
    private Func<Received, Reply> _answer = _ => new Reply(200, "{}");
    private readonly FakeServer _server;
    private readonly VaultClient _client;

    public AccountRequestTests()
    {
        _server = new FakeServer(request => _answer(request));
        _client = new VaultClient(TestAccounts.Server, "device-1", null, _server);
    }

    private Received Sent => _server.Requests[^1];

    private void Expect(string method, string path, string? body = null)
    {
        Assert.Equal(method, Sent.Method);
        Assert.Equal(path, Sent.Url.PathAndQuery);
        if (body is null)
        {
            Assert.Equal("", Sent.Body);
        }
        else
        {
            var expected = JsonNode.Parse(body);
            Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(Sent.Body)), Sent.Body);
        }
    }

    private void Answer(string body) => _answer = _ => new Reply(200, body);

    [Fact]
    public async Task Devices()
    {
        Answer("""{"data":[{"id":"d1","name":"firefox","type":10,"identifier":"other","creationDate":"2026-01-02T00:00:00Z"},{"id":"d2","name":"here","type":6,"identifier":"device-1"}]}""");

        var devices = await _client.DevicesAsync();

        Expect("GET", "/api/devices");
        Assert.Equal(["d2", "d1"], devices.Select(device => device.Id));
        Assert.True(devices[0].IsCurrent);
    }

    [Fact]
    public async Task Signing_out_everywhere()
    {
        await _client.DeauthorizeSessionsAsync("HASH");

        Expect("POST", "/api/accounts/security-stamp", """{"masterPasswordHash":"HASH"}""");
    }

    [Fact]
    public async Task Changing_the_key_settings()
    {
        var change = new MasterPasswordChange("usagi@example.com", new KdfConfig.Argon2Id(3, 64, 4), "usagi@example.com", "NEW", "2.key");

        await _client.ChangeKdfAsync("CURRENT", change);

        Expect("POST", "/api/accounts/kdf", """
            {"masterPasswordHash":"CURRENT",
             "kdf":1,"kdfIterations":3,"kdfMemory":64,"kdfParallelism":4,
             "authenticationData":{"salt":"usagi@example.com","kdf":{"kdf":1,"kdfIterations":3,"kdfMemory":64,"kdfParallelism":4},"masterPasswordAuthenticationHash":"NEW"},
             "unlockData":{"salt":"usagi@example.com","kdf":{"kdf":1,"kdfIterations":3,"kdfMemory":64,"kdfParallelism":4},"masterKeyWrappedUserKey":"2.key"},
             "newMasterPasswordHash":"NEW","key":"2.key"}
            """);
    }

    [Fact]
    public async Task Pbkdf2_settings_match_at_the_root_and_in_both_nested_objects()
    {
        var change = new MasterPasswordChange("qa@example.org", new KdfConfig.Pbkdf2(600_000), "qa@example.org", "NEW", "2.key");
        await _client.ChangeKdfAsync("CURRENT", change);

        var body = JsonNode.Parse(Sent.Body)!;
        var expected = JsonNode.Parse("""{"kdf":0,"kdfIterations":600000,"kdfMemory":null,"kdfParallelism":null}""")!;
        foreach (var (name, value) in expected.AsObject())
        {
            Assert.True(body.AsObject().ContainsKey(name));
            Assert.True(JsonNode.DeepEquals(value, body[name]));
        }
        Assert.True(JsonNode.DeepEquals(expected, body["authenticationData"]!["kdf"]));
        Assert.True(JsonNode.DeepEquals(expected, body["unlockData"]!["kdf"]));

        await _client.ChangeMasterPasswordAsync("CURRENT", change, null);
        Assert.False(JsonNode.Parse(Sent.Body)!.AsObject().ContainsKey("kdf"));
    }

    [Fact]
    public async Task A_users_public_key()
    {
        Answer("""{"publicKey":"QUJD"}""");

        Assert.Equal("QUJD", await _client.PublicKeyAsync("u 1"));
        Expect("GET", "/api/users/u%201/public-key");
    }

    /// <summary>Bitwarden says "not approved" from the start; only the date of the answer tells that there was one.</summary>
    [Theory]
    [InlineData("""{"id":"r1","requestApproved":false,"responseDate":null,"key":null}""", null, null)]
    [InlineData("""{"id":"r1","requestApproved":null}""", null, null)]
    [InlineData("""{"id":"r1","requestApproved":false,"responseDate":"2026-12-28T09:54:00Z"}""", false, null)]
    [InlineData("""{"id":"r1","requestApproved":true,"responseDate":"2026-12-28T09:54:00Z","key":"4.wrapped"}""", true, "4.wrapped")]
    [InlineData("""{"id":"r1","requestApproved":true,"key":"4.wrapped"}""", true, "4.wrapped")]
    public async Task A_request_waits_until_it_was_answered(string answer, bool? approved, string? key)
    {
        Answer(answer);
        Assert.Equal((approved, key), await _client.SignInResponseAsync("r1", "code"));
    }

    [Fact]
    public async Task Sign_in_requests()
    {
        Answer("""{"data":[{"id":"r1","publicKey":"QUJD","requestDeviceType":"Android","requestIpAddress":"10.0.0.2","creationDate":"2026-12-26T00:00:00Z"},{"id":"r2"}]}""");

        var request = Assert.Single(await _client.PendingSignInsAsync());
        Expect("GET", "/api/auth-requests/pending");
        Assert.Equal(("r1", "Android", "10.0.0.2"), (request.Id, request.DeviceType, request.IpAddress));

        await _client.AnswerSignInAsync("r1", "4.wrapped", approve: true);
        Expect("PUT", "/api/auth-requests/r1",
            """{"deviceIdentifier":"device-1","key":"4.wrapped","masterPasswordHash":null,"requestApproved":true}""");

        await _client.AnswerSignInAsync("r1", null, approve: false);
        Expect("PUT", "/api/auth-requests/r1",
            """{"deviceIdentifier":"device-1","key":"","masterPasswordHash":null,"requestApproved":false}""");
    }

    [Theory]
    [InlineData(false, "trusted")]
    [InlineData(true, "granted")]
    public async Task Emergency_contacts(bool granted, string path)
    {
        Answer("""{"data":[{"id":"e1","status":3,"type":1,"waitTimeDays":2,"granteeId":"u2","email":"a@b.test","name":"Ann"}]}""");

        var contact = Assert.Single(await _client.EmergencyContactsAsync(granted));

        Expect("GET", "/api/emergency-access/" + path);
        Assert.Equal((EmergencyStatus.RecoveryInitiated, true, 2, "u2"), (contact.Status, contact.Takeover, contact.WaitDays, contact.UserId));
    }

    [Fact]
    public async Task Inviting_and_accepting()
    {
        await _client.InviteEmergencyContactAsync("a@b.test", takeover: true, waitDays: 7);
        Expect("POST", "/api/emergency-access/invite", """{"email":"a@b.test","type":1,"waitTimeDays":7}""");

        await _client.AcceptEmergencyInviteAsync("e1", "tok");
        Expect("POST", "/api/emergency-access/e1/accept", """{"token":"tok"}""");
    }

    [Theory]
    [InlineData("initiate", "POST", "/api/emergency-access/e1/initiate")]
    [InlineData("approve", "POST", "/api/emergency-access/e1/approve")]
    [InlineData("reject", "POST", "/api/emergency-access/e1/reject")]
    [InlineData("reinvite", "POST", "/api/emergency-access/e1/reinvite")]
    [InlineData("delete", "DELETE", "/api/emergency-access/e1")]
    public async Task Emergency_actions(string action, string method, string path)
    {
        await _client.EmergencyAccessAsync(action, "e1");

        Expect(method, path);
    }

    [Fact]
    public async Task Confirming_a_contact_sends_the_wrapped_key()
    {
        await _client.EmergencyAccessAsync("confirm", "e1", "4.wrapped");

        Expect("POST", "/api/emergency-access/e1/confirm", """{"key":"4.wrapped"}""");
    }

    [Fact]
    public async Task Using_emergency_access()
    {
        Answer("""{"ciphers":[{"id":"c1"}],"keyEncrypted":"4.theirs"}""");
        var (ciphers, key) = await _client.EmergencyViewAsync("e1");
        Expect("POST", "/api/emergency-access/e1/view");
        Assert.Equal("4.theirs", key);
        Assert.Equal("c1", JsonNode.Parse(ciphers)![0]!["id"]!.GetValue<string>());

        Answer("""{"kdf":1,"kdfIterations":4,"kdfMemory":32,"kdfParallelism":2,"keyEncrypted":"4.theirs"}""");
        var (kdf, wrapped) = await _client.EmergencyTakeoverAsync("e1");
        Expect("POST", "/api/emergency-access/e1/takeover");
        Assert.Equal((new KdfConfig.Argon2Id(4, 32, 2), "4.theirs"), (kdf, wrapped));

        Answer("{}");
        await _client.EmergencySetPasswordAsync("e1", new MasterPasswordChange("a@b.test", kdf, "a@b.test", "NEW", "2.key"));
        Expect("POST", "/api/emergency-access/e1/password", """{"newMasterPasswordHash":"NEW","key":"2.key"}""");
    }

    [Fact]
    public async Task Equivalent_domains()
    {
        Answer("""{"equivalentDomains":[["a.test","b.test"]],"globalEquivalentDomains":[{"type":3,"domains":["c.test","d.test"],"excluded":true}]}""");

        var rules = await _client.DomainRulesAsync();
        Expect("GET", "/api/settings/domains");
        Assert.Equal([3], rules.ExcludedBuiltInTypes);

        // A group of one site is not sent.
        await _client.SaveDomainRulesAsync(rules with { Custom = [.. rules.Custom, ["alone.test"]] });
        Expect("PUT", "/api/settings/domains",
            """{"equivalentDomains":[["a.test","b.test"]],"excludedGlobalEquivalentDomains":[3]}""");
    }

    [Fact]
    public async Task Event_logs()
    {
        Answer("""{"data":[{"type":1000,"date":"2026-12-25T10:00:00Z","actingUserId":"u1"},{"type":1}]}""");

        var events = await _client.OrganizationEventsAsync("o1", TestCrypto.Now.AddDays(-7), TestCrypto.Now);

        Assert.Equal(1000, Assert.Single(events).Type);
        Assert.Equal("GET", Sent.Method);
        Assert.StartsWith("/api/organizations/o1/events?start=2026-12-19T12%3A30%3A15", Sent.Url.PathAndQuery);
        Assert.Contains("&end=2026-12-26T12%3A30%3A15", Sent.Url.PathAndQuery);

        Answer("""{"data":[{"id":"m1","userId":"u1","name":"Ann","email":"a@b.test"}]}""");
        var names = await _client.OrganizationMembersAsync("o1");
        Assert.StartsWith("/api/organizations/o1/users", Sent.Url.PathAndQuery);
        Assert.Equal("Ann", names["u1"]);
    }

    [Fact]
    public async Task Two_step_providers_and_the_recovery_code()
    {
        Answer("""{"data":[{"type":0,"enabled":true},{"type":1,"enabled":false}]}""");
        var providers = await _client.TwoFactorProvidersAsync();
        Expect("GET", "/api/two-factor");
        Assert.True(providers[0]);
        Assert.False(providers[1]);

        Answer("""{"code":"AAAA BBBB"}""");
        Assert.Equal("AAAA BBBB", await _client.TwoFactorRecoveryCodeAsync("HASH"));
        Expect("POST", "/api/two-factor/get-recover", """{"masterPasswordHash":"HASH"}""");
    }

    [Fact]
    public async Task Leaving_an_organization_and_setting_collections()
    {
        await _client.LeaveOrganizationAsync("o1");
        Expect("POST", "/api/organizations/o1/leave");

        await _client.SetCollectionsAsync("c1", ["x", "y"]);
        Assert.Equal(("PUT", "/api/ciphers/c1/collections_v2"), (Sent.Method, Sent.Url.AbsolutePath));
        Assert.Equal(["x", "y"], JsonNode.Parse(Sent.Body)!["collectionIds"]!.AsArray().Select(id => id!.GetValue<string>()));
    }
}
