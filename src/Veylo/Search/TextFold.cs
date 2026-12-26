using System.Globalization;
using System.Text;

namespace Veylo.Search;

/// <summary>Text without case and accents, for matching: "Đăng nhập" is found by "dang nhap".</summary>
public static class TextFold
{
    public static string Fold(string text)
    {
        // Most hosts and usernames already have their searchable form.
        if (Ascii.IsValid(text)) return text.ToLowerInvariant();

        string decomposed;
        try
        {
            decomposed = text.Normalize(NormalizationForm.FormD);
        }
        catch (ArgumentException)
        {
            // Half of a surrogate pair: compare the text as it is.
            decomposed = text;
        }

        var folded = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            // "đ" is a letter of its own to Unicode; people type "d".
            folded.Append(c is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(c));
        }

        return folded.ToString();
    }

    public static string[] Words(string text) => Fold(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
