using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace AtlasCaptureStudio.Core.Ocr;

public static class OcrLanguages
{
    public const string English = "en";
    public const string Arabic = "ar";
    public const string Both = "both";

    public static string ToTesseract(string? language) => Normalize(language) switch
    {
        Arabic => "ara",
        Both => "eng+ara",
        _ => "eng",
    };

    public static IReadOnlyList<string> ToWindows(string? language) => Normalize(language) switch
    {
        Arabic => ["ar"],
        Both => ["en", "ar"],
        _ => ["en"],
    };

    public static string Normalize(string? language)
    {
        var value = (language ?? "").Trim().ToLowerInvariant();
        return value switch
        {
            "ar" or "ara" or "arabic" => Arabic,
            "both" or "en+ar" or "eng+ara" => Both,
            _ => English,
        };
    }
}

public static class OcrText
{
    public static string Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "";
        }

        var lines = raw.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var cleaned = new List<string>(lines.Length);
        foreach (var line in lines)
        {
            var collapsed = string.Join(' ', line.Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries));
            if (collapsed.Length > 0)
            {
                cleaned.Add(collapsed);
            }
        }

        return string.Join(Environment.NewLine, cleaned).Trim();
    }

    public static string Merge(string? english, string? arabic)
    {
        var en = Normalize(english);
        var ar = Normalize(arabic);
        if (en.Length == 0)
        {
            return ar;
        }

        if (ar.Length == 0 || string.Equals(en, ar, StringComparison.Ordinal))
        {
            return en;
        }

        return en + Environment.NewLine + Environment.NewLine + ar;
    }
}

public static class OcrImagePrep
{
    public static byte[] Prepare(byte[] png, int minEdge = 900)
    {
        ArgumentNullException.ThrowIfNull(png);
        if (minEdge < 32)
        {
            throw new ArgumentOutOfRangeException(nameof(minEdge));
        }

        using var image = Image.Load<Rgba32>(png);
        var edge = Math.Min(image.Width, image.Height);
        if (edge < minEdge && edge > 0)
        {
            var scale = minEdge / (double)edge;
            var width = Math.Max(1, (int)Math.Round(image.Width * scale));
            var height = Math.Max(1, (int)Math.Round(image.Height * scale));
            image.Mutate(ctx => ctx.Resize(width, height));
        }

        using var stream = new MemoryStream();
        image.SaveAsPng(stream);
        return stream.ToArray();
    }
}

public static class TesseractCommands
{
    public static IReadOnlyList<string> Build(string imagePath, string language, string tessdataDirectory)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            throw new ArgumentException("An image path is required.", nameof(imagePath));
        }

        var args = new List<string> { imagePath, "stdout", "-l", OcrLanguages.ToTesseract(language), "--psm", "6" };
        if (!string.IsNullOrWhiteSpace(tessdataDirectory))
        {
            args.Add("--tessdata-dir");
            args.Add(tessdataDirectory);
        }

        return args;
    }
}
