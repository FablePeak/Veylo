namespace Veylo.Vault.Tests;

/// <summary>
/// Ported from upstream TwoFactorTests. Two-step login as each server generation answers it: reply shapes are from
/// Vaultwarden 1.30.5 and 1.38.0 and Bitwarden's server, which put a token (and no nesting) in between.
/// </summary>
public class TwoFactorTests
{
    private readonly FakeServer _server = new(Answer);

    private VaultClient Client(string host) =>
        new(new ServerEnvironment.SelfHosted(new Uri($"https://{host}")), "test", handler: _server);

    private static string Call(Received request) =>
        $"{request.Method} {request.Url.AbsolutePath.Replace("/api/two-factor/", "")}";

    private IReadOnlyList<string> Calls => [.. _server.Requests.Select(Call)];

    private static Reply Answer(Received request)
    {
        var host = request.Url.Host;
        var nested = host.StartsWith("nested", StringComparison.Ordinal);
        return Call(request) switch
        {
            "POST get-authenticator" when nested => new(200,
                """{"authenticator":{"enabled":true,"key":"NEWKEY"},"userVerificationToken":"proof"}"""),
            "POST get-authenticator" when host.StartsWith("tokenflat", StringComparison.Ordinal) => new(200,
                """{"enabled":false,"key":"MIDKEY","userVerificationToken":"proof","object":"twoFactorAuthenticator"}"""),
            "POST get-authenticator" when host.StartsWith("empty", StringComparison.Ordinal) => new(200, "{}"),
            "POST get-authenticator" => new(200, """{"Enabled":false,"Key":"OLDKEY","Object":"twoFactorAuthenticator"}"""),
            "POST get-email" when nested => new(200,
                """{"email":{"enabled":true,"email":"usagi@example.com"},"userVerificationToken":"proof"}"""),
            "POST get-email" => new(200, """{"Email":null,"Enabled":false,"Object":"twoFactorEmail"}"""),
            "POST get-webauthn" when nested => new(200, """{"webAuthn":{"enabled":true,"keys":[]},"userVerificationToken":"proof"}"""),
            "PUT disable" when nested => new(404, """{"error":{"code":404,"description":"The requested resource could not be found."}}"""),
            "PUT disable" when host.StartsWith("refused", StringComparison.Ordinal) => new(400, """{"message":"Invalid password"}"""),
            _ => new(200),
        };
    }

    private static Dictionary<string, string> Fields(Received request) =>
        request.Json.ToDictionary(field => field.Key, field => field.Value!.ToString());

    [Theory]
    [InlineData("flat-setup.test", "OLDKEY", false, null)]
    [InlineData("tokenflat-setup.test", "MIDKEY", false, "proof")]
    [InlineData("nested-setup.test", "NEWKEY", true, "proof")]
    public async Task Authenticator_setup(string host, string key, bool enabled, string? token)
    {
        using var client = Client(host);
        var setup = await client.AuthenticatorSetupAsync("hash");
        Assert.Equal((key, enabled, token), (setup.Key, setup.Enabled, setup.VerificationToken));

        await client.EnableAuthenticatorAsync(setup, "123456", "hash");

        Assert.Equal("PUT authenticator", Calls[^1]);
        var expected = new Dictionary<string, string> { ["key"] = key, ["token"] = "123456", ["masterPasswordHash"] = "hash" };
        if (token is not null)
        {
            expected["userVerificationToken"] = token;
        }

        Assert.Equal(expected, Fields(_server.Requests[^1]));
    }

    [Theory]
    [InlineData("flat-email.test", null)]
    [InlineData("nested-email.test", "proof")]
    public async Task Email_setup(string host, string? token)
    {
        using var client = Client(host);

        await client.SendTwoFactorEmailAsync("usagi@example.com", "hash");
        await client.EnableEmailTwoFactorAsync("usagi@example.com", "123456", "hash");

        // A fresh token for each step: the first can run out while the email is on its way.
        Assert.Equal(["POST get-email", "POST send-email", "POST get-email", "PUT email"], Calls);
        var expected = new Dictionary<string, string> { ["email"] = "usagi@example.com", ["masterPasswordHash"] = "hash" };
        if (token is not null)
        {
            expected["userVerificationToken"] = token;
        }

        Assert.Equal(expected, Fields(_server.Requests[1]));
        expected["token"] = "123456";
        Assert.Equal(expected, Fields(_server.Requests[3]));
    }

    /// <summary>Never an empty setup key on screen.</summary>
    [Fact]
    public async Task Missing_key_is_an_error()
    {
        using var client = Client("empty.test");

        await Assert.ThrowsAsync<ApiException>(() => client.AuthenticatorSetupAsync("hash"));
    }

    [Fact]
    public async Task Disable_on_older_servers()
    {
        using var client = Client("flat-off.test");

        await client.DisableTwoFactorAsync(0, "hash");

        Assert.Equal(["PUT disable"], Calls);
        var body = _server.Requests[0].Json;
        Assert.Equal(0, body["type"]!.GetValue<int>());
        Assert.Equal("hash", body["masterPasswordHash"]!.GetValue<string>());
    }

    [Theory]
    [InlineData(0, "authenticator", "authenticator")]
    [InlineData(1, "email", "email")]
    [InlineData(7, "webauthn", "webauthn/all")]
    public async Task Disable_on_newer_servers(int type, string name, string path)
    {
        using var client = Client($"nested-off{type}.test");

        await client.DisableTwoFactorAsync(type, "hash");

        Assert.Equal(["PUT disable", $"POST get-{name}", $"DELETE {path}"], Calls);
        var expected = new Dictionary<string, string> { ["userVerificationToken"] = "proof" };
        if (type == 0)
        {
            expected["key"] = "NEWKEY";
        }

        Assert.Equal(expected, Fields(_server.Requests[^1]));
    }

    /// <summary>Only a missing endpoint leads to the newer one; a refusal is shown as it is.</summary>
    [Fact]
    public async Task Refused_disable_is_not_retried()
    {
        using var client = Client("refused.test");

        var error = await Assert.ThrowsAsync<ApiException>(() => client.DisableTwoFactorAsync(0, "wrong"));

        Assert.Equal(new ApiError.Http(400, "Invalid password"), error.Error);
        Assert.Single(_server.Requests);
    }

    [Fact]
    public void Expired_verification_is_recognized()
    {
        Assert.True(new ApiError.Http(400, "Failed to decode verification token: Token has expired").IsExpiredVerification);
        Assert.False(new ApiError.Http(400, "Invalid TOTP code!").IsExpiredVerification);
    }
}
