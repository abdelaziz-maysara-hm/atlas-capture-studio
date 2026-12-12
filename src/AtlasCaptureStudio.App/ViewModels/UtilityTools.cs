using System.Collections.ObjectModel;
using System.Windows.Media;
using AtlasCaptureStudio.Core.Clipboard;
using AtlasCaptureStudio.Core.Color;
using AtlasCaptureStudio.Core.Ocr;
using AtlasCaptureStudio.Core.Windows;
using AtlasCaptureStudio.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtlasCaptureStudio.ViewModels;

public partial class ClipRow : ObservableObject
{
    public required Guid Id { get; init; }
    public required string Preview { get; init; }
    public required bool IsImage { get; init; }
    [ObservableProperty] private bool pinned;
    [ObservableProperty] private ImageSource? thumbnail;
}

public partial class ClipboardHistoryViewModel : ToolPageViewModel
{
    private readonly ClipboardHistoryStore _store;
    private readonly CaptureHost _host;

    public ClipboardHistoryViewModel(CaptureHost host, IUserDialogs dialogs) : base(dialogs, host, "Clipboard History", "Local searchable history for text and images. Pin favorites, copy, or paste. Nothing leaves this PC.", "Clipboard", false)
    {
        _host = host;
        _store = new ClipboardHistoryStore(Path.Combine(Core.Ffmpeg.FfmpegLocator.AppDataRoot(), "clipboard"));
        Reload();
    }

    public ObservableCollection<ClipRow> Items { get; } = [];
    [ObservableProperty] private string query = "";
    [ObservableProperty] private bool paused;

    partial void OnQueryChanged(string value) => Reload();
    partial void OnPausedChanged(bool value) => _store.IsPaused = value;

    public void Ingest()
    {
        if (_host.IgnoreClipboard || _store.IsPaused)
        {
            return;
        }

        try
        {
            var text = _host.ReadClipboardText();
            if (!string.IsNullOrWhiteSpace(text))
            {
                _store.AddText(text);
            }
            else
            {
                var png = _host.ReadClipboardPng();
                if (png is not null)
                {
                    _store.AddImage(png);
                }
            }

            Reload();
        }
        catch (System.Runtime.InteropServices.COMException)
        {
        }
    }

    [RelayCommand]
    private void Copy(ClipRow? row)
    {
        if (row is null)
        {
            return;
        }

        if (row.IsImage)
        {
            var png = _store.ReadImage(row.Id);
            if (png is not null)
            {
                Host.CopyPng(png);
            }
        }
        else
        {
            Host.CopyText(_store.TextOf(row.Id) ?? "");
        }

        Status = "Copied.";
    }

    [RelayCommand]
    private void Paste(ClipRow? row)
    {
        if (row is null)
        {
            return;
        }

        Copy(row);
        WindowTools.PasteForeground();
        Status = "Pasted into the previous window.";
    }

    [RelayCommand]
    private void Pin(ClipRow? row)
    {
        if (row is null)
        {
            return;
        }

        var next = !row.Pinned;
        _store.Pin(row.Id, next);
        row.Pinned = next;
        Status = next ? "Pinned." : "Unpinned.";
    }

    [RelayCommand]
    private void ClearAll()
    {
        _store.ClearAll();
        Reload();
        Status = "Clipboard history cleared.";
    }

    private void Reload()
    {
        Items.Clear();
        foreach (var entry in _store.Search(Query))
        {
            var row = new ClipRow { Id = entry.Id, Preview = entry.Preview, IsImage = entry.Kind == ClipKind.Image, Pinned = entry.Pinned };
            if (entry.Kind == ClipKind.Image)
            {
                var png = _store.ReadImage(entry.Id);
                if (png is not null)
                {
                    row.Thumbnail = BitmapUtil.FromPng(png);
                }
            }

            Items.Add(row);
        }
    }
}

public partial class OcrViewModel : ToolPageViewModel
{
    public OcrViewModel(IUserDialogs dialogs, ICaptureHost host) : base(dialogs, host, "OCR", "Extract text from an image or a screen region. Windows OCR is used when the language is installed, with Tesseract as a local fallback. English and Arabic.", "Ocr", false)
    {
        Language = Languages[0];
    }

