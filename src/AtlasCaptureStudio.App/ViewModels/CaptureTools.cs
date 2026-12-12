using System.Collections.ObjectModel;
using System.Windows.Media;
using AtlasCaptureStudio.Core.Capture;
using AtlasCaptureStudio.Core.Imaging;
using AtlasCaptureStudio.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SixLabors.ImageSharp;

namespace AtlasCaptureStudio.ViewModels;

public partial class ScreenshotViewModel : ToolPageViewModel
{
    public ScreenshotViewModel(IUserDialogs dialogs, ICaptureHost host) : base(dialogs, host, "Screenshot", "Full screen, the active window, or a region you drag. Save PNG, JPG, or WebP and copy it to the clipboard.", "Screenshots", false)
    {
        Mode = Modes[0];
        Delay = Delays[0];
        Format = Formats[0];
    }

    public Choice[] Modes { get; } =
    [
        new() { Label = "Full screen", Value = "full" },
        new() { Label = "Active window", Value = "window" },
        new() { Label = "Custom region", Value = "region" },
    ];

    public Choice[] Delays { get; } =
    [
        new() { Label = "No delay", Value = "0" },
        new() { Label = "3 seconds", Value = "3" },
        new() { Label = "5 seconds", Value = "5" },
        new() { Label = "10 seconds", Value = "10" },
    ];

    public Choice[] Formats { get; } =
    [
        new() { Label = "PNG", Value = "png" },
        new() { Label = "JPG", Value = "jpg" },
        new() { Label = "WebP", Value = "webp" },
    ];

    [ObservableProperty] private Choice mode;
    [ObservableProperty] private Choice delay;
    [ObservableProperty] private Choice format;
    [ObservableProperty] private bool copyToClipboard = true;
    [ObservableProperty] private ImageSource? preview;

    [RelayCommand(CanExecute = nameof(CanCapture))]
    private async Task CaptureAsync()
    {
        ScreenRect? region = null;
        if (Mode.Value == "region")
        {
            region = await Host.PickRegionAsync().ConfigureAwait(true);
            if (region is null)
            {
                Status = "Region capture cancelled.";
                return;
            }
        }

        var delaySeconds = int.Parse(Delay.Value, System.Globalization.CultureInfo.InvariantCulture);
        var format = Format.Value switch
        {
            "jpg" => ImageFormat.Jpeg,
            "webp" => ImageFormat.Webp,
            _ => ImageFormat.Png,
        };
        nint window = Mode.Value == "window" ? WindowTools.Foreground() : 0;
        await RunBusyAsync(async token =>
        {
            for (var second = delaySeconds; second > 0; second--)
            {
                Report((delaySeconds - second) * 40d / Math.Max(1, delaySeconds), $"Capturing in {second}… Switch to the window you want.");
                Host.HideForCapture();
                await Task.Delay(1000, token).ConfigureAwait(true);
            }

            Host.HideForCapture();
            await Task.Delay(180, token).ConfigureAwait(true);
            Report(70, "Capturing…");
            var png = Mode.Value switch
            {
                "window" => ScreenCapture.CaptureWindow(window == 0 ? WindowTools.Foreground() : window),
                "region" => ScreenCapture.CaptureRectangle(region!.Value.X, region.Value.Y, region.Value.Width, region.Value.Height),
                _ => ScreenCapture.CaptureVirtualScreen(),
            };
            Host.RestoreAfterCapture();
            var path = NewFile("screenshot", ImageFormats.Extension(format));
            using var image = Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(png);
            ImageSaver.Save(image, path, format, 90);
            if (CopyToClipboard)
            {
                Host.CopyPng(png);
            }

            Preview = BitmapUtil.FromPng(png);
            Report(100, CopyToClipboard ? "Saved and copied. " + path : "Saved " + path);
        }).ConfigureAwait(true);
        Host.RestoreAfterCapture();
    }

    private bool CanCapture() => !IsBusy;
    protected override void OnBusyChanged()
    {
        base.OnBusyChanged();
        CaptureCommand.NotifyCanExecuteChanged();
    }
}

public partial class GifRecorderViewModel : ToolPageViewModel
{
    private ScreenRect? _region;

