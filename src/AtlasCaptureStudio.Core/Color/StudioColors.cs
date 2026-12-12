using Colourful;

namespace AtlasCaptureStudio.Core.Color;

public readonly record struct HslColor(double H, double S, double L);

public readonly record struct HsvColor(double H, double S, double V);

public readonly record struct CmykColor(double C, double M, double Y, double K);

public static class StudioColors
{
    private static readonly IColorConverter<RGBColor, XYZColor> RgbToXyz =
        new ConverterBuilder().FromRGB(RGBWorkingSpaces.sRGB).ToXYZ(Illuminants.D65).Build();

    private static readonly IColorConverter<XYZColor, RGBColor> XyzToRgb =
        new ConverterBuilder().FromXYZ(Illuminants.D65).ToRGB(RGBWorkingSpaces.sRGB).Build();

    public static RGBColor FromBytes(byte r, byte g, byte b) => new(r / 255d, g / 255d, b / 255d);

    public static (byte R, byte G, byte B) ToBytes(RGBColor color)
    {
        var clamped = Clamp(color);
        return ((byte)Math.Round(clamped.R * 255d), (byte)Math.Round(clamped.G * 255d), (byte)Math.Round(clamped.B * 255d));
    }

    public static RGBColor FromHex(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            throw new FormatException("Enter a HEX color such as #1A73E8.");
        }

        var text = hex.Trim();
        if (text.StartsWith('#'))
        {
            text = text[1..];
        }

        if (text.Length == 3)
        {
            text = string.Concat(text[0], text[0], text[1], text[1], text[2], text[2]);
        }

