using System.IO.Compression;
using AtlasCaptureStudio.Core;
using AtlasCaptureStudio.Core.Ffmpeg;
using AtlasCaptureStudio.Core.Ocr;
using AtlasCaptureStudio.Core.SelfTest;
using AtlasCaptureStudio.Core.Windows;

namespace AtlasCaptureStudio.Tests;

public class FfmpegCommandTests
{
    [Fact]
    public void Screen_presets_use_openh264_or_vp9_and_never_gpl_codecs()
    {
        var tutorial = ScreenRecordCommands.Build(new ScreenRecordRequest
        {
            Target = ScreenTargetKind.Region,
            Preset = ScreenPresetKind.Tutorial1080p30,
            OutputPath = "C:\\Captures\\lesson.mp4",
            OffsetX = 10,
            OffsetY = 20,
            Width = 641,
            Height = 361,
            CaptureSystemAudio = true,
            CaptureMicrophone = true,
            SystemAudioDevice = "Speakers",
            MicrophoneDevice = "Mic",
        });
        Assert.True(tutorial.Ok, tutorial.Error);
        Assert.Contains("libopenh264", tutorial.Arguments);
        Assert.Contains("640x360", tutorial.Arguments);
        Assert.Contains("10", tutorial.Arguments);
        Assert.Contains("-loopback", tutorial.Arguments);
        Assert.Contains("[1:a][2:a]amix=inputs=2:duration=longest:dropout_transition=0[a]", tutorial.Arguments);
        Assert.DoesNotContain(tutorial.Arguments, arg => arg.Contains("libx264", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(tutorial.Arguments, arg => arg.Contains("libx265", StringComparison.OrdinalIgnoreCase));

        var smooth = ScreenRecordCommands.Build(new ScreenRecordRequest
        {
            Preset = ScreenPresetKind.Smooth60,
            OutputPath = "smooth.mp4",
            Target = ScreenTargetKind.Window,
            WindowTitle = "Notes",
        });
        Assert.Contains("title=Notes", smooth.Arguments);
        Assert.Contains("60", smooth.Arguments);
        Assert.Contains("libopenh264", smooth.Arguments);

        var webm = ScreenRecordCommands.Build(new ScreenRecordRequest
        {
            Preset = ScreenPresetKind.CompactWebM,
            OutputPath = "compact.webm",
            CaptureMicrophone = true,
        });
        Assert.Contains("libvpx-vp9", webm.Arguments);
        Assert.Contains("libopus", webm.Arguments);
        Assert.Equal(".webm", ScreenPresets.FileExtension(ScreenPresetKind.CompactWebM));
        Assert.Equal(".mp4", ScreenPresets.FileExtension(ScreenPresetKind.Smooth60));
    }

    [Fact]
    public void Invalid_screen_requests_fail_cleanly()
    {
        Assert.False(ScreenRecordCommands.Build(new ScreenRecordRequest { OutputPath = " " }).Ok);
        var region = ScreenRecordCommands.Build(new ScreenRecordRequest
        {
            Target = ScreenTargetKind.Region,
            OutputPath = "out.mp4",
            Width = 1,
            Height = 1,
        });
        Assert.False(region.Ok);
        var window = ScreenRecordCommands.Build(new ScreenRecordRequest
        {
            Target = ScreenTargetKind.Window,
            OutputPath = "out.mp4",
            WindowTitle = "  ",
        });
        Assert.False(window.Ok);
    }

    [Fact]
    public void Audio_and_gif_commands_stay_on_the_allow_list()
    {
        var mp3 = AudioEncodeCommands.BuildTranscode("take.wav", "take.mp3", AudioSaveFormat.Mp3);
        Assert.Contains("libmp3lame", mp3.Arguments);
        var m4a = AudioEncodeCommands.BuildTranscode("take.wav", "take.m4a", AudioSaveFormat.M4a);
        Assert.Contains("aac", m4a.Arguments);
        Assert.False(AudioEncodeCommands.RequiresFfmpeg(AudioSaveFormat.Wav));
        Assert.False(AudioEncodeCommands.BuildTranscode("take.wav", "take.wav", AudioSaveFormat.Wav).Ok);

        var gif = VideoGifCommands.BuildFrameExtract(new VideoGifRequest(
            "clip.mp4",
            Path.Combine("frames", "frame_%04d.png"),
            TimeSpan.FromSeconds(1.5),
            TimeSpan.FromSeconds(4),
            12,
            480));
        Assert.True(gif.Ok, gif.Error);
        Assert.Contains("fps=12,scale=480:-1:flags=lanczos", gif.Arguments);
        Assert.Contains("00:00:01.500", gif.Arguments);
        Assert.False(VideoGifCommands.BuildFrameExtract(new VideoGifRequest("clip.mp4", "f_%04d.png", TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(1), 8, 320)).Ok);
        Assert.False(VideoGifCommands.BuildFrameExtract(new VideoGifRequest("clip.mp4", "f_%04d.png", TimeSpan.Zero, TimeSpan.FromMinutes(5), 8, 320)).Ok);

        Assert.True(VideoGifCommands.TryParseDuration("12.5\n", out var duration));
        Assert.Equal(12.5, duration.TotalSeconds, 3);
        Assert.False(VideoGifCommands.TryParseDuration("nope", out _));
    }

    [Fact]
    public void Gpl_codecs_are_rejected_by_policy()
    {
        Assert.Throws<InvalidOperationException>(() => EncoderPolicy.EnsureAllowed(["-c:v", "libx264"]));
        Assert.Throws<InvalidOperationException>(() => EncoderPolicy.EnsureAllowed(["-c:v", "libx265"]));
        Assert.Throws<InvalidOperationException>(() => EncoderPolicy.EnsureAllowed(["-c:a", "libxvid"]));
    }

    [Fact]
    public void Progress_parser_reads_ffmpeg_time()
    {
        Assert.True(FfmpegProgress.TryParseTime("frame=10 fps=30 time=00:00:02.50 bitrate=100k", out var time));
        Assert.Equal(2.5, time.TotalSeconds, 3);
        Assert.Equal(50, FfmpegProgress.Percent(time, TimeSpan.FromSeconds(5)), 1);
        Assert.Equal(0, FfmpegProgress.Percent(time, TimeSpan.Zero));
        Assert.False(FfmpegProgress.TryParseTime("no time here", out _));
    }

    [Fact]
    public void Locator_installer_and_lgpl_url()
    {
        var url = FfmpegReleaseSources.BtbnLgplZip.AbsoluteUri;
        Assert.Contains("win64-lgpl", url, StringComparison.Ordinal);
        Assert.DoesNotContain("win64-gpl", url, StringComparison.Ordinal);
        Assert.Contains("AtlasCaptureStudio", FfmpegLocator.DefaultInstallDirectory(), StringComparison.Ordinal);
        Assert.EndsWith(Path.Combine("ffmpeg"), FfmpegLocator.DefaultInstallDirectory());

        var root = Directory.CreateTempSubdirectory("atlas-ff-").FullName;
        try
        {
            var bin = Path.Combine(root, "bin");
            Directory.CreateDirectory(bin);
            File.WriteAllText(Path.Combine(bin, "ffmpeg.exe"), "ff");
            File.WriteAllText(Path.Combine(bin, "ffprobe.exe"), "fp");
            var found = FfmpegLocator.Locate(new FfmpegLocateQuery(null, bin, null, ".exe"));
            Assert.NotNull(found);
            Assert.Equal(Path.GetFullPath(Path.Combine(bin, "ffmpeg.exe")), found!.FfmpegPath);

            var zip = Path.Combine(root, "build.zip");
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                Write(archive, "ffmpeg-n/bin/ffmpeg.exe", "ffmpeg-bytes");
                Write(archive, "ffmpeg-n/bin/ffprobe.exe", "probe-bytes");
                Write(archive, "../evil.exe", "nope");
            }

            var dest = Path.Combine(root, "out");
            var installed = FfmpegInstaller.InstallFromZip(zip, dest);
            Assert.Equal("ffmpeg-bytes", File.ReadAllText(installed.FfmpegPath));
            Assert.Equal("probe-bytes", File.ReadAllText(installed.FfprobePath));
            Assert.False(File.Exists(Path.Combine(dest, "evil.exe")));

            var empty = Path.Combine(root, "empty.zip");
            using (var archive = ZipFile.Open(empty, ZipArchiveMode.Create))
            {
                Write(archive, "readme.txt", "hi");
            }

            Assert.Throws<InvalidDataException>(() => FfmpegInstaller.InstallFromZip(empty, Path.Combine(root, "nowhere")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Process_runner_captures_output_and_cancels()
    {
        var runner = new ProcessRunner();
        var echo = OperatingSystem.IsWindows()
            ? new ProcessRequest("cmd.exe", ["/c", "echo", "atlas"], null)
            : new ProcessRequest("/bin/echo", ["atlas"], null);
        var result = await runner.RunAsync(echo, null, CancellationToken.None);
        Assert.Equal(0, result.ExitCode);
        Assert.Contains("atlas", result.StandardOutput, StringComparison.OrdinalIgnoreCase);

        var sleep = OperatingSystem.IsWindows()
            ? new ProcessRequest("cmd.exe", ["/c", "ping", "-n", "8", "127.0.0.1"], null)
            : new ProcessRequest("/bin/sleep", ["5"], null);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RunAsync(sleep, null, cts.Token));
    }

    private static void Write(ZipArchive archive, string name, string text)
    {
        var entry = archive.CreateEntry(name);
        using var writer = new StreamWriter(entry.Open());
        writer.Write(text);
    }
}

public class OcrAndWindowTests
{
    [Fact]
    public void Languages_cleanup_and_upscale()
    {
        Assert.Equal("eng+ara", OcrLanguages.ToTesseract("both"));
        Assert.Equal("ara", OcrLanguages.ToTesseract("Arabic"));
        Assert.Equal(["en", "ar"], OcrLanguages.ToWindows("eng+ara"));
        Assert.Equal("hello" + Environment.NewLine + "world", OcrText.Normalize("  hello \r\n\n\t world  "));
        Assert.Contains("مرحبا", OcrText.Merge("Hello", "مرحبا"), StringComparison.Ordinal);

        var prepared = OcrImagePrep.Prepare(ImageFixtures.Solid(20, 10, 1, 2, 3), 40);
        using var image = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(prepared);
        Assert.True(image.Width >= 40);
        Assert.True(image.Height >= 40);

        var args = TesseractCommands.Build("page.png", "both", @"C:\tessdata");
        Assert.Contains("eng+ara", args);
        Assert.Contains("--tessdata-dir", args);
        Assert.Contains("stdout", args);
    }

    [Fact]
    public void Topmost_toggle_and_restore()
    {
        var on = TopmostFlags.For(true);
        var off = TopmostFlags.For(false);
        Assert.Equal((nint)(-1), on.InsertAfter);
        Assert.Equal((nint)(-2), off.InsertAfter);
        Assert.True((on.Flags & TopmostFlags.NoMove) != 0);
        Assert.True((on.Flags & TopmostFlags.NoSize) != 0);
        Assert.True((on.Flags & TopmostFlags.NoActivate) != 0);

        var tracker = new TopmostTracker();
        Assert.True(tracker.Toggle((nint)7));
        Assert.True(tracker.IsPinned((nint)7));
        Assert.False(tracker.Toggle((nint)7));
        tracker.Remember((nint)9, true);
        tracker.Remember((nint)0, true);
        var restored = tracker.TakeAllForRestore();
        Assert.Contains((nint)9, restored);
        Assert.Empty(tracker.Pinned);
        Assert.Throws<ArgumentException>(() => tracker.Toggle(0));
    }

    [Fact]
    public void Self_test_passes_and_reports_version()
    {
        var writer = new StringWriter();
        var code = ProductSelfTest.Run(writer);
        Assert.True(code == 0, writer.ToString());
        var text = writer.ToString();
        Assert.Contains("SELF-TEST PASSED", text, StringComparison.Ordinal);
        Assert.Contains(AppInfo.VersionLine, text, StringComparison.Ordinal);
        Assert.Equal("1.0.0", AppInfo.Version);
    }
}
