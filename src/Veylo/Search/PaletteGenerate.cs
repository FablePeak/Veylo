using System.Globalization;
using Veylo.Crypto;
using Veylo.Vault;

namespace Veylo.Search;

/// <summary><c>gen</c>, <c>gen 24</c>, <c>password 16</c>, <c>passphrase</c>, <c>words 5</c>: a new secret in the results.</summary>
public sealed record PaletteGenerate(bool Passphrase, int? Size)
{
    public static PaletteGenerate? Parse(string text)
    {
        var parts = text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is 0 or > 2) return null;
        int? size = null;
        if (parts.Length == 2)
        {
            if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)) return null;
            size = number;
        }

        return parts[0] switch
        {
            "gen" or "generate" or "pwgen" or "pw" or "password" => new(false,
                size is { } length ? Math.Clamp(length, PasswordGenerator.MinLength, PasswordGenerator.MaxLength) : null),
            "passphrase" or "phrase" or "words" => new(true,
                size is { } words ? Math.Clamp(words, PassphraseGenerator.MinWords, PassphraseGenerator.MaxWords) : null),
            _ => null,
        };
    }

    /// <summary>A new value with the generator's saved options and the size asked for.</summary>
    public string Make(GeneratorSettings? saved = null)
    {
        saved ??= new();
        return Passphrase
            ? (saved.Passphrase with { Words = Size ?? saved.Passphrase.Words }).Generate()
            : (saved.Password with { Length = Size ?? saved.Password.Length }).Generate();
    }
}
