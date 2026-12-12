using System.Globalization;

namespace AtlasCaptureStudio.Core.Ffmpeg;

public enum ScreenTargetKind
{
    FullScreen,
    Region,
    Window,
}

public enum ScreenPresetKind
{
    Tutorial1080p30,
    Smooth60,
    CompactWebM,
}

public sealed record ScreenRecordRequest
{
    public ScreenTargetKind Target { get; init; } = ScreenTargetKind.FullScreen;

    public ScreenPresetKind Preset { get; init; } = ScreenPresetKind.Tutorial1080p30;

    public string OutputPath { get; init; } = "";

    public int OffsetX { get; init; }

    public int OffsetY { get; init; }

    public int Width { get; init; }

    public int Height { get; init; }

    public string? WindowTitle { get; init; }

    public bool CaptureSystemAudio { get; init; }

    public bool CaptureMicrophone { get; init; }

    public string SystemAudioDevice { get; init; } = "default";

    public string MicrophoneDevice { get; init; } = "default";
}

public static class ScreenPresets
{
    public static string FileExtension(ScreenPresetKind preset) =>
        preset == ScreenPresetKind.CompactWebM ? ".webm" : ".mp4";

    public static string Label(ScreenPresetKind preset) => preset switch
    {
        ScreenPresetKind.Tutorial1080p30 => "Tutorial 1080p 30fps",
        ScreenPresetKind.Smooth60 => "Smooth 60fps",
        ScreenPresetKind.CompactWebM => "Compact WebM",
        _ => preset.ToString(),
    };

    public static string Description(ScreenPresetKind preset) => preset switch
    {
        ScreenPresetKind.Tutorial1080p30 => "1920×1080, 30 fps, OpenH264, AAC. Clear enough for a walkthrough.",
        ScreenPresetKind.Smooth60 => "1920×1080, 60 fps, OpenH264, AAC. Motion stays smooth.",
        ScreenPresetKind.CompactWebM => "VP9 and Opus in WebM. Smaller files, no H.264.",
        _ => "",
    };
}

public static class ScreenRecordCommands
{
    public static CommandResult Build(ScreenRecordRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.OutputPath))
        {
            return CommandResult.Fail("Choose an output file.");
        }

        var args = new List<string> { "-y", "-hide_banner" };
        var fps = request.Preset == ScreenPresetKind.Smooth60 ? 60 : 30;
        args.Add("-f");
        args.Add("gdigrab");
        args.Add("-framerate");
        args.Add(fps.ToString(CultureInfo.InvariantCulture));
        args.Add("-draw_mouse");
        args.Add("1");

        switch (request.Target)
        {
            case ScreenTargetKind.FullScreen:
                args.Add("-i");
                args.Add("desktop");
                break;
            case ScreenTargetKind.Region:
                if (request.Width < 2 || request.Height < 2)
                {
                    return CommandResult.Fail("Drag a region at least 2×2 pixels.");
                }

                var width = Even(request.Width);
                var height = Even(request.Height);

                args.Add("-offset_x");
                args.Add(request.OffsetX.ToString(CultureInfo.InvariantCulture));
                args.Add("-offset_y");
                args.Add(request.OffsetY.ToString(CultureInfo.InvariantCulture));
                args.Add("-video_size");
                args.Add(width.ToString(CultureInfo.InvariantCulture) + "x" + height.ToString(CultureInfo.InvariantCulture));
                args.Add("-i");
                args.Add("desktop");
                break;
            case ScreenTargetKind.Window:
                if (string.IsNullOrWhiteSpace(request.WindowTitle))
                {
                    return CommandResult.Fail("Choose a window to record.");
                }

                args.Add("-i");
                args.Add("title=" + request.WindowTitle.Replace("\r", "", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal));
                break;
            default:
                return CommandResult.Fail("Unknown capture target.");
        }

        var audioInputs = 0;
        if (request.CaptureSystemAudio)
        {
            AddWasapi(args, request.SystemAudioDevice, loopback: true);
            audioInputs++;
        }

        if (request.CaptureMicrophone)
        {
            AddWasapi(args, request.MicrophoneDevice, loopback: false);
            audioInputs++;
        }

        if (audioInputs == 2)
        {
            args.Add("-filter_complex");
            args.Add("[1:a][2:a]amix=inputs=2:duration=longest:dropout_transition=0[a]");
            args.Add("-map");
            args.Add("0:v:0");
            args.Add("-map");
            args.Add("[a]");
        }
        else if (audioInputs == 1)
        {
            args.Add("-map");
            args.Add("0:v:0");
            args.Add("-map");
            args.Add("1:a:0");
        }

        switch (request.Preset)
        {
            case ScreenPresetKind.Tutorial1080p30:
                args.Add("-vf");
                args.Add("scale=1920:1080:force_original_aspect_ratio=decrease,pad=1920:1080:(ow-iw)/2:(oh-ih)/2,format=yuv420p");
                args.Add("-c:v");
                args.Add("libopenh264");
                args.Add("-b:v");
                args.Add("4500k");
                args.Add("-maxrate");
                args.Add("6000k");
                args.Add("-pix_fmt");
                args.Add("yuv420p");
                args.Add("-r");
                args.Add("30");
                args.Add("-movflags");
                args.Add("+frag_keyframe+empty_moov+default_base_moof");
                break;
            case ScreenPresetKind.Smooth60:
                args.Add("-vf");
                args.Add("scale=1920:1080:force_original_aspect_ratio=decrease,pad=1920:1080:(ow-iw)/2:(oh-ih)/2,format=yuv420p");
                args.Add("-c:v");
                args.Add("libopenh264");
                args.Add("-b:v");
                args.Add("8000k");
                args.Add("-maxrate");
                args.Add("10000k");
                args.Add("-pix_fmt");
                args.Add("yuv420p");
                args.Add("-r");
                args.Add("60");
                args.Add("-movflags");
                args.Add("+frag_keyframe+empty_moov+default_base_moof");
                break;
            case ScreenPresetKind.CompactWebM:
                args.Add("-vf");
                args.Add("scale='min(1280,iw)':-2,format=yuv420p");
                args.Add("-c:v");
                args.Add("libvpx-vp9");
                args.Add("-b:v");
                args.Add("1400k");
                args.Add("-crf");
                args.Add("34");
                args.Add("-deadline");
                args.Add("good");
                args.Add("-cpu-used");
                args.Add("4");
                args.Add("-row-mt");
                args.Add("1");
                args.Add("-pix_fmt");
                args.Add("yuv420p");
                args.Add("-r");
                args.Add("30");
                break;
            default:
                return CommandResult.Fail("Unknown preset.");
        }

        if (audioInputs > 0)
        {
            args.Add("-c:a");
            args.Add(request.Preset == ScreenPresetKind.CompactWebM ? "libopus" : "aac");
            args.Add("-b:a");
            args.Add(request.Preset == ScreenPresetKind.CompactWebM ? "96k" : "160k");
            args.Add("-ar");
            args.Add("48000");
        }

        args.Add(request.OutputPath);
        return CommandResult.Success(args);
    }

    public static int Even(int value)
    {
        var even = value & ~1;
        return Math.Max(2, even);
    }

    private static void AddWasapi(List<string> args, string? device, bool loopback)
    {
        args.Add("-f");
        args.Add("wasapi");
        args.Add("-thread_queue_size");
        args.Add("1024");
        if (loopback)
        {
            args.Add("-loopback");
            args.Add("1");
        }

        args.Add("-i");
        args.Add(string.IsNullOrWhiteSpace(device) ? "default" : device.Trim());
    }
}
