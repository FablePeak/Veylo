using Veylo.Vault;

namespace Veylo.Search;

/// <summary>
/// Orders items for a query: an exact name, then the name's start, a word's start, the website, anywhere in the name,
/// the username, every word somewhere, and last a loose match ("gthb" finds GitHub).
/// </summary>
public static class PaletteRank
{
    /// <returns>The score, or null when the item does not match.</returns>
    public static int? Score(VaultItem item, string query) => new Matcher(query).Score(item);

    /// <summary>Prepare the different forms of the same query once for the whole vault.</summary>
    internal sealed class Matcher : ISearchMatch
    {
        readonly string _query;
        readonly string _www;
        readonly string[] _parts;
        readonly string _needle;

        public Matcher(string query)
        {
            _query = TextFold.Fold(query.Trim());
            _www = "www." + _query;
            _parts = _query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            _needle = _query.Replace(" ", "");
        }

        public int? Score(VaultItem item)
        {
            var q = _query;
            if (q.Length == 0) return 0;
            var text = SearchableItem.Of(item);
            var (name, host, user) = (text.Name, text.Host, text.Username);

            if (name == q) return 1000;
            if (name.StartsWith(q, StringComparison.Ordinal)) return 900;
            if (StartsWord(name, q)) return 800;
            if (host.StartsWith(q, StringComparison.Ordinal) || host.StartsWith(_www, StringComparison.Ordinal)) return 700;
            if (name.Contains(q, StringComparison.Ordinal)) return 600;
            if (host.Contains(q, StringComparison.Ordinal)) return 500;
            if (user.StartsWith(q, StringComparison.Ordinal)) return 450;
            if (user.Contains(q, StringComparison.Ordinal)) return 400;
            if (_parts.Length > 1 && text.HasEvery(_parts)) return 300;
            return Subsequence(_needle, name) is { } loose ? 100 + loose : null;
        }

        public bool Matches(VaultItem item) => Score(item) is not null;

        /// <summary>
        /// What gave the item its score: the query as a whole, else each of its words, else the single letters of the
        /// name.
        /// </summary>
        public IReadOnlyList<TextMark> Marks(VaultItem item, SearchField field) => _query.Length == 0 ? [] : Score(item) switch
        {
            null => [],
            >= 400 => TextMark.Find(field.Of(item), [_query]),
            >= 300 => TextMark.Find(field.Of(item), _parts),
            _ => field == SearchField.Name ? TextMark.Find(item.Name, LettersOf) : [],
        };

        void LettersOf(string name, bool[] found)
        {
            List<int> positions = [with(capacity: _needle.Length)];
            Subsequence(_needle, name, positions);
            foreach (var position in positions) found[position] = true;
        }
    }

    static bool StartsWord(string text, string query)
    {
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            var inWord = i < text.Length && char.IsLetterOrDigit(text[i]);
            if (inWord && start < 0) start = i;
            else if (!inWord && start >= 0)
            {
                if (text.AsSpan(start, i - start).StartsWith(query, StringComparison.Ordinal)) return true;
                start = -1;
            }
        }

        return false;
    }

    /// <summary>All the letters, in order: 0 to 99, a tighter match higher. It takes at least two letters.</summary>
    static int? Subsequence(string needle, string name, List<int>? positions = null)
    {
        if (needle.Length < 2) return null;
        var (found, last, gaps) = (0, -1, 0);
        for (var position = 0; position < name.Length && found < needle.Length; position++)
        {
            if (name[position] != needle[found]) continue;
            if (last >= 0) gaps += position - last - 1;
            last = position;
            found++;
            positions?.Add(position);
        }

        return found == needle.Length ? Math.Max(0, 99 - gaps * 6) : null;
    }

    /// <summary>The matching items, best first; recently used and favorites break ties.</summary>
    public static IReadOnlyList<VaultItem> Rank(
        IEnumerable<VaultItem> items, string query, IReadOnlyList<string> recents, StringComparer names) =>
        Top(items, new Matcher(query), recents, names, int.MaxValue).Items;

    /// <summary>Keep only the visible results while counting every match for "Show all".</summary>
    internal static (IReadOnlyList<VaultItem> Items, int Total) Top(
        IEnumerable<VaultItem> items, Matcher matcher, IReadOnlyList<string> recents, StringComparer names,
        int limit, bool boost = true)
    {
        Dictionary<string, int> recent = [with(capacity: recents.Count, comparer: StringComparer.Ordinal)];
        for (var i = 0; i < recents.Count; i++) recent.TryAdd(recents[i], i);

        // Evict the lowest score first, then the last name, then the last item in source order.
        var worstFirst = Comparer<(int Score, string Name, int Index)>.Create((a, b) =>
        {
            if (a.Score != b.Score) return a.Score.CompareTo(b.Score);
            var byName = names.Compare(b.Name, a.Name);
            return byName != 0 ? byName : b.Index.CompareTo(a.Index);
        });
        var best = new PriorityQueue<VaultItem, (int, string, int)>(worstFirst);
        var total = 0;
        foreach (var item in items)
        {
            if (matcher.Score(item) is not { } score) continue;
            if (boost && recent.TryGetValue(item.Id, out var at)) score += 20 - Math.Min(at, 19);
            if (boost && item.Favorite) score += 5;
            var priority = (score, item.Name, total++);
            if (best.Count < limit) best.Enqueue(item, priority);
            else best.EnqueueDequeue(item, priority);
        }

        var results = new VaultItem[best.Count];
        for (var i = results.Length - 1; i >= 0; i--) results[i] = best.Dequeue();
        return (results, total);
    }
}
