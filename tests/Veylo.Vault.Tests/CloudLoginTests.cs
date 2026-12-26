using System.Text;
using Veylo.Crypto;

namespace Veylo.Vault.Tests;

/// <summary>
/// Upstream CloudLoginTests.swift: the token request is checked without sending credentials anywhere. The expected
/// password hashes are upstream's, made there with Python's hashlib and argon2-cffi.
/// </summary>
public class CloudLoginTests
{
    private const string Password = " Páss +密碼! ";

    private static readonly Uri Hosted = new("https://vault.example.org");

    [Theory]
    [InlineData(" User+Test@example.com ")]
    [InlineData(" User+Test1@example.com ")]
    [InlineData(" User+Test12@example.com ")]
    public Task Self_hosted_email_encoding(string email) =>
        CheckLogin(email, "hosted", new ServerEnvironment.SelfHosted(Hosted));

    [Theory]
    [InlineData("enabled", false)]
    [InlineData("disabled", false)]
    [InlineData("missing", false)]
    [InlineData("offline", false)]
    [InlineData("sameEmail", false)]
    [InlineData("legacy", false)]
    [InlineData("argon", false)]
    [InlineData("fallback", false)]
    [InlineData("enabled", true)]
    [InlineData("disabled", true)]
    [InlineData("missing", true)]
    [InlineData("offline", true)]
    [InlineData("sameEmail", true)]
    [InlineData("legacy", true)]
    [InlineData("argon", true)]
    [InlineData("fallback", true)]
    public Task Cloud_prelogin(string mode, bool eu) =>
        CheckLogin(" User+Test@example.com ", mode, eu ? ServerEnvironment.Eu : ServerEnvironment.Us);

    [Fact]
    public Task Custom_keeps_self_hosted_login() =>
        CheckLogin(" User+Test@example.com ", "hosted", new ServerEnvironment.Custom(new CustomUrls(Hosted)));

    [Fact]
    public void Legacy_email_and_modern_salt()
    {
        const string email = " User+Test@example.com ";
        var legacy = Prelogin("""{"kdf":0,"kdfIterations":600000}""");
        Assert.Null(legacy.Salt);
        Assert.Null(Prelogin("""{"Kdf":0,"KdfIterations":600000,"Salt":null}""").Salt);
        var master = Kdf.MasterKey(Password, email, legacy.Config(), legacy.Salt);
        Assert.Equal("TFXC3PaNsMu1II8ZkpHSki4vQRau84O7cCx20Fq/6Yg=", Kdf.MasterPasswordHash(master, Password));

        var modern = Prelogin(
            """{"kdfSettings":{"kdfType":1,"iterations":3,"memory":64,"parallelism":4},"salt":"CaseSensitiveABcd1234"}""");
        Assert.Equal(new KdfConfig.Argon2Id(3, 64, 4), modern.Config());
        Assert.Equal("CaseSensitiveABcd1234", modern.Salt);
        Assert.Throws<CryptoException>(
            () => Kdf.MasterKey(Password, email, new KdfConfig.Pbkdf2(1), modern.Salt));
    }

    /// <summary>
    /// The unlock half of upstream's passwordChangeKeepsAccountSalt. The change of the password itself belongs to a
    /// later phase.
    /// </summary>
    [Fact]
    public void An_sso_session_unlocks_with_the_account_salt()
    {
        const string salt = "CaseSensitiveABcd1234";
        const string email = "user+test@example.com";
        var config = new KdfConfig.Pbkdf2(600_000);
        using var key = SymmetricKeyPair.FromCombined([.. Enumerable.Range(0, 64).Select(i => (byte)i)]);
        var master = Kdf.MasterKey(Password, email, config, salt);
        using var stretched = SymmetricKeyPair.Stretched(master);
        var session = new SsoSession(email, config, salt, EncString.Wrap(key.Combined(), stretched).ToString(), null);

        Assert.Equal("PsYl0rHQFCMfhw1NfyxjgCpVD/l9jCfQCATqaQhE/BA=", Kdf.MasterPasswordHash(master, Password));
        using var opened = VaultClient.UnlockSso(session, Password);
        Assert.Equal(key, opened);
    }

    private static PreloginResponse Prelogin(string json) =>
        WireObject.Parse(Encoding.UTF8.GetBytes(json), PreloginResponse.Read);

