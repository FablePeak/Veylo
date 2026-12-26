namespace Veylo.Vault;

/// <summary>
/// Per-service URLs for a self-hosted server ("Custom environment"). Any empty one is derived like the official
/// clients do: base + suffix, else web vault + suffix.
/// </summary>
public sealed record CustomUrls(
    Uri? Base = null,
    Uri? WebVault = null,
    Uri? Api = null,
    Uri? Identity = null,
    Uri? Icons = null,
    Uri? Notifications = null)
{
    /// <summary>The explicit URL, else base + suffix, else web vault + suffix.</summary>
    internal Uri? Resolve(Uri? given, string suffix)
    {
        if (given is not null)
        {
            return given.WithTrailingSlash();
        }

        return (Base ?? WebVault)?.Append(suffix + "/");
    }

    public bool IsUsable => Resolve(Api, "api") is not null && Resolve(Identity, "identity") is not null;
}

/// <summary>Where an account lives: the official Bitwarden cloud or a self-hosted (Vaultwarden) server.</summary>
public closed record ServerEnvironment
{
    public sealed record BitwardenUs : ServerEnvironment;

    public sealed record BitwardenEu : ServerEnvironment;

    public sealed record SelfHosted(Uri Base) : ServerEnvironment;

    /// <summary>Self-hosted with some services on their own URLs.</summary>
    public sealed record Custom(CustomUrls Urls) : ServerEnvironment;

    /// <summary>Stands in for a custom service that has no URL at all; it resolves nowhere.</summary>
    private static readonly Uri Unusable = new("https://invalid.invalid/");

    public static ServerEnvironment Us { get; } = new BitwardenUs();

    public static ServerEnvironment Eu { get; } = new BitwardenEu();

    public Uri ApiUrl => this switch
    {
        BitwardenUs => new Uri("https://api.bitwarden.com/"),
        BitwardenEu => new Uri("https://api.bitwarden.eu/"),
        SelfHosted server => server.Base.Append("api/"),
        Custom custom => custom.Urls.Resolve(custom.Urls.Api, "api") ?? Unusable,
    };

    public Uri IdentityUrl => this switch
    {
        BitwardenUs => new Uri("https://identity.bitwarden.com/"),
        BitwardenEu => new Uri("https://identity.bitwarden.eu/"),
        SelfHosted server => server.Base.Append("identity/"),
        Custom custom => custom.Urls.Resolve(custom.Urls.Identity, "identity") ?? Unusable,
    };

    /// <summary>Icon service root: <c>&lt;IconsUrl&gt;/&lt;domain&gt;/icon.png</c>.</summary>
    public Uri? IconsUrl => this switch
    {
        BitwardenUs or BitwardenEu => new Uri("https://icons.bitwarden.net/"),
        SelfHosted server => server.Base.Append("icons/"),
        Custom custom => custom.Urls.Resolve(custom.Urls.Icons, "icons"),
    };

    /// <summary>The live-update hub (upstream declares it in LiveSync).</summary>
    public Uri NotificationsUrl => this switch
    {
        BitwardenUs => new Uri("https://notifications.bitwarden.com/hub"),
        BitwardenEu => new Uri("https://notifications.bitwarden.eu/hub"),
        SelfHosted server => server.Base.Append("notifications/hub"),
        Custom custom => (custom.Urls.Resolve(custom.Urls.Notifications, "notifications") ?? Unusable).Append("hub"),
    };

    public bool IsOfficialCloud => this switch
    {
        BitwardenUs or BitwardenEu => true,
        SelfHosted or Custom => false,
    };

    /// <summary>Short label for the UI, such as "bitwarden.com" or "vault.home.arpa".</summary>
    public string DisplayHost => this switch
    {
        BitwardenUs => "bitwarden.com",
        BitwardenEu => "bitwarden.eu",
        SelfHosted server => server.Base.Host,
        Custom custom => (custom.Urls.WebVault ?? custom.Urls.Base ?? custom.Urls.Api)?.Host ?? "custom",
    };
}

internal static class UriPaths
{
    public static Uri WithTrailingSlash(this Uri uri)
    {
        var text = uri.AbsoluteUri;
        return text.EndsWith('/') ? uri : new Uri(text + "/");
    }

    /// <summary>Adds <paramref name="path"/> under the URL, keeping the path it already has.</summary>
    public static Uri Append(this Uri uri, string path) => new(uri.WithTrailingSlash().AbsoluteUri + path);
}
