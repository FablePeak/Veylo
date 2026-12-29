namespace Veylo.Vault.Tests;

/// <summary>Upstream ForegroundDomainTests.</summary>
public class ForegroundDomainTests
{
    private static VaultItem Login(string site) => new() { Id = site, Name = site, Password = "x", Uris = [site] };

    private static bool Offered(string website, UriMatch match, string page)
    {
        var item = Login(website) with { UriMatches = new Dictionary<string, UriMatch> { [website] = match } };
        var address = new Uri(page);
        return new EquivalentDomains([["example.com", "other.test"]]).Matches(item, address.Host, address);
    }

    [Fact]
    public void Prepared_matcher_keeps_the_front_tab_rules()
    {
        var domains = new EquivalentDomains([["example.com", "other.test"], ["other.test", "third.test"]]);
        var matches = domains.Matcher("Shop.Example.com");

        Assert.True(matches(Login("EXAMPLE.COM")));
        Assert.True(matches(Login("login.shop.example.com")));
        Assert.True(matches(Login("auth.OTHER.test")));
        Assert.False(matches(Login("notexample.com")));
        Assert.False(matches(Login("third.test")), "Overlapping groups must not chain");
        string[] sites = ["example.com", "child.example.com", "other.test", "third.test", "unrelated.test"];
        foreach (var site in sites)
        {
            var prepared = domains.Matcher(site);
            foreach (var host in sites)
            {
                Assert.Equal(domains.Matches(host, site), prepared(Login(host)));
            }
        }
    }

    [Fact]
    public void Base_domain_matches_sibling_subdomains()
    {
        var none = EquivalentDomains.None;

        Assert.True(none.Matches(Login("https://www.example.com"), "login.example.com"));
        Assert.True(none.Matches(Login("https://www.example.co.uk/a"), "id.example.co.uk"));
        Assert.False(none.Matches(Login("https://example.co.uk"), "other.co.uk"));
        Assert.False(none.Matches(Login("https://alice.github.io"), "bob.github.io"), "Shared hosting: different owners");
        Assert.False(none.Matches(Login("http://192.168.1.10"), "192.168.1.11"));
    }

    [Theory]
    [InlineData("duckdns.org", "evil.duckdns.org")]
    [InlineData("evil.github.io", "github.io")]
    [InlineData("example.co.uk", "co.uk")]
    [InlineData("amazonaws.com", "evil.s3.amazonaws.com")] // The suffix lies between the two.
    [InlineData("com", "evil.com")]
    [InlineData("192.168.1.10", "1.192.168.1.10")]
    public void A_shared_parent_domain_does_not_join_its_customers(string saved, string site)
    {
        var none = EquivalentDomains.None;
        Assert.False(none.Matches(saved, site));
        Assert.False(none.Matches(Login("https://" + saved), site));
        Assert.True(none.Matches(Login("https://" + saved), saved), "The site itself still matches");

        EquivalentDomains grouped = new([[saved, "example.test"]]);
        Assert.False(grouped.Matches("example.test", site));
        Assert.False(grouped.Matches(Login("https://example.test"), site));
        Assert.True(grouped.Matches(Login("https://example.test"), saved));
    }

    [Theory]
    [InlineData("localhost", "app.localhost")]
    [InlineData("nas", "nas")]
    [InlineData("192.168.1.10", "192.168.1.10")]
    [InlineData("example.com", "a.b.example.com")]
    [InlineData("nas.local", "files.nas.local")]
    public void Local_names_and_subdomains_still_match(string saved, string site)
    {
        Assert.True(EquivalentDomains.None.Matches(saved, site));
        Assert.True(EquivalentDomains.None.Matches(site, saved));
        Assert.True(EquivalentDomains.None.Matches(Login("http://" + saved), site));
        Assert.True(EquivalentDomains.None.Matches(Login("http://" + site), saved));
    }

