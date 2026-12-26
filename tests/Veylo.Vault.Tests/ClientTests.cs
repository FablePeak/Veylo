using System.Text;

namespace Veylo.Vault.Tests;

/// <summary>Headers, redirects, plain HTTP, form encoding, refresh and single sign-on, against a fake server.</summary>
public class ClientTests
{
    private static readonly Dictionary<string, string> Extra = new() { ["CF-Access-Client-Secret"] = "cf-secret" };

    private static VaultClient Client(FakeServer server, string address = "https://vault.example.org", bool extra = true) =>
        new(new ServerEnvironment.SelfHosted(new Uri(address)), "device-1", extra ? Extra : null, server);

    private static async Task<ApiError> Failure(Func<Task> call) => (await Assert.ThrowsAsync<ApiException>(call)).Error;

    [Fact]
    public async Task Extra_headers_go_with_every_request_to_the_own_server()
    {
        var server = new FakeServer(_ => new(200, "1700000000000\n"));
        using var client = Client(server);

        Assert.Equal("1700000000000", await client.RevisionDateAsync());

        var request = Assert.Single(server.Requests);
        Assert.Equal("https://vault.example.org/api/accounts/revision-date", request.Url.AbsoluteUri);
        Assert.Equal("cf-secret", request.Header("CF-Access-Client-Secret"));
        Assert.Null(request.Header("Authorization"));
    }

    [Theory]
    [InlineData(302)]
    [InlineData(307)]
    public async Task Extra_headers_and_the_token_do_not_follow_a_redirect_to_another_host(int status)
    {
        var server = new FakeServer(request => request.Url.Host switch
        {
            "vault.example.org" when request.Url.AbsolutePath.EndsWith("connect/token", StringComparison.Ordinal) =>
                new(200, """{"access_token":"ACCESS","expires_in":1}"""),
            "vault.example.org" => new(status, Location: "https://elsewhere.example.net/sync"),
            _ => new(200, "payload"),
        });
        using var client = Client(server);
        client.Restore("REFRESH");
        await client.RefreshAccessTokenAsync();

        Assert.Equal("payload", Encoding.UTF8.GetString(await client.SyncDataAsync()));

        var redirected = server.Requests[^1];
        Assert.Equal("elsewhere.example.net", redirected.Url.Host);
        Assert.Null(redirected.Header("CF-Access-Client-Secret"));
        Assert.Null(redirected.Header("Authorization"));
        Assert.Equal("Bearer ACCESS", server.Requests[^2].Header("Authorization"));
    }

    [Fact]
    public async Task A_redirect_on_the_same_server_keeps_the_headers()
    {
        var server = new FakeServer(request => request.Url.AbsolutePath == "/api/config"
            ? new(302, Location: "/api/config2")
            : new(200, "{}"));
        using var client = Client(server);

        await client.ConfigAsync();

        Assert.Equal("cf-secret", server.Requests[^1].Header("CF-Access-Client-Secret"));
        Assert.Equal("/api/config2", server.Requests[^1].Url.AbsolutePath);
    }

