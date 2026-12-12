using System.Windows.Media;
using AtlasCaptureStudio.Core.Capture;
using AtlasCaptureStudio.Core.Ffmpeg;
using AtlasCaptureStudio.Core.Imaging;
using AtlasCaptureStudio.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtlasCaptureStudio.ViewModels;

public partial class AnnotateViewModel : ToolPageViewModel
{
    private AnnotationSession? _session;
    private int _step = 1;

    public AnnotateViewModel(IUserDialogs dialogs, ICaptureHost host) : base(dialogs, host, "Annotate Screenshot", "Arrows, boxes, ellipses, pen, callouts, numbered steps, and crop. Drawn with SkiaSharp. Undo and redo stay in this session.", "Annotated", false)
    {
        Tool = Tools[0];
        Color = Colors[0];
        ExportFormat = Formats[0];
    }

    public Choice[] Tools { get; } =
    [
        new() { Label = "Arrow", Value = "arrow" },
        new() { Label = "Rectangle", Value = "rect" },
        new() { Label = "Ellipse", Value = "ellipse" },
        new() { Label = "Pen", Value = "pen" },
        new() { Label = "Callout", Value = "callout" },
        new() { Label = "Step badge", Value = "step" },
        new() { Label = "Crop", Value = "crop" },
    ];

    public Choice[] Colors { get; } =
    [
        new() { Label = "Red", Value = "FFE23B3B" },
        new() { Label = "Blue", Value = "FF3B82F6" },
        new() { Label = "Green", Value = "FF22C55E" },
        new() { Label = "Yellow", Value = "FFF5C518" },
        new() { Label = "White", Value = "FFFFFFFF" },
        new() { Label = "Black", Value = "FF111111" },
    ];

    public Choice[] Formats { get; } =
    [
        new() { Label = "PNG", Value = "png" },
        new() { Label = "JPG", Value = "jpg" },
        new() { Label = "WebP", Value = "webp" },
    ];

    [ObservableProperty] private Choice tool;
    [ObservableProperty] private Choice color;
    [ObservableProperty] private Choice exportFormat;
    [ObservableProperty] private string calloutText = "Look here";
    [ObservableProperty] private ImageSource? preview;
    [ObservableProperty] private bool canUndo;
    [ObservableProperty] private bool canRedo;
    public bool PenMode => Tool.Value == "pen";
    partial void OnToolChanged(Choice value) => OnPropertyChanged(nameof(PenMode));

    [RelayCommand]
    private void OpenFiles(string[]? paths)
    {
        var path = paths?.FirstOrDefault(IsImage) ?? Dialogs.PickFile("Open a screenshot", "Images|*.png;*.jpg;*.jpeg;*.webp;*.bmp");
        if (path is null)
        {
            return;
        }

        var png = LoadPng(path);
        _session = new AnnotationSession(png);
        _step = 1;
        Show();
        Status = "Image loaded. Draw on it, then export.";
    }

    [RelayCommand]
    private void Apply(StrokeGesture? gesture)
    {
        if (_session is null || gesture is null)
        {
            Status = "Open an image first.";
            StatusIsError = true;
            return;
        }

        var color = uint.Parse(Color.Value, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture);
        try
        {
            switch (Tool.Value)
            {
                case "arrow":
                    _session.Add(new Annotation(AnnotationKind.Arrow, gesture.X, gesture.Y, gesture.X2, gesture.Y2, null, null, 0, color, 4));
                    break;
                case "rect":
                    _session.Add(new Annotation(AnnotationKind.Rectangle, gesture.X, gesture.Y, gesture.X2, gesture.Y2, null, null, 0, color, 4));
                    break;
                case "ellipse":
                    _session.Add(new Annotation(AnnotationKind.Ellipse, gesture.X, gesture.Y, gesture.X2, gesture.Y2, null, null, 0, color, 4));
                    break;
                case "pen":
                    _session.Add(new Annotation(AnnotationKind.Pen, 0, 0, 0, 0, gesture.Points, null, 0, color, 4));
                    break;
                case "callout":
                    _session.Add(new Annotation(AnnotationKind.Callout, gesture.X, gesture.Y, gesture.X2, gesture.Y2, null, CalloutText, 0, color, 3));
                    break;
                case "step":
                    _session.Add(new Annotation(AnnotationKind.StepBadge, gesture.X, gesture.Y, 0, 0, null, null, _step, color, 2));
                    _step++;
                    break;
                case "crop":
                    var x = (int)Math.Round(Math.Min(gesture.X, gesture.X2));
                    var y = (int)Math.Round(Math.Min(gesture.Y, gesture.Y2));
                    var w = (int)Math.Round(Math.Abs(gesture.X2 - gesture.X));
                    var h = (int)Math.Round(Math.Abs(gesture.Y2 - gesture.Y));
                    _session.Crop(x, y, Math.Max(1, w), Math.Max(1, h));
                    break;
            }
        }
        catch (Exception ex)
        {
            Status = ex.Message;
            StatusIsError = true;
            return;
        }

        Show();
        Status = "Updated. Export when it looks right.";
        StatusIsError = false;
    }

