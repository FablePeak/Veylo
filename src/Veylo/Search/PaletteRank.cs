using Veylo.Vault;

namespace Veylo.Search;

/// <summary>
/// Orders items for a query: an exact name, then the name's start, a word's start, the website, anywhere in the name,
/// the username, every word somewhere, and last a loose match ("gthb" finds GitHub).
/// </summary>
public static class PaletteRank
{
    /// <returns>The score, or null when the item does not match.</returns>
    public static int? Score(VaultItem item, string query)
    {
        var q = TextFold.Fold(query.Trim());
        if (q.Length == 0) return 0;
        var text = SearchableItem.Of(item);
        var (name, host, user) = (text.Name, text.Host, text.Username);

        if (name == q) return 1000;
        if (name.StartsWith(q, StringComparison.Ordinal)) return 900;
        if (Words(name).Any(word => word.StartsWith(q, StringComparison.Ordinal))) return 800;
        if (host.StartsWith(q, StringComparison.Ordinal) || host.StartsWith("www." + q, StringComparison.Ordinal)) return 700;
        if (name.Contains(q, StringComparison.Ordinal)) return 600;
        if (host.Contains(q, StringComparison.Ordinal)) return 500;
        if (user.StartsWith(q, StringComparison.Ordinal)) return 450;
        if (user.Contains(q, StringComparison.Ordinal)) return 400;
        var parts = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 1 && text.HasEvery(parts)) return 300;
        return Subsequence(q, name) is { } loose ? 100 + loose : null;
    }

    static IEnumerable<string> Words(string text)
    {
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            var inWord = i < text.Length && char.IsLetterOrDigit(text[i]);
            if (inWord && start < 0) start = i;
            else if (!inWord && start >= 0)
            {
                yield return text[start..i];
                start = -1;
            }
        }
    }

    /// <summary>All the letters, in order: 0 to 99, a tighter match higher. It takes at least two letters.</summary>
    static int? Subsequence(string query, string name)
    {
        var needle = query.Replace(" ", "");
        if (needle.Length < 2) return null;
        var (found, last, gaps) = (0, -1, 0);
        for (var position = 0; position < name.Length && found < needle.Length; position++)
        {
            if (name[position] != needle[found]) continue;
            if (last >= 0) gaps += position - last - 1;
            last = position;
            found++;
        }

        return found == needle.Length ? Math.Max(0, 99 - gaps * 6) : null;
    }

    /// <summary>The matching items, best first; recently used and favorites break ties.</summary>
    public static IReadOnlyList<VaultItem> Rank(
        IEnumerable<VaultItem> items, string query, IReadOnlyList<string> recents, StringComparer names)
    {
        var recent = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < recents.Count; i++) recent.TryAdd(recents[i], i);

        List<(VaultItem Item, int Score)> ranked = [];
        foreach (var item in items)
        {
            if (Score(item, query) is not { } score) continue;
            var bonus = (recent.TryGetValue(item.Id, out var at) ? 20 - Math.Min(at, 19) : 0) + (item.Favorite ? 5 : 0);
            ranked.Add((item, score + bonus));
        }

        ranked.Sort((a, b) => a.Score != b.Score ? b.Score.CompareTo(a.Score) : names.Compare(a.Item.Name, b.Item.Name));
        return [.. ranked.Select(r => r.Item)];
    }
}