    private static async Task CheckLogin(string email, string mode, ServerEnvironment environment)
    {
        var expected = email.Trim().ToLowerInvariant();
        var server = new FakeServer(request => Identity(request, mode, expected));
        using var client = new VaultClient(environment, "fixture", handler: server);

        var challenge = await Assert.ThrowsAsync<ApiException>(() => client.LoginAsync(email, Password));
        Assert.Equal(new ApiError.TwoFactorRequired(["0"]), challenge.Error);

        var approved = await client.LoginWithApprovedRequestAsync(email, "approved", "fixture");
        if (mode == "argon")
        {
            Assert.Equal(new KdfConfig.Argon2Id(6, 32, 4), approved.Kdf);
        }

        Assert.Equal(
            mode switch
            {
                "hosted" => "CaseSensitiveABcd1234",
                "enabled" => "casesensitiveabcd1234",
                _ => null,
            },
            approved.Salt);

        // The configuration is asked only where its flag can change the salt.
        var configRequests = server.Requests.Count(request => request.Url.AbsolutePath.EndsWith("/config", StringComparison.Ordinal));
        // Twice where it can: once for each of the two sign-ins above.
        Assert.Equal(mode is "enabled" or "disabled" or "missing" or "offline" ? 2 : 0, configRequests);
    }

    private static Reply Identity(Received request, string mode, string expected)
    {
        var url = request.Url;
        var path = url.AbsolutePath;
        var clientName = request.Header("Bitwarden-Client-Name");
        var hosted = url.Host == Hosted.Host;
        if (mode == "fallback" && path.EndsWith("/accounts/prelogin/password", StringComparison.Ordinal))
        {
            Assert.Equal("veylo", clientName);
            return new(404, "{}");
        }

        if (mode == "fallback" && path == "/accounts/prelogin")
        {
            Assert.Equal("veylo", clientName);
            return url.Host.StartsWith("identity.", StringComparison.Ordinal)
                ? new(405, """{"kdf":0,"kdfIterations":600000}""")
                : new(200, """{"kdf":0,"kdfIterations":600000}""");
        }

        if (path == "/config")
        {
            return new(mode == "offline" ? 503 : 200, mode switch
            {
                "enabled" => """{"featureStates":{"pm-27060-password-prelogin-from-sdk":true,"other":42}}""",
                "disabled" => """{"featureStates":{"pm-27060-password-prelogin-from-sdk":false}}""",
                _ => "{}",
            });
        }

        Assert.NotEqual("/api/config", path); // a self-hosted sign-in asks for no cloud flags
        if (path.EndsWith("/accounts/prelogin/password", StringComparison.Ordinal))
        {
            if (hosted)
            {
                Assert.Equal("desktop", clientName);
            }

            if ((string?)request.Json["email"] != expected)
            {
                return new(400, "{}");
            }

            return new(200, mode switch
            {
                // Upstream issue 321: the answer for "desktop" has the wrong settings.
                "argon" => clientName == "veylo"
                    ? """{"kdfSettings":{"kdfType":1,"iterations":6,"memory":32,"parallelism":4},"salt":"user+test@example.com"}"""
                    : """{"kdf":0,"kdfIterations":600000}""",
                "sameEmail" => """{"kdf":0,"kdfIterations":600000,"salt":" User+Test@Example.COM "}""",
                "legacy" => """{"kdf":0,"kdfIterations":600000,"salt":null}""",
                _ => """{"Kdf":0,"KdfIterations":600000,"Salt":"CaseSensitiveABcd1234"}""",
            });
        }

        var form = request.Form;
        Assert.Equal("desktop", clientName);
        Assert.Equal("desktop", form["client_id"]);
        Assert.Equal("6", form["deviceType"]);
        Assert.Equal("veylo", form["deviceName"]);
        var hash = mode switch
        {
            "argon" => "nvDF+pgt7ds6scRJPiJqf8iYxdSGbYgZ9wQ16iZPRys=",
            "enabled" => "asmDxCXTKG4UOlbA8f2t+Nburs07VqcBeA2LSJ6QLjQ=",
            "hosted" => "PsYl0rHQFCMfhw1NfyxjgCpVD/l9jCfQCATqaQhE/BA=",
            _ => "TFXC3PaNsMu1II8ZkpHSki4vQRau84O7cCx20Fq/6Yg=",
        };
        var header = request.Header("Auth-Email");
        var validHeader = hosted ? header is not null && DecodeUnpadded(header) == expected : header is null;
        var valid = path.EndsWith("/connect/token", StringComparison.Ordinal) && validHeader && form["username"] == expected;
        if (valid && form.GetValueOrDefault("authRequest") == "approved")
        {
            return new(200, """{"access_token":"fixture","expires_in":3600,"key":"protected"}""");
        }

        return valid && form["password"] == hash
            ? new(400, """{"TwoFactorProviders":[0]}""")
            : new(400, """{"error":"invalid_grant","error_description":"invalid_username_or_password"}""");
    }

    /// <summary>Restores the padding without the decoder under test.</summary>
    private static string DecodeUnpadded(string value)
    {
        var base64 = value.Replace('-', '+').Replace('_', '/');
        base64 += new string('=', (4 - (base64.Length % 4)) % 4);
        return Encoding.UTF8.GetString(Convert.FromBase64String(base64));
    }
}
