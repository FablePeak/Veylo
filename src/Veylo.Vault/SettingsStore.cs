using System.Text.Json;
using System.Text.Json.Serialization;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>What happens to an account after the inactivity time.</summary>
public enum TimeoutAction
{
    Lock,
    LogOut,
}

/// <summary>The colours of the app's windows.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ColorTheme>))]
public enum ColorTheme
{
    /// <summary>As Windows is set, and changing with it.</summary>
    System,
    Light,
    Dark,
}

/// <summary>Settings of the app as a whole, in <c>settings.json</c>, sealed for this Windows user.</summary>
public sealed record AppSettings
{
    /// <summary>The identifier of this computer, created once.</summary>
    public required string DeviceIdentifier { get; init; }

    /// <summary>Added CA certificates (public), as PEM or DER data.</summary>
    public IReadOnlyList<byte[]> TrustedCertificates { get; init; } = [];

    /// <summary>"en" or "vi"; null follows Windows.</summary>
    public string? Language { get; init; }

    public ColorTheme Theme { get; init; }

    public bool WebsiteIcons { get; init; } = true;

    /// <summary>Asks GitHub once a day for a newer version of the app.</summary>
    public bool CheckForUpdates { get; init; } = true;

    /// <summary>A new login keeps only the site of its website, without the path.</summary>
    public bool NewItemSiteOnly { get; init; }

    /// <summary>Minutes without activity before an account times out; 0 is never.</summary>
    public int AutoLockMinutes { get; init; } = 15;

    public TimeoutAction TimeoutAction { get; init; } = TimeoutAction.Lock;

    /// <summary>Lock when the computer sleeps or the screen locks.</summary>
    public bool LockOnSleep { get; init; } = true;

    /// <summary>Seconds before automatic clearing. Zero disables the timer. Lock and exit still clear the copy.</summary>
    public int ClipboardSeconds { get; init; } = 30;

    /// <summary>Leaves the app's windows out of screenshots and screen sharing.</summary>
    public bool HideFromCapture { get; init; }

    /// <summary>Stops the movement of the controls, also when Windows does not ask for that.</summary>
    public bool ReduceMotion { get; init; }

    /// <summary>Dialogs cover the page behind them instead of dimming it.</summary>
    public bool ReduceTransparency { get; init; }

    public SearchFilters Filters { get; init; } = new();

    /// <summary>The vault the list is narrowed to: "personal", an organization's id, or null for every vault.</summary>
    public string? SearchVault { get; init; }

    /// <summary>The ids of the items used last from the palette, newest first. Never names or secrets.</summary>
    public IReadOnlyList<string> RecentItems { get; init; } = [];

    /// <summary>Closing the main window leaves the app in the notification area.</summary>
    public bool KeepInTray { get; init; }

    /// <summary>Lists the logins of the page open in the browser. Off until the user turns it on.</summary>
    public bool MatchOpenPage { get; init; }

    /// <summary>Answers the browser extension. Off until the user turns it on.</summary>
    public bool BrowserEnabled { get; init; }

    /// <summary>The extension opens its suggestions when a login field takes focus.</summary>
    public bool BrowserAutoShow { get; init; } = true;

    /// <summary>Filling a login also copies its one-time code, when the page has no field for it.</summary>
    public bool BrowserCopyTotp { get; init; }

    /// <summary>Seconds an approval covers a browser; 0 asks every time, -1 asks once until a vault locks.</summary>
    public int BrowserApprovalSeconds { get; init; } = 600;

    public const string DefaultPaletteHotKey = "Ctrl+Shift+Space";

    /// <summary>The system-wide shortcuts, such as "Ctrl+Shift+Space"; empty is off.</summary>
    public string PaletteHotKey { get; init; } = DefaultPaletteHotKey;

    public string ShowHotKey { get; init; } = "";

    public string GenerateHotKey { get; init; } = "";

    public string LockHotKey { get; init; } = "";

    public GeneratorSettings Generator { get; init; } = new();
}

/// <summary>What the generator page shows.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<GeneratorMode>))]
public enum GeneratorMode
{
    Password,
    Passphrase,
    Username,
    Pin,
    SshKey,
}

/// <summary>The generator as it was last used. The values it made are never in here.</summary>
public sealed record GeneratorSettings
{
    public GeneratorMode Mode { get; set; }

    public PasswordGenerator Password { get; set; } = new();

    public PassphraseGenerator Passphrase { get; set; } = new();

    public UsernameGenerator Username { get; set; } = new();

    public PinGenerator Pin { get; set; } = new();

    /// <summary>The same, with a damaged or edited file's values brought back into range.</summary>
    public GeneratorSettings Sanitized()
    {
        var password = Password ?? new();
        var passphrase = Passphrase ?? new();
        var username = Username ?? new();
        var pin = Pin ?? new();
        var separator = passphrase.Separator ?? "-";
        return new GeneratorSettings
        {
            Mode = Enum.IsDefined(Mode) ? Mode : GeneratorMode.Password,
            Password = password with
            {
                Length = Math.Clamp(password.Length, PasswordGenerator.MinLength, PasswordGenerator.MaxLength),
                MinNumbers = Math.Clamp(password.MinNumbers, 0, 9),
                MinSpecial = Math.Clamp(password.MinSpecial, 0, 9),
            },
            Passphrase = passphrase with
            {
                Words = Math.Clamp(passphrase.Words, PassphraseGenerator.MinWords, PassphraseGenerator.MaxWords),
                Separator = separator.Length > 3 ? separator[..3] : separator,
            },
            Username = username with { Email = username.Email ?? "", Domain = username.Domain ?? "" },
            Pin = pin with { Length = Math.Clamp(pin.Length, PinGenerator.MinLength, PinGenerator.MaxLength) },
        };
    }
}

