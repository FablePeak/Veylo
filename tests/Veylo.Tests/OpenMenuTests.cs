using System.Runtime.InteropServices;
using Veylo.Desktop;

namespace Veylo.Tests;

/// <summary>With a real window of Windows, out of sight and never in front: only Windows knows what a menu does.</summary>
public sealed partial class OpenMenuTests
{
    const uint SystemCommand = 0x0112;
    const uint Close = 0x0010;
    const nuint KeyMenu = 0xF100;
    const uint Popup = 0x80000000, Visible = 0x10000000, Caption = 0x00C00000, SystemMenu = 0x00080000;
    const uint NoActivate = 0x08000000, ToolWindow = 0x80;

    [Fact]
    public void A_selected_menu_is_closed()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var ready = new ManualResetEventSlim();
        nint window = 0;
        var program = new Thread(() =>
        {
            window = CreateWindowExW(
                NoActivate | ToolWindow, "STATIC", "", Popup | Visible | Caption | SystemMenu, -3000, -3000, 200, 100, 0, 0, 0, 0);
            ready.Set();
            while (IsWindow(window) && GetMessageW(out var message, 0, 0, 0) > 0) DispatchMessageW(in message);
        }) { IsBackground = true };
        program.Start();
        Assert.True(ready.Wait(TimeSpan.FromSeconds(10)));
        Assert.NotEqual(0, window);
        try
        {
            Assert.Equal(0, OpenMenu.Owner(window));
            // What Alt alone does.
            PostMessageW(window, SystemCommand, KeyMenu, 0);
            Assert.True(SpinWait.SpinUntil(() => OpenMenu.Owner(window) == window, TimeSpan.FromSeconds(10)));

            OpenMenu.Close(window);

            Assert.True(SpinWait.SpinUntil(() => OpenMenu.Owner(window) == 0, TimeSpan.FromSeconds(10)));
        }
        finally
        {
            PostMessageW(window, Close, 0, 0);
            program.Join(TimeSpan.FromSeconds(10));
        }
    }

    [Fact]
    public void Without_a_window_nothing_happens()
    {
        if (!OperatingSystem.IsWindows()) return;

        OpenMenu.Close(0);

        Assert.Equal(0, OpenMenu.Owner(0));
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Message
    {
        public nint Window;
        public uint Id;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int X, Y;
        public uint Private;
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowExW(
        uint extended, string type, string title, uint style, int x, int y, int width, int height,
        nint parent, nint menu, nint instance, nint data);

    [LibraryImport("user32.dll")]
    private static partial int GetMessageW(out Message message, nint window, uint first, uint last);

    [LibraryImport("user32.dll")]
    private static partial nint DispatchMessageW(in Message message);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindow(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(nint window, uint message, nuint wParam, nint lParam);
}
