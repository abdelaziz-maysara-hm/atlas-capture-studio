using AtlasCaptureStudio.Core.Imaging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;

namespace AtlasCaptureStudio.Services;

public static class ScreenCapture
{
    public static byte[] CaptureRectangle(int x, int y, int width, int height)
    {
        if (width < 1 || height < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "The capture rectangle is empty.");
        }

        var screen = PInvoke.GetDC(default);
        var memory = PInvoke.CreateCompatibleDC(screen);
        var bitmap = PInvoke.CreateCompatibleBitmap(screen, width, height);
        var previous = PInvoke.SelectObject(memory, bitmap);
        try
        {
            if (!PInvoke.BitBlt(memory, 0, 0, width, height, screen, x, y, ROP_CODE.SRCCOPY))
            {
                throw new InvalidOperationException("The screen could not be copied.");
            }

            var info = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<BITMAPINFOHEADER>(),
                    biWidth = width,
                    biHeight = -height,
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = 0,
                },
            };
            var pixels = new byte[width * height * 4];
            unsafe
            {
                fixed (byte* raw = pixels)
                {
                    if (PInvoke.GetDIBits(memory, bitmap, 0, (uint)height, raw, &info, DIB_USAGE.DIB_RGB_COLORS) == 0)
                    {
                        throw new InvalidOperationException("The screen pixels could not be read.");
                    }
                }
            }

            using var image = ImageSaver.FromBgra(pixels, width, height, width * 4);
            return ImageSaver.Encode(image, Core.Capture.ImageFormat.Png);
        }
        finally
        {
            PInvoke.SelectObject(memory, previous);
            PInvoke.DeleteObject(bitmap);
            PInvoke.DeleteDC(memory);
            PInvoke.ReleaseDC(default, screen);
        }
    }

    public static byte[] CaptureVirtualScreen()
    {
        var bounds = VirtualScreen();
        return CaptureRectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height);
    }

    public static (int X, int Y, int Width, int Height) VirtualScreen() =>
    (
        (int)System.Windows.SystemParameters.VirtualScreenLeft,
        (int)System.Windows.SystemParameters.VirtualScreenTop,
        Math.Max(1, (int)System.Windows.SystemParameters.VirtualScreenWidth),
        Math.Max(1, (int)System.Windows.SystemParameters.VirtualScreenHeight)
    );

    public static bool TryGetWindowRect(nint hwnd, out int x, out int y, out int width, out int height)
    {
        x = y = width = height = 0;
        if (hwnd == 0)
        {
            return false;
        }

        unsafe
        {
            RECT frame;
            var handle = new HWND(hwnd);
            if (PInvoke.DwmGetWindowAttribute(handle, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &frame, (uint)sizeof(RECT)).Succeeded)
            {
                x = frame.left;
                y = frame.top;
                width = Math.Max(0, frame.right - frame.left);
                height = Math.Max(0, frame.bottom - frame.top);
                return width > 1 && height > 1;
            }
        }

        if (!PInvoke.GetWindowRect(new HWND(hwnd), out var rect))
        {
            return false;
        }

        x = rect.left;
        y = rect.top;
        width = Math.Max(0, rect.right - rect.left);
        height = Math.Max(0, rect.bottom - rect.top);
        return width > 1 && height > 1;
    }

    public static byte[] CaptureWindow(nint hwnd)
    {
        if (!TryGetWindowRect(hwnd, out var x, out var y, out var width, out var height))
        {
            throw new InvalidOperationException("That window is not visible.");
        }

        return CaptureRectangle(x, y, width, height);
    }

    public static (int X, int Y) Cursor()
    {
        PInvoke.GetCursorPos(out var point);
        return (point.X, point.Y);
    }
}
