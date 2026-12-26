using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Veylo.Crypto;

namespace Veylo.Vault.Tests;

/// <summary>A whole sign-in against a fake server: legacy and V2 accounts, their failures, and single sign-on.</summary>
public class LoginTests
{
    private const string Email = "user@example.com";
    private const string Password = "correct horse battery staple";

    private static readonly KdfConfig s_kdf = new KdfConfig.Pbkdf2(600_000);
    private static readonly byte[] s_masterKey = Kdf.MasterKey(Password, Email, s_kdf);
    private static readonly string s_passwordHash = Kdf.MasterPasswordHash(s_masterKey, Password);
    private static readonly (string UserKey, JsonObject AccountKeys) s_v2 = LoadV2();

    private static VaultClient Client(FakeServer server) =>
        new(new ServerEnvironment.SelfHosted(new Uri("https://vault.example.org")), "device-1", handler: server);

    [Fact]
    public async Task A_legacy_account_signs_in_and_keeps_its_session()
    {
        using var userKey = SymmetricKeyPair.FromCombined(RandomKey());
        var server = Server(Token(userKey.Combined()));
        using var client = Client(server);

        var result = await client.LoginAsync("  USER@example.com ", Password);

        using (result.UserKey)
        {
            Assert.Equal(userKey, result.UserKey);
            Assert.Equal(s_kdf, result.Kdf);
            Assert.Null(result.Salt);
            Assert.Equal("refresh", result.RefreshToken);
        }

        Assert.Equal("access", client.CurrentAccessToken);
        var form = server.Requests[^1].Form;
        Assert.Equal(
            ["client_id", "deviceIdentifier", "deviceName", "deviceType", "grant_type", "password", "scope", "username"],
            form.Keys);
        Assert.Equal(Email, form["username"]);
        Assert.Equal(s_passwordHash, form["password"]);
        Assert.Equal("api offline_access", form["scope"]);
        Assert.Equal("device-1", form["deviceIdentifier"]);
        Assert.DoesNotContain(server.Requests, request => request.Body.Contains(Password, StringComparison.Ordinal));
        Assert.DoesNotContain("2.", result.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("refresh", result.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_two_step_code_and_an_emailed_code_are_sent()
    {
        var server = Server(Token(RandomKey()));
        using var client = Client(server);

        var result = await client.LoginAsync(Email, Password, new TwoFactorCode("0", "123456"), newDeviceOtp: "654321");

        result.UserKey.Dispose();
        var form = server.Requests[^1].Form;
        Assert.Equal("0", form["twoFactorProvider"]);
        Assert.Equal("123456", form["twoFactorToken"]);
        Assert.Equal("0", form["twoFactorRemember"]);
        Assert.Equal("654321", form["newDeviceOtp"]);
    }

    [Fact]
    public async Task A_v2_account_signs_in_once_its_keys_prove_themselves()
    {
        var server = Server(Token(Convert.FromBase64String(s_v2.UserKey), s_v2.AccountKeys));
        using var client = Client(server);

        var result = await client.LoginAsync(Email, Password);

        using (result.UserKey)
        {
            Assert.True(result.UserKey.IsV2);
            Assert.StartsWith("7.", EncString.Encrypt("x"u8, result.UserKey).ToString(), StringComparison.Ordinal);
        }

        Assert.Equal("access", client.CurrentAccessToken);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("state")]
    [InlineData("privateKey")]
    public async Task A_v2_account_with_keys_that_do_not_hold_is_not_signed_in(string fault)
    {
        var keys = (JsonObject)s_v2.AccountKeys.DeepClone();
        if (fault == "state")
        {
            keys["securityState"]!["securityVersion"] = 1;
        }

        var token = Token(Convert.FromBase64String(s_v2.UserKey), fault == "missing" ? null : keys);

        if (fault == "privateKey")
        {
            token["privateKey"] = "7.gw==";
        }

        var server = Server(token);
        using var client = Client(server);

        var error = await Assert.ThrowsAsync<ApiException>(() => client.LoginAsync(Email, Password));

        Assert.IsType<ApiError.AccountVerificationFailed>(error.Error);
        Assert.Null(client.CurrentAccessToken);
    }

    [Fact]
    public async Task An_answer_without_the_user_key_fails()
    {
        var token = Token(RandomKey());
        token.Remove("Key");
        using var client = Client(Server(token));

        var error = await Assert.ThrowsAsync<ApiException>(() => client.LoginAsync(Email, Password));

        Assert.IsType<ApiError.MissingUserKey>(error.Error);
    }

    [Fact]
    public async Task A_user_key_of_another_password_fails_as_a_crypto_error()
    {
        using var other = SymmetricKeyPair.FromCombined(RandomKey());
        var token = Token(RandomKey());
        token["Key"] = EncString.Wrap(RandomKey(), other).ToString();
        using var client = Client(Server(token));

        var error = await Assert.ThrowsAsync<ApiException>(() => client.LoginAsync(Email, Password));

        Assert.IsType<CryptoError.MacMismatch>(Assert.IsType<ApiError.Crypto>(error.Error).Error);
    }

    [Theory]
    [InlineData("""{"kdf":7,"kdfIterations":600000}""", "UnsupportedKdf")]
    [InlineData("""{"kdf":0,"kdfIterations":5000}""", "Crypto")]
    public async Task Key_settings_that_are_not_acceptable_stop_before_anything_is_sent(string prelogin, string kind)
    {
        var server = new FakeServer(_ => new(200, prelogin));
        using var client = Client(server);

        var error = await Assert.ThrowsAsync<ApiException>(() => client.LoginAsync(Email, Password));

        Assert.Equal(kind, error.Error.GetType().Name);
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task The_password_hint_is_returned_when_the_server_answers_with_it()
    {
        var server = new FakeServer(request => new(400, """{"message":"Your password hint is: a horse"}"""));
        using var client = Client(server);

        Assert.Equal("a horse", await client.RequestPasswordHintAsync(" User@Example.com "));

        var request = Assert.Single(server.Requests);
        Assert.Equal("https://vault.example.org/api/accounts/password-hint", request.Url.AbsoluteUri);
        Assert.Equal(Email, (string?)request.Json["email"]);
    }

    [Fact]
    public async Task A_hint_sent_by_email_returns_nothing_and_another_error_stays()
    {
        using var mailed = Client(new FakeServer(_ => new(200)));
        using var broken = Client(new FakeServer(_ => new(500, """{"message":"Mail is down"}""")));

        Assert.Null(await mailed.RequestPasswordHintAsync(Email));
        var error = await Assert.ThrowsAsync<ApiException>(() => broken.RequestPasswordHintAsync(Email));
        Assert.Equal(new ApiError.Http(500, "Mail is down"), error.Error);
    }

    [Fact]
    public async Task Single_sign_on_ends_with_the_master_password()
    {
        using var userKey = SymmetricKeyPair.FromCombined(RandomKey());
        using var stretched = SymmetricKeyPair.Stretched(s_masterKey);
        var access = Jwt($$"""{"email":"{{Email}}","sub":"user-id"}""");
        var server = new FakeServer(request => new(200, new JsonObject
        {
            ["access_token"] = access,
            ["refresh_token"] = "refresh",
            ["Key"] = EncString.Wrap(userKey.Combined(), stretched).ToString(),
            ["Kdf"] = 0,
            ["KdfIterations"] = 600_000,
        }.ToJsonString()));
        using var client = Client(server);
        var start = new SsoStart(new Uri("https://vault.example.org/identity/connect/authorize"), "state-1", "verifier-1");

        var session = await client.FinishSsoAsync(
            new Uri("bitwarden://sso-callback?code=code-1&state=state-1"), start, new TwoFactorCode("0", "123456"));

        var form = Assert.Single(server.Requests).Form;
        Assert.Equal("authorization_code", form["grant_type"]);
        Assert.Equal("code-1", form["code"]);
        Assert.Equal("verifier-1", form["code_verifier"]);
        Assert.Equal("bitwarden://sso-callback", form["redirect_uri"]);
        Assert.Equal("123456", form["twoFactorToken"]);
        Assert.Equal(Email, session.Email);
        Assert.Equal(s_kdf, session.Kdf);
        Assert.DoesNotContain("refresh", session.ToString(), StringComparison.Ordinal);
        using (var opened = VaultClient.UnlockSso(session, Password))
        {
            Assert.Equal(userKey, opened);
        }

        var wrong = Assert.Throws<ApiException>(() => VaultClient.UnlockSso(session, "wrong"));
        Assert.IsType<ApiError.WrongMasterPassword>(wrong.Error);
    }

    [Theory]
    [InlineData("""{"access_token":"not-a-token","Key":"2.a"}""", "UnexpectedResponse")]
    [InlineData("""{"access_token":"{jwt}"}""", "NoMasterPassword")]
    [InlineData("""{"access_token":"{jwt}","Key":"2.a","Kdf":1,"KdfIterations":1}""", "Crypto")]
    public async Task A_single_sign_on_answer_that_cannot_be_used_fails(string answer, string kind)
    {
        var body = answer.Replace("{jwt}", Jwt($$"""{"email":"{{Email}}"}"""), StringComparison.Ordinal);
        using var client = Client(new FakeServer(_ => new(200, body)));
        var start = new SsoStart(new Uri("https://vault.example.org/"), "s", "v");

        var error = await Assert.ThrowsAsync<ApiException>(
            () => client.FinishSsoAsync(new Uri("bitwarden://sso-callback?code=c&state=s"), start));

        Assert.Equal(kind, error.Error.GetType().Name);
    }

    private static byte[] RandomKey() => System.Security.Cryptography.RandomNumberGenerator.GetBytes(64);

    private static string Jwt(string claims) =>
        "e30." + System.Buffers.Text.Base64Url.EncodeToString(Encoding.UTF8.GetBytes(claims)) + ".sig";

    /// <summary>A token answer whose user key is wrapped under the password of these tests.</summary>
    private static JsonObject Token(byte[] userKey, JsonObject? accountKeys = null)
    {
        using var stretched = SymmetricKeyPair.Stretched(s_masterKey);
        var token = new JsonObject
        {
            ["access_token"] = "access",
            ["refresh_token"] = "refresh",
            ["expires_in"] = 3600,
            ["Key"] = EncString.Wrap(userKey, stretched).ToString(),
        };
        if (accountKeys is not null)
        {
            token["AccountKeys"] = accountKeys.DeepClone();
        }

        return token;
    }

    private static FakeServer Server(JsonObject token) => new(request =>
        request.Url.AbsolutePath.EndsWith("/prelogin/password", StringComparison.Ordinal)
            ? new(200, """{"kdf":0,"kdfIterations":600000}""")
            : new(200, token.ToJsonString()));

    private static (string, JsonObject) LoadV2()
    {
        using var stream = typeof(LoginTests).Assembly.GetManifestResourceStream("VaultV2.json")!;
        var root = JsonNode.Parse(stream)!.AsObject();
        return (root["userKey"]!.GetValue<string>(), root["accountKeys"]!.AsObject());
    }
}
