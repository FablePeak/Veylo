using System.Text.Json;

namespace Veylo.Bridge;

public enum BrowserFamily
{
    Chromium,
    Firefox,
}

/// <summary>A browser that can be connected, and where in the user's registry it looks for hosts.</summary>
public sealed record ConnectableBrowser(string Id, string Title, BrowserFamily Family, string RegistryPath);

public enum ConnectionState
{
    NotConnected,
    Connected,

    /// <summary>Registered for a copy of Veylo in another folder.</summary>
    OtherCopy,
}

/// <summary>The user's part of the registry, as far as registering the host needs it.</summary>
public interface IUserRegistry
{
    /// <returns>The key's default value, or null when there is no key.</returns>
    string? Read(string key);

    void Write(string key, string value);

    void Delete(string key);
}

/// <summary>The native messaging host: its name, the extension that may start it, and each browser's place for it.</summary>
public static class NativeHost
{
    /// <summary>The same as <c>HOST</c> in <c>extension/entrypoints/background.ts</c>.</summary>
    public const string Name = "io.github.fablepeak.veylo";

    /// <summary>The same as <c>gecko.id</c> in <c>extension/wxt.config.ts</c>.</summary>
    public const string FirefoxExtensionId = "veylo@fablepeak.github.io";

    /// <summary>Follows from the public <c>key</c> in <c>extension/wxt.config.ts</c>.</summary>
    public const string ChromeExtensionId = "dadkddpagjdhamdmfgcibobbkgeijfaa";

    /// <summary>The host's file, which lies beside the app.</summary>
    public const string HostFileName = "Veylo.BrowserHost.exe";

    // Each path is the one of the browser's own documentation. Brave and Vivaldi document none, so these follow their
    // product folders.
    public static IReadOnlyList<ConnectableBrowser> Browsers { get; } =
    [
        new("chrome", "Google Chrome", BrowserFamily.Chromium, @"Software\Google\Chrome\NativeMessagingHosts"),
        new("edge", "Microsoft Edge", BrowserFamily.Chromium, @"Software\Microsoft\Edge\NativeMessagingHosts"),
        new("firefox", "Firefox", BrowserFamily.Firefox, @"Software\Mozilla\NativeMessagingHosts"),
        new("chromium", "Chromium", BrowserFamily.Chromium, @"Software\Chromium\NativeMessagingHosts"),
        new("brave", "Brave", BrowserFamily.Chromium, @"Software\BraveSoftware\Brave-Browser\NativeMessagingHosts"),
        new("vivaldi", "Vivaldi", BrowserFamily.Chromium, @"Software\Vivaldi\NativeMessagingHosts"),
    ];

    public static string ManifestFileName(BrowserFamily family) =>
        family == BrowserFamily.Firefox ? Name + ".firefox.json" : Name + ".chromium.json";

    public static byte[] Manifest(BrowserFamily family, string hostPath)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteString("name", Name);
            json.WriteString("description", "Veylo");
            json.WriteString("path", hostPath);
            json.WriteString("type", "stdio");
            if (family == BrowserFamily.Firefox)
            {
                json.WriteStartArray("allowed_extensions");
                json.WriteStringValue(FirefoxExtensionId);
            }
            else
            {
                json.WriteStartArray("allowed_origins");
                json.WriteStringValue($"chrome-extension://{ChromeExtensionId}/");
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return buffer.ToArray();
    }
}

/// <summary>Connects browsers to the host that lies beside the app, and takes the registration away again.</summary>
public sealed class BrowserRegistrar(IUserRegistry registry, string appFolder)
{
    public string HostPath => Path.Combine(appFolder, NativeHost.HostFileName);

    public bool HasHost => File.Exists(HostPath);

    public ConnectionState State(ConnectableBrowser browser)
    {
        if (registry.Read(Key(browser)) is not { } manifest) return ConnectionState.NotConnected;
        return string.Equals(manifest, ManifestPath(browser), StringComparison.OrdinalIgnoreCase)
            ? ConnectionState.Connected
            : ConnectionState.OtherCopy;
    }

    /// <summary>Whether any browser is registered for this copy.</summary>
    public bool IsAnyConnected() => NativeHost.Browsers.Any(browser => State(browser) == ConnectionState.Connected);

    /// <exception cref="IOException">The manifest cannot be written beside the app.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder or the registry does not allow it.</exception>
    public void Connect(ConnectableBrowser browser)
    {
        File.WriteAllBytes(ManifestPath(browser), NativeHost.Manifest(browser.Family, HostPath));
        registry.Write(Key(browser), ManifestPath(browser));
    }

    public void Remove(ConnectableBrowser browser)
    {
        registry.Delete(Key(browser));
        // The manifest is shared by a family: it goes with the last browser that names it.
        if (NativeHost.Browsers.Any(other => other.Family == browser.Family && State(other) == ConnectionState.Connected))
        {
            return;
        }

        File.Delete(ManifestPath(browser));
    }

    string ManifestPath(ConnectableBrowser browser) => Path.Combine(appFolder, NativeHost.ManifestFileName(browser.Family));

    static string Key(ConnectableBrowser browser) => $@"{browser.RegistryPath}\{NativeHost.Name}";
}
