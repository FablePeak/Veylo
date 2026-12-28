using System.Globalization;

namespace Veylo.Vault.Tests;

/// <summary>How far this computer's clock is off, from the Date header of the answers.</summary>
public sealed class ServerClockTests : IDisposable
{
    private readonly ManualTime _time = new();
    private readonly FakeServer _server;
    private readonly VaultClient _client;

    /// <summary>The time at the server, as its difference to this computer in seconds.</summary>
    private double _serverAhead;

    private TimeSpan _roundTrip;
    private Func<string, Reply> _reply = date => new Reply(200, "1", Date: date);

    public ServerClockTests()
    {
        _server = new FakeServer(_ =>
        {
            // The header is written half way.
            _time.Advance(_roundTrip / 2);
            var date = _time.GetUtcNow().AddSeconds(_serverAhead).ToString("R", CultureInfo.InvariantCulture);
            _time.Advance(_roundTrip / 2);
            return _reply(date);
        });
        _client = new VaultClient(
            new ServerEnvironment.SelfHosted(new Uri("https://vault.example.org")), "device-1", handler: _server, time: _time);
    }

    public void Dispose() => _client.Dispose();

    private async Task<ServerClock?> Ask()
    {
        await _client.RevisionDateAsync();
        return _client.Clock;
    }

    [Theory]
    [InlineData(51.6)]
    [InlineData(-51.6)]
    [InlineData(12)]
    [InlineData(-12)]
    [InlineData(86_400)]
    public async Task A_clock_far_from_the_servers_is_off_by_about_that_much(double serverAhead)
    {
        _serverAhead = serverAhead;
        _roundTrip = TimeSpan.FromMilliseconds(300);

        var clock = await Ask();

        Assert.True(clock!.IsOff);
        Assert.InRange(clock.Offset.TotalSeconds, -serverAhead - 0.65, -serverAhead + 0.65);
        Assert.Single(_server.Requests);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.9)]
    [InlineData(-9.9)]
    [InlineData(9.9)]
    public async Task A_small_difference_is_tolerated_at_every_fraction_of_a_second(double serverAhead)
    {
        _serverAhead = serverAhead;
        for (var tenth = 0; tenth < 10; tenth++)
        {
            Assert.False((await Ask())!.IsOff);
            _time.Advance(TimeSpan.FromMilliseconds(100));
        }
    }

    [Fact]
    public async Task A_slow_answer_is_not_taken_for_a_wrong_clock()
    {
        _roundTrip = TimeSpan.FromSeconds(4);
        _serverAhead = 9;
        Assert.False((await Ask())!.IsOff);

        _roundTrip = TimeSpan.FromSeconds(30);
        _serverAhead = 60;
        Assert.False((await Ask())!.IsOff);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("yesterday")]
    [InlineData("Mon, 99 Jun 2026 12:00:00 GMT")]
    public async Task A_missing_or_malformed_header_says_nothing(string? header)
    {
        _reply = _ => new Reply(200, "1", Date: header);
        Assert.Null(await Ask());

        _serverAhead = 52;
        _reply = date => new Reply(200, "1", Date: date);
        var known = await Ask();
        _reply = _ => new Reply(200, "1", Date: header);
        Assert.Same(known, await Ask());
    }

    [Fact]
    public async Task A_stored_answer_is_not_the_time_of_now()
    {
        _serverAhead = -300;
        _reply = date => new Reply(200, "1", Date: date, Age: 300);

        Assert.Null(await Ask());
    }

    [Fact]
    public async Task Only_the_accounts_own_server_is_asked_for_the_time()
    {
        _serverAhead = 52;
        var asked = 0;
        _reply = date => ++asked == 1 ? new Reply(302, Location: "https://elsewhere.example.net/x") : new Reply(200, "1", Date: date);

        Assert.Null(await Ask());
        Assert.Equal(2, asked);
    }

    [Fact]
    public async Task A_refused_request_tells_the_time_as_well()
    {
        _serverAhead = 52;
        _reply = date => new Reply(400, "{}", Date: date);

        await Assert.ThrowsAsync<ApiException>(() => _client.RevisionDateAsync());

        Assert.True(_client.Clock!.IsOff);
    }

    [Fact]
    public async Task A_later_answer_shows_that_the_clock_is_right()
    {
        _serverAhead = 52;
        Assert.True((await Ask())!.IsOff);

        _serverAhead = 0;
        Assert.False((await Ask())!.IsOff);
    }

    [Fact]
    public async Task Setting_the_clock_right_shows_without_another_answer()
    {
        _serverAhead = 52;
        var clock = (await Ask())!;
        _time.Advance(TimeSpan.FromHours(1));
        Assert.True(clock.IsOff);

        _time.AdjustWallClock(TimeSpan.FromSeconds(52));

        Assert.False(clock.IsOff);
        Assert.Single(_server.Requests);
    }
}
