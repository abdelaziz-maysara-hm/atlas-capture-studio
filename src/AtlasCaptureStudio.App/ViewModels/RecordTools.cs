using System.Collections.ObjectModel;
using System.Diagnostics;
using AtlasCaptureStudio.Core.Ffmpeg;
using AtlasCaptureStudio.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtlasCaptureStudio.ViewModels;

public partial class ScreenRecorderViewModel : ToolPageViewModel
{
    private readonly FfmpegRuntime _runtime;
    private FfmpegSession? _session;
    private string? _output;

    public ScreenRecorderViewModel(FfmpegRuntime runtime, IUserDialogs dialogs, ICaptureHost host) : base(dialogs, host, "Screen Recorder", "Record the full screen, a region, or a window. Optional system audio and microphone. Presets stay on OpenH264, VP9, AAC, and Opus.", "Recordings", true)
    {
        _runtime = runtime;
        Preset = Presets[0];
        Target = Targets[0];
    }

    public Choice[] Presets { get; } =
    [
        new() { Label = ScreenPresets.Label(ScreenPresetKind.Tutorial1080p30), Value = nameof(ScreenPresetKind.Tutorial1080p30) },
        new() { Label = ScreenPresets.Label(ScreenPresetKind.Smooth60), Value = nameof(ScreenPresetKind.Smooth60) },
        new() { Label = ScreenPresets.Label(ScreenPresetKind.CompactWebM), Value = nameof(ScreenPresetKind.CompactWebM) },
    ];

    public Choice[] Targets { get; } =
    [
        new() { Label = "Full screen", Value = "full" },
        new() { Label = "Region", Value = "region" },
        new() { Label = "Window", Value = "window" },
    ];

    public ObservableCollection<WindowEntry> Windows { get; } = [];
    public ObservableCollection<AudioDeviceChoice> Outputs { get; } = [];
    public ObservableCollection<AudioDeviceChoice> Mics { get; } = [];

    [ObservableProperty] private Choice preset;
    [ObservableProperty] private Choice target;
    [ObservableProperty] private WindowEntry? selectedWindow;
    [ObservableProperty] private AudioDeviceChoice? selectedOutput;
    [ObservableProperty] private AudioDeviceChoice? selectedMic;
    [ObservableProperty] private bool systemAudio;
    [ObservableProperty] private bool microphone;
    [ObservableProperty] private string regionText = "No region yet.";
    [ObservableProperty] private string presetDescription = ScreenPresets.Description(ScreenPresetKind.Tutorial1080p30);
    private ScreenRect? _region;

    partial void OnPresetChanged(Choice value)
    {
        PresetDescription = Enum.TryParse<ScreenPresetKind>(value.Value, out var kind)
            ? ScreenPresets.Description(kind)
            : "";
    }

    [RelayCommand]
    private void RefreshDevices()
    {
        Windows.Clear();
        foreach (var window in WindowTools.ListOpenWindows())
        {
            Windows.Add(window);
        }

        Outputs.Clear();
        Mics.Clear();
        foreach (var device in AudioRecorder.Outputs())
        {
            Outputs.Add(device);
        }

        foreach (var device in AudioRecorder.Microphones())
        {
            Mics.Add(device);
        }

        Status = "Device list refreshed.";
    }

    [RelayCommand]
    private async Task PickRegionAsync()
    {
        var region = await Host.PickRegionAsync().ConfigureAwait(true);
        if (region is null)
        {
            return;
        }

        _region = region;
        RegionText = $"{region.Value.Width} × {region.Value.Height}";
    }

