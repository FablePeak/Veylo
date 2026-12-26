namespace Veylo.Vault.Tests;

/// <summary>
/// Upstream PwnedPasswordsTests. Its live call to api.pwnedpasswords.com is replaced by a fake server: the default
/// test run makes no network call.
/// </summary>
public class PwnedPasswordsTests
{
    [Fact]
    public void Parses_and_ignores_padding()
    {
        var counts = PwnedPasswords.Parse("0018A45C4D1DEF81644B54AB7F969B88D65:10\r\n00D4F6E8FA6EECAD2A3AA415EEC418D38EC:0\n");

        Assert.Equal([KeyValuePair.Create("0018A45C4D1DEF81644B54AB7F969B88D65", 10)], counts);
    }

    [Fact]
    public async Task A_breached_password_is_counted_and_only_a_prefix_is_sent()
    {
        // SHA-1("password") is 5BAA61E4C9B93F3F0682250B6CF8331B7EE68FD8.
        var server = new FakeServer(request => new Reply(
            200, request.Url.AbsolutePath.EndsWith("/5BAA6", StringComparison.Ordinal)
                ? "1E4C9B93F3F0682250B6CF8331B7EE68FD8:3861493\r\n"
                : "0018A45C4D1DEF81644B54AB7F969B88D65:0\r\n"));

        var result = await PwnedPasswords.CheckAsync(["password", "password", "not-in-any-list"], server);

        Assert.Equal(3_861_493, result["password"]);
        Assert.Equal(0, result["not-in-any-list"]);
        Assert.Equal(2, server.Requests.Count);
        Assert.All(server.Requests, request =>
        {
            Assert.Equal("GET", request.Method);
            Assert.Equal("api.pwnedpasswords.com", request.Url.Host);
            Assert.Matches("^/range/[0-9A-F]{5}$", request.Url.AbsolutePath);
            Assert.Equal("true", request.Header("Add-Padding"));
            Assert.Equal("", request.Body);
        });
    }

    [Fact]
    public async Task A_refused_request_is_an_error_not_an_empty_answer()
    {
        var server = new FakeServer(_ => new Reply(503));

        var error = await Assert.ThrowsAsync<ApiException>(() => PwnedPasswords.CheckAsync(["password"], server));

        Assert.Equal(503, Assert.IsType<ApiError.Http>(error.Error).Status);
    }
}