    [Theory]
    [InlineData("https://www.example.com", UriMatch.Domain, "https://login.example.com/", true)]
    [InlineData("https://www.example.com", UriMatch.Host, "https://www.example.com/any", true)]
    [InlineData("https://www.example.com", UriMatch.Host, "https://login.example.com/", false)]
    [InlineData("https://example.com", UriMatch.Host, "https://other.test/", false)] // Shared sign-ins widen the default only.
    [InlineData("https://example.com:8443", UriMatch.Host, "https://example.com/", false)]
    [InlineData("https://example.com:443", UriMatch.Host, "https://example.com/", true)]
    [InlineData("example.com:443", UriMatch.Host, "https://example.com:8443/", false)]
    [InlineData("example.com", UriMatch.Host, "https://example.com:8443/", true)]
    [InlineData("https://example.com/app", UriMatch.StartsWith, "https://example.com/app/login", true)]
    [InlineData("https://example.com/app", UriMatch.StartsWith, "https://example.com/blog", false)]
    [InlineData("https://example.com", UriMatch.StartsWith, "https://example.com.evil.test/", false)]
    [InlineData("https://example.com", UriMatch.Exact, "https://example.com/", true)]
    [InlineData("https://example.com/login", UriMatch.Exact, "https://example.com/login?next=1", false)]
    [InlineData(@"^https://(a|b)\.example\.com/", UriMatch.RegularExpression, "https://b.example.com/x", true)]
    [InlineData(@"^https://(a|b)\.example\.com/", UriMatch.RegularExpression, "https://c.example.com/x", false)]
    [InlineData("(", UriMatch.RegularExpression, "https://example.com/", false)] // A broken pattern matches nothing.
    [InlineData("https://example.com", UriMatch.Never, "https://example.com/", false)]
    public void Match_detection(string website, UriMatch match, string page, bool offered)
    {
        Assert.Equal(offered, Offered(website, match, page));
    }

    [Fact]
    public void Each_website_has_its_own_match_detection()
    {
        var item = Login("https://www.example.com") with
        {
            Uris = ["https://www.example.com", "https://shop.example.com"],
            UriMatches = new Dictionary<string, UriMatch> { ["https://www.example.com"] = UriMatch.Never },
        };

        Assert.True(EquivalentDomains.None.Matches(item, "login.example.com"), "The other website is on the default");
    }

    [Fact]
    public void Excluded_built_in_groups_are_left_out()
    {
        var rules = new DomainRules([["mine.test", "also.test"]], [new(1, ["a.test", "b.test"], Excluded: true), new(2, ["c.test", "d.test"], false)]);

        var domains = EquivalentDomains.From(rules);

        Assert.True(domains.Matches("mine.test", "also.test"));
        Assert.True(domains.Matches("c.test", "d.test"));
        Assert.False(domains.Matches("a.test", "b.test"));
    }
}

/// <summary>Upstream WebsiteHostTests.</summary>
public class WebsiteHostTests
{
    private static VaultItem Login(string[] websites, string? host = null) => new()
    {
        Id = "1", Name = "web-1", Username = "root", Host = host, Password = "secret",
        Uris = websites, Uri = websites.Length > 0 ? websites[0] : null,
    };

    [Fact]
    public void Only_web_pages_are_matched_to_sites()
    {
        var item = Login(
            ["ssh://root@web-1.example.com", "HTTPS://Panel.example.com/login", "example.org", "androidapp://com.example"],
            host: "web-1.example.com");

        Assert.Equal(["panel.example.com", "example.org"], item.Hosts);
    }

    [Fact]
    public void A_server_alone_matches_no_site()
    {
        Assert.Empty(Login(["ssh://root@web-1.example.com"], host: "web-1.example.com").Hosts);
    }

    [Fact]
    public void The_old_single_host_still_matches()
    {
        Assert.Equal(["example.com"], Login([], host: "Example.com").Hosts);
    }

    [Theory]
    [InlineData("SSH://root@web-1:2222", "ssh://root@web-1:2222")]
    [InlineData("ssh://web_1.example.com/path?x=1", "ssh://web_1.example.com")]
    [InlineData("ssh://root@[fe80::1]:22", "ssh://root@[fe80::1]:22")]
    public void A_server_is_the_first_website(string address, string link)
    {
        var rebuilt = Login([address, "https://panel.example.com"]).SshLink!;

        Assert.Equal(new Uri(link), rebuilt);
        Assert.Equal(link, rebuilt.OriginalString);
    }

    [Fact]
    public void A_later_or_bare_address_is_no_server()
    {
        Assert.Null(Login(["https://gitlab.example.com", "ssh://git@gitlab.example.com"]).SshLink);
        Assert.Null(Login(["web-1"]).SshLink);
    }

    [Theory]
    [InlineData("ssh://")]
    [InlineData("ssh://-oProxyCommand=x")]
    [InlineData("ssh://-oProxyCommand=x@web-1")]
    [InlineData("ssh://%2DoProxyCommand=x@web-1")]
    [InlineData("ssh://web-1%20-oProxyCommand=x")]
    [InlineData("ssh://root%20-oProxyCommand=x@web-1")]
    [InlineData("ssh://%20-oProxyCommand=x@web-1")]
    [InlineData("ssh://web-1;id")]
    [InlineData("ssh://$(id)@web-1")]
    [InlineData("ssh://web-1%0Aid")]
    [InlineData("ssh://`id`@web-1")]
    [InlineData("ssh://web-1:22;id")]
    [InlineData(" ssh://web-1;id")]
    [InlineData("\t\nssh://-oProxyCommand=x@web-1")]
    public void An_address_ssh_or_a_shell_could_misread_is_not_a_link(string address)
    {
        Assert.Null(Login([address]).WebsiteLink);
    }