    public GifRecorderViewModel(IUserDialogs dialogs, ICaptureHost host) : base(dialogs, host, "GIF Recorder", "Record a region straight to an optimized animated GIF. Set the frame rate, width, and loop.", "Gifs", false)
    {
    }

    [ObservableProperty] private int framesPerSecond = 10;
    [ObservableProperty] private int maxWidth = 640;
    [ObservableProperty] private int loopCount;
    [ObservableProperty] private string regionText = "No region yet.";
    [ObservableProperty] private ImageSource? preview;

    [RelayCommand]
    private async Task PickRegionAsync()
    {
        var region = await Host.PickRegionAsync().ConfigureAwait(true);
        if (region is null)
        {
            return;
        }

        _region = region;
        RegionText = $"{region.Value.Width} × {region.Value.Height} at {region.Value.X}, {region.Value.Y}";
        Status = "Region ready. Press Record GIF.";
    }

    [RelayCommand(CanExecute = nameof(CanRecord))]
    private async Task RecordAsync()
    {
        if (_region is null)
        {
            Status = "Drag a region first.";
            StatusIsError = true;
            return;
        }

        var region = _region.Value;
        var fps = Math.Clamp(FramesPerSecond, 1, 20);
        var width = Math.Clamp(MaxWidth, 16, 1280);
        var loop = Math.Clamp(LoopCount, 0, 100);
        var frames = new List<byte[]>();
        await RunBusyAsync(async token =>
        {
            Host.HideForCapture();
            await Task.Delay(200, token).ConfigureAwait(true);
            var interval = TimeSpan.FromSeconds(1d / fps);
            var maxFrames = fps * 20;
            while (frames.Count < maxFrames && !token.IsCancellationRequested)
            {
                var started = DateTime.UtcNow;
                frames.Add(ScreenCapture.CaptureRectangle(region.X, region.Y, region.Width, region.Height));
                Report(frames.Count * 80d / maxFrames, $"Recording… {frames.Count} frames. Cancel to finish.");
                var wait = interval - (DateTime.UtcNow - started);
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, token).ConfigureAwait(true);
                }
            }
        }).ConfigureAwait(true);
        Host.RestoreAfterCapture();
        if (frames.Count == 0)
        {
            Status = "No frames were captured.";
            return;
        }

        await RunBusyAsync(token =>
        {
            ThrowIfCanceled(token);
            Report(90, "Encoding GIF…");
            var gif = AnimatedGifEncoder.Encode(frames, new GifEncodeOptions(fps, width, loop));
            var path = NewFile("recording", ".gif");
            File.WriteAllBytes(path, gif);
            Preview = BitmapUtil.FromPng(frames[^1]);
            Report(100, $"Saved {frames.Count} frames to {path}");
            return Task.CompletedTask;
        }).ConfigureAwait(true);
    }

    private bool CanRecord() => !IsBusy;
    protected override void OnBusyChanged()
    {
        base.OnBusyChanged();
        RecordCommand.NotifyCanExecuteChanged();
    }
}

public partial class ScrollingCaptureViewModel : ToolPageViewModel
{
    public ScrollingCaptureViewModel(IUserDialogs dialogs, ICaptureHost host) : base(dialogs, host, "Scrolling Capture", "Snap a scrolling region, drop images, or let Atlas scroll a window and stitch the overlap.", "Scrolls", false)
    {
    }

    public ObservableCollection<string> Frames { get; } = [];
    [ObservableProperty] private string? selectedFrame;
    [ObservableProperty] private WindowEntry? selectedWindow;
    [ObservableProperty] private ImageSource? preview;
    [ObservableProperty] private int maxSteps = 12;
    private ScreenRect? _region;
    private readonly List<byte[]> _pngs = [];

    [RelayCommand]
    private void RefreshWindows()
    {
        Windows.Clear();
        foreach (var window in WindowTools.ListOpenWindows())
        {
            Windows.Add(window);
        }

        Status = Windows.Count == 0 ? "No other windows are open." : $"{Windows.Count} windows.";
    }

    public ObservableCollection<WindowEntry> Windows { get; } = [];

