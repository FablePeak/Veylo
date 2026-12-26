using System.Text;

namespace Veylo.Vault.Tests;

public sealed class TwoFactorDirectoryTests : IDisposable
{
    private const string List = """
        [["Example",{"domain":"Example.com","additional-domains":["example.net"],"documentation":"https://example.com/2fa"}],
         ["Plain",{"domain":"plain.example"}],
         ["Odd",{"domain":"odd.example","documentation":"file:///c:/windows/win.ini"}],
         ["Broken"], 4]
        """;

    private readonly TemporaryFolder _folder = new();
    private readonly ManualTime _time = new();
    private Func<Received, Reply> _answer = _ => new Reply(200, List);
    private readonly FakeServer _server;

    public TwoFactorDirectoryTests() => _server = new FakeServer(request => _answer(request));

    public void Dispose() => _folder.Dispose();

    private TwoFactorDirectory Directory() => new(Path.Combine(_folder.Path, "2fa-directory.json"), _server, _time);

    [Fact]
    public async Task The_list_maps_each_domain_to_its_guide_and_only_web_pages()
    {
        var sites = await Directory().LoadAsync();

        Assert.Equal("https://example.com/2fa", sites["example.com"].AbsoluteUri);
        Assert.Equal(sites["example.com"], sites["example.net"]);
        Assert.Equal("https://plain.example/", sites["plain.example"].AbsoluteUri);
        Assert.Equal("https://odd.example/", sites["odd.example"].AbsoluteUri);
        Assert.Equal(4, sites.Count);
    }

    [Fact]
    public async Task The_whole_list_is_asked_for_with_nothing_of_the_vault()
    {
        await Directory().LoadAsync();

        var request = Assert.Single(_server.Requests);
        Assert.Equal("GET", request.Method);
        Assert.Equal(TwoFactorDirectory.Source, request.Url);
        Assert.Empty(request.Body);
        Assert.Null(request.Header("Authorization"));
    }

    [Fact]
    public async Task It_is_downloaded_once_a_week()
    {
        var directory = Directory();
        await directory.LoadAsync();
        _time.Advance(TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1));
        await directory.LoadAsync();
        Assert.Single(_server.Requests);

        _time.Advance(TimeSpan.FromMinutes(1));
        await Directory().LoadAsync();

        Assert.Equal(2, _server.Requests.Count);
    }

    [Theory]
    [InlineData(500, List)]
    [InlineData(200, "<html>sign in to the hotel network</html>")]
    public async Task A_bad_answer_keeps_the_kept_copy_and_waits_an_hour(int status, string body)
    {
        var directory = Directory();
        await directory.LoadAsync();
        _time.Advance(TimeSpan.FromDays(8));
        _answer = _ => new Reply(status, body);

        Assert.Equal(4, (await directory.LoadAsync()).Count);
        _time.Advance(TimeSpan.FromMinutes(59));
        await directory.LoadAsync();
        Assert.Equal(2, _server.Requests.Count);

        _time.Advance(TimeSpan.FromMinutes(1));
        await directory.LoadAsync();
        Assert.Equal(3, _server.Requests.Count);
    }

    [Fact]
    public async Task Without_a_copy_or_an_answer_the_list_is_empty()
    {
        _answer = _ => throw new HttpRequestException("offline");

        Assert.Empty(await Directory().LoadAsync());
    }

    [Fact]
    public void A_list_that_is_no_json_is_empty() =>
        Assert.Empty(TwoFactorDirectory.Parse(Encoding.UTF8.GetBytes("[[\"x\"")));
}
