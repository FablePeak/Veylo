using Veylo.Services;
using Veylo.Vault;

namespace Veylo.Tests;

/// <summary>Upstream GeneratorHistoryTests and SignUpEmailsTests.</summary>
public class GeneratorHistoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);

    private static IReadOnlyList<GeneratorHistoryEntry> Remember(
        IReadOnlyList<GeneratorHistoryEntry> history, params string[] values)
    {
        foreach (var value in values)
        {
            history = GeneratorHistory.Remembering(value, GeneratorMode.Password, null, Now, history);
        }

        return history;
    }

    [Fact]
    public void The_newest_value_is_first_and_keeps_its_site()
    {
        var history = Remember([], "one");

        history = GeneratorHistory.Remembering("two", GeneratorMode.Username, "github.com", Now.AddMinutes(1), history);

        Assert.Equal(["two", "one"], history.Select(entry => entry.Value));
        Assert.Equal(("github.com", GeneratorMode.Username, Now.AddMinutes(1)),
            (history[0].Site, history[0].Kind, history[0].Date));
    }

    [Fact]
    public void An_empty_value_and_an_immediate_repeat_are_not_kept()
    {
        var history = Remember([], "one", "", "one", "two", "one");

        Assert.Equal(["one", "two", "one"], history.Select(entry => entry.Value));
    }

    [Fact]
    public void Only_the_newest_fifty_are_kept()
    {
        var history = Remember([], [.. Enumerable.Range(0, 55).Select(i => $"v{i}")]);

        Assert.Equal(50, history.Count);
        Assert.Equal(("v54", "v5"), (history[0].Value, history[^1].Value));
    }

    [Fact]
    public void An_ssh_key_is_never_kept()
    {
        Assert.Empty(GeneratorHistory.Remembering("made-up", GeneratorMode.SshKey, null, Now, []));
    }

    [Theory]
    [InlineData("https://www.GitHub.com/signup?x=1", "github.com")]
    [InlineData("http://shop.example/register", "shop.example")]
    [InlineData(null, null)]
    [InlineData("file:///Users/me/page.html", null)]
    [InlineData("safari-web-extension://abc/popup.html", null)]
    [InlineData("not a url", null)]
    public void The_site_is_the_host_of_a_web_page(string? url, string? site)
    {
        Assert.Equal(site, GeneratorHistory.SiteFromPageUrl(url));
    }

    [Fact]
    public void An_entry_does_not_print_its_value()
    {
        var entry = Assert.Single(Remember([], "made-up-secret"));

        Assert.DoesNotContain("made-up-secret", entry.ToString());
    }

    [Fact]
    public void Sign_up_emails_are_the_account_first_then_the_most_used()
    {
        string[] usernames = ["b@example.com", "a@example.com", " A@Example.com ", "alex", "c@example.com", "Me@Proton.me"];

        Assert.Equal(
            ["me@proton.me", "a@example.com", "b@example.com"],
            SignUpEmails.Ranked(["me@proton.me"], usernames));
    }
}
