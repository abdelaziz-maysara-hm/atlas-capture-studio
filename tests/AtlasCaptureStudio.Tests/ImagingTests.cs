using AtlasCaptureStudio.Core.Capture;
using AtlasCaptureStudio.Core.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace AtlasCaptureStudio.Tests;

public class ImageSaverTests
{
    [Fact]
    public void Bgra_rows_become_opaque_rgba_and_round_trip_formats()
    {
        var bgra = new byte[8 * 2];
        bgra[0] = 10;
        bgra[1] = 20;
        bgra[2] = 30;
        bgra[3] = 0;
        using var image = ImageSaver.FromBgra(bgra, 2, 2, 8);
        Assert.Equal(new Rgba32(30, 20, 10, 255), image[0, 0]);

        var root = Directory.CreateTempSubdirectory("atlas-img-").FullName;
        try
        {
            foreach (var format in new[] { ImageFormat.Png, ImageFormat.Jpeg, ImageFormat.Webp })
            {
                var path = Path.Combine(root, "shot" + ImageFormats.Extension(format));
                ImageSaver.Save(image, path, format, 90);
                Assert.True(new FileInfo(path).Length > 16);
                Assert.Equal(format, ImageFormats.FromExtension(path));
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Short_buffers_and_unknown_extensions_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => ImageSaver.FromBgra(new byte[4], 2, 2, 8));
        Assert.Throws<ArgumentException>(() => ImageFormats.FromExtension("clip.mp4"));
        Assert.False(CaptureTiming.IsSupported(7));
        Assert.Equal(5, CaptureTiming.Seconds(ShotDelay.Five));
        Assert.Throws<ArgumentOutOfRangeException>(() => CaptureTiming.FromSeconds(4));
    }
}

public class GifEncoderTests
{
    [Fact]
    public void Encodes_resized_looping_frames()
    {
        var frames = new[]
        {
            ImageFixtures.Solid(40, 20, 255, 0, 0),
            ImageFixtures.Solid(40, 20, 0, 255, 0),
            ImageFixtures.Solid(40, 20, 0, 0, 255),
        };
        var bytes = AnimatedGifEncoder.Encode(frames, new GifEncodeOptions(10, 20, 0));
        using var gif = Image.Load<Rgba32>(bytes);
        Assert.Equal(3, gif.Frames.Count);
        Assert.Equal(20, gif.Width);
        Assert.Equal(10, gif.Height);
        Assert.Equal(0, gif.Metadata.GetGifMetadata().RepeatCount);
        Assert.Equal(10, gif.Frames[0].Metadata.GetGifMetadata().FrameDelay);
    }

    [Fact]
    public void Rejects_empty_input_and_clamps_extreme_options()
    {
        Assert.Throws<ArgumentException>(() => AnimatedGifEncoder.Encode([], GifEncodeOptions.Standard));
        var bytes = AnimatedGifEncoder.Encode([ImageFixtures.Solid(8, 8, 1, 2, 3)], new GifEncodeOptions(500, 1, -4));
        using var gif = Image.Load<Rgba32>(bytes);
        Assert.Equal(8, gif.Width);
        Assert.InRange(gif.Frames[0].Metadata.GetGifMetadata().FrameDelay, 2, 100);
    }
}

public class ScrollStitchTests
{
    [Fact]
    public void Detects_known_overlap_and_stitches_new_rows_only()
    {
        using var previous = Image.Load<Rgba32>(ImageFixtures.Rows(12, 10, 0));
        using var next = Image.Load<Rgba32>(ImageFixtures.Rows(12, 10, 4));
        var match = ScrollStitcher.DetectOverlap(previous, next);
        Assert.True(match.Confident);
        Assert.Equal(6, match.OverlapRows);
        Assert.Equal(0, match.MeanAbsoluteError, 1);

        var (png, report) = ScrollStitcher.Stitch([ImageFixtures.Rows(12, 10, 0), ImageFixtures.Rows(12, 10, 4)]);
        using var stitched = Image.Load<Rgba32>(png);
        Assert.Equal(14, stitched.Height);
        Assert.Equal([6], report.OverlapRows);
        Assert.True(report.AllConfident);
        Assert.Equal(previous[0, 0].R, stitched[0, 0].R);
        Assert.Equal(next[0, 9].R, stitched[0, 13].R);
    }

    [Fact]
    public void Single_image_identical_pair_and_empty_input()
    {
        var only = ImageFixtures.Rows(6, 5, 1);
        var (png, report) = ScrollStitcher.Stitch([only]);
        using var image = Image.Load<Rgba32>(png);
        Assert.Equal(5, image.Height);
        Assert.Empty(report.OverlapRows);

        var same = ImageFixtures.Solid(8, 8, 20, 30, 40);
        var (dup, dupReport) = ScrollStitcher.Stitch([same, same]);
        using var duplicated = Image.Load<Rgba32>(dup);
        Assert.Equal(8, duplicated.Height);
        Assert.Equal(8, dupReport.OverlapRows[0]);

        Assert.Throws<ArgumentException>(() => ScrollStitcher.Stitch([]));
    }

    [Fact]
    public void Unrelated_images_stack_and_width_mismatch_is_normalized()
    {
        var wide = ImageFixtures.Solid(16, 4, 1, 2, 3);
        var narrow = ImageFixtures.Solid(8, 4, 200, 10, 10);
        var (png, report) = ScrollStitcher.Stitch([wide, narrow]);
        using var image = Image.Load<Rgba32>(png);
        Assert.Equal(16, image.Width);
        Assert.Equal(12, image.Height);
        Assert.False(report.AllConfident);
        Assert.Equal(0, report.OverlapRows[0]);
    }
}

public class CoordinateMapTests
{
    [Fact]
    public void Maps_letterboxed_view_and_rejects_outside_clicks()
    {
        var center = ImageCoordinateMap.ToPixel(100, 50, 200, 100, 100, 50);
        Assert.True(center.Inside);
        Assert.Equal(50, center.X, 1);
        Assert.Equal(25, center.Y, 1);

        var outside = ImageCoordinateMap.ToPixel(2, 50, 200, 100, 50, 100);
        Assert.False(outside.Inside);
        Assert.False(ImageCoordinateMap.ToPixel(0, 0, 0, 10, 10, 10).Inside);
    }
}