    [RelayCommand(CanExecute = nameof(CanRecord))]
    private async Task RecordAsync()
    {
        if (!_runtime.IsAvailable || _runtime.FfmpegPath is null)
        {
            Status = "Download FFmpeg first. The button is in the sidebar.";
            StatusIsError = true;
            return;
        }

        if (!Enum.TryParse<ScreenPresetKind>(Preset.Value, out var preset))
        {
            preset = ScreenPresetKind.Tutorial1080p30;
        }

        var kind = Target.Value switch
        {
            "region" => ScreenTargetKind.Region,
            "window" => ScreenTargetKind.Window,
            _ => ScreenTargetKind.FullScreen,
        };
        _output = NewFile("recording", ScreenPresets.FileExtension(preset));
        var built = ScreenRecordCommands.Build(new ScreenRecordRequest
        {
            Target = kind,
            Preset = preset,
            OutputPath = _output,
            OffsetX = _region?.X ?? 0,
            OffsetY = _region?.Y ?? 0,
            Width = _region?.Width ?? 0,
            Height = _region?.Height ?? 0,
            WindowTitle = SelectedWindow?.Title,
            CaptureSystemAudio = SystemAudio,
            CaptureMicrophone = Microphone,
            SystemAudioDevice = SelectedOutput?.Name ?? "default",
            MicrophoneDevice = SelectedMic?.Name ?? "default",
        });
        if (!built.Ok)
        {
            Status = built.Error ?? "Could not build the recording command.";
            StatusIsError = true;
            return;
        }

        await RunBusyAsync(async token =>
        {
            _session = ProcessRunner.StartSession(new ProcessRequest(_runtime.FfmpegPath, built.Arguments, null), line =>
            {
                if (line.IsError && FfmpegProgress.TryParseTime(line.Text, out var time))
                {
                    Report(Math.Min(95, time.TotalSeconds), "Recording " + time.ToString(@"mm\:ss", System.Globalization.CultureInfo.InvariantCulture));
                }
            });
            ProgressIndeterminate = true;
            Status = "Recording… Stop saves the file. Cancel discards it.";
            StopCommand.NotifyCanExecuteChanged();
            using (token.Register(() => _session.Kill()))
            {
                Host.HideForCapture();
                var result = await _session.Completion.ConfigureAwait(true);
                Host.RestoreAfterCapture();
                token.ThrowIfCancellationRequested();
                if (!File.Exists(_output) || new FileInfo(_output).Length < 1024)
                {
                    throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.StandardError) ? "FFmpeg did not produce a video." : LastLine(result.StandardError));
                }

                Report(100, "Saved " + _output);
            }
        }).ConfigureAwait(true);
        if (Status == "Cancelled." && _output is not null)
        {
            Core.Output.OutputPaths.DeleteQuiet(_output);
            Status = "Recording discarded.";
        }

        _session = null;
        Host.RestoreAfterCapture();
        StopCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(IsRecording))]
    private async Task StopAsync()
    {
        if (_session is null)
        {
            return;
        }

        Status = "Finishing the file…";
        _session.StopGracefully();
        try
        {
            await _session.Completion.WaitAsync(TimeSpan.FromSeconds(8)).ConfigureAwait(true);
        }
        catch (TimeoutException)
        {
            _session.Kill();
        }
    }

    [RelayCommand]
    private void Discard()
    {
        _session?.Kill();
        if (_output is not null)
        {
            Core.Output.OutputPaths.DeleteQuiet(_output);
        }

        Status = "Recording discarded.";
        StatusIsError = false;
    }

    private bool CanRecord() => !IsBusy;
    private bool IsRecording() => _session is not null;
    protected override void OnBusyChanged()
    {
        base.OnBusyChanged();
        RecordCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
    }

    private static string LastLine(string text)
    {
        var line = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "FFmpeg failed.";
        return line.Length > 240 ? line[^240..] : line;
    }
}

public partial class SoundRecorderViewModel : ToolPageViewModel
{
    private readonly FfmpegRuntime _runtime;
    private readonly AudioRecorder _recorder = new();
    private bool _recording;

