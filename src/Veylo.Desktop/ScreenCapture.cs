using System.Runtime.InteropServices;
using AwAUI;
using AwAUI.UI;
using Veylo.Services;

namespace Veylo.Desktop;

/// <summary>
/// The picture of every screen, taken only when the user asks to scan a QR code. It stays in memory and is dropped
/// after it was read.
/// </summary>
sealed partial class ScreenCapture(Func<Window?> ownWindow) : IScreenCapture
{
    const int VirtualLeft = 76;
    const int VirtualTop = 77;
    const int VirtualWidth = 78;
    const int VirtualHeight = 79;
    const uint SourceCopy = 0x00CC0020;
    const uint IncludeLayered = 0x40000000;

    public async Task<ScreenImage?> CaptureAsync()
    {
        var window = ownWindow();
        window?.Hide();
        try
        {
            // Windows takes a moment to take the window off the screen.
            await Task.Delay(400);
            return Capture();
        }
        finally
        {
            window?.Show();
            window?.Activate();
        }
    }

    static unsafe ScreenImage? Capture()
    {
        var (left, top) = (GetSystemMetrics(VirtualLeft), GetSystemMetrics(VirtualTop));
        var (width, height) = (GetSystemMetrics(VirtualWidth), GetSystemMetrics(VirtualHeight));
        if (width <= 0 || height <= 0) return null;

        var screen = GetDC(0);
        if (screen == 0) return null;
        nint memory = 0, picture = 0, previous = 0;
        try
        {
            memory = CreateCompatibleDC(screen);
            // A negative height makes the rows run from the top.
            var header = new BitmapHeader { Size = (uint)sizeof(BitmapHeader), Width = width, Height = -height, Planes = 1, BitCount = 32 };
            picture = CreateDIBSection(screen, in header, 0, out var bits, 0, 0);
            if (memory == 0 || picture == 0 || bits == 0) return null;
            previous = SelectObject(memory, picture);
            if (!BitBlt(memory, 0, 0, width, height, screen, left, top, SourceCopy | IncludeLayered)) return null;
            _ = GdiFlush();

            var source = new ReadOnlySpan<byte>((void*)bits, checked(width * height * 4));
            var rgba = new byte[source.Length];
            for (var i = 0; i < source.Length; i += 4)
            {
                rgba[i] = source[i + 2];
                rgba[i + 1] = source[i + 1];
                rgba[i + 2] = source[i];
                rgba[i + 3] = 255;
            }

            return new ScreenImage(rgba, width, height);
        }
        finally
        {
            if (previous != 0) _ = SelectObject(memory, previous);
            if (picture != 0) _ = DeleteObject(picture);
            if (memory != 0) _ = DeleteDC(memory);
            _ = ReleaseDC(0, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BitmapHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPixelsPerMetre;
        public int YPixelsPerMetre;
        public uint ColorsUsed;
        public uint ColorsImportant;
    }

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint window);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint window, nint context);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint context);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateDIBSection(
        nint context, in BitmapHeader header, uint usage, out nint bits, nint section, uint offset);

    [LibraryImport("gdi32.dll")]
    private static partial nint SelectObject(nint context, nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool BitBlt(
        nint target, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GdiFlush();

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint context);
}
