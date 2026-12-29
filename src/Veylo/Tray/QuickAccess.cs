using System.ComponentModel;
using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;
using Veylo.Browser;
using Veylo.Crypto;
using Veylo.Services;
using Veylo.State;
using Veylo.ViewModels;
using Veylo.Views;

namespace Veylo.Tray;

/// <summary>The window another program has in front, to give the keyboard back to it.</summary>
public interface IForegroundWindow
{
    /// <returns>0 when there is none, or when it is one of Veylo's own.</returns>
    nint OtherProgram();

    /// <summary>
    /// The window of another program that was used last. A click on the tray icon has already put the taskbar in front.
    /// </summary>
    /// <returns>0 when there is none.</returns>
    nint LastOtherProgram();

    void Activate(nint window);

    /// <summary>Closes the menu selected in the program in front. With one, Windows lets no other window come there.</summary>
    void CloseMenu();

    /// <returns>The name Windows gives the screen that shows most of the window, or null.</returns>
    string? ScreenName(nint window);
}

/// <summary>
/// What reaches Veylo while its window is not in front: the system-wide shortcuts, the tray icon with its panel, and
/// the palette in a window of its own. Everything it registers is given back by <see cref="Dispose"/>.
/// </summary>
public sealed class QuickAccess : IDisposable
{
    // As it opens, the palette lists up to five items and five commands under three headings. All of them fit.
    static readonly Size PaletteSize = new(620, 560);
    static readonly Size TraySize = new(360, 500);

    readonly AppModel _app;
    readonly Application _application;
    readonly Window _main;
    readonly Action _quit;
    readonly IForegroundWindow? _foreground;
    readonly Dictionary<HotKeyAction, (string Keys, GlobalHotKeyRegistration? Registration)> _hotKeys = [];
    readonly TrayIcon? _tray;
    string? _trayText;
    Window? _palette;
    Window? _panel;

    // A browser's question brought the window up: where the keyboard goes back to, and whether it was hidden.
    nint _askedFrom;
    bool _wasHidden;
    bool _asking;

    // The logins a notification was shown for.
    readonly HashSet<string> _notified = [with(StringComparer.Ordinal)];
    bool _listening;
    readonly SynchronizationContext? _ui = SynchronizationContext.Current;

    public QuickAccess(AppModel app, Application application, Window main, Action quit, IForegroundWindow? foreground)
    {
        _app = app;
        _application = application;
        _main = main;
        _quit = quit;
        _foreground = foreground;
        app.ShowRequested += ShowMain;
        app.PaletteRequested += OpenPalette;
        app.PropertyChanged += OnAppChanged;
        app.ApprovalChanged += OnApprovalChanged;
        app.Browser.PendingSavesChanged += OnSavesChanged;
        application.Platform.Notifications.Activated += OnNotification;
        main.ClosingRequested += OnMainClosing;
        _tray = MakeTray();
        Apply();
    }

    void OnAppChanged(object? sender, PropertyChangedEventArgs args) => Apply();

    /// <summary>Follows the settings: the shortcuts, and the tray menu in the chosen language.</summary>
    void Apply()
    {
        // Well before the first notification: Windows takes a few seconds to know the name.
        if (_app.BrowserEnabled && !_listening)
        {
            _listening = true;
            _app.Services.NotificationSupport?.Listen(Clicked);
        }

        HashSet<HotKeyAction> failed = [];
        var service = _application.Platform.HotKeys;
        if (service.IsSupported)
        {
            // All that changed are given back first, so that two can swap their keys.
            HotKeyAction[] changed =
            [
                .. Enum.GetValues<HotKeyAction>().Where(action =>
                    !_hotKeys.TryGetValue(action, out var current) || current.Keys != _app.HotKey(action)),
            ];
            foreach (var action in changed)
            {
                if (_hotKeys.Remove(action, out var old)) old.Registration?.Dispose();
            }

            foreach (var action in changed) _hotKeys[action] = (_app.HotKey(action), Register(service, action));
            foreach (var (action, (keys, registration)) in _hotKeys)
            {
                if (keys.Length > 0 && registration is null) failed.Add(action);
            }
        }

        _app.ReportHotKeys(failed);
        if (_tray is not null && _trayText != _app.Text.Culture.Name + _app.IsDemo) FillMenu(_tray);
    }

    GlobalHotKeyRegistration? Register(GlobalHotKeyService service, HotKeyAction action)
    {
        if (HotKeyText.Parse(_app.HotKey(action)) is not { } gesture) return null;
        try
        {
            return service.Register(gesture, () => Pressed(action));
        }
        catch (Exception error)
        {
            // Another program has the keys. Settings says so.
            System.Diagnostics.Debug.WriteLine(error);
            return null;
        }
    }