    public Choice[] Languages { get; } =
    [
        new() { Label = "English", Value = OcrLanguages.English },
        new() { Label = "Arabic", Value = OcrLanguages.Arabic },
        new() { Label = "English + Arabic", Value = OcrLanguages.Both },
    ];

    [ObservableProperty] private Choice language;
    [ObservableProperty] private string extracted = "";
    [ObservableProperty] private ImageSource? preview;
    [ObservableProperty] private string engine = "";

    [RelayCommand]
    private void OpenFiles(string[]? paths)
    {
        var path = paths?.FirstOrDefault(file => IsImage(file));
        if (path is null)
        {
            var picked = Dialogs.PickFile("Choose an image", "Images|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.tif");
            if (picked is null)
            {
                return;
            }

            path = picked;
        }

        _ = RecognizeFileAsync(path);
    }

    [RelayCommand]
    private async Task RegionAsync()
    {
        var region = await Host.PickRegionAsync().ConfigureAwait(true);
        if (region is null)
        {
            return;
        }

        var png = ScreenCapture.CaptureRectangle(region.Value.X, region.Value.Y, region.Value.Width, region.Value.Height);
        await RecognizePngAsync(png).ConfigureAwait(true);
    }

    [RelayCommand(CanExecute = nameof(HasText))]
    private void CopyText()
    {
        Host.CopyText(Extracted);
        Status = "Text copied.";
    }

    private async Task RecognizeFileAsync(string path)
    {
        var png = path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
            ? await File.ReadAllBytesAsync(path).ConfigureAwait(true)
            : ImageToPng(path);
        await RecognizePngAsync(png).ConfigureAwait(true);
    }

    private async Task RecognizePngAsync(byte[] png)
    {
        Preview = BitmapUtil.FromPng(png);
        var language = Language.Value;
        await RunBusyAsync(async token =>
        {
            Report(20, "Reading text…");
            var (text, used) = await OcrService.RecognizeAsync(png, language, token).ConfigureAwait(true);
            Extracted = text;
            Engine = used;
            CopyTextCommand.NotifyCanExecuteChanged();
            if (text.Length == 0)
            {
                throw new InvalidOperationException("No text was found. Try a larger image, or install the English or Arabic Windows OCR language.");
            }

            var saved = NewFile("ocr", ".txt");
            await File.WriteAllTextAsync(saved, text, token).ConfigureAwait(true);
            Report(100, used + " · saved " + saved);
        }).ConfigureAwait(true);
    }

    private static byte[] ImageToPng(string path)
    {
        using var image = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(path);
        return Core.Imaging.ImageSaver.Encode(image, Core.Capture.ImageFormat.Png);
    }

    private static bool IsImage(string path)
    {
        var ext = Path.GetExtension(path);
        return ext.Equals(".png", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".webp", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".tif", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".tiff", StringComparison.OrdinalIgnoreCase);
    }

    private bool HasText() => !string.IsNullOrWhiteSpace(Extracted);
}

public partial class ColorPickerViewModel : ToolPageViewModel
{
    private readonly PaletteHistory _palette = new(18);
    private CancellationTokenSource? _live;
    private bool _sampling;

    public ColorPickerViewModel(IUserDialogs dialogs, ICaptureHost host) : base(dialogs, host, "Color Picker", "A live magnified eyedropper. HEX, RGB, HSL, HSV, and CMYK stay in sync, and recent colors are kept on this PC.", "Colors", false)
    {
    }

    public ObservableCollection<string> Recent { get; } = [];
    [ObservableProperty] private bool live;
    [ObservableProperty] private string hex = "#000000";
    [ObservableProperty] private string rgb = "rgb(0, 0, 0)";
    [ObservableProperty] private string hsl = "hsl(0, 0%, 0%)";
    [ObservableProperty] private string hsv = "hsv(0, 0%, 0%)";
    [ObservableProperty] private string cmyk = "cmyk(0%, 0%, 0%, 100%)";
    [ObservableProperty] private ImageSource? magnifier;
    [ObservableProperty] private SolidColorBrush swatch = new(System.Windows.Media.Color.FromRgb(0, 0, 0));

