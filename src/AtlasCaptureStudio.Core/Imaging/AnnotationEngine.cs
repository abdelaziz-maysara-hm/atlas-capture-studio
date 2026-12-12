using SkiaSharp;

namespace AtlasCaptureStudio.Core.Imaging;

public enum AnnotationKind
{
    Arrow,
    Rectangle,
    Ellipse,
    Pen,
    Callout,
    StepBadge,
}

public sealed record Annotation(
    AnnotationKind Kind,
    double X,
    double Y,
    double X2,
    double Y2,
    IReadOnlyList<double>? Points,
    string? Text,
    int Number,
    uint Color,
    float Stroke);

public sealed class AnnotationSession
{
    private readonly Stack<Snapshot> _undo = new();
    private readonly Stack<Snapshot> _redo = new();
    private byte[] _png;
    private List<Annotation> _items;

    public AnnotationSession(byte[] png)
    {
        _png = png ?? throw new ArgumentNullException(nameof(png));
        if (png.Length < 8)
        {
            throw new ArgumentException("The image is empty.", nameof(png));
        }

        _items = [];
    }

    public byte[] BasePng => _png;

    public IReadOnlyList<Annotation> Items => _items;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public void Add(Annotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        PushUndo();
        _items.Add(annotation);
        _redo.Clear();
    }

    public void Crop(int x, int y, int width, int height)
    {
        var rendered = AnnotationRenderer.Render(_png, _items);
        var cropped = AnnotationRenderer.Crop(rendered, x, y, width, height);
        PushUndo();
        _png = cropped;
        _items = [];
        _redo.Clear();
    }

    public bool Undo()
    {
        if (_undo.Count == 0)
        {
            return false;
        }

        _redo.Push(new Snapshot(_png, _items));
        var previous = _undo.Pop();
        _png = previous.Png;
        _items = previous.Items;
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0)
        {
            return false;
        }

        _undo.Push(new Snapshot(_png, _items));
        var next = _redo.Pop();
        _png = next.Png;
        _items = next.Items;
        return true;
    }

    public byte[] RenderPng() => AnnotationRenderer.Render(_png, _items);

    private void PushUndo() => _undo.Push(new Snapshot(_png, _items.ToList()));

    private sealed record Snapshot(byte[] Png, List<Annotation> Items);
}

public static class AnnotationRenderer
{
    public static byte[] Render(byte[] basePng, IReadOnlyList<Annotation> items)
    {
        using var bitmap = Decode(basePng);
        using var canvas = new SKCanvas(bitmap);
        foreach (var item in items)
        {
            Draw(canvas, item);
        }

        canvas.Flush();
        return Encode(bitmap);
    }

    public static byte[] Crop(byte[] png, int x, int y, int width, int height)
    {
        using var bitmap = Decode(png);
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Crop size must be positive.");
        }

