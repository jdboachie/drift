using System;
using System.Runtime.InteropServices;

namespace Drift;

/// <summary>
/// A few rows of pixels read off the screen (GDI), as it's shown: what a page draws rather than colours, a gradient, a
/// picture, a canvas, for its bar (PageBars.cs). 7 to 36ms in the demo, against 64 to 100 for the engine's own
/// screenshot (Page.captureScreenshot), which waits for the page to draw a frame for it ("everything needs to be super
/// performant (sub 50ms)", 2026-12-07). Off the UI thread.
/// </summary>
internal static class ScreenPixels
{
    /// <summary>The pixels (0xRRGGBB) of the screen's <paramref name="width"/> by <paramref name="height"/> from (x, y), row by row; null if unread.</summary>
    public static uint[]? Block(int x, int y, int width, int height)
    {
        if (width <= 0 || height <= 0) return null;
        var header = new BitmapInfoHeader
        {
            Size = Marshal.SizeOf<BitmapInfoHeader>(), Width = width, Height = -height, Planes = 1, BitCount = 32,
        };
        var screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) return null;
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateDIBSection(screen, ref header, 0, out var bits, IntPtr.Zero, 0);
        try
        {
            if (memory == IntPtr.Zero || bitmap == IntPtr.Zero) return null;
            var old = SelectObject(memory, bitmap);
            var copied = BitBlt(memory, 0, 0, width, height, screen, x, y, SourceCopy);
            SelectObject(memory, old);
            if (!copied) return null;
            var bgra = new int[width * height];
            Marshal.Copy(bits, bgra, 0, bgra.Length);
            var pixels = new uint[bgra.Length];
            for (var i = 0; i < bgra.Length; i++) pixels[i] = (uint)bgra[i] & 0xFFFFFF;
            return pixels;
        }
        finally
        {
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (memory != IntPtr.Zero) DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    private const uint SourceCopy = 0x00CC0020;

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfoHeader header, uint usage, out IntPtr bits, IntPtr section, uint offset);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr dest, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint rop);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);
}