    [RelayCommand(CanExecute = nameof(CanUndoNow))]
    private void Undo()
    {
        if (_session?.Undo() == true)
        {
            Show();
            Status = "Undid the last change.";
        }
    }

    [RelayCommand(CanExecute = nameof(CanRedoNow))]
    private void Redo()
    {
        if (_session?.Redo() == true)
        {
            Show();
            Status = "Redid the change.";
        }
    }

    [RelayCommand(CanExecute = nameof(HasImage))]
    private void Export()
    {
        if (_session is null)
        {
            return;
        }

        var format = ExportFormat.Value switch
        {
            "jpg" => ImageFormat.Jpeg,
            "webp" => ImageFormat.Webp,
            _ => ImageFormat.Png,
        };
        var path = NewFile("annotated", ImageFormats.Extension(format));
        File.WriteAllBytes(path, ImageSaver.EncodePng(_session.RenderPng(), format, 92));
        Status = "Exported " + path;
        StatusIsError = false;
    }

    private void Show()
    {
        if (_session is null)
        {
            return;
        }

        Preview = BitmapUtil.FromPng(_session.RenderPng());
        CanUndo = _session.CanUndo;
        CanRedo = _session.CanRedo;
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        ExportCommand.NotifyCanExecuteChanged();
    }

    private bool CanUndoNow() => _session?.CanUndo == true;
    private bool CanRedoNow() => _session?.CanRedo == true;
    private bool HasImage() => _session is not null;

    private static byte[] LoadPng(string path)
    {
        using var image = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(path);
        return ImageSaver.Encode(image, ImageFormat.Png);
    }

    private static bool IsImage(string path)
    {
        var ext = Path.GetExtension(path);
        return ext.Equals(".png", StringComparison.OrdinalIgnoreCase) || ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) || ext.Equals(".webp", StringComparison.OrdinalIgnoreCase) || ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase);
    }
}

public partial class RedactViewModel : ToolPageViewModel
{
    private RedactionSession? _session;

    public RedactViewModel(IUserDialogs dialogs, ICaptureHost host) : base(dialogs, host, "Redact Screenshot", RedactionNotice.Text, "Redacted", false)
    {
        Kind = Kinds[0];
    }

    public string Notice => RedactionNotice.Text;
    public Choice[] Kinds { get; } =
    [
        new() { Label = "Solid black", Value = "black" },
        new() { Label = "Pixelate", Value = "pixel" },
        new() { Label = "Blur", Value = "blur" },
    ];

    [ObservableProperty] private Choice kind;
    [ObservableProperty] private int strength = 8;
    [ObservableProperty] private ImageSource? preview;
    [ObservableProperty] private bool canUndo;

    [RelayCommand]
    private void OpenFiles(string[]? paths)
    {
        var path = paths?.FirstOrDefault(file => file.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
            ?? Dialogs.PickFile("Open an image to redact", "Images|*.png;*.jpg;*.jpeg;*.webp;*.bmp");
        if (path is null)
        {
            return;
        }

        using var image = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(path);
        _session = new RedactionSession(ImageSaver.Encode(image, ImageFormat.Png));
        Show();
        Status = "Drag a box. The pixels underneath are overwritten.";
    }

    [RelayCommand]
    private void Apply(StrokeGesture? gesture)
    {
        if (_session is null || gesture is null)
        {
            Status = "Open an image first.";
            StatusIsError = true;
            return;
        }

        var mark = new RedactionMark(
            (int)Math.Round(Math.Min(gesture.X, gesture.X2)),
            (int)Math.Round(Math.Min(gesture.Y, gesture.Y2)),
            Math.Max(1, (int)Math.Round(Math.Abs(gesture.X2 - gesture.X))),
            Math.Max(1, (int)Math.Round(Math.Abs(gesture.Y2 - gesture.Y))),
            Kind.Value switch
            {
                "pixel" => RedactionKind.Pixelate,
                "blur" => RedactionKind.Blur,
                _ => RedactionKind.SolidBlack,
            },
            Math.Clamp(Strength, 2, 48));
        _session.Apply(mark);
        Show();
        Status = "Pixels overwritten. Export to save the destroyed image. Undo only works until you close it.";
        StatusIsError = false;
    }

    [RelayCommand(CanExecute = nameof(CanUndoNow))]
    private void Undo()
    {
        if (_session?.Undo() == true)
        {
            Show();
            Status = "Undid the last redaction in this session.";
        }
    }

    [RelayCommand(CanExecute = nameof(HasImage))]
    private void Export()
    {
        if (_session is null)
        {
            return;
        }

        var path = NewFile("redacted", ".png");
        File.WriteAllBytes(path, _session.Png);
        Status = "Exported. The original pixels are not in this file. " + path;
    }

    private void Show()
    {
        if (_session is null)
        {
            return;
        }

        Preview = BitmapUtil.FromPng(_session.Png);
        CanUndo = _session.CanUndo;
        UndoCommand.NotifyCanExecuteChanged();
        ExportCommand.NotifyCanExecuteChanged();
    }

    private bool CanUndoNow() => _session?.CanUndo == true;
    private bool HasImage() => _session is not null;
}

public partial class VideoGifViewModel : ToolPageViewModel
{
    private readonly FfmpegRuntime _runtime;