    void Pressed(HotKeyAction action)
    {
        _app.NoteActivity();
        switch (action)
        {
            case HotKeyAction.Palette:
                if (_palette is not null) ClosePalette();
                else
                {
                    _foreground?.CloseMenu();
                    OpenPalette();
                }

                break;
            case HotKeyAction.Show:
                _foreground?.CloseMenu();
                ShowMain();
                break;
            case HotKeyAction.Generate:
                _ = _app.CopyAsync(_app.Generator.Password.Generate());
                break;
            case HotKeyAction.Lock:
                _ = _app.LockAsync();
                break;
        }
    }

    public void ShowMain()
    {
        _main.Show();
        _main.BringToFront();
        _main.Activate();
    }

    // The question of a browser is asked in the main window; answering it gives the keyboard back to the browser.
    void OnApprovalChanged()
    {
        if (_app.Approval is not null)
        {
            if (!_asking)
            {
                _asking = true;
                _askedFrom = _foreground?.OtherProgram() ?? 0;
                _wasHidden = !_main.IsVisible;
            }

            ShowMain();
        }
        else if (_asking)
        {
            _asking = false;
            // Before the window goes: only the program in front may hand the front to another.
            if (_askedFrom != 0) _foreground?.Activate(_askedFrom);
            if (_wasHidden) _main.Hide();
        }
    }

    void OnSavesChanged()
    {
        var service = _application.Platform.Notifications;
        if (!service.IsSupported) return;
        var waiting = _app.Browser.PendingSaves.ToDictionary(save => save.Id, StringComparer.Ordinal);
        foreach (var answered in _notified.Where(id => !waiting.ContainsKey(id)).ToList())
        {
            _notified.Remove(answered);
            CloseNotification(answered);
        }

        foreach (var (id, save) in waiting)
        {
            if (_notified.Add(id)) _ = QuietlyAsync(() => NotifyAsync(service, save));
        }
    }

    // Names only: a notification can be read over a shoulder and stays in the list of Windows.
    async Task NotifyAsync(NotificationService service, PendingLoginSave save)
    {
        if (await service.GetPermissionAsync() == NotificationPermission.NotDetermined)
        {
            await service.RequestPermissionAsync();
        }

        var text = _app.Text;
        var request = new NotificationRequest
        {
            Id = NotificationId(save.Id),
            Title = save.Title(text),
            Body = save.Username.Length > 0 ? save.Username + " · " + text.FromYourBrowser(save.Host) : text.FromYourBrowser(save.Host),
        };
        if (service.Capabilities.HasFlag(NotificationCapabilities.Actions))
        {
            request.Actions.Add(new NotificationAction("save", save.Verb(text)));
            request.Actions.Add(new NotificationAction("not-now", text.Ignore));
        }

        await service.ShowAsync(request, CancellationToken.None);
    }

    void OnNotification(NotificationActivatedEventArgs args) => Clicked(args.NotificationId, args.ActionId);

    // A click on the notification, or on one of its buttons. It may arrive on any thread.
    void Clicked(string notification, string? action)
    {
        void Answer()
        {
            if (_app.Browser.PendingSaves.FirstOrDefault(save => NotificationId(save.Id) == notification) is not { } save) return;
            if (action is "save" or "not-now") _app.AnswerSave(save, action == "save");
            else
            {
                ShowMain();
                _app.ShowSaves(true);
            }
        }

        if (_ui is null || _ui == SynchronizationContext.Current) Answer();
        else _ui.Post(_ => Answer(), null);
    }

    void CloseNotification(string save)
    {
        _ = QuietlyAsync(() => _application.Platform.Notifications.CloseAsync(NotificationId(save)));
        _app.Services.NotificationSupport?.Close(NotificationId(save));
    }

    static string NotificationId(string save) => "login-save-" + save;

