using AwAUI.Platform;
using AwAUI.UI;

namespace Veylo.Tray;

/// <summary>A system-wide shortcut as text, such as "Ctrl+Shift+Space". This is how it is saved and shown.</summary>
public static class HotKeyText
{
    /// <returns>Null when the text is empty or not a shortcut that may be registered.</returns>
    public static GlobalHotKeyGesture? Parse(string text)
    {
        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < 2) return null;
        var modifiers = KeyModifiers.None;
        foreach (var part in parts[..^1])
        {
            switch (part)
            {
                case "Ctrl": modifiers |= KeyModifiers.Control; break;
                case "Alt": modifiers |= KeyModifiers.Alt; break;
                case "Shift": modifiers |= KeyModifiers.Shift; break;
                case "Win": modifiers |= KeyModifiers.Meta; break;
                default: return null;
            }
        }

        var name = parts[^1] switch
        {
            [>= 'A' and <= 'Z'] letter => "Key" + letter,
            [>= '0' and <= '9'] digit => "Digit" + digit,
            var other => other,
        };
        return Enum.TryParse<PhysicalKey>(name, out var key) && Enum.IsDefined(key) && Allowed(key, modifiers)
            ? new GlobalHotKeyGesture(key, modifiers)
            : null;
    }

    /// <returns>Null when these keys may not be a system-wide shortcut.</returns>
    public static string? Format(PhysicalKey key, KeyModifiers modifiers)
    {
        if (!Allowed(key, modifiers)) return null;
        var name = key.ToString();
        if (name.Length == 4 && name.StartsWith("Key", StringComparison.Ordinal)) name = name[3..];
        else if (name.Length == 6 && name.StartsWith("Digit", StringComparison.Ordinal)) name = name[5..];

        List<string> parts = [];
        if (modifiers.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(KeyModifiers.Meta)) parts.Add("Win");
        parts.Add(name);
        return string.Join('+', parts);
    }

    // A shortcut takes its keys away from every program, so it needs Ctrl, Alt or Win: Shift alone only makes capitals.
    // AltGr arrives as Ctrl+Alt on some layouts and types letters there, so it is left out.
    static bool Allowed(PhysicalKey key, KeyModifiers modifiers) =>
        (modifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) != 0
        && !modifiers.HasFlag(KeyModifiers.AltGraph)
        && IsMainKey(key.ToString());

    static bool IsMainKey(string name) =>
        name.StartsWith("Key", StringComparison.Ordinal) && name.Length == 4
        || name.StartsWith("Digit", StringComparison.Ordinal) && name.Length == 6
        || name.Length is 2 or 3 && name[0] == 'F' && char.IsAsciiDigit(name[1])
        || name is "Space" or "Insert" or "Home" or "End" or "PageUp" or "PageDown";
}