/// <summary>Reads and writes <see cref="AppSettings"/> in the data folder.</summary>
public sealed class SettingsStore(string dataFolder, IDataProtector protector)
{
    internal const string FileName = "settings.json";

    private readonly string _path = Path.Combine(dataFolder, FileName);

    /// <summary>The saved settings. The first call creates the device identifier and saves it.</summary>
    public AppSettings Load()
    {
        SettingsFile? file = null;
        try
        {
            if (File.Exists(_path) && SealedFile.Read(_path, protector) is { } data)
            {
                file = JsonSerializer.Deserialize(data, StoreJsonContext.Default.SettingsFile);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // Unreadable settings are replaced by the defaults.
        }

        var settings = new AppSettings
        {
            DeviceIdentifier = file?.DeviceIdentifier ?? Connection.NewDeviceIdentifier(),
            TrustedCertificates = file?.TrustedCertificates ?? [],
            Language = file?.Language,
            Theme = file?.Theme is { } theme && Enum.IsDefined(theme) ? theme : ColorTheme.System,
            WebsiteIcons = file?.WebsiteIcons ?? true,
            CheckForUpdates = file?.CheckForUpdates ?? true,
            NewItemSiteOnly = file?.NewItemSiteOnly ?? false,
            AutoLockMinutes = file?.AutoLockMinutes is >= 0 and var minutes ? minutes : 15,
            TimeoutAction = file?.LogOutOnTimeout == true ? TimeoutAction.LogOut : TimeoutAction.Lock,
            LockOnSleep = file?.LockOnSleep ?? true,
            ClipboardSeconds = file?.ClipboardSeconds is >= 0 and var seconds ? seconds : 30,
            HideFromCapture = file?.HideFromCapture ?? false,
            ReduceMotion = file?.ReduceMotion ?? false,
            ReduceTransparency = file?.ReduceTransparency ?? false,
            Filters = file?.Filters ?? new(),
            SearchVault = file?.SearchVault,
            RecentItems = file?.RecentItems ?? [],
            KeepInTray = file?.KeepInTray ?? false,
            MatchOpenPage = file?.MatchOpenPage ?? false,
            BrowserEnabled = file?.BrowserEnabled ?? false,
            BrowserAutoShow = file?.BrowserAutoShow ?? true,
            BrowserCopyTotp = file?.BrowserCopyTotp ?? false,
            BrowserApprovalSeconds = file?.BrowserApprovalSeconds is >= -1 and var approval ? approval : 600,
            PaletteHotKey = file?.PaletteHotKey ?? AppSettings.DefaultPaletteHotKey,
            ShowHotKey = file?.ShowHotKey ?? "",
            GenerateHotKey = file?.GenerateHotKey ?? "",
            LockHotKey = file?.LockHotKey ?? "",
            Generator = (file?.Generator ?? new()).Sanitized(),
        };
        if (file?.DeviceIdentifier is null)
        {
            Save(settings);
        }

        return settings;
    }

    /// <summary>Keeps the settings; a failure leaves the previous file and is reported, not thrown.</summary>
    public bool Save(AppSettings settings)
    {
        var file = new SettingsFile(
            settings.DeviceIdentifier, [.. settings.TrustedCertificates], settings.Language, settings.WebsiteIcons,
            settings.NewItemSiteOnly, settings.AutoLockMinutes, settings.TimeoutAction == TimeoutAction.LogOut,
            settings.LockOnSleep, settings.ClipboardSeconds, settings.HideFromCapture,
            settings.Filters, settings.SearchVault, [.. settings.RecentItems], settings.KeepInTray, settings.MatchOpenPage,
            settings.PaletteHotKey, settings.ShowHotKey, settings.GenerateHotKey, settings.LockHotKey, settings.Generator, settings.BrowserEnabled,
            settings.BrowserAutoShow, settings.BrowserCopyTotp, settings.BrowserApprovalSeconds,
            settings.ReduceMotion, settings.ReduceTransparency, settings.Theme, settings.CheckForUpdates);
        try
        {
            Directory.CreateDirectory(dataFolder);
            SealedFile.Write(_path, JsonSerializer.SerializeToUtf8Bytes(file, StoreJsonContext.Default.SettingsFile), protector);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

internal sealed record SettingsFile(
    string? DeviceIdentifier, byte[][]? TrustedCertificates, string? Language, bool? WebsiteIcons,
    bool? NewItemSiteOnly = null, int? AutoLockMinutes = null, bool? LogOutOnTimeout = null, bool? LockOnSleep = null,
    int? ClipboardSeconds = null, bool? HideFromCapture = null, SearchFilters? Filters = null, string? SearchVault = null,
    string[]? RecentItems = null, bool? KeepInTray = null, bool? MatchOpenPage = null, string? PaletteHotKey = null, string? ShowHotKey = null,
    string? GenerateHotKey = null, string? LockHotKey = null, GeneratorSettings? Generator = null,
    bool? BrowserEnabled = null, bool? BrowserAutoShow = null, bool? BrowserCopyTotp = null,
    int? BrowserApprovalSeconds = null, bool? ReduceMotion = null, bool? ReduceTransparency = null, ColorTheme? Theme = null,
    bool? CheckForUpdates = null);
