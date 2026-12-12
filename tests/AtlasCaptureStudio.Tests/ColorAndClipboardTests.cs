using AtlasCaptureStudio.Core.Clipboard;
using AtlasCaptureStudio.Core.Color;
using Colourful;

namespace AtlasCaptureStudio.Tests;

public class ColorConversionTests
{
    [Theory]
    [InlineData("#F00", 255, 0, 0)]
    [InlineData("#00ff00", 0, 255, 0)]
    [InlineData("0000FF", 0, 0, 255)]
    [InlineData("#fff", 255, 255, 255)]
    public void Hex_parses_and_formats(string hex, byte r, byte g, byte b)
    {
        var color = StudioColors.FromHex(hex);
        var bytes = StudioColors.ToBytes(color);
        Assert.Equal((r, g, b), bytes);
        Assert.Equal($"#{r:X2}{g:X2}{b:X2}", StudioColors.ToHex(color));
    }

    [Fact]
    public void Hsl_round_trips_primary_colors()
    {
        foreach (var hex in new[] { "#FF0000", "#00FF00", "#0000FF", "#FFFFFF", "#000000", "#808080", "#1A73E8" })
        {
            var original = StudioColors.FromHex(hex);
            var back = StudioColors.FromHsl(StudioColors.ToHsl(original));
            AssertClose(original, back);
        }
    }

    [Fact]
    public void Hsv_round_trips_and_matches_known_green()
    {
        var green = StudioColors.FromHex("#00FF00");
        var hsv = StudioColors.ToHsv(green);
        Assert.Equal(120, Math.Round(hsv.H));
        Assert.Equal(1, hsv.S, 3);
        Assert.Equal(1, hsv.V, 3);
        AssertClose(green, StudioColors.FromHsv(hsv));
        Assert.Equal("hsv(120, 100%, 100%)", StudioColors.FormatHsv(hsv));
    }

    [Fact]
    public void Cmyk_matches_known_values()
    {
        var black = StudioColors.ToCmyk(StudioColors.FromHex("#000000"));
        Assert.Equal(1, black.K, 3);
        Assert.Equal(0, black.C, 3);

        var red = StudioColors.ToCmyk(StudioColors.FromHex("#FF0000"));
        Assert.Equal(0, red.C, 3);
        Assert.Equal(1, red.M, 3);
        Assert.Equal(1, red.Y, 3);
        Assert.Equal(0, red.K, 3);

        var white = StudioColors.ToCmyk(StudioColors.FromHex("#FFFFFF"));
        Assert.Equal(0, white.K, 3);
        AssertClose(StudioColors.FromHex("#336699"), StudioColors.FromCmyk(StudioColors.ToCmyk(StudioColors.FromHex("#336699"))));
    }

    [Fact]
    public void Colourful_xyz_round_trip_keeps_srgb_bytes()
    {
        var input = new RGBColor(0.2, 0.4, 0.8);
        var xyz = StudioColors.ToXyz(input);
        Assert.InRange(xyz.Y, 0.05, 0.5);
        var back = StudioColors.FromXyz(xyz);
        AssertClose(input, back);

        var white = StudioColors.ToXyz(new RGBColor(1, 1, 1));
        Assert.InRange(white.Y, 0.99, 1.01);
    }

    [Fact]
    public void Invalid_hex_is_rejected()
    {
        Assert.Throws<FormatException>(() => StudioColors.FromHex("zzzzzz"));
        Assert.Throws<FormatException>(() => StudioColors.FromHex("#12"));
        Assert.Throws<FormatException>(() => StudioColors.FromHex(" "));
    }

    [Fact]
    public void Palette_keeps_newest_unique_colors_within_capacity()
    {
        var palette = new PaletteHistory(3);
        palette.Remember(StudioColors.FromHex("#111111"));
        palette.Remember(StudioColors.FromHex("#222222"));
        palette.Remember(StudioColors.FromHex("#111111"));
        palette.Remember(StudioColors.FromHex("#333333"));
        palette.Remember(StudioColors.FromHex("#444444"));
        Assert.Equal(["#444444", "#333333", "#111111"], palette.RecentHex);
    }

    private static void AssertClose(RGBColor expected, RGBColor actual)
    {
        Assert.InRange(Math.Abs(expected.R - actual.R), 0, 1.5 / 255d);
        Assert.InRange(Math.Abs(expected.G - actual.G), 0, 1.5 / 255d);
        Assert.InRange(Math.Abs(expected.B - actual.B), 0, 1.5 / 255d);
    }
}

public class ClipboardHistoryTests
{
    [Fact]
    public void Search_pin_pause_and_clear_round_trip()
    {
        var root = Directory.CreateTempSubdirectory("atlas-clip-").FullName;
        try
        {
            var store = new ClipboardHistoryStore(root, capacity: 3);
            var first = store.AddText("Hello Atlas");
            Assert.NotNull(first);
            Assert.Same(first, store.AddText("  Hello Atlas  "));
            store.Pin(first.Id, true);
            store.AddText("second");
            store.AddText("third");
            store.AddText("fourth");
            Assert.Contains(store.Entries, entry => entry.Id == first.Id && entry.Pinned);
            Assert.Equal(3, store.Entries.Count);
            Assert.DoesNotContain(store.Entries, entry => entry.Text == "second");

            store.IsPaused = true;
            Assert.Null(store.AddText("ignored"));
            store.IsPaused = false;

            var found = store.Search("atlas");
            Assert.Single(found);
            store.ClearAll();
            Assert.Empty(store.Entries);

            var reloaded = new ClipboardHistoryStore(root, 3);
            Assert.Empty(reloaded.Entries);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Image_bytes_survive_a_reload_and_empty_text_is_ignored()
    {
        var root = Directory.CreateTempSubdirectory("atlas-clip-img-").FullName;
        try
        {
            var store = new ClipboardHistoryStore(root);
            Assert.Null(store.AddText("   "));
            var png = ImageFixtures.Solid(4, 4, 10, 20, 30);
            var entry = store.AddImage(png);
            Assert.NotNull(entry);
            Assert.Equal(png, store.ReadImage(entry.Id));
            Assert.Contains(store.Search("image"), item => item.Id == entry.Id);

            var reloaded = new ClipboardHistoryStore(root);
            Assert.Equal(png, reloaded.ReadImage(entry.Id));
            reloaded.Remove(entry.Id);
            Assert.Empty(reloaded.Search(null));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Missing_item_throws()
    {
        var root = Directory.CreateTempSubdirectory("atlas-clip-miss-").FullName;
        try
        {
            var store = new ClipboardHistoryStore(root);
            Assert.Throws<KeyNotFoundException>(() => store.Pin(Guid.NewGuid(), true));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
