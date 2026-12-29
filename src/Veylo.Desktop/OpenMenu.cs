using System.Runtime.InteropServices;

namespace Veylo.Desktop;

/// <summary>
/// The menu of another program. While one is selected, also by Alt alone, Windows lets no other window come to the
/// front: Veylo's would show without the keyboard, and what is typed would go to that program.
/// </summary>
static partial class OpenMenu
{
    const uint CancelMode = 0x001F;
    const uint InMenu = 0x4 | 0x8 | 0x10; // The menu bar, the window's own menu, a menu that popped up.
    const uint AbortIfHung = 0x2;
    const uint Patience = 200;

    /// <summary>
    /// Closes the menu of the program this window belongs to, as a click elsewhere would. A program that runs as
    /// administrator does not take the message, and keeps its menu.
    /// </summary>
    public static void Close(nint window)
    {
        if (Owner(window) is var owner and not 0)
        {
            _ = SendMessageTimeoutW(owner, CancelMode, 0, 0, AbortIfHung, Patience, out _);
        }
    }

    /// <returns>The window whose menu is selected, or 0.</returns>
    internal static nint Owner(nint window)
    {
        var state = new ThreadState { Size = (uint)Marshal.SizeOf<ThreadState>() };
        var thread = GetWindowThreadProcessId(window, 0);
        return thread != 0 && GetGUIThreadInfo(thread, ref state) && (state.Flags & InMenu) != 0 ? state.MenuOwner : 0;
    }

    /// <summary><c>GUITHREADINFO</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    struct ThreadState
    {
        public uint Size;
        public uint Flags;
        public nint Active;
        public nint Focus;
        public nint Capture;
        public nint MenuOwner;
        public nint MoveSize;
        public nint Caret;
        public int Left, Top, Right, Bottom;
    }

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, nint process);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetGUIThreadInfo(uint thread, ref ThreadState state);

    [LibraryImport("user32.dll")]
    private static partial nint SendMessageTimeoutW(
        nint window, uint message, nuint wParam, nint lParam, uint flags, uint timeout, out nuint result);
}
