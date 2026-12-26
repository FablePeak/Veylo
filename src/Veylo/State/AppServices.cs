using System.Globalization;
using Veylo.Icons;
using Veylo.Services;
using Veylo.Sessions;
using Veylo.Vault;

namespace Veylo.State;

/// <summary>What the app needs from outside. The demo has no <see cref="Sessions"/>: no network and no disk.</summary>
public sealed class AppServices
{
    public TimeProvider Time { get; init; } = TimeProvider.System;

    public SessionServices? Sessions { get; init; }

    public SettingsStore? Settings { get; init; }

    public ISsoBrowser? Sso { get; init; }

    public IconStore? Icons { get; set; }

    /// <summary>Where attachments the user opens are decrypted to; null when they cannot be opened.</summary>
    public TempAttachments? Attachments { get; init; }

    public ISshLauncher? Ssh { get; init; }

    /// <summary>Looks at the screen for a QR code; null where that is not possible.</summary>
    public IScreenCapture? Screen { get; init; }

    /// <summary>Reads the page a browser has open; null where that is not possible.</summary>
    public IOpenPageReader? OpenPage { get; init; }

    public IClipboardAccess? Clipboard { get; set; }

    /// <summary>Reaches the public services, such as the breach check; null where nothing may go to the network.</summary>
    public HttpMessageHandler? Web { get; init; }

    /// <summary>The list of sites that offer two-step login; null where there is no network or disk.</summary>
    public TwoFactorDirectory? TwoFactor { get; init; }

    /// <summary>Null when there is no PIN unlock.</summary>
    public PinStore? Pins { get; init; }

    /// <summary>Whether this is the account's master password; null checks the saved account.</summary>
    public Func<string, string, bool>? CheckMasterPassword { get; init; }

    public CultureInfo SystemCulture { get; init; } = CultureInfo.CurrentUICulture;

    /// <summary>The vaults the demo starts with.</summary>
    public IReadOnlyList<IVaultSource> DemoSources { get; init; } = [];
}
