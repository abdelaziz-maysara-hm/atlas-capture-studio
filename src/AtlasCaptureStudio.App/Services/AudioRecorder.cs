using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace AtlasCaptureStudio.Services;

public sealed record AudioDeviceChoice(string Id, string Name);

public sealed class AudioRecorder : IDisposable
{
    private WasapiCapture? _mic;
    private WasapiCapture? _loop;
    private WaveFileWriter? _micWriter;
    private WaveFileWriter? _loopWriter;
    private string? _micPath;
    private string? _loopPath;

    public float Level { get; private set; }

    public event Action? LevelChanged;

    public static IReadOnlyList<AudioDeviceChoice> Microphones() => List(DataFlow.Capture);

    public static IReadOnlyList<AudioDeviceChoice> Outputs() => List(DataFlow.Render);

    public void Start(string directory, bool microphone, bool systemAudio, string? micId, string? outputId)
    {
        if (!microphone && !systemAudio)
        {
            throw new InvalidOperationException("Choose the microphone, system audio, or both.");
        }

        Stop();
        Directory.CreateDirectory(directory);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        if (microphone)
        {
            var device = Find(micId, DataFlow.Capture);
            _mic = device is null ? new WasapiCapture() : new WasapiCapture(device);
            _micPath = Path.Combine(directory, "mic-" + stamp + ".wav");
            _micWriter = new WaveFileWriter(_micPath, _mic.WaveFormat);
            _mic.DataAvailable += (_, args) => OnData(_mic, _micWriter, args);
            _mic.StartRecording();
        }

        if (systemAudio)
        {
            var device = Find(outputId, DataFlow.Render);
            _loop = device is null ? new WasapiLoopbackCapture() : new WasapiLoopbackCapture(device);
            _loopPath = Path.Combine(directory, "system-" + stamp + ".wav");
            _loopWriter = new WaveFileWriter(_loopPath, _loop.WaveFormat);
            _loop.DataAvailable += (_, args) => OnData(_loop, _loopWriter, args);
            _loop.StartRecording();
        }
    }

    public string Stop()
    {
        var micPath = Finish(ref _mic, ref _micWriter, _micPath);
        var loopPath = Finish(ref _loop, ref _loopWriter, _loopPath);
        _micPath = null;
        _loopPath = null;
        Level = 0;
        LevelChanged?.Invoke();
        if (micPath is not null && loopPath is not null)
        {
            var mixed = Path.Combine(Path.GetDirectoryName(micPath)!, "mix-" + Path.GetFileName(micPath));
            Mix(micPath, loopPath, mixed);
            TryDelete(micPath);
            TryDelete(loopPath);
            return mixed;
        }

        return micPath ?? loopPath ?? throw new InvalidOperationException("Nothing was recorded.");
    }

    public void Dispose() => StopQuiet();

    private void StopQuiet()
    {
        try
        {
            if (_mic is not null || _loop is not null)
            {
                Stop();
            }
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void OnData(IWaveIn capture, WaveFileWriter? writer, WaveInEventArgs args)
    {
        writer?.Write(args.Buffer, 0, args.BytesRecorded);
        Level = Peak(capture.WaveFormat, args.Buffer, args.BytesRecorded);
        LevelChanged?.Invoke();
    }

    private static string? Finish(ref WasapiCapture? capture, ref WaveFileWriter? writer, string? path)
    {
        try
        {
            capture?.StopRecording();
        }
        catch (Exception ex) when (ex is InvalidOperationException or NAudio.MmException)
        {
        }

        capture?.Dispose();
        writer?.Dispose();
        capture = null;
        writer = null;
        return path is not null && File.Exists(path) && new FileInfo(path).Length > 44 ? path : null;
    }

    private static void Mix(string micPath, string loopPath, string output)
    {
        using var mic = new AudioFileReader(micPath);
        using var loop = new AudioFileReader(loopPath);
        ISampleProvider left = mic;
        ISampleProvider right = loop;
        var rate = Math.Max(mic.WaveFormat.SampleRate, loop.WaveFormat.SampleRate);
        if (mic.WaveFormat.SampleRate != rate)
        {
            left = new WdlResamplingSampleProvider(left, rate);
        }

        if (loop.WaveFormat.SampleRate != rate)
        {
            right = new WdlResamplingSampleProvider(right, rate);
        }

        if (left.WaveFormat.Channels == 1)
        {
            left = new MonoToStereoSampleProvider(left);
        }

        if (right.WaveFormat.Channels == 1)
        {
            right = new MonoToStereoSampleProvider(right);
        }

        var mixer = new MixingSampleProvider([left, right]) { ReadFully = true };
        WaveFileWriter.CreateWaveFile16(output, mixer);
    }

    private static float Peak(WaveFormat format, byte[] buffer, int count)
    {
        float peak = 0;
        if (format.Encoding == WaveFormatEncoding.IeeeFloat)
        {
            for (var i = 0; i + 4 <= count; i += 4)
            {
                peak = Math.Max(peak, Math.Abs(BitConverter.ToSingle(buffer, i)));
            }
        }
        else if (format.BitsPerSample == 16)
        {
            for (var i = 0; i + 2 <= count; i += 2)
            {
                peak = Math.Max(peak, Math.Abs(BitConverter.ToInt16(buffer, i) / 32768f));
            }
        }

        return Math.Clamp(peak, 0, 1);
    }

    private static IReadOnlyList<AudioDeviceChoice> List(DataFlow flow)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            return enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active)
                .Select(device => new AudioDeviceChoice(device.ID, device.FriendlyName))
                .ToList();
        }
        catch (Exception ex) when (ex is NAudio.MmException or COMException or InvalidOperationException)
        {
            return [];
        }
    }

    private static MMDevice? Find(string? id, DataFlow flow)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        try
        {
            using var enumerator = new MMDeviceEnumerator();
            return enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active).FirstOrDefault(device => device.ID == id);
        }
        catch (Exception ex) when (ex is NAudio.MmException or COMException or InvalidOperationException)
        {
            return null;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
    }
}
