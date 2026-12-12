using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace AtlasCaptureStudio.Tests;

internal static class ImageFixtures
{
    public static byte[] Solid(int width, int height, byte r, byte g, byte b)
    {
        using var image = new Image<Rgba32>(width, height, new Rgba32(r, g, b, 255));
        using var stream = new MemoryStream();
        image.SaveAsPng(stream);
        return stream.ToArray();
    }

    public static byte[] Rows(int width, int height, int rowOffset)
    {
        using var image = new Image<Rgba32>(width, height);
        image.ProcessPixelRows(accessor =>
        {
            for (var y = 0; y < height; y++)
            {
                var row = accessor.GetRowSpan(y);
                var value = (byte)Math.Clamp((y + rowOffset) * 12, 0, 255);
                for (var x = 0; x < row.Length; x++)
                {
                    row[x] = new Rgba32(value, (byte)(x * 3), (byte)(255 - value), 255);
                }
            }
        });
        using var stream = new MemoryStream();
        image.SaveAsPng(stream);
        return stream.ToArray();
    }

    public static byte[] Checker(int size, int cell = 1)
    {
        using var image = new Image<Rgba32>(size, size);
        image.ProcessPixelRows(accessor =>
        {
            for (var y = 0; y < size; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (var x = 0; x < size; x++)
                {
                    var on = ((x / cell) + (y / cell)) % 2 == 0;
                    row[x] = on ? new Rgba32(240, 10, 10, 255) : new Rgba32(10, 10, 240, 255);
                }
            }
        });
        using var stream = new MemoryStream();
        image.SaveAsPng(stream);
        return stream.ToArray();
    }
}
