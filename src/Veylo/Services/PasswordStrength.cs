namespace Veylo.Services;

public enum StrengthLevel
{
    Weak,
    Fair,
    Strong,
    VeryStrong,
}

/// <summary>A rough strength of a typed password, from its length and the kinds of characters in it.</summary>
public static class PasswordStrength
{
    // A typed password that Watchtower flags must not be labelled fair or strong in the editor.
    public static StrengthLevel ForEditor(string password) =>
        Vault.Watchtower.IsWeak(password) ? StrengthLevel.Weak : Level(Bits(password));

    public static double Bits(string password)
    {
        var pool = 0;
        if (password.Any(char.IsLower)) pool += 26;
        if (password.Any(char.IsUpper)) pool += 26;
        if (password.Any(char.IsNumber)) pool += 10;
        if (password.Any(c => !char.IsLetterOrDigit(c))) pool += 15;
        // Counted as the reader counts: an emoji or a letter with its accent is one.
        return new System.Globalization.StringInfo(password).LengthInTextElements * Math.Log2(Math.Max(pool, 2));
    }

    public static StrengthLevel Level(double bits) => bits switch
    {
        < 40 => StrengthLevel.Weak,
        < 64 => StrengthLevel.Fair,
        < 90 => StrengthLevel.Strong,
        _ => StrengthLevel.VeryStrong,
    };
}