    [Theory]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("search-ms://query=x&crumb=location:x")]
    [InlineData("ms-msdt://id")]
    [InlineData("androidapp://com.example.app")]
    public void Only_a_web_page_or_a_server_can_be_opened(string address)
    {
        Assert.Null(Login([address]).WebsiteLink);
    }

    [Theory]
    [InlineData("  ssh://root@web-1  ", "ssh://root@web-1/")]
    [InlineData("example.com/a?b=c", "https://example.com/a?b=c")]
    [InlineData("https://example.com:8443/#x", "https://example.com:8443/#x")]
    public void Other_links_are_left_alone(string address, string link)
    {
        Assert.Equal(link, Login([address]).WebsiteLink?.AbsoluteUri);
    }
}

/// <summary>Upstream WebsiteSiteOnlyTests.</summary>
public class WebsiteSiteOnlyTests
{
    [Theory]
    [InlineData("https://example.com/login?redirect=x&client_id=1#top", "https://example.com")]
    [InlineData("  https://accounts.example.com/o/oauth2/callback?code=abc \n", "https://accounts.example.com")]
    [InlineData("http://www.example.com/a", "http://www.example.com")]
    [InlineData("https://example.com:8443/admin", "https://example.com:8443")]
    [InlineData("http://[::1]:8080/x", "http://[::1]:8080")]
    [InlineData("example.com/sign-in", "example.com")]
    [InlineData("https://user:pw@example.com", "https://example.com")]
    public void Keeps_only_the_site(string address, string site)
    {
        Assert.Equal(site, WebAddress.SiteOnly(address));
    }

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("https://example.com/")]
    [InlineData("example.com")]
    [InlineData("")]
    [InlineData("androidapp://com.example.app/path")]
    [InlineData("iosapp://com.example.app")]
    public void Nothing_to_trim(string address)
    {
        Assert.Null(WebAddress.SiteOnly(address));
    }
}

/// <summary>Upstream ItemFieldDetailTests.</summary>
public class ItemFieldDetailTests
{
    private static ItemField Field(string name, string value, bool secret = false) => new(name, new FieldName.Custom(name), value, secret);

    [Fact]
    public void Same_named_fields_keep_distinct_ids_and_values()
    {
        ItemField[] fields = [Field("Account ID", "acct-one"), Field("Account ID", "acct-two"), Field("Account ID", "acct-three")];

        var rows = fields.ForDetailDisplay();

        Assert.Equal(["acct-one", "acct-two", "acct-three"], rows.Select(row => row.Value));
        Assert.All(rows, row => Assert.Equal(new FieldName.Custom("Account ID"), row.Name));
        Assert.Equal(3, rows.Select(row => row.Id).Distinct().Count());
    }

    [Fact]
    public void Empty_duplicates_are_left_out()
    {
        ItemField[] fields =
        [
            Field("NuxtHub", "token", secret: true),
            Field("Account ID", ""), Field("Account ID", ""), Field("Account ID", ""), Field("Account ID", ""), Field("Account ID", ""),
            Field("Account ID", "f96ded6bfbaaf53f631f9c29fbe4ae19"),
        ];

        var rows = fields.ForDetailDisplay();

        Assert.Equal(["token", "f96ded6bfbaaf53f631f9c29fbe4ae19"], rows.Select(row => row.Value));
        Assert.Equal(2, rows.Select(row => row.Id).Distinct().Count());
    }

    [Fact]
    public void Blank_values_are_left_out_without_reordering()
    {
        ItemField[] fields = [Field("PIN", "0420", secret: true), Field("Note", "   "), Field("Branch", "Shibuya"), Field("Empty", "")];

        Assert.Equal(["0420", "Shibuya"], fields.ForDetailDisplay().Select(row => row.Value));
    }

    [Fact]
    public void Card_numbers_are_grouped()
    {
        Assert.Equal("4111 1111 1111 1111", "4111111111111111".FormattedAsCardNumber());
        Assert.Equal("3782 822463 10005", "378282246310005".FormattedAsCardNumber());
        Assert.Equal("3056 930902 5904", "30569309025904".FormattedAsCardNumber());
        Assert.Equal("none", "none".FormattedAsCardNumber());
    }
}
