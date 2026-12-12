using System.Globalization;
using System.Text.RegularExpressions;

namespace AtlasCaptureStudio.Core.Ffmpeg;

public static partial class FfmpegProgress
{
    public static bool TryParseTime(string? line, out TimeSpan time)
    {
        time = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        var match = TimeRegex().Match(line);
        if (!match.Success)
        {
            return false;
        }

        if (!int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var hours) ||
            !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) ||
            !double.TryParse(match.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds))
        {
            return false;
        }

        time = TimeSpan.FromHours(hours) + TimeSpan.FromMinutes(minutes) + TimeSpan.FromSeconds(seconds);
        return true;
    }

    public static double Percent(TimeSpan current, TimeSpan total)
    {
        if (total <= TimeSpan.Zero)
        {
            return 0;
        }

        return Math.Clamp(current.TotalSeconds * 100d / total.TotalSeconds, 0, 100);
    }

    [GeneratedRegex(@"time=(\d+):(\d+):(\d+(?:\.\d+)?)", RegexOptions.CultureInvariant)]
    private static partial Regex TimeRegex();
}
