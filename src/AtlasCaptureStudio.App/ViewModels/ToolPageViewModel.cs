using AtlasCaptureStudio.Core.Ffmpeg;
using AtlasCaptureStudio.Core.Output;
using AtlasCaptureStudio.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtlasCaptureStudio.ViewModels;

public sealed class StrokeGesture
{
    public double X { get; init; }
    public double Y { get; init; }
    public double X2 { get; init; }
    public double Y2 { get; init; }
    public double[] Points { get; init; } = [];
}

public sealed class Choice
{
    public required string Label { get; init; }
    public required string Value { get; init; }
    public override string ToString() => Label;
}

public partial class FfmpegRuntime : ObservableObject
{
    [ObservableProperty] private string? ffmpegPath;
    [ObservableProperty] private string? ffprobePath;
    [ObservableProperty] private string status = "Checking FFmpeg…";
    [ObservableProperty] private bool isAvailable;

    public void Refresh() => Apply(FfmpegLocator.LocateDefault());

    public void Apply(FfmpegLocation? location)
    {
        FfmpegPath = location?.FfmpegPath;
        FfprobePath = location?.FfprobePath;
        IsAvailable = location is not null;
        Status = location is null
            ? "FFmpeg is not installed. Recording and video tools can download the LGPL build."
            : "FFmpeg ready — OpenH264, VP9, and LAME. GPL codecs are not used.";
    }
}

public abstract partial class ToolPageViewModel : ObservableObject
{
    private CancellationTokenSource? _cts;

    protected ToolPageViewModel(IUserDialogs dialogs, ICaptureHost host, string title, string blurb, string folder, bool video)
    {
        Dialogs = dialogs;
        Host = host;
        Title = title;
        Blurb = blurb;
        OutputDirectory = OutputPaths.ForTool(folder, video);
        Directory.CreateDirectory(OutputDirectory);
    }

    protected IUserDialogs Dialogs { get; }
    protected ICaptureHost Host { get; }
    public string Title { get; }
    public string Blurb { get; }

    [ObservableProperty] private double progress;
    [ObservableProperty] private bool progressIndeterminate;
    [ObservableProperty] private string status = "Ready.";
    [ObservableProperty] private bool statusIsError;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string outputDirectory;

    protected async Task RunBusyAsync(Func<CancellationToken, Task> work)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        StatusIsError = false;
        Progress = 0;
        _cts = new CancellationTokenSource();
        try
        {
            await work(_cts.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            Status = "Cancelled.";
            StatusIsError = false;
        }
        catch (Exception ex)
        {
            Status = ex.Message;
            StatusIsError = true;
        }
        finally
        {
            IsBusy = false;
            ProgressIndeterminate = false;
            _cts.Dispose();
            _cts = null;
        }
    }

    partial void OnIsBusyChanged(bool value) => OnBusyChanged();

    protected virtual void OnBusyChanged()
    {
        CancelCommand.NotifyCanExecuteChanged();
        OpenOutputCommand.NotifyCanExecuteChanged();
    }

    protected void Report(double percent, string message)
    {
        var apply = () =>
        {
            Progress = Math.Clamp(percent, 0, 100);
            if (!string.IsNullOrWhiteSpace(message))
            {
                Status = message;
            }
        };
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            apply();
        }
        else
        {
            dispatcher.Invoke(apply);
        }
    }

    private bool CanCancel() => IsBusy;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => _cts?.Cancel();

    [RelayCommand]
    private void OpenOutput()
    {
        Directory.CreateDirectory(OutputDirectory);
        Dialogs.OpenFolder(OutputDirectory);
    }

    protected string NewFile(string prefix, string extension) => OutputPaths.NewFile(OutputDirectory, prefix, extension);

    protected static void ThrowIfCanceled(CancellationToken cancellationToken) => cancellationToken.ThrowIfCancellationRequested();
}
