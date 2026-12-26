using static Veylo.Vault.Tests.TestCrypto;

namespace Veylo.Vault.Tests;

/// <summary>Upstream DomainRulesTests and PublicSuffixTests.</summary>
public class DomainRulesTests
{
    [Fact]
    public void Decodes_camelCase()
    {
        var rules = DomainRules.FromJson(Json("""
            {"equivalentDomains":[["Apple.com","icloud.com"]],
             "globalEquivalentDomains":[{"type":0,"domains":["youtube.com","google.com"],"excluded":false},
                                        {"type":1,"domains":["apple.com","icloud.com"],"excluded":true}],
             "object":"domains"}
            """));

        Assert.Equal([["apple.com", "icloud.com"]], rules.Custom);
        Assert.Equal([0, 1], rules.BuiltIn.Select(group => group.Type));
        Assert.Equal(["youtube.com", "google.com"], rules.BuiltIn[0].Domains);
        Assert.Equal([1], rules.ExcludedBuiltInTypes);
    }

    [Fact]
    public void Decodes_PascalCase()
    {
        var rules = DomainRules.FromJson(Json("""
            {"EquivalentDomains":[["a.example","b.example"]],
             "GlobalEquivalentDomains":[{"Type":7,"Domains":["x.example","y.example"],"Excluded":true}],"Object":"domains"}
            """));

        Assert.Equal([["a.example", "b.example"]], rules.Custom);
        Assert.Equal([new DomainRules.BuiltInGroup(7, ["x.example", "y.example"], true)], rules.BuiltIn);
    }

    [Fact]
    public void Reads_the_domains_of_a_sync()
    {
        const string Sync = """{"Profile":{},"Domains":{"EquivalentDomains":[["a.example","b.example"]],"GlobalEquivalentDomains":[]}}""";

        Assert.Equal([["a.example", "b.example"]], DomainRules.FromSync(Utf8(Sync))!.Custom);
        Assert.Null(DomainRules.FromSync(Utf8("""{"profile":{}}""")));
    }

    [Fact]
    public void Missing_or_null_lists_are_empty()
    {
        var rules = DomainRules.FromJson(Json("""{"equivalentDomains":null,"globalEquivalentDomains":null}"""));

        Assert.Empty(rules.Custom);
        Assert.Empty(rules.BuiltIn);
    }

    [Fact]
    public void The_body_cleans_groups_and_lists_exclusions()
    {
        var rules = new DomainRules(
            [["https://www.Apple.com/login", "icloud.com", "ICLOUD.com"], ["lonely.example"], ["not a site", "ok.example"]],
            [new(4, [], true), new(2, [], false), new(3, [], true)]);

        var body = rules.Body();

        Assert.Equal("""[["apple.com","icloud.com"]]""", body["equivalentDomains"]!.ToJsonString());
        Assert.Equal("[3,4]", body["excludedGlobalEquivalentDomains"]!.ToJsonString());
        var changed = rules with { BuiltIn = [rules.BuiltIn[0], rules.BuiltIn[1] with { Excluded = true }, rules.BuiltIn[2]] };
        Assert.Equal([2, 3, 4], changed.ExcludedBuiltInTypes);
    }

    [Theory]
    [InlineData("apple.com", "apple.com")]
    [InlineData("  iCloud.COM ", "icloud.com")]
    [InlineData("https://accounts.google.com/signin?x=1", "accounts.google.com")]
    [InlineData("example.com:8443", "example.com")]
    [InlineData("user@mail.example.com", "mail.example.com")]
    [InlineData("*.example.org", "example.org")]
    [InlineData("example.net.", "example.net")]
    [InlineData("bücher.de", "bücher.de")]
    [InlineData("192.168.1.10", "192.168.1.10")]
    [InlineData("https://WWW.Apple.com/", "apple.com")]
    [InlineData("www2.example.com", "www2.example.com")]
    public void Normalizes_hosts(string input, string expected) => Assert.Equal(expected, DomainRules.NormalizedHost(input));

    [Theory]
    [InlineData("")]
    [InlineData("localhost")]
    [InlineData("two words.com")]
    [InlineData("-bad.com")]
    [InlineData("bad-.com")]
    [InlineData("a..b")]
    [InlineData("under_score.com")]
    [InlineData(".com")]
    public void Rejects_what_is_not_a_host(string input) => Assert.Null(DomainRules.NormalizedHost(input));
}

public class PublicSuffixTests
{
    [Theory]
    [InlineData("example.com", "example.com")]
    [InlineData("Login.Example.com", "example.com")]
    [InlineData("a.b.example.co.uk", "example.co.uk")]
    // Private section: each customer is a site of its own.
    [InlineData("www.alice.github.io", "alice.github.io")]
    // Wildcard rule and its exception (*.ck, !www.ck).
    [InlineData("a.shop.foo.ck", "shop.foo.ck")]
    [InlineData("a.www.ck", "www.ck")]
    // Not on the list: the last label is the suffix.
    [InlineData("nas.home.lan", "home.lan")]
    // The first and last lines of the list are found too.
    [InlineData("a.b.aaa", "b.aaa")]
    [InlineData("www.example.zw", "example.zw")]
    public void Finds_the_base_domain(string host, string expected) => Assert.Equal(expected, PublicSuffix.BaseDomain(host));

    [Theory]
    [InlineData("com")]
    [InlineData("co.uk")]
    [InlineData("github.io")]
    [InlineData("foo.ck")]
    [InlineData("localhost")]
    [InlineData("192.168.1.20")]
    [InlineData("[::1]")]
    [InlineData("::1")]
    [InlineData("")]
    [InlineData("example.com.")]
    public void Some_hosts_have_no_base_domain(string host) => Assert.Null(PublicSuffix.BaseDomain(host));

    /// <summary>Browsers report international hosts in punycode, and so does the list.</summary>
    [Fact]
    public void Finds_international_hosts() =>
        Assert.Equal("xn--e1afmkfd.xn--p1ai", PublicSuffix.BaseDomain("www.xn--e1afmkfd.xn--p1ai"));

    /// <summary>Every rule is reachable: the binary search relies on the file staying sorted.</summary>
    [Fact]
    public void Every_rule_is_found()
    {
        using var stream = typeof(PublicSuffix).Assembly.GetManifestResourceStream("public_suffixes.txt")!;
        using var reader = new StreamReader(stream);
        var rules = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.True(rules.Length > 9_000);
        Assert.All(rules.Zip(rules.Skip(1)), pair => Assert.True(
            Utf8(pair.First).AsSpan().SequenceCompareTo(Utf8(pair.Second)) < 0, pair.Second));
        Assert.DoesNotContain(rules, rule => !rule.StartsWith('*') && !rule.StartsWith('!') && PublicSuffix.BaseDomain(rule) is not null);
    }
}