        var left = Math.Clamp(x, 0, bitmap.Width - 1);
        var top = Math.Clamp(y, 0, bitmap.Height - 1);
        var right = Math.Clamp(x + width, left + 1, bitmap.Width);
        var bottom = Math.Clamp(y + height, top + 1, bitmap.Height);
        var rect = new SKRectI(left, top, right, bottom);
        using var subset = new SKBitmap(rect.Width, rect.Height, bitmap.ColorType, bitmap.AlphaType);
        if (!bitmap.ExtractSubset(subset, rect))
        {
            using var canvas = new SKCanvas(subset);
            using var paint = new SKPaint();
            canvas.DrawBitmap(bitmap, rect, new SKRect(0, 0, rect.Width, rect.Height), new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None), paint);
            canvas.Flush();
        }

        return Encode(subset);
    }

    private static void Draw(SKCanvas canvas, Annotation item)
    {
        var color = new SKColor(item.Color);
        var stroke = Math.Clamp(item.Stroke, 1f, 64f);
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Color = color,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = stroke,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
        };

        switch (item.Kind)
        {
            case AnnotationKind.Arrow:
                DrawArrow(canvas, paint, (float)item.X, (float)item.Y, (float)item.X2, (float)item.Y2, stroke);
                break;
            case AnnotationKind.Rectangle:
                canvas.DrawRect(Normalize(item), paint);
                break;
            case AnnotationKind.Ellipse:
                canvas.DrawOval(Normalize(item), paint);
                break;
            case AnnotationKind.Pen:
                DrawPen(canvas, paint, item.Points);
                break;
            case AnnotationKind.Callout:
                DrawCallout(canvas, item, color, stroke);
                break;
            case AnnotationKind.StepBadge:
                DrawBadge(canvas, (float)item.X, (float)item.Y, item.Number, color);
                break;
        }
    }

    private static void DrawArrow(SKCanvas canvas, SKPaint paint, float x1, float y1, float x2, float y2, float stroke)
    {
        canvas.DrawLine(x1, y1, x2, y2, paint);
        var angle = Math.Atan2(y2 - y1, x2 - x1);
        var length = 10f + stroke * 2f;
        var spread = Math.PI * 0.82;
        using var head = new SKPathBuilder();
        head.MoveTo(x2, y2);
        head.LineTo(x2 + (float)(length * Math.Cos(angle + spread)), y2 + (float)(length * Math.Sin(angle + spread)));
        head.LineTo(x2 + (float)(length * Math.Cos(angle - spread)), y2 + (float)(length * Math.Sin(angle - spread)));
        head.Close();
        using var fill = paint.Clone();
        fill.Style = SKPaintStyle.Fill;
        using var headPath = head.Snapshot();
        canvas.DrawPath(headPath, fill);
    }

    private static void DrawPen(SKCanvas canvas, SKPaint paint, IReadOnlyList<double>? points)
    {
        if (points is null || points.Count < 4)
        {
            return;
        }

        using var path = new SKPathBuilder();
        path.MoveTo((float)points[0], (float)points[1]);
        for (var i = 2; i + 1 < points.Count; i += 2)
        {
            path.LineTo((float)points[i], (float)points[i + 1]);
        }

        using var built = path.Snapshot();
        canvas.DrawPath(built, paint);
    }

    private static void DrawCallout(SKCanvas canvas, Annotation item, SKColor color, float stroke)
    {
        var rect = Normalize(item);
        if (rect.Width < 8 || rect.Height < 8)
        {
            rect = SKRect.Create((float)item.X, (float)item.Y, 160, 64);
        }

        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = new SKColor(color.Red, color.Green, color.Blue, 230) };
        using var border = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = stroke, Color = color };
        canvas.DrawRoundRect(rect, 10, 10, fill);
        canvas.DrawRoundRect(rect, 10, 10, border);
        using var tail = new SKPathBuilder();
        var mid = rect.MidX;
        tail.MoveTo(mid - 8, rect.Bottom);
        tail.LineTo(mid + 8, rect.Bottom);
        tail.LineTo(mid, rect.Bottom + 14);
        tail.Close();
        using var tailPath = tail.Snapshot();
        canvas.DrawPath(tailPath, fill);

        var text = string.IsNullOrWhiteSpace(item.Text) ? "Note" : item.Text.Trim();
        using var font = new SKFont(SKTypeface.Default, Math.Max(14, rect.Height * 0.28f));
        using var textPaint = new SKPaint { IsAntialias = true, Color = SKColors.White };
        canvas.DrawText(text, rect.Left + 12, rect.MidY + font.Size * 0.35f, SKTextAlign.Left, font, textPaint);
    }

    private static void DrawBadge(SKCanvas canvas, float x, float y, int number, SKColor color)
    {
        const float radius = 16f;
        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = color };
        canvas.DrawCircle(x, y, radius, fill);
        DigitFont.Draw(canvas, x, y, Math.Clamp(number, 0, 99), SKColors.White);
    }

    private static SKRect Normalize(Annotation item)
    {
        var left = (float)Math.Min(item.X, item.X2);
        var top = (float)Math.Min(item.Y, item.Y2);
        var right = (float)Math.Max(item.X, item.X2);
        var bottom = (float)Math.Max(item.Y, item.Y2);
        return new SKRect(left, top, Math.Max(left + 1, right), Math.Max(top + 1, bottom));
    }

    private static SKBitmap Decode(byte[] png)
    {
        var bitmap = SKBitmap.Decode(png) ?? throw new InvalidDataException("The image could not be decoded.");
        return bitmap;
    }

    private static byte[] Encode(SKBitmap bitmap)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100) ?? throw new InvalidOperationException("PNG encoding failed.");
        return data.ToArray();
    }
}

internal static class DigitFont
{
    private const int Width = 5;
    private const int Height = 7;
    private static readonly string[] Glyphs =
    [
        "01110100011000110001100011000101110",
        "00100011000010000100001000010001110",
        "01110100010000100010001000100001111",
        "01110100010000100110000011000101110",
        "00010001100101010010111110000100001",
        "11111100001111000001000011000101110",
        "00110010001000011110100011000101110",
        "11111000010001000100010000100001000",
        "01110100011000101110100011000101110",
        "01110100011000101111000010001001100",
    ];

    public static void Draw(SKCanvas canvas, float centerX, float centerY, int number, SKColor color)
    {
        var text = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var scale = 2f;
        var totalWidth = text.Length * (Width + 1) * scale;
        var originX = centerX - totalWidth / 2f;
        var originY = centerY - Height * scale / 2f;
        using var paint = new SKPaint { IsAntialias = false, Style = SKPaintStyle.Fill, Color = color };
        for (var i = 0; i < text.Length; i++)
        {
            var glyph = Glyphs[text[i] - '0'];
            var left = originX + i * (Width + 1) * scale;
            for (var py = 0; py < Height; py++)
            {
                for (var px = 0; px < Width; px++)
                {
                    if (glyph[py * Width + px] == '1')
                    {
                        canvas.DrawRect(left + px * scale, originY + py * scale, scale, scale, paint);
                    }
                }
            }
        }
    }
}