    [RelayCommand]
    private async Task PickRegionAsync()
    {
        var region = await Host.PickRegionAsync().ConfigureAwait(true);
        if (region is null)
        {
            return;
        }

        _region = region;
        Status = $"Region {region.Value.Width} × {region.Value.Height}. Snap a frame or start auto capture.";
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void Snap()
    {
        if (_region is null)
        {
            Status = "Pick the scrolling region first.";
            StatusIsError = true;
            return;
        }

        AddPng(ScreenCapture.CaptureRectangle(_region.Value.X, _region.Value.Y, _region.Value.Width, _region.Value.Height), "Snap");
    }

    [RelayCommand]
    private void AddFiles(string[]? paths)
    {
        if (paths is null)
        {
            return;
        }

        var added = 0;
        foreach (var path in paths.Where(path => path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)))
        {
            AddPng(File.ReadAllBytes(path), Path.GetFileName(path));
            added++;
        }

        Status = added == 0 ? "Drop PNG, JPG, or WebP images." : $"Added {added} image{(added == 1 ? "" : "s")}.";
        StatusIsError = added == 0;
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task AutoAsync()
    {
        if (SelectedWindow is null)
        {
            Status = "Choose a window to scroll.";
            StatusIsError = true;
            return;
        }

        if (!ScreenCapture.TryGetWindowRect(SelectedWindow.Handle, out var x, out var y, out var width, out var height))
        {
            Status = "That window is no longer visible.";
            StatusIsError = true;
            return;
        }

        var steps = Math.Clamp(MaxSteps, 2, 30);
        await RunBusyAsync(async token =>
        {
            Host.HideForCapture();
            byte[]? previous = null;
            for (var step = 0; step < steps && !token.IsCancellationRequested; step++)
            {
                var png = ScreenCapture.CaptureRectangle(x, y, width, height);
                if (previous is not null)
                {
                    using var before = Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(previous);
                    using var after = Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(png);
                    var overlap = ScrollStitcher.DetectOverlap(before, after);
                    AddPng(png, "Auto " + (step + 1));
                    if (overlap.Confident && overlap.NewRows(after.Height) < 4)
                    {
                        Report(100, "Reached the end of the scroll.");
                        break;
                    }
                }
                else
                {
                    AddPng(png, "Auto 1");
                }

                previous = png;
                Report((step + 1) * 100d / steps, $"Scrolling… step {step + 1} of {steps}");
                WindowTools.ScrollWindow(SelectedWindow.Handle);
                await Task.Delay(400, token).ConfigureAwait(true);
            }
        }).ConfigureAwait(true);
        Host.RestoreAfterCapture();
    }

    [RelayCommand(CanExecute = nameof(CanStitch))]
    private Task StitchAsync() => RunBusyAsync(token =>
    {
        ThrowIfCanceled(token);
        Report(40, "Matching overlap…");
        var (png, report) = ScrollStitcher.Stitch(_pngs);
        var path = NewFile("scroll", ".png");
        File.WriteAllBytes(path, png);
        Preview = BitmapUtil.FromPng(png);
        Report(100, report.AllConfident
            ? $"Stitched {report.OutputWidth} × {report.OutputHeight}. {path}"
            : $"Stitched with a best-effort seam ({report.OutputWidth} × {report.OutputHeight}). {path}");
        return Task.CompletedTask;
    });

    [RelayCommand]
    private void ClearFrames()
    {
        Frames.Clear();
        _pngs.Clear();
        Preview = null;
        Status = "Cleared.";
        StitchCommand.NotifyCanExecuteChanged();
    }

    private void AddPng(byte[] png, string label)
    {
        _pngs.Add(png);
        Frames.Add(label + "  " + _pngs.Count);
        Preview = BitmapUtil.FromPng(png);
        StatusIsError = false;
        StitchCommand.NotifyCanExecuteChanged();
    }

    private bool CanEdit() => !IsBusy;
    private bool CanStitch() => !IsBusy && _pngs.Count > 0;
    protected override void OnBusyChanged()
    {
        base.OnBusyChanged();
        SnapCommand.NotifyCanExecuteChanged();
        AutoCommand.NotifyCanExecuteChanged();
        StitchCommand.NotifyCanExecuteChanged();
    }
}
