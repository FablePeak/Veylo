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
    const uint Sized = 0x0005;
    const uint Shown = 0x0018;
    const uint Destroyed = 0x0082;
    const uint PowerBroadcast = 0x0218;
    const uint SessionChange = 0x02B1;
    const nuint Suspending = 0x0004;
    const nuint ConsoleDisconnected = 0x2;
    const nuint RemoteDisconnected = 0x4;
    const nuint SessionLocked = 0x7;
    const nuint Minimized = 1;
    const uint OnlySize = 0x0416; // Not moved, not raised, not activated, no limits asked.
    const uint NotExcluded = 0x00;
    const uint Blackened = 0x01;
    const uint Excluded = 0x11;

    static WindowGuard? s_current;

    readonly AppModel _app;
    readonly HashSet<nint> _windows = [];
    readonly HashSet<nint> _misplaced = [];
    readonly uint _realign = RegisterWindowMessageW("Veylo.Realign");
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
        _misplaced.Remove(window);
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

    void Hide(nint window, bool hide)
    {
        if (!hide) SetWindowDisplayAffinity(window, NotExcluded);
        // Windows before 2004 cannot leave a window out; it can show it black.
        else if (!SetWindowDisplayAffinity(window, Excluded)) SetWindowDisplayAffinity(window, Blackened);
        _misplaced.Add(window);
        PostMessageW(window, _realign, 0, 0);
    }

    /// <summary>
    /// After that change Windows shows what the window draws too far up and to the left, by the width of its frame, until
    /// the drawn area changes size. So the window gets shorter for a moment. One pixel is enough, except when it is
    /// maximized: its frame lies outside the screen, and only what goes beyond that changes the drawn area. A window that
    /// is not on the screen draws nothing then; its turn comes when it shows. AwAUI's own ExcludeFromCapture does the same
    /// since 0.4.0, but not for a maximized window.
    /// </summary>
    void Realign(nint window)
    {
        if (!_misplaced.Contains(window) || !IsWindowVisible(window) || IsIconic(window)) return;
        _misplaced.Remove(window);
        if (!GetWindowRect(window, out var bounds) || !GetClientRect(window, out var drawn)) return;
        var (width, height) = (bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
        for (var less = 1; less <= 256 && less < height; less *= 2)
        {
            SetWindowPos(window, 0, 0, 0, width, height - less, OnlySize);
            if (GetClientRect(window, out var now) && now.Bottom != drawn.Bottom) break;
        }

        SetWindowPos(window, 0, 0, 0, width, height, OnlySize);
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
            case Shown when wParam != 0:
            case Sized when wParam != Minimized:
                if (_misplaced.Contains(window)) PostMessageW(window, _realign, 0, 0);
                break;
            case Destroyed:
                Detach(window);
                break;
            case var _ when message == _realign:
                Realign(window);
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

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessageW(string name);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(nint window, uint message, nuint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out Bounds bounds);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(nint window, out Bounds bounds);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint window);

    [StructLayout(LayoutKind.Sequential)]
    struct Bounds
    {
        public int Left, Top, Right, Bottom;
    }
}
