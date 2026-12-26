using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace Veylo.Vault;

/// <summary>
/// The providers a "Sign in with" login can name. The browser extension finds the button; the app only accepts these.
/// </summary>
public enum SignInProvider
{
    Google,
    Apple,
    Microsoft,
    GitHub,
    Facebook,
    X,
    Amazon,
    Discord,
    Slack,
    LinkedIn,
    GitLab,
    Twitch,
}

/// <summary>
/// A "Sign in with" is saved as a text custom field ("Sign in with" = "Google"), which every Bitwarden client shows and
/// an export keeps.
/// </summary>
public static partial class SignInProviders
{
    public const string FieldName = "Sign in with";

    private static readonly FrozenDictionary<string, SignInProvider> s_byName =
        Enum.GetValues<SignInProvider>().ToFrozenDictionary(DisplayName, StringComparer.OrdinalIgnoreCase);

    public static string DisplayName(this SignInProvider provider) => provider.ToString();

    /// <summary>What the extension and the app call it on the wire: "google", "github".</summary>
    public static string Id(this SignInProvider provider) => provider.ToString().ToLowerInvariant();

    /// <summary>Only the exact wire name; a page cannot name a provider that is not on the list.</summary>
    public static SignInProvider? FromId(string? id) =>
        id is not null && s_byName.TryGetValue(id, out var provider) && provider.Id() == id ? provider : null;

    /// <summary>A field value typed by hand or by another client: "Google", "google", "Sign in with Apple".</summary>
    public static SignInProvider? FromFieldValue(string value)
    {
        var text = value.Trim();
        const string Prefix = "sign in with ";
        if (text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) text = text[Prefix.Length..];
        if (text.Equals("twitter", StringComparison.OrdinalIgnoreCase)) return SignInProvider.X;
        return s_byName.TryGetValue(text, out var provider) ? provider : null;
    }

    /// <summary>The provider this login signs in with, from its "Sign in with" text field.</summary>
    public static SignInProvider? SignInWith(this VaultItem item) =>
        item.CustomFields
            .Where(field => field.Kind == CustomFieldKind.Text
                && field.Name.Equals(FieldName, StringComparison.OrdinalIgnoreCase))
            .Select(field => FromFieldValue(field.Value))
            .FirstOrDefault(provider => provider is not null);

    /// <summary>One short address without spaces: what an account chooser shows. Anything else is dropped.</summary>
    public static bool IsEmail(string text) => text.Length <= 254 && Address().IsMatch(text);

    [GeneratedRegex(@"\A[^\s@]+@[^\s@]+\.[^\s@]+\z")]
    private static partial Regex Address();
}