    public VideoGifViewModel(FfmpegRuntime runtime, IUserDialogs dialogs, ICaptureHost host) : base(dialogs, host, "Video to GIF", "Turn a clip range into an optimized GIF. FFmpeg extracts the frames and ImageSharp builds the animation.", "VideoGifs", true)
    {
        _runtime = runtime;
    }

    [ObservableProperty] private string? videoPath;
    [ObservableProperty] private string videoName = "Drop a video or browse.";
    [ObservableProperty] private double startSeconds;
    [ObservableProperty] private double endSeconds = 3;
    [ObservableProperty] private int framesPerSecond = 12;
    [ObservableProperty] private int maxWidth = 480;

    [RelayCommand]
    private void OpenFiles(string[]? paths)
    {
        var path = paths?.FirstOrDefault(IsVideo) ?? Dialogs.PickFile("Choose a video", "Video|*.mp4;*.mkv;*.webm;*.mov;*.avi");
        if (path is null)
        {
            return;
        }

        VideoPath = path;
        VideoName = Path.GetFileName(path);
        Status = "Clip ready.";
        StatusIsError = false;
    }

    [RelayCommand(CanExecute = nameof(CanConvert))]
    private async Task ConvertAsync()
    {
        if (VideoPath is null || !_runtime.IsAvailable || _runtime.FfmpegPath is null)
        {
            Status = "Choose a video and download FFmpeg first.";
            StatusIsError = true;
            return;
        }

        var video = VideoPath;
        var start = TimeSpan.FromSeconds(Math.Max(0, StartSeconds));
        var end = TimeSpan.FromSeconds(Math.Max(StartSeconds + 0.2, EndSeconds));
        var fps = Math.Clamp(FramesPerSecond, 1, 24);
        var width = Math.Clamp(MaxWidth, 16, 960);
        await RunBusyAsync(async token =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "atlas-gif-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var pattern = Path.Combine(folder, "frame_%04d.png");
                var built = VideoGifCommands.BuildFrameExtract(new VideoGifRequest(video, pattern, start, end, fps, width));
                if (!built.Ok)
                {
                    throw new InvalidOperationException(built.Error);
                }

                var duration = end - start;
                var runner = new ProcessRunner();
                Report(5, "Extracting frames…");
                var result = await runner.RunAsync(new ProcessRequest(_runtime.FfmpegPath, built.Arguments, null), line =>
                {
                    if (line.IsError && FfmpegProgress.TryParseTime(line.Text, out var time))
                    {
                        Report(10 + FfmpegProgress.Percent(time, duration) * 0.6, "Extracting frames…");
                    }
                }, token).ConfigureAwait(true);
                if (result.ExitCode != 0)
                {
                    throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.StandardError) ? "FFmpeg could not read that clip." : result.StandardError.Trim());
                }

                var frames = Directory.GetFiles(folder, "frame_*.png").OrderBy(path => path, StringComparer.Ordinal).Select(File.ReadAllBytes).ToList();
                if (frames.Count == 0)
                {
                    throw new InvalidOperationException("No frames were extracted. Check the start and end times.");
                }

                Report(80, "Encoding GIF…");
                var gif = AnimatedGifEncoder.Encode(frames, new GifEncodeOptions(fps, width, 0));
                var path = NewFile("clip", ".gif");
                await File.WriteAllBytesAsync(path, gif, token).ConfigureAwait(true);
                Report(100, $"Saved {frames.Count} frames to {path}");
            }
            finally
            {
                Core.Output.OutputPaths.DeleteQuiet(folder);
            }
        }).ConfigureAwait(true);
    }

    private bool CanConvert() => !IsBusy;
    protected override void OnBusyChanged()
    {
        base.OnBusyChanged();
        ConvertCommand.NotifyCanExecuteChanged();
    }

    private static bool IsVideo(string path)
    {
        var ext = Path.GetExtension(path);
        return ext.Equals(".mp4", StringComparison.OrdinalIgnoreCase) || ext.Equals(".mkv", StringComparison.OrdinalIgnoreCase) || ext.Equals(".webm", StringComparison.OrdinalIgnoreCase) || ext.Equals(".mov", StringComparison.OrdinalIgnoreCase) || ext.Equals(".avi", StringComparison.OrdinalIgnoreCase);
    }
}