    public SoundRecorderViewModel(FfmpegRuntime runtime, IUserDialogs dialogs, ICaptureHost host) : base(dialogs, host, "Sound Recorder", "Record the microphone, system audio, or both. Watch the level meter. Save WAV directly, or MP3 and M4A through LAME and the native AAC encoder.", "Audio", true)
    {
        _runtime = runtime;
        _recorder.LevelChanged += () =>
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher is null || dispatcher.CheckAccess())
            {
                Level = _recorder.Level * 100;
            }
            else
            {
                dispatcher.BeginInvoke(() => Level = _recorder.Level * 100);
            }
        };
        Format = Formats[0];
    }

    public Choice[] Formats { get; } =
    [
        new() { Label = "WAV", Value = "wav" },
        new() { Label = "MP3 (LAME)", Value = "mp3" },
        new() { Label = "M4A (AAC)", Value = "m4a" },
    ];

    public ObservableCollection<AudioDeviceChoice> Outputs { get; } = [];
    public ObservableCollection<AudioDeviceChoice> Mics { get; } = [];
    [ObservableProperty] private Choice format;
    [ObservableProperty] private AudioDeviceChoice? selectedOutput;
    [ObservableProperty] private AudioDeviceChoice? selectedMic;
    [ObservableProperty] private bool microphone = true;
    [ObservableProperty] private bool systemAudio;
    [ObservableProperty] private double level;

    [RelayCommand]
    private void RefreshDevices()
    {
        Outputs.Clear();
        Mics.Clear();
        foreach (var device in AudioRecorder.Outputs()) Outputs.Add(device);
        foreach (var device in AudioRecorder.Microphones()) Mics.Add(device);
        Status = "Audio devices refreshed.";
    }

    [RelayCommand(CanExecute = nameof(CanRecord))]
    private void Record()
    {
        _recorder.Start(OutputDirectory, Microphone, SystemAudio, SelectedMic?.Id, SelectedOutput?.Id);
        _recording = true;
        IsBusy = true;
        ProgressIndeterminate = true;
        Status = "Recording… press Stop when you are done.";
        StopCommand.NotifyCanExecuteChanged();
        RecordCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(IsRecordingNow))]
    private async Task StopAsync()
    {
        _recording = false;
        var wav = _recorder.Stop();
        IsBusy = false;
        ProgressIndeterminate = false;
        var format = Format.Value switch
        {
            "mp3" => AudioSaveFormat.Mp3,
            "m4a" => AudioSaveFormat.M4a,
            _ => AudioSaveFormat.Wav,
        };
        if (format == AudioSaveFormat.Wav)
        {
            var path = NewFile("sound", ".wav");
            File.Move(wav, path, overwrite: true);
            Report(100, "Saved " + path);
            return;
        }

        if (!_runtime.IsAvailable || _runtime.FfmpegPath is null)
        {
            Report(100, "Saved WAV because FFmpeg is not installed yet. " + wav);
            return;
        }

        await RunBusyAsync(async token =>
        {
            var path = NewFile("sound", AudioEncodeCommands.Extension(format));
            var built = AudioEncodeCommands.BuildTranscode(wav, path, format);
            if (!built.Ok)
            {
                throw new InvalidOperationException(built.Error);
            }

            var runner = new ProcessRunner();
            Report(30, "Encoding " + format.ToString().ToUpperInvariant() + "…");
            var result = await runner.RunAsync(new ProcessRequest(_runtime.FfmpegPath, built.Arguments, null), null, token).ConfigureAwait(true);
            if (result.ExitCode != 0 || !File.Exists(path))
            {
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.StandardError) ? "Encoding failed." : result.StandardError.Trim());
            }

            Core.Output.OutputPaths.DeleteQuiet(wav);
            Report(100, "Saved " + path);
        }).ConfigureAwait(true);
    }

    private bool CanRecord() => !IsBusy;
    private bool IsRecordingNow() => _recording;
    protected override void OnBusyChanged()
    {
        base.OnBusyChanged();
        RecordCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
    }
}