    [RelayCommand]
    private async Task ToggleLiveAsync()
    {
        if (_sampling)
        {
            _live?.Cancel();
            return;
        }

        _sampling = true;
        Live = true;
        _live = new CancellationTokenSource();
        var token = _live.Token;
        Status = "Move the pointer. Click Copy HEX to keep the color. Toggle again to stop.";
        try
        {
            while (!token.IsCancellationRequested)
            {
                Sample();
                await Task.Delay(50, token).ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException)
        {
            Status = "Eyedropper stopped.";
        }
        finally
        {
            _sampling = false;
            Live = false;
        }
    }

    [RelayCommand]
    private void CopyHex()
    {
        var color = StudioColors.FromHex(Hex);
        _palette.Remember(color);
        Recent.Clear();
        foreach (var item in _palette.RecentHex)
        {
            Recent.Add(item);
        }

        Host.CopyText(Hex);
        Status = "Copied " + Hex;
    }

    [RelayCommand]
    private void UseRecent(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return;
        }

        Show(StudioColors.FromHex(hex));
        Host.CopyText(this.Hex);
        Status = "Copied " + this.Hex;
    }

    private void Sample()
    {
        var (x, y) = ScreenCapture.Cursor();
        var png = ScreenCapture.CaptureRectangle(x - 7, y - 7, 15, 15);
        Magnifier = BitmapUtil.FromPng(png);
        using var image = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(png);
        var pixel = image[Math.Min(7, image.Width - 1), Math.Min(7, image.Height - 1)];
        Show(StudioColors.FromBytes(pixel.R, pixel.G, pixel.B));
    }

    private void Show(Colourful.RGBColor color)
    {
        var (r, g, b) = StudioColors.ToBytes(color);
        Hex = StudioColors.ToHex(color);
        Rgb = StudioColors.FormatRgb(color);
        Hsl = StudioColors.FormatHsl(StudioColors.ToHsl(color));
        Hsv = StudioColors.FormatHsv(StudioColors.ToHsv(color));
        Cmyk = StudioColors.FormatCmyk(StudioColors.ToCmyk(color));
        Swatch = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
        Swatch.Freeze();
    }
}

public partial class AlwaysOnTopViewModel : ToolPageViewModel
{
    private readonly TopmostTracker _tracker = new();

    public AlwaysOnTopViewModel(IUserDialogs dialogs, ICaptureHost host) : base(dialogs, host, "Always on Top", "Pin any open window above the others. Ctrl+Shift+A toggles the window you are using. Restore all puts them back.", "Windows", false)
    {
        Refresh();
    }

    public ObservableCollection<PinnedWindowRow> Windows { get; } = [];

    [RelayCommand]
    private void Refresh()
    {
        Windows.Clear();
        foreach (var window in WindowTools.ListOpenWindows())
        {
            Windows.Add(new PinnedWindowRow { Handle = window.Handle, Title = window.Title, Pinned = _tracker.IsPinned(window.Handle) });
        }

        Status = Windows.Count == 0 ? "No other windows are open." : $"{Windows.Count} windows. Ctrl+Shift+A pins the active one.";
    }

    [RelayCommand]
    private void Toggle(PinnedWindowRow? row)
    {
        if (row is null)
        {
            return;
        }

        var pinned = _tracker.Toggle(row.Handle);
        WindowTools.SetTopmost(row.Handle, pinned);
        row.Pinned = pinned;
        Status = pinned ? "Pinned " + row.Title : "Restored " + row.Title;
    }

    public void ToggleForeground()
    {
        var hwnd = WindowTools.Foreground();
        if (hwnd == 0 || hwnd == Host.Handle)
        {
            return;
        }

        var pinned = _tracker.Toggle(hwnd);
        WindowTools.SetTopmost(hwnd, pinned);
        Refresh();
        Status = pinned ? "Pinned the active window." : "The active window is no longer pinned.";
    }

    [RelayCommand]
    private void RestoreAll()
    {
        foreach (var hwnd in _tracker.TakeAllForRestore())
        {
            try
            {
                WindowTools.SetTopmost(hwnd, false);
            }
            catch (InvalidOperationException)
            {
            }
        }

        Refresh();
        Status = "Every pin from this session was removed.";
    }
}

public partial class PinnedWindowRow : ObservableObject
{
    public nint Handle { get; init; }
    public required string Title { get; init; }
    [ObservableProperty] private bool pinned;
}
