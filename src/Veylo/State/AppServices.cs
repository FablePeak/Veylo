using System.Globalization;
using Veylo.Bridge;
using Veylo.Browser;
using Veylo.Icons;
using Veylo.Services;
using Veylo.Sessions;
using Veylo.Updates;
using Veylo.Vault;

namespace Veylo.State;

/// <summary>What the system needs to show notifications of the app, to say which one was clicked and to drop them.</summary>
public interface INotificationSupport : IDisposable
{
    /// <param name="clicked">Gets the notification's id and the button's, null beside the buttons. Called on any thread.</param>
    void Listen(Action<string, string?> clicked);

    /// <summary>Takes a notification off the screen and out of the system's list.</summary>
    void Close(string notification);
}

/// <summary>Whether the app starts when the user signs in.</summary>
public interface IStartAtLogin
{
    bool IsOn { get; }

    /// <summary>False when the system did not allow the change.</summary>
    bool Set(bool on);
}

/// <summary>The file of the running program.</summary>
public interface IProgram
{
    /// <summary>Puts another version in its place. Throws when the folder does not allow it.</summary>
    void Replace(byte[] contents);

    /// <summary>Closes the app and starts the file that is there now.</summary>
    void Restart();
}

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

    /// <summary>Lets Windows show the app's notifications and tell of clicks on them; null where that is not needed.</summary>
    public INotificationSupport? NotificationSupport { get; init; }

    /// <summary>Reads the page a browser has open; null where that is not possible.</summary>
    public IOpenPageReader? OpenPage { get; init; }

    public IClipboardAccess? Clipboard { get; set; }

    /// <summary>Where the browser extension's host reaches the app; null where that is not possible.</summary>
    public IBrowserChannel? BrowserChannel { get; init; }

    /// <summary>Connects browsers to the host beside the app; null where that is not possible.</summary>
    public BrowserRegistrar? BrowserRegistrar { get; init; }

    /// <summary>Starts the app when the user signs in to Windows; null where that is not possible.</summary>
    public IStartAtLogin? StartAtLogin { get; init; }

    /// <summary>What a program file says it is, to name a browser in an approval.</summary>
    public Func<string, string?> ProgramName { get; init; } = _ => null;

    /// <summary>Reaches the public services, such as the breach check; null where nothing may go to the network.</summary>
    public HttpMessageHandler? Web { get; init; }

    /// <summary>Where newer versions of the app are; null where nothing may go to the network.</summary>
    public UpdateFeed? Updates { get; init; }

    /// <summary>The running program, for an update; null where it cannot be replaced.</summary>
    public IProgram? Program { get; init; }

    /// <summary>The list of sites that offer two-step login; null where there is no network or disk.</summary>
    public TwoFactorDirectory? TwoFactor { get; init; }

    /// <summary>Null when there is no PIN unlock.</summary>
    public PinStore? Pins { get; init; }

    public HelloStore? Hello { get; init; }

    /// <summary>Whether this is the account's master password; null checks the saved account.</summary>
    public Func<string, string, bool>? CheckMasterPassword { get; init; }

    /// <summary>Gives unused memory back to the system; null leaves it to the runtime.</summary>
    public Action? FreeMemory { get; init; }

    public CultureInfo SystemCulture { get; init; } = CultureInfo.CurrentUICulture;

    /// <summary>The vaults the demo starts with.</summary>
    public IReadOnlyList<IVaultSource> DemoSources { get; init; } = [];
}
