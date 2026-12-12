using AtlasCaptureStudio.Core.Capture;
using AtlasCaptureStudio.Core.Clipboard;
using AtlasCaptureStudio.Core.Color;
using AtlasCaptureStudio.Core.Ffmpeg;
using AtlasCaptureStudio.Core.Imaging;
using AtlasCaptureStudio.Core.Ocr;
using AtlasCaptureStudio.Core.Windows;
using Colourful;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace AtlasCaptureStudio.Core.SelfTest;

public static class ProductSelfTest
{
    public static int Run(TextWriter output)
    {
        var checks = new (string Name, Action Run)[]
        {
            ("version", CheckVersion),
            ("color-roundtrip", CheckColors),
            ("clipboard-store", CheckClipboard),
            ("scroll-stitch", CheckStitch),
            ("annotation", CheckAnnotation),
            ("redaction-destroys-pixels", CheckRedaction),
            ("gif-encode", CheckGif),
            ("ffmpeg-lgpl-commands", CheckFfmpeg),
            ("ocr-prep", CheckOcr),
            ("topmost-flags", CheckTopmost),
        };

        output.WriteLine(AppInfo.VersionLine + " self-test");
        var failed = 0;
        foreach (var check in checks)
        {
            try
            {
                check.Run();
                output.WriteLine("[pass] " + check.Name);
            }
            catch (Exception ex)
            {
                failed++;
                output.WriteLine("[fail] " + check.Name + " — " + ex.Message);
            }
        }

        output.WriteLine(failed == 0 ? "SELF-TEST PASSED" : "SELF-TEST FAILED");
        return failed == 0 ? 0 : 1;
    }

    private static void CheckVersion()
    {
        if (AppInfo.Version != "1.0.0")
        {
            throw new InvalidOperationException("Expected version 1.0.0 but found " + AppInfo.Version);
        }
    }

