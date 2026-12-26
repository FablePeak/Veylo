using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace Veylo.Vault;

/// <summary>
/// The account's equivalent-domain rules (<c>settings/domains</c>): the groups the user made, and Bitwarden's built-in
/// groups with whether each is turned off. Sites in one group share sign-ins.
/// </summary>
public sealed record DomainRules(IReadOnlyList<IReadOnlyList<string>> Custom, IReadOnlyList<DomainRules.BuiltInGroup> BuiltIn)
{
    /// <summary>One of the server's built-in groups. <c>Type</c> is how the server names it; there is no title.</summary>
    public sealed record BuiltInGroup(int Type, IReadOnlyList<string> Domains, bool Excluded)
    {
        public bool Equals(BuiltInGroup? other) =>
            other is not null && Type == other.Type && Excluded == other.Excluded && Domains.SequenceEqual(other.Domains);

        public override int GetHashCode() => HashCode.Combine(Type, Excluded, Domains.Count);
    }

    /// <summary>The built-in groups turned off, by type.</summary>
    public IReadOnlyList<int> ExcludedBuiltInTypes => [.. BuiltIn.Where(group => group.Excluded).Select(group => group.Type).Order()];

    public bool Equals(DomainRules? other) =>
        other is not null && BuiltIn.SequenceEqual(other.BuiltIn) && Custom.Count == other.Custom.Count
        && Custom.Zip(other.Custom).All(pair => pair.First.SequenceEqual(pair.Second));

    public override int GetHashCode() => HashCode.Combine(Custom.Count, BuiltIn.Count);

    /// <summary>From the server's answer, in camelCase or PascalCase.</summary>
    public static DomainRules FromJson(JsonObject json)
    {
        var root = WireJson.NormalizedObject(json);
        var custom = new List<IReadOnlyList<string>>();
        foreach (var group in root["equivalentDomains"] as JsonArray ?? [])
        {
            if (group is JsonArray hosts
                && hosts.Select(host => host.Text()?.ToLowerInvariant()).OfType<string>().ToList() is { Count: > 0 } list)
            {
                custom.Add(list);
            }
        }

        var builtIn = new List<BuiltInGroup>();
        foreach (var group in (root["globalEquivalentDomains"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (group["type"].Number() is { } type)
            {
                builtIn.Add(new BuiltInGroup(
                    type,
                    [.. (group["domains"] as JsonArray ?? []).Select(host => host.Text()?.ToLowerInvariant()).OfType<string>()],
                    group["excluded"].Boolean() ?? false));
            }
        }

        return new DomainRules(custom, builtIn);
    }

    /// <summary>From the already decoded sync.</summary>
    public static DomainRules From(SyncResponse.DomainData domains)
    {
        IReadOnlyList<IReadOnlyList<string>> custom =
        [
            .. (domains.EquivalentDomains ?? []).Where(group => group.Count > 0)
                .Select(group => (IReadOnlyList<string>)[.. group.Select(host => host.ToLowerInvariant())]),
        ];
        IReadOnlyList<BuiltInGroup> builtIn =
        [
            .. (domains.GlobalEquivalentDomains ?? []).Where(group => group.Type is not null)
                .Select(group => new BuiltInGroup(
                    group.Type!.Value, [.. (group.Domains ?? []).Select(host => host.ToLowerInvariant())], group.Excluded ?? false)),
        ];
        return new DomainRules(custom, builtIn);
    }

    /// <summary>From a sync payload's <c>domains</c>, or null when it has none.</summary>
    public static DomainRules? FromSync(ReadOnlySpan<byte> payload)
    {
        var root = WireJson.ParseObject(payload);
        return (root?["domains"] ?? root?["Domains"]) is JsonObject domains ? FromJson(domains) : null;
    }

    /// <summary>
    /// What <c>PUT settings/domains</c> takes: the user's groups (hosts normalized, repeats and groups of one dropped)
    /// and the built-in types turned off.
    /// </summary>
    public JsonObject Body() => new()
    {
        ["equivalentDomains"] = new JsonArray([.. Cleaned(Custom).Select(group => (JsonNode?)WireJson.Strings(group))]),
        ["excludedGlobalEquivalentDomains"] = new JsonArray([.. ExcludedBuiltInTypes.Select(type => (JsonNode?)JsonValue.Create(type))]),
    };

    /// <summary>
    /// Groups as they should be saved: every entry normalized, invalid ones and repeats dropped, groups of fewer than
    /// two sites left out.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> Cleaned(IEnumerable<IReadOnlyList<string>> groups) =>
    [
        .. groups.Select(group => (IReadOnlyList<string>)[.. group.Select(NormalizedHost).OfType<string>().Distinct(StringComparer.Ordinal)])
            .Where(hosts => hosts.Count > 1),
    ];

    /// <summary>
    /// A site from what someone typed or pasted: <c>https://www.Example.com/login</c> gives <c>example.com</c>. A
    /// leading <c>www.</c> is dropped: whoever pastes www.apple.com means apple.com, and a group's site already covers
    /// its subdomains. Null when it is not a site address (no dot, spaces, odd characters).
    /// </summary>
    public static string? NormalizedHost(string input)
    {
        var text = input.Trim().ToLowerInvariant();
        if (text.IndexOf("://", StringComparison.Ordinal) is var scheme and >= 0)
        {
            text = text[(scheme + 3)..];
        }

        if (text.IndexOfAny(['/', '?', '#']) is var end and >= 0)
        {
            text = text[..end];
        }

        if (text.LastIndexOf('@') is var at and >= 0)
        {
            text = text[(at + 1)..];
        }

        if (text.LastIndexOf(':') is var colon and >= 0)
        {
            text = text[..colon];
        }

        if (text.StartsWith("*.", StringComparison.Ordinal))
        {
            text = text[2..];
        }

        text = text.TrimEnd('.');
        if (text.StartsWith("www.", StringComparison.Ordinal) && text.AsSpan(4).Contains('.'))
        {
            text = text[4..];
        }

        var labels = text.Split('.');
        if (labels.Length < 2 || new StringInfo(text).LengthInTextElements > 253)
        {
            return null;
        }

        foreach (var label in labels)
        {
            var length = new StringInfo(label).LengthInTextElements;
            if (length is < 1 or > 63 || label[0] == '-' || label[^1] == '-' || !IsLabel(label))
            {
                return null;
            }
        }

        return text;
    }

    /// <summary>Letters, digits and hyphens. A combining mark belongs to the letter before it.</summary>
    private static bool IsLabel(string label)
    {
        var elements = StringInfo.GetTextElementEnumerator(label);
        while (elements.MoveNext())
        {
            var first = Rune.GetRuneAt((string)elements.Current, 0);
            if (first.Value != '-' && !Rune.IsLetter(first) && !Rune.IsNumber(first))
            {
                return false;
            }
        }

        return true;
    }
}
