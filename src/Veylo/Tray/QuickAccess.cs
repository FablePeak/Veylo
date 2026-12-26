using System.ComponentModel;
using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;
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

    void Activate(nint window);
}

/// <summary>
/// What reaches Veylo while its window is not in front: the system-wide shortcuts, the tray icon with its panel, and
/// the palette in a window of its own. Everything it registers is given back by <see cref="Dispose"/>.
/// </summary>
public sealed class QuickAccess : IDisposable
{
    static readonly Size PaletteSize = new(620, 440);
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
        main.ClosingRequested += OnMainClosing;
        _tray = MakeTray();
        Apply();
    }

    void OnAppChanged(object? sender, PropertyChangedEventArgs args) => Apply();

    /// <summary>Follows the settings: the shortcuts, and the tray menu in the chosen language.</summary>
    void Apply()
    {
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
                else OpenPalette();
                break;
            case HotKeyAction.Show:
                ShowMain();
                break;
            case HotKeyAction.Generate:
                _ = _app.CopyAsync(new PasswordGenerator().Generate());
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
        if (_app.MatchOpenPage && previous != 0 && _app.Services.OpenPage is { } reader) _ = ReadPageAsync(window, palette, reader, previous);
    }

    // Asked off the UI thread: a browser that hangs must not take Veylo with it.
    async Task ReadPageAsync(Window window, PaletteViewModel palette, IOpenPageReader reader, nint browser)
    {
        var page = await Task.Run(() => reader.Read(browser));
        if (page is not null && _palette == window) palette.ShowOpenPage(page);
    }

    void ClosePalette() => _palette?.Close();

    void TogglePanel()
    {
        if (_panel is not null)
        {
            ClosePanel();
            return;
        }

        ClosePalette();
        var model = new TrayViewModel(_app);
        var window = MakePopup(
            new TrayPanelView { App = _app, Tray = model, T = _app.Text, OpenPalette = OpenPalette }, TraySize, "Veylo",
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
    }

    void ClosePanel() => _panel?.Close();

    Window MakePopup(Node content, Size size, string title, Func<Rect, Point> place)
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
        if (_application.Platform.Screens is { IsSupported: true, Primary: { } screen })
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
        menu.Items.Add(new NativeMenuItem(text.CopyNewPassword, () => _ = _app.CopyAsync(new PasswordGenerator().Generate())));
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
        _main.ClosingRequested -= OnMainClosing;
        foreach (var (_, registration) in _hotKeys.Values) registration?.Dispose();
        _hotKeys.Clear();
        ClosePalette();
        ClosePanel();
        _tray?.Dispose();
    }
}
