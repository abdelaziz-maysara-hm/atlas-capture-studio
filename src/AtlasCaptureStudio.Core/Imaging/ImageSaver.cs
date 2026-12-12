using AtlasCaptureStudio.Core.Capture;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;

namespace AtlasCaptureStudio.Core.Imaging;

public static class ImageSaver
{
    public static Image<Rgba32> FromBgra(ReadOnlySpan<byte> bgra, int width, int height, int stride)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Capture size must be positive.");
        }

        if (stride < width * 4)
        {
            throw new ArgumentOutOfRangeException(nameof(stride), "Stride is shorter than one BGRA row.");
        }

        if (bgra.Length < stride * height)
        {
            throw new ArgumentException("The pixel buffer is smaller than stride × height.", nameof(bgra));
        }

        var copy = bgra.ToArray();
        var image = new Image<Rgba32>(width, height);
        image.ProcessPixelRows(accessor =>
        {
            for (var y = 0; y < height; y++)
            {
                var row = accessor.GetRowSpan(y);
                var source = copy.AsSpan(y * stride, width * 4);
                for (var x = 0; x < width; x++)
                {
                    var i = x * 4;
                    var alpha = source[i + 3];
                    row[x] = new Rgba32(source[i + 2], source[i + 1], source[i], alpha == 0 ? (byte)255 : alpha);
                }
            }
        });
        return image;
    }

    public static byte[] Encode(Image<Rgba32> image, ImageFormat format, int quality = 90)
    {
        using var stream = new MemoryStream();
        Save(image, stream, format, quality);
        return stream.ToArray();
    }

    public static void Save(Image<Rgba32> image, string path, ImageFormat format, int quality = 90)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var stream = File.Create(path);
        Save(image, stream, format, quality);
    }

    public static void Save(Image<Rgba32> image, Stream stream, ImageFormat format, int quality = 90)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(stream);
        quality = Math.Clamp(quality, 1, 100);
        switch (format)
        {
            case ImageFormat.Png:
                image.Save(stream, new PngEncoder());
                break;
            case ImageFormat.Jpeg:
                image.Save(stream, new JpegEncoder { Quality = quality });
                break;
            case ImageFormat.Webp:
                image.Save(stream, new WebpEncoder { Quality = quality });
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format));
        }
    }

    public static byte[] EncodePng(byte[] png, ImageFormat format, int quality = 90)
    {
        using var image = Image.Load<Rgba32>(png);
        return Encode(image, format, quality);
    }
}