    private static void CheckColors()
    {
        var red = StudioColors.FromHex("#F00");
        var hsl = StudioColors.ToHsl(red);
        var back = StudioColors.FromHsl(hsl);
        var bytes = StudioColors.ToBytes(back);
        if (bytes != (255, 0, 0))
        {
            throw new InvalidOperationException("Red HSL round-trip failed.");
        }

        var xyz = StudioColors.ToXyz(new RGBColor(1, 1, 1));
        if (xyz.Y < 0.9)
        {
            throw new InvalidOperationException("White did not convert to a bright XYZ Y.");
        }

        if (!StudioColors.ToHex(red).Equals("#FF0000", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("HEX formatting failed.");
        }
    }

    private static void CheckClipboard()
    {
        var root = Directory.CreateTempSubdirectory("atlas-clip-selftest-").FullName;
        try
        {
            var store = new ClipboardHistoryStore(root, 5);
            store.AddText("alpha");
            store.IsPaused = true;
            if (store.AddText("beta") is not null)
            {
                throw new InvalidOperationException("Paused clipboard accepted text.");
            }

            store.IsPaused = false;
            var hit = store.Search("alp");
            if (hit.Count != 1)
            {
                throw new InvalidOperationException("Clipboard search missed the saved text.");
            }
        }
        finally
        {
            Output.OutputPaths.DeleteQuiet(root);
        }
    }

    private static void CheckStitch()
    {
        var first = SolidRows(8, 6, 0);
        var second = SolidRows(8, 6, 3);
        var (png, report) = ScrollStitcher.Stitch([first, second]);
        using var image = Image.Load<Rgba32>(png);
        if (image.Height != 9 || report.OverlapRows[0] != 3)
        {
            throw new InvalidOperationException($"Stitch height {image.Height}, overlap {report.OverlapRows[0]}.");
        }
    }

    private static void CheckAnnotation()
    {
        var blank = Blank(32, 32);
        var session = new AnnotationSession(blank);
        session.Add(new Annotation(AnnotationKind.Rectangle, 4, 4, 20, 20, null, null, 0, 0xFFFF0000, 3));
        var rendered = session.RenderPng();
        using var image = Image.Load<Rgba32>(rendered);
        var found = false;
        image.ProcessPixelRows(accessor =>
        {
            for (var y = 0; y < accessor.Height && !found; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (var x = 0; x < row.Length; x++)
                {
                    if (row[x].R > 200 && row[x].G < 40 && row[x].B < 40)
                    {
                        found = true;
                        break;
                    }
                }
            }
        });
        if (!found)
        {
            throw new InvalidOperationException("Annotation rectangle was not drawn.");
        }

        if (!session.Undo())
        {
            throw new InvalidOperationException("Undo failed.");
        }
    }

    private static void CheckRedaction()
    {
        var source = Checker(24);
        var redacted = RedactionEngine.Apply(source, [new RedactionMark(4, 4, 16, 16, RedactionKind.SolidBlack, 8)]);
        using var before = Image.Load<Rgba32>(source);
        using var after = Image.Load<Rgba32>(redacted);
        for (var y = 4; y < 20; y++)
        {
            for (var x = 4; x < 20; x++)
            {
                var pixel = after[x, y];
                if (pixel.R != 0 || pixel.G != 0 || pixel.B != 0 || pixel.A != 255)
                {
                    throw new InvalidOperationException("Solid redaction left a recoverable pixel.");
                }

                if (pixel.R == before[x, y].R && pixel.G == before[x, y].G && pixel.B == before[x, y].B && (before[x, y].R | before[x, y].G | before[x, y].B) != 0)
                {
                    throw new InvalidOperationException("Original pixel survived.");
                }
            }
        }

        if (after[1, 1].R == 0 && after[1, 1].G == 0 && after[1, 1].B == 0)
        {
            throw new InvalidOperationException("Redaction spilled outside the rectangle.");
        }
    }

    private static void CheckGif()
    {
        var frames = new[] { Solid(32, 32, 255, 0, 0), Solid(32, 32, 0, 255, 0), Solid(32, 32, 0, 0, 255) };
        var gif = AnimatedGifEncoder.Encode(frames, new GifEncodeOptions(10, 16, 0));
        using var image = Image.Load<Rgba32>(gif);
        if (image.Frames.Count != 3 || image.Width != 16)
        {
            throw new InvalidOperationException($"GIF frame count or max width is wrong (frames={image.Frames.Count}, width={image.Width}, height={image.Height}).");
        }
    }

    private static void CheckFfmpeg()
    {
        var tutorial = ScreenRecordCommands.Build(new ScreenRecordRequest
        {
            Preset = ScreenPresetKind.Tutorial1080p30,
            OutputPath = "out.mp4",
            CaptureSystemAudio = true,
        });
        Require(tutorial, "libopenh264");
        var webm = ScreenRecordCommands.Build(new ScreenRecordRequest
        {
            Preset = ScreenPresetKind.CompactWebM,
            OutputPath = "out.webm",
            CaptureMicrophone = true,
        });
        Require(webm, "libvpx-vp9");
        Require(webm, "libopus");
        var mp3 = AudioEncodeCommands.BuildTranscode("in.wav", "out.mp3", AudioSaveFormat.Mp3);
        Require(mp3, "libmp3lame");
        var gif = VideoGifCommands.BuildFrameExtract(new VideoGifRequest("clip.mp4", "frame_%04d.png", TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), 12, 480));
        if (!gif.Ok || !gif.Arguments.Contains("fps=12,scale=480:-1:flags=lanczos"))
        {
            throw new InvalidOperationException(gif.Error ?? "GIF extract filter is wrong.");
        }

        if (!FfmpegReleaseSources.BtbnLgplZip.AbsoluteUri.Contains("win64-lgpl", StringComparison.Ordinal) ||
            FfmpegReleaseSources.BtbnLgplZip.AbsoluteUri.Contains("win64-gpl.", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("FFmpeg download URL is not the LGPL build.");
        }
    }

    private static void CheckOcr()
    {
        if (OcrLanguages.ToTesseract("both") != "eng+ara" || OcrText.Normalize("  hello \r\n\t world  ") != "hello" + Environment.NewLine + "world")
        {
            throw new InvalidOperationException("OCR language or cleanup failed.");
        }

        var prepared = OcrImagePrep.Prepare(Solid(20, 10, 10, 20, 30), 40);
        using var image = Image.Load<Rgba32>(prepared);
        if (image.Height < 40)
        {
            throw new InvalidOperationException("OCR prep did not upscale the short edge.");
        }
    }

    private static void CheckTopmost()
    {
        var on = TopmostFlags.For(true);
        var off = TopmostFlags.For(false);
        if (on.InsertAfter != (nint)(-1) || off.InsertAfter != (nint)(-2))
        {
            throw new InvalidOperationException("HWND_TOPMOST flags are wrong.");
        }

        var tracker = new TopmostTracker();
        if (!tracker.Toggle(5) || tracker.Toggle(5) || tracker.IsPinned(5))
        {
            throw new InvalidOperationException("Topmost tracker toggle failed.");
        }
    }

    private static void Require(CommandResult result, string token)
    {
        if (!result.Ok || !result.Arguments.Contains(token))
        {
            throw new InvalidOperationException(result.Error ?? ("Missing " + token));
        }
    }

    private static byte[] Solid(int width, int height, byte r, byte g, byte b)
    {
        using var image = new Image<Rgba32>(width, height, new Rgba32(r, g, b, 255));
        using var stream = new MemoryStream();
        image.SaveAsPng(stream);
        return stream.ToArray();
    }

    private static byte[] SolidRows(int width, int height, int rowOffset)
    {
        using var image = new Image<Rgba32>(width, height);
        image.ProcessPixelRows(accessor =>
        {
            for (var y = 0; y < height; y++)
            {
                var row = accessor.GetRowSpan(y);
                var value = (byte)Math.Clamp((y + rowOffset) * 20, 0, 255);
                for (var x = 0; x < row.Length; x++)
                {
                    row[x] = new Rgba32(value, (byte)(255 - value), 40, 255);
                }
            }
        });
        using var stream = new MemoryStream();
        image.SaveAsPng(stream);
        return stream.ToArray();
    }

    private static byte[] Blank(int width, int height) => Solid(width, height, 255, 255, 255);

    private static byte[] Checker(int size)
    {
        using var image = new Image<Rgba32>(size, size);
        image.ProcessPixelRows(accessor =>
        {
            for (var y = 0; y < size; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (var x = 0; x < size; x++)
                {
                    var on = ((x / 2) + (y / 2)) % 2 == 0;
                    row[x] = on ? new Rgba32(255, 255, 255, 255) : new Rgba32(0, 0, 0, 255);
                }
            }
        });
        using var stream = new MemoryStream();
        image.SaveAsPng(stream);
        return stream.ToArray();
    }
}