    [Theory]
    [InlineData(307, "https://elsewhere.example.net/identity/connect/token")]
    [InlineData(308, "https://elsewhere.example.net/identity/connect/token")]
    [InlineData(302, "http://vault.example.org/identity/connect/token")]
    public async Task Credentials_are_never_resent_to_another_host_or_over_plain_http(int status, string location)
    {
        var server = new FakeServer(_ => new(status, Location: location));
        using var client = Client(server);
        client.Restore("REFRESH");

        var error = await Failure(() => client.RefreshAccessTokenAsync());

        Assert.Equal(status, Assert.IsType<ApiError.Http>(error).Status);
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task A_redirected_form_post_becomes_a_get_without_its_body()
    {
        var server = new FakeServer(request => request.Url.Host == "vault.example.org"
            ? new(302, Location: "https://login.example.net/")
            : new(200, "<html>"));
        using var client = Client(server);
        client.Restore("REFRESH");

        Assert.IsType<ApiError.UnexpectedResponse>(await Failure(() => client.RefreshAccessTokenAsync()));

        Assert.Equal(("GET", ""), (server.Requests[^1].Method, server.Requests[^1].Body));
    }

    [Theory]
    [InlineData("http://vault.example.com")]
    [InlineData("http://8.8.8.8")]
    [InlineData("http://[2001:4860:4860::8888]")]
    public async Task Public_plain_http_is_refused_before_anything_is_sent(string address)
    {
        var server = new FakeServer(_ => new(200, "{}"));
        using var client = Client(server, address);

        Assert.IsType<ApiError.InsecureServerUrl>(await Failure(() => client.ConfigAsync()));

        Assert.Empty(server.Requests);
    }

    [Theory]
    [InlineData("http://localhost:8080")]
    [InlineData("http://vaultwarden")]
    [InlineData("http://vault.home.arpa")]
    [InlineData("http://nas.local")]
    [InlineData("http://192.168.1.10")]
    [InlineData("http://172.31.255.1")]
    [InlineData("http://10.0.0.1")]
    [InlineData("http://[::1]")]
    [InlineData("http://[fd00::2]")]
    public async Task The_local_network_may_use_plain_http(string address)
    {
        var server = new FakeServer(_ => new(200, "{}"));
        using var client = Client(server, address);

        await client.ConfigAsync();

        Assert.Single(server.Requests);
    }

    [Theory]
    [InlineData("vault.example.com", "https://vault.example.com/")]
    [InlineData(" https://vault.example.com/vw// ", "https://vault.example.com/vw")]
    [InlineData("http://192.168.1.10:8080", "http://192.168.1.10:8080/")]
    [InlineData("", null)]
    [InlineData("https:/", null)]
    [InlineData("ftp://example.com", null)]
    public void Addresses_are_read_as_typed(string text, string? expected)
    {
        Assert.Equal(expected, ServerAddress.Parse(text)?.AbsoluteUri);
    }

    [Fact]
    public void Form_fields_leave_only_the_unreserved_characters_as_they_are()
    {
        var body = Encoding.UTF8.GetString(VaultClient.FormBody(
            [new("username", "a+b@example.com"), new("password", "aZ09-._~ !*'();:@&=$,/?#[]%é密")]));

        Assert.Equal(
            "password=aZ09-._~%20%21%2A%27%28%29%3B%3A%40%26%3D%24%2C%2F%3F%23%5B%5D%25%C3%A9%E5%AF%86&username=a%2Bb%40example.com",
            body);
    }

    [Fact]
    public async Task Refreshing_keeps_the_rotated_token()
    {
        var server = new FakeServer(_ => new(200, """{"access_token":"a","refresh_token":"second","expires_in":1}"""));
        using var client = Client(server);
        client.Restore("first");

        Assert.Equal("second", await client.RefreshAccessTokenAsync());
        await client.RefreshAccessTokenAsync();

        Assert.Equal("a", client.CurrentAccessToken);
        Assert.Equal("first", server.Requests[0].Form["refresh_token"]);
        Assert.Equal("second", server.Requests[1].Form["refresh_token"]);
        Assert.Equal("desktop", server.Requests[0].Form["client_id"]);
    }

    [Fact]
    public async Task Refreshing_without_a_session_is_a_401_and_sends_nothing()
    {
        var server = new FakeServer(_ => new(200));
        using var client = Client(server);

        Assert.Equal(new ApiError.Http(401, null), await Failure(() => client.RefreshAccessTokenAsync()));

        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task No_answer_carries_the_systems_reason()
    {
        var server = new FakeServer(_ => throw new HttpRequestException("No such host is known."));
        using var client = Client(server);

        Assert.Equal(new ApiError.Http(-1, "No such host is known."), await Failure(() => client.ConfigAsync()));
    }

    [Fact]
    public async Task Cancelling_is_not_an_api_error()
    {
        var server = new FakeServer(_ => new(200, "{}"));
        using var client = Client(server);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.ConfigAsync(cancel.Token));
    }

    [Fact]
    public void A_handler_that_follows_redirects_is_refused()
    {
        using var handler = new SocketsHttpHandler();

        Assert.Throws<ArgumentException>(() => new VaultClient(ServerEnvironment.Us, "test", handler: handler));
    }

    [Fact]
    public void A_header_that_cannot_be_sent_is_refused_without_quoting_its_value()
    {
        var error = Assert.Throws<ArgumentException>(() => new VaultClient(
            ServerEnvironment.Us, "test", new Dictionary<string, string> { ["X-Token"] = "secret\r\nInjected: 1" }));

        Assert.DoesNotContain("secret", error.Message);
        Assert.Equal(
            new Dictionary<string, string> { ["X-A"] = "2" },
            Connection.Headers([new(" X-A ", "1"), new("x-a", "2"), new("  ", "3")]));
    }

    [Fact]
    public async Task Sso_builds_the_authorize_address_with_pkce_and_checks_the_state()
    {
        var server = new FakeServer(_ => new(200, """{"Token":"sso+token"}"""));
        using var client = Client(server);

        var start = await client.BeginSsoAsync("my org+1");

        Assert.Equal("/identity/sso/prevalidate?domainHint=my%20org%2B1", server.Requests[0].Url.PathAndQuery);
        Assert.Equal("/identity/connect/authorize", start.AuthorizeUrl.AbsolutePath);
        var query = VaultClient.QueryItems(start.AuthorizeUrl).ToDictionary(item => item.Name, item => item.Value);
        Assert.Equal("desktop", query["client_id"]);
        Assert.Equal("bitwarden://sso-callback", query["redirect_uri"]);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("api offline_access", query["scope"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal("query", query["response_mode"]);
        Assert.Equal("my org+1", query["domain_hint"]);
        Assert.Equal("sso+token", query["ssoToken"]);
        Assert.Equal(start.State, query["state"]);
        Assert.Equal(Tokens.Challenge(start.Verifier), query["code_challenge"]);
        Assert.Equal(86, start.Verifier.Length);
        Assert.DoesNotContain(start.Verifier, start.ToString());
        Assert.DoesNotContain("sso", start.ToString().Replace("/identity/connect/authorize", ""), StringComparison.Ordinal);

        // Windows delivers the callback with a "/" added.
        var callback = new Uri($"bitwarden://sso-callback/?code=a%2Bb&state={start.State}");
        Assert.Equal("a+b", VaultClient.AuthorizationCode(callback, start));

        var forged = Assert.Throws<ApiException>(
            () => VaultClient.AuthorizationCode(new Uri("bitwarden://sso-callback?code=x&state=nope"), start));
        Assert.IsType<ApiError.SsoStateMismatch>(forged.Error);
        var cancelled = Assert.Throws<ApiException>(() => VaultClient.AuthorizationCode(
            new Uri($"bitwarden://sso-callback?error=access_denied&state={start.State}"), start));
        Assert.Equal(new ApiError.SsoRejected("access_denied"), cancelled.Error);
    }

    [Fact]
    public void A_pkce_challenge_is_the_base64url_hash_of_the_verifier()
    {
        // RFC 7636, appendix B.
        Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", Tokens.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));
    }

    [Fact]
    public void A_token_claim_is_read_without_trusting_anything_else()
    {
        // {"alg":"none"} . {"email":"usagi@example.com","sub":"u1","n":1}
        var jwt = "eyJhbGciOiJub25lIn0.eyJlbWFpbCI6InVzYWdpQGV4YW1wbGUuY29tIiwic3ViIjoidTEiLCJuIjoxfQ.";

        Assert.Equal("usagi@example.com", Tokens.Claim("email", jwt));
        Assert.Null(Tokens.Claim("n", jwt));
        Assert.Null(Tokens.Claim("email", "nothing"));
        Assert.Null(Tokens.Claim("email", "a.!!!.c"));
    }
}
