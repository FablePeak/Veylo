using Veylo.Vault;

namespace Veylo.Search;

/// <summary>The texts of an item that a list shows and a search looks through. Its other fields are never marked.</summary>
public enum SearchField
{
    Name,
    Username,
    Host,
}

/// <summary>What is being searched for: which items it finds, and where in their texts it found it.</summary>
public interface ISearchMatch
{
    bool Matches(VaultItem item);

    /// <summary>The parts of the text that matched; none when the item was found by something else.</summary>
    IReadOnlyList<TextMark> Marks(VaultItem item, SearchField field);
}

/// <summary>The search field of the vault: every word is somewhere in the item, in any order.</summary>
public sealed class WordMatch : ISearchMatch
{
    readonly string[] _words;

    WordMatch(string[] words) => _words = words;

    /// <returns>Null when the text holds no word: then nothing is searched for.</returns>
    public static WordMatch? Of(string text) => TextFold.Words(text) is { Length: > 0 } words ? new WordMatch(words) : null;

    public bool Matches(VaultItem item) => SearchableItem.Of(item).HasEvery(_words);

    public IReadOnlyList<TextMark> Marks(VaultItem item, SearchField field) => TextMark.Find(field.Of(item), _words);
}

/// <summary>A part of a text that a search found, as indices into the text as it is shown.</summary>
public readonly record struct TextMark(int Start, int End)
{
    /// <summary>Every place where one of the folded words is in the text. Parts that touch become one.</summary>
    public static IReadOnlyList<TextMark> Find(string text, IReadOnlyList<string> words) => Find(text, (folded, found) =>
    {
        foreach (var word in words)
        {
            for (var at = folded.IndexOf(word, StringComparison.Ordinal);
                 at >= 0;
                 at = folded.IndexOf(word, at + 1, StringComparison.Ordinal))
            {
                found.AsSpan(at, word.Length).Fill(true);
            }
        }
    });

    /// <summary>
    /// Finds in the folded text, as searching does, and carries the places over to the text itself.
    /// </summary>
    internal static IReadOnlyList<TextMark> Find(string text, Action<string, bool[]> find)
    {
        List<int> origins = [];
        var folded = TextFold.Fold(text, origins);
        var found = new bool[folded.Length];
        find(folded, found);

        List<TextMark> marks = [];
        for (var i = 0; i < found.Length; i++)
        {
            if (!found[i]) continue;
            var start = origins.Count == 0 ? i : origins[i];
            // Up to the next letter, so that the accents of this one are in it. One letter can fold to several.
            var next = i + 1;
            while (next < origins.Count && origins[next] == start) next++;
            var end = next >= folded.Length ? text.Length : origins.Count == 0 ? next : origins[next];

            if (marks is [.., var last] && last.End >= start) marks[^1] = last with { End = Math.Max(last.End, end) };
            else marks.Add(new TextMark(start, end));
        }

        return marks;
    }
}

public static class SearchFields
{
    /// <summary>The text as the item has it.</summary>
    public static string Of(this SearchField field, VaultItem item) => field switch
    {
        SearchField.Name => item.Name,
        SearchField.Username => item.Username ?? "",
        SearchField.Host => item.Host ?? "",
        _ => "",
    };
}
