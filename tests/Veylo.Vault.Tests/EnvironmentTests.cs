using System.Text;

namespace Veylo.Vault.Tests;

/// <summary>Ported from upstream EnvironmentTests and, for the request headers, APIErrorLocalizedDescriptionTests.swift.</summary>
public class EnvironmentTests
{
    [Fact]
    public void Cloud_endpoints()
    {
        Assert.Equal("https://identity.bitwarden.com/", ServerEnvironment.Us.IdentityUrl.AbsoluteUri);
        Assert.Equal("https://api.bitwarden.eu/", ServerEnvironment.Eu.ApiUrl.AbsoluteUri);
    }

    [Theory]
    [InlineData("https://vault.home.arpa")]
    [InlineData("https://vault.home.arpa/")]
    [InlineData("https://example.com/vw")]
    public void Self_hosted_endpoints(string address)
    {
        var environment = new ServerEnvironment.SelfHosted(new Uri(address));
        var trimmed = address.TrimEnd('/');

        Assert.Equal(trimmed + "/api/", environment.ApiUrl.AbsoluteUri);
        Assert.Equal(trimmed + "/identity/", environment.IdentityUrl.AbsoluteUri);
    }

    [Fact]
    public void Custom_environment_derivation()
    {
        // Only a base: every service derives from it.
        var fromBase = new ServerEnvironment.Custom(new CustomUrls(Base: new Uri("https://vault.example.com/")));
        Assert.Equal("https://vault.example.com/api/", fromBase.ApiUrl.AbsoluteUri);
        Assert.Equal("https://vault.example.com/notifications/hub", fromBase.NotificationsUrl.AbsoluteUri);

        // Explicit overrides win; the rest still derive from the base.
        var split = new ServerEnvironment.Custom(new CustomUrls(
            Base: new Uri("https://vault.example.com"),
            Identity: new Uri("https://id.example.com"),
            Icons: new Uri("https://icons.example.com/")));
        Assert.Equal("https://id.example.com/", split.IdentityUrl.AbsoluteUri);
        Assert.Equal("https://vault.example.com/api/", split.ApiUrl.AbsoluteUri);
        Assert.Equal("https://icons.example.com/", split.IconsUrl?.AbsoluteUri);

        // No base: derive from the web vault, like the official clients.
        var webOnly = new ServerEnvironment.Custom(new CustomUrls(WebVault: new Uri("https://web.example.com")));
        Assert.Equal("https://web.example.com/identity/", webOnly.IdentityUrl.AbsoluteUri);
        Assert.False(new CustomUrls().IsUsable);
    }

    [Theory]
    [InlineData("""{"error":"invalid_grant","error_description":"New device verification required"}""", "NewDeviceVerificationRequired")]
    [InlineData("""{"HCaptcha_SiteKey":"abc"}""", "CaptchaRequired")]
    [InlineData("""{"error":"invalid_client_version"}""", "InvalidClientVersion")]
    [InlineData("""{"Error":"invalid_client_version","error_description":"Client version too old"}""", "InvalidClientVersion")]
    [InlineData("""{"error":"INVALID_CLIENT_VERSION"}""", "InvalidClientVersion")]
    public void Challenge_mapping(string body, string kind)
    {
        Assert.Equal(kind, ApiErrors.From(400, Encoding.UTF8.GetBytes(body)).GetType().Name);
    }

    [Fact]
    public void Two_factor_and_generic_challenges_keep_their_details()
    {
        Assert.Equal(new ApiError.TwoFactorRequired(["0", "1"]), ApiErrors.From(400, """{"TwoFactorProviders":[0,1]}"""u8.ToArray()));
        // A generic 400 stays an HTTP error; do not collapse it into the version case.
        Assert.Equal(
            new ApiError.Http(400, "invalid_username_or_password"),
            ApiErrors.From(400, """{"error":"invalid_grant","error_description":"invalid_username_or_password"}"""u8.ToArray()));
    }

    [Fact]
    public void Eu_token_request_advertises_v2_support()
    {
        using var client = new VaultClient(ServerEnvironment.Eu, "test");

        var request = client.CreateRequest(ServerEnvironment.Eu.IdentityUrl, "connect/token");

        Assert.Equal("https://identity.bitwarden.eu/connect/token", request.Url.AbsoluteUri);
        var version = Version.Parse(request.Header("Bitwarden-Client-Version")!);
        Assert.True(version >= new Version(2026, 10, 2));
        Assert.Equal("6", request.Header("Device-Type"));
        Assert.Equal("desktop", request.Header("Bitwarden-Client-Name"));
    }
}
