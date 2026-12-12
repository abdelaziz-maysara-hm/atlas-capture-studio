using SkiaSharp;

namespace AtlasCaptureStudio.Core.Imaging;

public enum RedactionKind
{
    Blur,
    Pixelate,
    SolidBlack,
}

public readonly record struct RedactionMark(int X, int Y, int Width, int Height, RedactionKind Kind, int Strength);

public static class RedactionNotice
{
    public const string Text =
        "Redaction permanently overwrites pixels. Blur, pixelate, and solid black remove the original pixels from the exported image. They cannot be recovered from the saved file. Undo works only in this editing session.";
}

public sealed class RedactionSession
{
    private readonly Stack<byte[]> _undo = new();
    private readonly Stack<byte[]> _redo = new();
    private byte[] _png;

    public RedactionSession(byte[] png)
    {
        _png = png ?? throw new ArgumentNullException(nameof(png));
        if (png.Length < 8)
        {
            throw new ArgumentException("The image is empty.", nameof(png));
        }
    }

    public byte[] Png => _png;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public void Apply(RedactionMark mark)
    {
        var next = RedactionEngine.Apply(_png, [mark]);
        _undo.Push(_png);
        _png = next;
        _redo.Clear();
    }

    public bool Undo()
    {
        if (_undo.Count == 0)
        {
            return false;
        }

        _redo.Push(_png);
        _png = _undo.Pop();
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0)
        {
            return false;
        }

        _undo.Push(_png);
        _png = _redo.Pop();
        return true;
    }
}

public static class RedactionEngine
{
    public static byte[] Apply(byte[] png, IReadOnlyList<RedactionMark> marks)
    {
        ArgumentNullException.ThrowIfNull(png);
        ArgumentNullException.ThrowIfNull(marks);
        using var bitmap = SKBitmap.Decode(png) ?? throw new InvalidDataException("The image could not be decoded.");
        var original = bitmap.Pixels;
        foreach (var mark in marks)
        {
            var rect = Clip(mark, bitmap.Width, bitmap.Height);
            if (rect.Width <= 0 || rect.Height <= 0)
            {
                continue;
            }

            switch (mark.Kind)
            {
                case RedactionKind.SolidBlack:
                    Fill(bitmap, rect, SKColors.Black);
                    break;
                case RedactionKind.Pixelate:
                    Pixelate(bitmap, original, rect, Math.Clamp(mark.Strength, 2, 64));
                    break;
                case RedactionKind.Blur:
                    BoxBlur(bitmap, original, rect, Math.Clamp(mark.Strength, 2, 48));
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(marks));
            }
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100) ?? throw new InvalidOperationException("PNG encoding failed.");
        return data.ToArray();
    }

    private static SKRectI Clip(RedactionMark mark, int width, int height)
    {
        var left = Math.Clamp(mark.X, 0, width);
        var top = Math.Clamp(mark.Y, 0, height);
        var right = Math.Clamp(mark.X + Math.Max(0, mark.Width), 0, width);
        var bottom = Math.Clamp(mark.Y + Math.Max(0, mark.Height), 0, height);
        return new SKRectI(left, top, right, bottom);
    }

    private static void Fill(SKBitmap bitmap, SKRectI rect, SKColor color)
    {
        for (var y = rect.Top; y < rect.Bottom; y++)
        {
            for (var x = rect.Left; x < rect.Right; x++)
            {
                bitmap.SetPixel(x, y, color);
            }
        }
    }

    private static void Pixelate(SKBitmap bitmap, SKColor[] source, SKRectI rect, int block)
    {
        var width = bitmap.Width;
        for (var y = rect.Top; y < rect.Bottom; y += block)
        {
            for (var x = rect.Left; x < rect.Right; x += block)
            {
                long r = 0, g = 0, b = 0, count = 0;
                var y2 = Math.Min(rect.Bottom, y + block);
                var x2 = Math.Min(rect.Right, x + block);
                for (var yy = y; yy < y2; yy++)
                {
                    for (var xx = x; xx < x2; xx++)
                    {
                        var pixel = source[yy * width + xx];
                        r += pixel.Red;
                        g += pixel.Green;
                        b += pixel.Blue;
                        count++;
                    }
                }

                var color = new SKColor((byte)(r / count), (byte)(g / count), (byte)(b / count), 255);
                for (var yy = y; yy < y2; yy++)
                {
                    for (var xx = x; xx < x2; xx++)
                    {
                        bitmap.SetPixel(xx, yy, color);
                    }
                }
            }
        }
    }

    private static void BoxBlur(SKBitmap bitmap, SKColor[] source, SKRectI rect, int radius)
    {
        var width = bitmap.Width;
        var height = bitmap.Height;
        for (var y = rect.Top; y < rect.Bottom; y++)
        {
            for (var x = rect.Left; x < rect.Right; x++)
            {
                long r = 0, g = 0, b = 0, count = 0;
                var y1 = Math.Max(0, y - radius);
                var y2 = Math.Min(height - 1, y + radius);
                var x1 = Math.Max(0, x - radius);
                var x2 = Math.Min(width - 1, x + radius);
                for (var yy = y1; yy <= y2; yy++)
                {
                    for (var xx = x1; xx <= x2; xx++)
                    {
                        var pixel = source[yy * width + xx];
                        r += pixel.Red;
                        g += pixel.Green;
                        b += pixel.Blue;
                        count++;
                    }
                }

                bitmap.SetPixel(x, y, new SKColor((byte)(r / count), (byte)(g / count), (byte)(b / count), 255));
            }
        }
    }
}
