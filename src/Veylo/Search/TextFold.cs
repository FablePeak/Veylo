using System.Globalization;
using System.Text;

namespace Veylo.Search;

/// <summary>Text without case and accents, for matching: "Đăng nhập" is found by "dang nhap".</summary>
public static class TextFold
{
    public static string Fold(string text) => Fold(text, origins: null);

    /// <summary>
    /// The same folding, which also notes for every character of the result the index in <paramref name="text"/> it
    /// came from, because folding changes the length. Nothing is noted when both have the same indices.
    /// </summary>
    internal static string Fold(string text, List<int>? origins)
    {
        // Most hosts and usernames already have their searchable form.
        if (Ascii.IsValid(text)) return text.ToLowerInvariant();

        string decomposed;
        List<int>? sources = null;
        try
        {
            decomposed = text.Normalize(NormalizationForm.FormD);
            if (origins is not null) sources = Sources(text, decomposed.Length);
        }
        catch (ArgumentException)
        {
            // Half of a surrogate pair: compare the text as it is.
            decomposed = text;
        }

        var folded = new StringBuilder(decomposed.Length);
        for (var i = 0; i < decomposed.Length; i++)
        {
            var c = decomposed[i];
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            // "đ" is a letter of its own to Unicode; people type "d".
            folded.Append(c is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(c));
            origins?.Add(sources is null ? i : sources[i]);
        }

        return folded.ToString();
    }

    /// <summary>
    /// Where each character of the decomposed text came from. Decomposing a text decomposes each of its characters,
    /// and then only moves the marks of one letter among themselves.
    /// </summary>
    static List<int> Sources(string text, int length)
    {
        List<int> sources = [with(capacity: length)];
        for (var i = 0; i < text.Length;)
        {
            var size = char.IsSurrogatePair(text, i) ? 2 : 1;
            var parts = text.Substring(i, size).Normalize(NormalizationForm.FormD).Length;
            for (var part = 0; part < parts; part++) sources.Add(i);
            i += size;
        }

        return sources;
    }

    public static string[] Words(string text) => Fold(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
