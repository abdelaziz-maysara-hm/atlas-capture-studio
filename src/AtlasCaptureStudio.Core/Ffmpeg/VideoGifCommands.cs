using System.Globalization;

namespace AtlasCaptureStudio.Core.Ffmpeg;

public sealed record VideoGifRequest(string VideoPath, string FramePattern, TimeSpan Start, TimeSpan End, int FramesPerSecond, int MaxWidth);

public static class VideoGifCommands
{
    public static CommandResult BuildFrameExtract(VideoGifRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.VideoPath))
        {
            return CommandResult.Fail("Choose a video file.");
        }

        if (string.IsNullOrWhiteSpace(request.FramePattern))
        {
            return CommandResult.Fail("A frame pattern is required.");
        }

        if (request.Start < TimeSpan.Zero || request.End <= request.Start)
        {
            return CommandResult.Fail("The end time has to be after the start time.");
        }

        if (request.End - request.Start > TimeSpan.FromMinutes(2))
        {
            return CommandResult.Fail("Keep the clip under two minutes so the GIF stays a reasonable size.");
        }

        var fps = Math.Clamp(request.FramesPerSecond, 1, 30);
        var width = Math.Clamp(request.MaxWidth, 16, 1280);
        var filter = string.Create(CultureInfo.InvariantCulture, $"fps={fps},scale={width}:-1:flags=lanczos");
        var args = new List<string>
        {
            "-y",
            "-hide_banner",
            "-ss",
            Format(request.Start),
            "-to",
            Format(request.End),
            "-i",
            request.VideoPath,
            "-vf",
            filter,
            request.FramePattern,
        };
        return CommandResult.Success(args);
    }

    public static IReadOnlyList<string> ProbeDuration(string videoPath) =>
    [
        "-v", "error",
        "-show_entries", "format=duration",
        "-of", "default=noprint_wrappers=1:nokey=1",
        videoPath,
    ];

    public static bool TryParseDuration(string? stdout, out TimeSpan duration)
    {
        duration = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(stdout))
        {
            return false;
        }

        var line = stdout.Trim().Split('\n', '\r')[0].Trim();
        if (!double.TryParse(line, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) || seconds < 0)
        {
            return false;
        }

        duration = TimeSpan.FromSeconds(seconds);
        return true;
    }

    public static string Format(TimeSpan time) => time.ToString(@"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture);
}
