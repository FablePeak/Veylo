using System.Text.Json;

namespace Veylo.Bridge;

public enum BrowserFamily
{
    Chromium,
    Firefox,
}

/// <summary>A browser that can be connected, and where in the user's registry it looks for hosts.</summary>
/// <param name="Store">The extension in the browser's own store; null while it is not there.</param>
public sealed record ConnectableBrowser(string Id, string Title, BrowserFamily Family, string RegistryPath, Uri? Store = null);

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

    /// <summary>Given by Microsoft Edge Add-ons.</summary>
    const string EdgeExtensionId = "bcmebdfjjbajbojegojenboookcmjmjd";

    /// <summary>The IDs the stores gave the extension: each store signs it with a key of its own.</summary>
    // TODO: the ID of the Chrome Web Store, once the extension is there; see docs/store/README.md.
    public static IReadOnlyList<string> StoreExtensionIds { get; } = [EdgeExtensionId];

    /// <summary>Every extension a Chromium browser may start the host for.</summary>
    public static IReadOnlyList<string> ChromiumExtensionIds { get; } = [ChromeExtensionId, .. StoreExtensionIds];

    /// <summary>The usual name of the app's file.</summary>
    public const string AppFileName = "Veylo.Desktop.exe";

    /// <summary>The host's file beside an app of the usual name.</summary>
    public const string HostFileName = "Veylo.BrowserHost.exe";

    const string HostEnding = ".BrowserHost.exe";

    /// <summary>
    /// The host's file beside an app of that name. The host answers to one program only, and an app that was renamed
    /// or downloaded under another name is found by the name of the host.
    /// </summary>
    public static string HostFileFor(string appFile) =>
        string.Equals(appFile, AppFileName, StringComparison.OrdinalIgnoreCase)
            ? HostFileName
            : Path.GetFileNameWithoutExtension(appFile) + HostEnding;

    /// <summary>The app a host of that name belongs to.</summary>
    public static string AppFileFor(string hostFile) =>
        string.Equals(hostFile, HostFileName, StringComparison.OrdinalIgnoreCase)
        || !hostFile.EndsWith(HostEnding, StringComparison.OrdinalIgnoreCase)
            ? AppFileName
            : hostFile[..^HostEnding.Length] + ".exe";

    // Each path is the one of the browser's own documentation. Brave and Vivaldi document none, so these follow their
    // product folders.
    public static IReadOnlyList<ConnectableBrowser> Browsers { get; } =
    [
        new("chrome", "Google Chrome", BrowserFamily.Chromium, @"Software\Google\Chrome\NativeMessagingHosts"),
        new("edge", "Microsoft Edge", BrowserFamily.Chromium, @"Software\Microsoft\Edge\NativeMessagingHosts",
            new Uri($"https://microsoftedge.microsoft.com/addons/detail/veylo/{EdgeExtensionId}")),
        new("firefox", "Firefox", BrowserFamily.Firefox, @"Software\Mozilla\NativeMessagingHosts"),
        new("chromium", "Chromium", BrowserFamily.Chromium, @"Software\Chromium\NativeMessagingHosts"),
        new("brave", "Brave", BrowserFamily.Chromium, @"Software\BraveSoftware\Brave-Browser\NativeMessagingHosts"),
        new("vivaldi", "Vivaldi", BrowserFamily.Chromium, @"Software\Vivaldi\NativeMessagingHosts"),
    ];

    /// <summary>Where a Chromium browser lists its extensions.</summary>
    public static string ExtensionsPage(ConnectableBrowser browser) =>
        browser.Id is "edge" or "brave" or "vivaldi" ? browser.Id + "://extensions" : "chrome://extensions";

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
                foreach (var id in ChromiumExtensionIds) json.WriteStringValue($"chrome-extension://{id}/");
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return buffer.ToArray();
    }
}

/// <summary>Connects browsers to the host beside the app, and takes the registration away again.</summary>
/// <param name="appFile">The file name of the running app.</param>
/// <param name="host">The host the app carries inside itself; null when it has to lie beside the app already.</param>
public sealed class BrowserRegistrar(
    IUserRegistry registry, string appFolder, string appFile = NativeHost.AppFileName, Func<byte[]?>? host = null)
{
    public string HostPath => Path.Combine(appFolder, NativeHost.HostFileFor(appFile));

    public bool HasHost => File.Exists(HostPath) || Carried is not null;

    byte[]? _carried;

    byte[]? Carried => _carried ??= host?.Invoke();

    public ConnectionState State(ConnectableBrowser browser)
    {
        if (registry.Read(Key(browser)) is not { } manifest) return ConnectionState.NotConnected;
        return string.Equals(manifest, ManifestPath(browser), StringComparison.OrdinalIgnoreCase)
            ? ConnectionState.Connected
            : ConnectionState.OtherCopy;
    }

    /// <summary>Whether any browser is registered for this copy.</summary>
    public bool IsAnyConnected() => NativeHost.Browsers.Any(browser => State(browser) == ConnectionState.Connected);

    /// <summary>
    /// After an update or a new name of the app, the browsers that are connected get the host that belongs to it.
    /// </summary>
    /// <exception cref="IOException">The files cannot be written beside the app.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder does not allow it.</exception>
    public void Refresh()
    {
        if (Carried is null) return;
        foreach (var family in NativeHost.Browsers.Where(browser => State(browser) == ConnectionState.Connected)
                     .DistinctBy(browser => browser.Family))
        {
            WriteFiles(family);
        }
    }

    void WriteFiles(ConnectableBrowser browser)
    {
        if (Carried is { } carried) Write(HostPath, carried);
        Write(ManifestPath(browser), NativeHost.Manifest(browser.Family, HostPath));

        static void Write(string path, byte[] contents)
        {
            if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(contents)) return;
            ProgramFiles.Replace(path, contents);
        }
    }

    /// <exception cref="IOException">The manifest cannot be written beside the app.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder or the registry does not allow it.</exception>
    public void Connect(ConnectableBrowser browser)
    {
        WriteFiles(browser);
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
        // The app can put its host there again. One that a browser still runs is left.
        if (Carried is not null && !IsAnyConnected()) ProgramFiles.TryDelete(HostPath);
    }

    string ManifestPath(ConnectableBrowser browser) => Path.Combine(appFolder, NativeHost.ManifestFileName(browser.Family));

    static string Key(ConnectableBrowser browser) => $@"{browser.RegistryPath}\{NativeHost.Name}";
}
