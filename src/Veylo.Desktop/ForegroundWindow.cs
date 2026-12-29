using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Veylo.Tray;

namespace Veylo.Desktop;

/// <summary>Remembers which program was in front when the palette opened, and hands the keyboard back to it.</summary>
sealed partial class ForegroundWindow : IForegroundWindow
{
    public nint OtherProgram()
    {
        var window = GetForegroundWindow();
        if (window == 0) return 0;
        _ = GetWindowThreadProcessId(window, out var process);
        return process == (uint)System.Environment.ProcessId ? 0 : window;
    }

    // Windows lists its windows from the front to the back, so the first one of a program is the one used last.
    public unsafe nint LastOtherProgram()
    {
        nint found = 0;
        _ = EnumWindows(&IsNext, (nint)(&found));
        return found;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static unsafe int IsNext(nint window, nint found)
    {
        if (!IsProgram(window)) return 1;
        *(nint*)found = window;
        return 0;
    }

    /// <summary>What Alt+Tab would show, without Veylo and without windows that always stay on top.</summary>
    static bool IsProgram(nint window)
    {
        const int OwnerOf = 4;
        const int ExtendedStyle = -20;
        const int TopMost = 0x8, ToolWindow = 0x80, NoActivate = 0x8000000;
        const int Cloaked = 14;
        if (!IsWindowVisible(window) || IsIconic(window) || GetWindow(window, OwnerOf) != 0) return false;
        if ((GetWindowLong(window, ExtendedStyle) & (TopMost | ToolWindow | NoActivate)) != 0) return false;
        // On another virtual desktop, or an app of Windows that is only kept ready.
        if (DwmGetWindowAttribute(window, Cloaked, out var cloaked, sizeof(int)) == 0 && cloaked != 0) return false;
        _ = GetWindowThreadProcessId(window, out var process);
        return process != (uint)System.Environment.ProcessId;
    }

    public void Activate(nint window) => SetForegroundWindow(window);

    public void CloseMenu() => OpenMenu.Close(GetForegroundWindow());

    public unsafe string? ScreenName(nint window)
    {
        const uint Nearest = 2;
        var info = new MonitorInfo { Size = (uint)sizeof(MonitorInfo) };
        return GetMonitorInfo(MonitorFromWindow(window, Nearest), ref info) ? new string(info.Device) : null;
    }

    /// <summary><c>MONITORINFOEXW</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    unsafe struct MonitorInfo
    {
        public uint Size;
        public fixed int Bounds[4];
        public fixed int WorkingArea[4];
        public uint Flags;
        public fixed char Device[32];
    }

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromWindow(nint window, uint otherwise);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static unsafe partial int EnumWindows(delegate* unmanaged[Stdcall]<nint, nint, int> each, nint value);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint window, uint which);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static partial int GetWindowLong(nint window, int index);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint window, uint attribute, out int value, int size);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint process);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);
}
