using AtlasCaptureStudio.Core.Capture;
using AtlasCaptureStudio.Core.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace AtlasCaptureStudio.Tests;

public class AnnotationTests
{
    [Fact]
    public void Shapes_are_drawn_and_undo_redo_restores_them()
    {
        var session = new AnnotationSession(ImageFixtures.Solid(64, 48, 255, 255, 255));
        session.Add(new Annotation(AnnotationKind.Rectangle, 8, 8, 40, 30, null, null, 0, 0xFFCC2200, 4));
        session.Add(new Annotation(AnnotationKind.Arrow, 4, 40, 50, 8, null, null, 0, 0xFF0066FF, 3));
        session.Add(new Annotation(AnnotationKind.Ellipse, 20, 10, 50, 36, null, null, 0, 0xFF00AA44, 3));
        session.Add(new Annotation(AnnotationKind.Pen, 0, 0, 0, 0, [2, 2, 10, 8, 18, 4], null, 0, 0xFF111111, 2));
        session.Add(new Annotation(AnnotationKind.Callout, 6, 4, 58, 22, null, "Step", 0, 0xFF222222, 2));
        session.Add(new Annotation(AnnotationKind.StepBadge, 32, 24, 0, 0, null, null, 7, 0xFFAA3300, 2));

        using var rendered = Image.Load<Rgba32>(session.RenderPng());
        Assert.True(CountChanged(ImageFixtures.Solid(64, 48, 255, 255, 255), rendered) > 30);

        Assert.True(session.Undo());
        Assert.True(session.Redo());
        Assert.Equal(6, session.Items.Count);
    }

    [Fact]
    public void Crop_removes_pixels_outside_the_rectangle_and_can_be_undone()
    {
        var session = new AnnotationSession(ImageFixtures.Checker(40));
        session.Add(new Annotation(AnnotationKind.Rectangle, 2, 2, 18, 18, null, null, 0, 0xFF000000, 2));
        session.Crop(5, 5, 10, 12);
        using var cropped = Image.Load<Rgba32>(session.RenderPng());
        Assert.Equal(10, cropped.Width);
        Assert.Equal(12, cropped.Height);
        Assert.Empty(session.Items);
        Assert.True(session.Undo());
        using var restored = Image.Load<Rgba32>(session.RenderPng());
        Assert.Equal(40, restored.Width);
    }

    [Fact]
    public void Crop_rejects_an_empty_rectangle()
    {
        var session = new AnnotationSession(ImageFixtures.Solid(8, 8, 1, 1, 1));
        Assert.ThrowsAny<ArgumentException>(() => session.Crop(0, 0, 0, 4));
    }

    private static int CountChanged(byte[] beforePng, Image<Rgba32> after)
    {
        using var before = Image.Load<Rgba32>(beforePng);
        var changed = 0;
        for (var y = 0; y < before.Height; y++)
        {
            for (var x = 0; x < before.Width; x++)
            {
                if (before[x, y] != after[x, y])
                {
                    changed++;
                }
            }
        }

        return changed;
    }
}

public class RedactionTests
{
    [Theory]
    [InlineData(RedactionKind.SolidBlack, 8)]
    [InlineData(RedactionKind.Pixelate, 4)]
    [InlineData(RedactionKind.Blur, 3)]
    public void Original_pixels_inside_the_mark_are_destroyed(RedactionKind kind, int strength)
    {
        var source = ImageFixtures.Checker(32, 1);
        var result = RedactionEngine.Apply(source, [new RedactionMark(4, 6, 18, 16, kind, strength)]);
        using var before = Image.Load<Rgba32>(source);
        using var after = Image.Load<Rgba32>(result);
        var unchanged = 0;
        var transparent = 0;
        for (var y = 6; y < 22; y++)
        {
            for (var x = 4; x < 22; x++)
            {
                var pixel = after[x, y];
                if (pixel.A != 255)
                {
                    transparent++;
                }

                if (pixel.R == before[x, y].R && pixel.G == before[x, y].G && pixel.B == before[x, y].B)
                {
                    unchanged++;
                }
            }
        }

        Assert.Equal(0, transparent);
        Assert.Equal(0, unchanged);
        Assert.Equal(before[0, 0], after[0, 0]);
        Assert.Equal(before[31, 31], after[31, 31]);
        Assert.Contains("permanently overwrites pixels", RedactionNotice.Text, StringComparison.Ordinal);
        Assert.Contains("cannot be recovered", RedactionNotice.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Exported_file_does_not_keep_a_hidden_original_under_black()
    {
        var source = ImageFixtures.Checker(20, 1);
        var session = new RedactionSession(source);
        session.Apply(new RedactionMark(2, 2, 10, 10, RedactionKind.SolidBlack, 1));
        var exported = ImageSaver.EncodePng(session.Png, ImageFormat.Png);
        using var image = Image.Load<Rgba32>(exported);
        using var before = Image.Load<Rgba32>(source);
        for (var y = 2; y < 12; y++)
        {
            for (var x = 2; x < 12; x++)
            {
                Assert.Equal(new Rgba32(0, 0, 0, 255), image[x, y]);
                Assert.NotEqual(before[x, y], image[x, y]);
            }
        }

        Assert.True(session.Undo());
        using var restored = Image.Load<Rgba32>(session.Png);
        Assert.Equal(before[5, 5], restored[5, 5]);
    }

    [Fact]
    public void Marks_outside_the_image_are_clipped()
    {
        var source = ImageFixtures.Solid(8, 8, 255, 0, 0);
        var result = RedactionEngine.Apply(source, [new RedactionMark(-4, -4, 6, 6, RedactionKind.SolidBlack, 4)]);
        using var image = Image.Load<Rgba32>(result);
        Assert.Equal(new Rgba32(0, 0, 0, 255), image[0, 0]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), image[4, 4]);
    }
}