    static async Task QuietlyAsync(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception error)
        {
            // The list in the app has it either way.
            System.Diagnostics.Debug.WriteLine(error.GetType().Name);
        }
    }

    // Closing the window keeps the program when asked to, and only while there is an icon to bring it back with.
    void OnMainClosing(WindowClosingEventArgs args)
    {
        if (args.Reason != WindowCloseReason.UserClosing || !_app.KeepInTray || _tray is null) return;
        args.Cancel = true;
        _main.Hide();
    }

    public void OpenPalette()
    {
        ClosePanel();
        if (_palette is not null)
        {
            _palette.Activate();
            return;
        }

        var previous = _foreground?.OtherProgram() ?? 0;
        var palette = new PaletteViewModel(_app, fromOtherApp: previous != 0);
        var window = MakePopup(
            new PaletteView { App = _app, Palette = palette, T = _app.Text }, PaletteSize, _app.Text.SearchAndCommands,
            PaletteScreen(
                _application.Platform.Screens, previous == 0 ? _main.CurrentScreen?.Name : _foreground?.ScreenName(previous)),
            screen => new Point(
                screen.X + (screen.Width - PaletteSize.Width) / 2, screen.Y + (screen.Height - PaletteSize.Height) / 4));
        palette.Closed += returnFocus =>
        {
            // Before the window goes: only the program in front may hand the front to another.
            if (returnFocus && previous != 0) _foreground?.Activate(previous);
            window.Close();
        };
        window.Closed += _ =>
        {
            palette.Dispose();
            if (_palette == window) _palette = null;
        };
        _palette = window;
        Show(window);
        _ = ReadPageAsync(previous, page =>
        {
            if (_palette == window) palette.ShowOpenPage(page);
        });
    }

    // Only when the user turned it on. Asked off the UI thread: a browser that hangs must not take Veylo with it.
    async Task ReadPageAsync(nint browser, Action<Uri> show)
    {
        if (!_app.MatchOpenPage || browser == 0 || _app.Services.OpenPage is not { } reader) return;
        if (await Task.Run(() => reader.Read(browser)) is { } page) show(page);
    }

    /// <summary>The screen in use, so that the palette opens where the user looks. The main one when that is unknown.</summary>
    internal static Screen? PaletteScreen(Screens screens, string? inUse) =>
        screens.IsSupported ? screens.All.FirstOrDefault(screen => screen.Name == inUse) ?? screens.Primary : null;

    void ClosePalette() => _palette?.Close();

    void TogglePanel()
    {
        if (_panel is not null)
        {
            ClosePanel();
            return;
        }

        ClosePalette();
        var previous = _foreground?.LastOtherProgram() ?? 0;
        var model = new TrayViewModel(_app);
        var window = MakePopup(
            new TrayPanelView { App = _app, Tray = model, T = _app.Text, OpenPalette = OpenPalette }, TraySize, "Veylo",
            _application.Platform.Screens is { IsSupported: true } screens ? screens.Primary : null,
            screen => new Point(
                screen.X + screen.Width - TraySize.Width - 12, screen.Y + screen.Height - TraySize.Height - 12));
        model.Closed += () => window.Close();
        window.Closed += _ =>
        {
            model.Dispose();
            if (_panel == window) _panel = null;
        };
        _panel = window;
        Show(window);
        if (model.Unlocked) _ = ReadPageAsync(previous, page =>
        {
            if (_panel == window) model.ShowOpenPage(page);
        });
    }

    void ClosePanel() => _panel?.Close();

    Window MakePopup(Node content, Size size, string title, Screen? screen, Func<Rect, Point> place)
    {
        var options = new WindowOptions
        {
            Title = title,
            Size = size,
            Decorations = WindowDecorations.None,
            Resizable = false,
            Topmost = true,
            ShowInTaskbar = false,
        };
        if (screen is not null)
        {
            options.StartupLocation = WindowStartupLocation.Manual;
            options.Position = place(screen.WorkingArea);
        }
        else
        {
            options.StartupLocation = WindowStartupLocation.CenterScreen;
        }

        return new Window(options) { Content = content };
    }

    void Show(Window window)
    {
        // It goes away when something else is clicked, once it has been in front.
        var wasActive = false;
        window.Activated += _ => wasActive = true;
        window.Deactivated += _ =>
        {
            if (wasActive) window.Close();
        };
        _application.WindowManager?.Show(window);
        window.Activate();
    }

    TrayIcon? MakeTray()
    {
        var service = _application.Platform.Tray;
        if (!service.IsSupported) return null;
        var tray = service.Create();
        tray.Icon = TrayPicture.Make();
        tray.ToolTip = "Veylo";
        tray.ClickBehavior = TrayIconClickBehavior.ClickOpensActionRightClickOpensMenu;
        tray.Clicked += TogglePanel;
        FillMenu(tray);
        tray.IsVisible = true;
        return tray;
    }

    void FillMenu(TrayIcon tray)
    {
        var text = _app.Text;
        _trayText = text.Culture.Name + _app.IsDemo;
        var menu = new NativeMenu();
        menu.Items.Add(new NativeMenuItem(text.SearchAndCommands, OpenPalette));
        menu.Items.Add(new NativeMenuItem(text.ShowVeylo, ShowMain));
        menu.Items.Add(new NativeMenuItem(text.CopyNewPassword, () => _ = _app.CopyAsync(_app.Generator.Password.Generate())));
        if (!_app.IsDemo) menu.Items.Add(new NativeMenuItem(text.LockAll, () => _ = _app.LockAsync()));
        menu.Items.Add(NativeMenuItem.Separator());
        menu.Items.Add(new NativeMenuItem(text.Quit, _quit));
        tray.Menu = menu;
    }

    public void Dispose()
    {
        _app.ShowRequested -= ShowMain;
        _app.PaletteRequested -= OpenPalette;
        _app.PropertyChanged -= OnAppChanged;
        _app.ApprovalChanged -= OnApprovalChanged;
        _app.Browser.PendingSavesChanged -= OnSavesChanged;
        _application.Platform.Notifications.Activated -= OnNotification;
        // Nobody is left to answer them.
        foreach (var id in _notified) CloseNotification(id);
        _app.Services.NotificationSupport?.Dispose();
        _main.ClosingRequested -= OnMainClosing;
        foreach (var (_, registration) in _hotKeys.Values) registration?.Dispose();
        _hotKeys.Clear();
        ClosePalette();
        ClosePanel();
        _tray?.Dispose();
    }
}
