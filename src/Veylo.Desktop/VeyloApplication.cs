using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;
using Veylo.Bridge;
using Veylo.Browser;
using Veylo.Icons;
using Veylo.Services;
using Veylo.Sessions;
using Veylo.State;
using Veylo.Tray;
using Veylo.Updates;
using Veylo.Vault;

namespace Veylo.Desktop;

/// <summary>Builds the app's services and its window. The demo has no network or saved account.</summary>
sealed class VeyloApplication : Application
{
    AppModel? _model;
    TempAttachments? _attachments;
    WindowGuard? _guard;
    QuickAccess? _quickAccess;

    protected override Node? CreateMainView()
    {
        var demo = System.Environment.GetCommandLineArgs().Contains("--demo");
        var attachments = TempAttachments.ForWindow(Path.GetTempPath(), demo);
        // Copies left by a run that did not end by locking.
        attachments.Clear();
        var model = new AppModel(demo ? DemoServices(attachments) : Services(attachments));
        model.Start();
        if (!demo) _ = LoadIconsAsync(model);
        _model = model;
        _attachments = attachments;
        return new RootPage { App = model };
    }

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (_model is not { } model || WindowManager is not { } windows || !OperatingSystem.IsWindows()) return;
        _guard = new WindowGuard(model, windows);
        if (Lifetime is DesktopApplicationLifetime { MainWindow: { } main } desktop)
        {
            // The palette and the tray panel do not keep the program alive; the main window does, also while hidden.
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
            _quickAccess = new QuickAccess(model, this, main, () => desktop.Shutdown(0), new ForegroundWindow());
            // Starting Veylo again while it is hidden brings the window back.
            if (Platform.Get<IAppActivationService>() is { } activation) activation.Activated += _ => _quickAccess.ShowMain();
        }
    }

    public override void OnExit(int exitCode)
    {
        // Gives the shortcuts and the tray icon back to Windows.
        _quickAccess?.Dispose();
        // The clipboard answers at once on Windows, so this is done before the process ends. Another program may hold
        // it for a moment; no timer runs any more, so the next tries are made here.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            _ = _model?.ClearClipboardAsync();
            if (_model is not { HasPendingClear: true }) break;
            Thread.Sleep(50);
        }

        _attachments?.Clear();
        base.OnExit(exitCode);
    }

    protected override void ConfigureMainWindow(WindowOptions options)
    {
        options.Title = "Veylo";
        // The title bar does not take the icon of the program by itself.
        options.Icon = TrayPicture.Make();
        options.Size = new Size(1240, 820);
        options.MinWidth = 880;
        options.MinHeight = 560;
    }

    AppServices DemoServices(TempAttachments attachments) => new()
    {
        DemoSources =
        [
            new SampleVaultSource(TimeProvider.System)
            {
                // To look at the notice about a wrong clock; there is no server to compare with.
                Clock = System.Environment.GetCommandLineArgs().Contains("--slow-clock")
                    ? ServerClock.Read(DateTimeOffset.UtcNow.AddSeconds(51), TimeSpan.Zero, TimeProvider.System)
                    : null,
            },
        ],
        Attachments = attachments,
        Ssh = new SshLauncher(),
        Screen = Screen(),
        OpenPage = PageReader(),
        BrowserChannel = BrowserChannel(),
        BrowserRegistrar = Registrar(),
        ProgramName = ProgramFile.Name,
        StartAtLogin = StartAtLogin(),
        NotificationSupport = NotificationClicks(),
    };

    internal static TempAttachments Attachments() => TempAttachments.ForWindow(Path.GetTempPath(), demo: false);

    // The host lies beside the app.
    static PipeBrowserChannel? BrowserChannel() =>
        OperatingSystem.IsWindows()
            ? new PipeBrowserChannel(Path.Combine(AppContext.BaseDirectory, NativeHost.HostFileFor(ProgramName)))
            : null;

    internal static BrowserRegistrar? Registrar() =>
        OperatingSystem.IsWindows()
            ? new BrowserRegistrar(new UserRegistry(), AppContext.BaseDirectory, ProgramName, CarriedHost)
            : null;

    // Read once, at the start: an update renames the file that runs.
    internal static readonly string? ProgramPath = System.Environment.ProcessPath;

    static string ProgramName => Path.GetFileName(ProgramPath) ?? NativeHost.AppFileName;

    /// <summary>The browser host inside a published program (see the project file); null in a normal build.</summary>
    static byte[]? CarriedHost()
    {
        using var host = typeof(VeyloApplication).Assembly.GetManifestResourceStream(NativeHost.HostFileName + ".gz");
        if (host is null) return null;
        // The final four bytes of this single gzip member give the original host size.
        Span<byte> size = stackalloc byte[4];
        host.Seek(-size.Length, SeekOrigin.End);
        host.ReadExactly(size);
        host.Position = 0;
        var contents = new byte[BinaryPrimitives.ReadInt32LittleEndian(size)];
        using var gzip = new GZipStream(host, CompressionMode.Decompress);
        gzip.ReadExactly(contents);
        if (gzip.ReadByte() != -1) throw new InvalidDataException();
        return contents;
    }

    static RunAtLogin? StartAtLogin() =>
        OperatingSystem.IsWindows() && ProgramPath is { } program ? new RunAtLogin(program) : null;

    // The same name AwAUI sends notifications as; no other is chosen in Program.cs.
    static readonly string? NotificationSender = typeof(VeyloApplication).Assembly.GetName().Name;

    internal static NotificationName? Notifications() =>
        OperatingSystem.IsWindows() && NotificationSender is { } id
            ? new NotificationName(NotificationName.UserClasses, id, NotificationName.VeyloActivator)
            : null;

    static NotificationClicks? NotificationClicks() =>
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041) && NotificationSender is { } id && Notifications() is { } name
            ? new NotificationClicks(name, notification => NotificationHistory.Remove(id, notification))
            : null;

    static BrowserPageReader? PageReader() => OperatingSystem.IsWindows() ? new BrowserPageReader() : null;

    ScreenCapture? Screen() =>
        OperatingSystem.IsWindows() ? new ScreenCapture(() => (Lifetime as DesktopApplicationLifetime)?.MainWindow) : null;

    internal static string DataFolder =>
        Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "Veylo");

    AppServices Services(TempAttachments attachments)
    {
        var protector = new DpapiProtector();
        SealedFile.SealPlainFiles(DataFolder, protector);
        var settings = new SettingsStore(DataFolder, protector);
        var saved = settings.Load();
        // Read each time: certificates can be added while the app runs.
        ServerTrust Trust() => new(settings.Load().TrustedCertificates);
        var sessions = new SessionServices
        {
            Store = new AccountStore(DataFolder, new PlatformSecretStore(Platform.SecureStorage), protector),
            MakeClient = (environment, headers) =>
                Connection.MakeClient(environment, saved.DeviceIdentifier, headers, settings.Load().TrustedCertificates),
            MakeSocket = (environment, token, headers) => LiveSync.Connector(
                environment, token, Connection.Headers(headers), Trust().ValidationCallback),
        };
        var sso = OperatingSystem.IsWindows() ? new ProtocolSsoBrowser(Platform, DataFolder) : null;
        // For public services, apart from the server of the account: no cookies are kept or sent.
        var web = new SocketsHttpHandler { UseCookies = false };
        return new AppServices
        {
            Web = web,
            Updates = new UpdateFeed(web),
            Program = ProgramPath is { } program
                ? new RunningProgram(program, () => (Lifetime as DesktopApplicationLifetime)?.Shutdown(0))
                : null,
            TwoFactor = new TwoFactorDirectory(Path.Combine(DataFolder, "2fa-directory.json"), web, TimeProvider.System),
            Sessions = sessions,
            Settings = settings,
            Sso = sso,
            Attachments = attachments,
            Ssh = new SshLauncher(),
            Screen = Screen(),
            OpenPage = PageReader(),
            BrowserChannel = BrowserChannel(),
            BrowserRegistrar = Registrar(),
            ProgramName = ProgramFile.Name,
            StartAtLogin = StartAtLogin(),
            NotificationSupport = NotificationClicks(),
            Pins = OperatingSystem.IsWindows() ? new PinStore(DataFolder, protector) : null,
            Hello = new HelloStore(DataFolder, protector, new WindowsHello()),
            // Aggressive also hands the emptied parts of the heap back to Windows.
            FreeMemory = () => GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true),
        };
    }

    /// <summary>The icon cache needs a key from the Credential Manager, so icons start a moment after the window.</summary>
    async Task LoadIconsAsync(AppModel model)
    {
        try
        {
            var key = await IconKeyAsync(new PlatformSecretStore(Platform.SecureStorage));
            var trust = new ServerTrust(new SettingsStore(DataFolder, new DpapiProtector()).Load().TrustedCertificates);
            var handler = new SocketsHttpHandler { AllowAutoRedirect = false };
            if (trust.ValidationCallback is { } check) handler.SslOptions.RemoteCertificateValidationCallback = check;
            var http = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(20),
                MaxResponseContentBufferSize = 512 * 1024,
            };

            model.Services.Icons = new IconStore(
                Path.Combine(DataFolder, "icons"),
                key,
                async (url, cancel) =>
                {
                    // No redirects: the icon comes from the account's own server or not at all.
                    using var response = await http.GetAsync(url, cancel);
                    return response.IsSuccessStatusCode ? await response.Content.ReadAsByteArrayAsync(cancel) : null;
                },
                () => model.ShowWebsiteIcons);
            model.Show(model.Phase);
        }
        catch (Exception)
        {
            // The app works without icons.
        }
    }

    /// <summary>The key of the icon cache, made on the first start.</summary>
    static async Task<byte[]> IconKeyAsync(ISecretStore secrets)
    {
        const string Name = IconStore.KeyName;
        const int Bytes = 32;
        var key = new byte[Bytes];
        if (await secrets.GetAsync(Name, CancellationToken.None) is { } saved
            && Convert.TryFromBase64String(saved, key, out var length) && length == Bytes)
        {
            return key;
        }

        RandomNumberGenerator.Fill(key);
        await secrets.SetAsync(Name, Convert.ToBase64String(key), CancellationToken.None);
        return key;
    }
}
