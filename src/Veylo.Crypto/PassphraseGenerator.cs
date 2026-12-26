using System.Globalization;
using System.Text.Json.Serialization;

namespace Veylo.Crypto;

/// <summary>Diceware-style passphrases from the EFF Large Wordlist (7,776 words, about 12.9 bits each).</summary>
public sealed record PassphraseGenerator
{
    public const int MinWords = 3;
    public const int MaxWords = 20;

    private static readonly Lazy<IReadOnlyList<string>> s_wordList = new(LoadWordList);

    public int Words { get; set; } = 6;

    public string Separator { get; set; } = "-";

    public bool Capitalize { get; set; }

    public bool IncludeNumber { get; set; }

    /// <summary>The EFF Large Wordlist, embedded in this assembly.</summary>
    public static IReadOnlyList<string> WordList => s_wordList.Value;

    [JsonIgnore]
    public double EntropyBits
    {
        get
        {
            var count = Math.Clamp(Words, MinWords, MaxWords);
            return count * Math.Log2(WordList.Count) + (IncludeNumber ? Math.Log2(10) + Math.Log2(count) : 0);
        }
    }

    public string Generate()
    {
        var list = WordList;
        var picked = new string[Math.Clamp(Words, MinWords, MaxWords)];
        for (var i = 0; i < picked.Length; i++)
        {
            var word = list[PasswordGenerator.Uniform(list.Count)];
            picked[i] = Capitalize ? Capitalized(word) : word;
        }

        if (IncludeNumber)
        {
            var i = PasswordGenerator.Uniform(picked.Length);
            picked[i] += PasswordGenerator.Uniform(10).ToString(CultureInfo.InvariantCulture);
        }

        return string.Join(Separator, picked);
    }

    internal static string Capitalized(string word) => char.ToUpperInvariant(word[0]) + word[1..];

    private static IReadOnlyList<string> LoadWordList()
    {
        using var stream = typeof(PassphraseGenerator).Assembly.GetManifestResourceStream("eff_large_wordlist.txt")
            ?? throw new InvalidOperationException("The word list is not embedded");
        using var reader = new StreamReader(stream);
        var words = new List<string>(capacity: 7776);
        while (reader.ReadLine() is { } line)
        {
            var parts = line.Split('\t', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 0)
            {
                words.Add(parts[^1]);
            }
        }

        return words;
    }
}