        if (text.Length != 6 || !uint.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out var packed))
        {
            throw new FormatException("Use #RGB or #RRGGBB.");
        }

        return FromBytes((byte)((packed >> 16) & 0xFF), (byte)((packed >> 8) & 0xFF), (byte)(packed & 0xFF));
    }

    public static string ToHex(RGBColor color)
    {
        var (r, g, b) = ToBytes(color);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    public static XYZColor ToXyz(RGBColor color) => RgbToXyz.Convert(Clamp(color));

    public static RGBColor FromXyz(XYZColor color) => Clamp(XyzToRgb.Convert(color));

    public static HslColor ToHsl(RGBColor color)
    {
        var (r, g, b) = Channels(color);
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        var l = (max + min) / 2d;
        if (delta < 1e-8)
        {
            return new HslColor(0, 0, l);
        }

        var s = delta / (1d - Math.Abs(2d * l - 1d));
        return new HslColor(Hue(r, g, b, max, delta), s, l);
    }

    public static RGBColor FromHsl(HslColor hsl)
    {
        var h = NormalizeHue(hsl.H);
        var s = Clamp01(hsl.S);
        var l = Clamp01(hsl.L);
        if (s <= 1e-8)
        {
            return new RGBColor(l, l, l);
        }

        var c = (1d - Math.Abs(2d * l - 1d)) * s;
        var hp = h / 60d;
        var x = c * (1d - Math.Abs(hp % 2d - 1d));
        var (r, g, b) = Sector(hp, c, x);
        var m = l - c / 2d;
        return new RGBColor(r + m, g + m, b + m);
    }

    public static HsvColor ToHsv(RGBColor color)
    {
        var (r, g, b) = Channels(color);
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        var s = max <= 1e-8 ? 0 : delta / max;
        var h = delta < 1e-8 ? 0 : Hue(r, g, b, max, delta);
        return new HsvColor(h, s, max);
    }

    public static RGBColor FromHsv(HsvColor hsv)
    {
        var h = NormalizeHue(hsv.H);
        var s = Clamp01(hsv.S);
        var v = Clamp01(hsv.V);
        var c = v * s;
        var hp = h / 60d;
        var x = c * (1d - Math.Abs(hp % 2d - 1d));
        var (r, g, b) = Sector(hp, c, x);
        var m = v - c;
        return new RGBColor(r + m, g + m, b + m);
    }

    public static CmykColor ToCmyk(RGBColor color)
    {
        var (r, g, b) = Channels(color);
        var k = 1d - Math.Max(r, Math.Max(g, b));
        if (k >= 1d - 1e-8)
        {
            return new CmykColor(0, 0, 0, 1);
        }

        var scale = 1d - k;
        return new CmykColor((1d - r - k) / scale, (1d - g - k) / scale, (1d - b - k) / scale, k);
    }

    public static RGBColor FromCmyk(CmykColor cmyk)
    {
        var c = Clamp01(cmyk.C);
        var m = Clamp01(cmyk.M);
        var y = Clamp01(cmyk.Y);
        var k = Clamp01(cmyk.K);
        return new RGBColor((1d - c) * (1d - k), (1d - m) * (1d - k), (1d - y) * (1d - k));
    }

    public static string FormatRgb(RGBColor color)
    {
        var (r, g, b) = ToBytes(color);
        return $"rgb({r}, {g}, {b})";
    }

    public static string FormatHsl(HslColor hsl) =>
        $"hsl({Math.Round(NormalizeHue(hsl.H))}, {Math.Round(Clamp01(hsl.S) * 100)}%, {Math.Round(Clamp01(hsl.L) * 100)}%)";

    public static string FormatHsv(HsvColor hsv) =>
        $"hsv({Math.Round(NormalizeHue(hsv.H))}, {Math.Round(Clamp01(hsv.S) * 100)}%, {Math.Round(Clamp01(hsv.V) * 100)}%)";

    public static string FormatCmyk(CmykColor cmyk) =>
        $"cmyk({Math.Round(Clamp01(cmyk.C) * 100)}%, {Math.Round(Clamp01(cmyk.M) * 100)}%, {Math.Round(Clamp01(cmyk.Y) * 100)}%, {Math.Round(Clamp01(cmyk.K) * 100)}%)";

    private static (double R, double G, double B) Channels(RGBColor color)
    {
        var clamped = Clamp(color);
        return (clamped.R, clamped.G, clamped.B);
    }

    private static RGBColor Clamp(RGBColor color) => new(Clamp01(color.R), Clamp01(color.G), Clamp01(color.B));

    private static double Clamp01(double value) => Math.Clamp(value, 0d, 1d);

    private static double NormalizeHue(double hue)
    {
        var wrapped = hue % 360d;
        return wrapped < 0 ? wrapped + 360d : wrapped;
    }

    private static double Hue(double r, double g, double b, double max, double delta)
    {
        double h;
        if (Math.Abs(max - r) < 1e-8)
        {
            h = 60d * (((g - b) / delta) % 6d);
        }
        else if (Math.Abs(max - g) < 1e-8)
        {
            h = 60d * (((b - r) / delta) + 2d);
        }
        else
        {
            h = 60d * (((r - g) / delta) + 4d);
        }

        return NormalizeHue(h);
    }

    private static (double R, double G, double B) Sector(double hp, double c, double x)
    {
        if (hp < 1) return (c, x, 0);
        if (hp < 2) return (x, c, 0);
        if (hp < 3) return (0, c, x);
        if (hp < 4) return (0, x, c);
        if (hp < 5) return (x, 0, c);
        return (c, 0, x);
    }
}

public sealed class PaletteHistory
{
    private readonly int _capacity;
    private readonly List<string> _items = [];

    public PaletteHistory(int capacity = 16)
    {
        if (capacity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }

        _capacity = capacity;
    }

    public IReadOnlyList<string> RecentHex => _items;

    public void Remember(RGBColor color)
    {
        var hex = StudioColors.ToHex(color);
        _items.RemoveAll(item => string.Equals(item, hex, StringComparison.OrdinalIgnoreCase));
        _items.Insert(0, hex);
        if (_items.Count > _capacity)
        {
            _items.RemoveRange(_capacity, _items.Count - _capacity);
        }
    }

    public void Clear() => _items.Clear();
}
