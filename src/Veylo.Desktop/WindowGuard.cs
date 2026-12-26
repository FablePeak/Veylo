using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AwAUI;
using AwAUI.UI;
using Veylo.State;

namespace Veylo.Desktop;

/// <summary>
/// What every window of the app gets from Windows: activity for the inactivity timeout, the screen being locked and
/// the computer going to sleep, and being left out of screen captures when the user asks for that. Locking closes
/// every window but the main one.
/// </summary>
sealed partial class WindowGuard
{
    const uint DarkTitle = 20;
    const uint Destroyed = 0x0082;
    const uint PowerBroadcast = 0x0218;
    const uint SessionChange = 0x02B1;
    const nuint Suspending = 0x0004;
    const nuint ConsoleDisconnected = 0x2;
    const nuint RemoteDisconnected = 0x4;
    const nuint SessionLocked = 0x7;
    const uint NotExcluded = 0x00;
    const uint Blackened = 0x01;
    const uint Excluded = 0x11;

    static WindowGuard? s_current;

    readonly AppModel _app;
    readonly HashSet<nint> _windows = [];
    nint _pointer;
    bool _hidden;
    bool _dark;

    public WindowGuard(AppModel app, WindowManager windows)
    {
        _app = app;
        _hidden = app.HideFromCapture;
        _dark = app.IsDark;
        s_current = this;
        windows.WindowOpened += Watch;
        foreach (var window in windows.Windows) Watch(window);
        app.PropertyChanged += (_, _) =>
        {
            ApplyCapture();
            ApplyColors();
        };
        app.Locked += () => windows.CloseSecondaryWindows();
    }

    void Watch(Window window)
    {
        if (window.TryGetPlatformHandle() is not { IsValid: true } handle)
        {
            window.Opened += OnOpened;
            return;
        }

        Attach(handle.Handle);
    }

    void OnOpened(Window window)
    {
        window.Opened -= OnOpened;
        if (window.TryGetPlatformHandle() is { IsValid: true } handle) Attach(handle.Handle);
    }

    unsafe void Attach(nint window)
    {
        if (!_windows.Add(window)) return;
        SetWindowSubclass(window, &Procedure, 1, 0);
        WTSRegisterSessionNotification(window, 0);
        if (_hidden) Hide(window, true);
        DarkenTitle(window, _dark);
    }

    unsafe void Detach(nint window)
    {
        if (!_windows.Remove(window)) return;
        WTSUnRegisterSessionNotification(window);
        RemoveWindowSubclass(window, &Procedure, 1);
    }

    void ApplyColors()
    {
        if (_dark == _app.IsDark) return;
        _dark = _app.IsDark;
        foreach (var window in _windows) DarkenTitle(window, _dark);
    }

    // The title bar is drawn by Windows, which knows nothing of the app's own choice.
    static void DarkenTitle(nint window, bool dark)
    {
        var on = dark ? 1 : 0;
        DwmSetWindowAttribute(window, DarkTitle, in on, sizeof(int));
    }

    void ApplyCapture()
    {
        if (_hidden == _app.HideFromCapture) return;
        _hidden = _app.HideFromCapture;
        foreach (var window in _windows) Hide(window, _hidden);
    }

    static void Hide(nint window, bool hide)
    {
        if (!hide) SetWindowDisplayAffinity(window, NotExcluded);
        // Windows before 2004 cannot leave a window out; it can show it black.
        else if (!SetWindowDisplayAffinity(window, Excluded)) SetWindowDisplayAffinity(window, Blackened);
    }

    void Observe(nint window, uint message, nuint wParam, nint lParam)
    {
        switch (message)
        {
            // Keys, buttons, wheels and touches.
            case 0x0100 or 0x0104 or 0x0201 or 0x0204 or 0x0207 or 0x020A or 0x020E or 0x0246 or 0x024E:
                _app.NoteActivity();
                break;
            // Moves. Windows also sends one when the pointer did not move.
            case 0x0200 or 0x0245 when lParam != _pointer:
                _pointer = lParam;
                _app.NoteActivity();
                break;
            case SessionChange when wParam is SessionLocked or ConsoleDisconnected or RemoteDisconnected:
            case PowerBroadcast when wParam == Suspending:
                // Now, not posted: a computer going to sleep does not wait.
                _ = _app.SystemSuspendedAsync();
                break;
            case Destroyed:
                Detach(window);
                break;
        }
    }

    [UnmanagedCallersOnly]
    static nint Procedure(nint window, uint message, nuint wParam, nint lParam, nuint id, nuint data)
    {
        try
        {
            s_current?.Observe(window, message, wParam, lParam);
        }
        catch (Exception error)
        {
            // An exception must not cross into Windows.
            System.Diagnostics.Debug.WriteLine(error);
        }

        return DefSubclassProc(window, message, wParam, lParam);
    }

    [LibraryImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SetWindowSubclass(
        nint window, delegate* unmanaged<nint, uint, nuint, nint, nuint, nuint, nint> procedure, nuint id, nuint data);

    [LibraryImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool RemoveWindowSubclass(
        nint window, delegate* unmanaged<nint, uint, nuint, nint, nuint, nuint, nint> procedure, nuint id);

    [LibraryImport("comctl32.dll")]
    private static partial nint DefSubclassProc(nint window, uint message, nuint wParam, nint lParam);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint window, uint attribute, in int value, uint size);

    [LibraryImport("wtsapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSRegisterSessionNotification(nint window, uint flags);

    [LibraryImport("wtsapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSUnRegisterSessionNotification(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowDisplayAffinity(nint window, uint affinity);
}
