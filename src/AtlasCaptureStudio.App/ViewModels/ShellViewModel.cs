using AtlasCaptureStudio.Core;
using AtlasCaptureStudio.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtlasCaptureStudio.ViewModels;

public partial class ShellViewModel : ObservableObject
{
    private readonly FfmpegDownloadService _downloader = new();
    private nint _hwnd;

    public ShellViewModel(FfmpegRuntime runtime, IUserDialogs dialogs, CaptureHost host, bool dark)
    {
        Runtime = runtime;
        IsDark = dark;
        Screenshot = new ScreenshotViewModel(dialogs, host);
        ScreenRecorder = new ScreenRecorderViewModel(runtime, dialogs, host);
        GifRecorder = new GifRecorderViewModel(dialogs, host);
        ClipboardHistory = new ClipboardHistoryViewModel(host, dialogs);
        SoundRecorder = new SoundRecorderViewModel(runtime, dialogs, host);
        Ocr = new OcrViewModel(dialogs, host);
        ColorPicker = new ColorPickerViewModel(dialogs, host);
        Scrolling = new ScrollingCaptureViewModel(dialogs, host);
        Annotate = new AnnotateViewModel(dialogs, host);
        VideoGif = new VideoGifViewModel(runtime, dialogs, host);
        AlwaysOnTop = new AlwaysOnTopViewModel(dialogs, host);
        Redact = new RedactViewModel(dialogs, host);
        Current = Screenshot;
    }

    public FfmpegRuntime Runtime { get; }
    public string VersionLine => AppInfo.VersionLine;
    public ScreenshotViewModel Screenshot { get; }
    public ScreenRecorderViewModel ScreenRecorder { get; }
    public GifRecorderViewModel GifRecorder { get; }
    public ClipboardHistoryViewModel ClipboardHistory { get; }
    public SoundRecorderViewModel SoundRecorder { get; }
    public OcrViewModel Ocr { get; }
    public ColorPickerViewModel ColorPicker { get; }
    public ScrollingCaptureViewModel Scrolling { get; }
    public AnnotateViewModel Annotate { get; }
    public VideoGifViewModel VideoGif { get; }
    public AlwaysOnTopViewModel AlwaysOnTop { get; }
    public RedactViewModel Redact { get; }

    [ObservableProperty] private ToolPageViewModel current;
    [ObservableProperty] private bool isDark = true;
    [ObservableProperty] private bool isDownloading;
    [ObservableProperty] private double downloadProgress;

    public string ThemeLabel => IsDark ? "Light mode" : "Dark mode";

    public void AttachWindow(nint hwnd)
    {
        _hwnd = hwnd;
        WindowTools.RegisterQuickPin(hwnd);
        WindowTools.WatchClipboard(hwnd, true);
    }

    public void DetachWindow()
    {
        if (_hwnd == 0)
        {
            return;
        }

        WindowTools.UnregisterQuickPin(_hwnd);
        WindowTools.WatchClipboard(_hwnd, false);
    }

    public void OnHotkey() => AlwaysOnTop.ToggleForeground();

    public void OnClipboardChanged() => ClipboardHistory.Ingest();

    [RelayCommand]
    private void SelectTool(object? tool)
    {
        if (tool is ToolPageViewModel page)
        {
            Current = page;
        }
    }

    [RelayCommand]
    private void ToggleTheme()
    {
        IsDark = !IsDark;
        ThemeManager.Apply(IsDark);
        ThemeSettings.Save(IsDark);
        OnPropertyChanged(nameof(ThemeLabel));
    }

    [RelayCommand]
    private void RecheckFfmpeg() => Runtime.Refresh();

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task DownloadFfmpegAsync(CancellationToken cancellationToken)
    {
        IsDownloading = true;
        DownloadProgress = 0;
        try
        {
            var progress = new Progress<double>(value =>
            {
                DownloadProgress = value;
                Runtime.Status = value >= 96 ? "Extracting FFmpeg…" : $"Downloading the LGPL build… {value:0}%";
            });
            var location = await _downloader.DownloadAsync(progress, cancellationToken).ConfigureAwait(true);
            Runtime.Apply(location);
        }
        catch (OperationCanceledException)
        {
            Runtime.Status = "Download cancelled.";
        }
        catch (Exception ex)
        {
            Runtime.Status = ex.Message;
        }
        finally
        {
            IsDownloading = false;
        }
    }
}
