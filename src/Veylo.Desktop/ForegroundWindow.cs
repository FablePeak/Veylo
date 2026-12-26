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

    public void Activate(nint window) => SetForegroundWindow(window);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint process);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);
}
