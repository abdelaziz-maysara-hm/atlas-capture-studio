namespace AtlasCaptureStudio.Core.Ffmpeg;

public sealed record FfmpegLocation(string FfmpegPath, string FfprobePath, string Directory);

public sealed record FfmpegLocateQuery(string? AppDirectory, string? InstallDirectory, string? PathVariable, string ExecutableExtension);

public static class FfmpegReleaseSources
{
    /// <summary>BtbN LGPL win64 build. It includes OpenH264, VP9, Opus, and LAME, and excludes GPL libraries such as x264 and x265.</summary>
    public static readonly Uri BtbnLgplZip = new("https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-lgpl.zip");

    public static readonly Uri BtbnLgplStableZip = new("https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-n8.1-latest-win64-lgpl-8.1.zip");

    public static IReadOnlyList<Uri> WindowsZipUrls { get; } = [BtbnLgplZip, BtbnLgplStableZip];
}

public static class FfmpegLocator
{
    public static string AppDataRoot()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local))
        {
            local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        }

        return Path.Combine(local, "AtlasCaptureStudio");
    }

    public static string DefaultInstallDirectory() => Path.Combine(AppDataRoot(), "ffmpeg");

    public static FfmpegLocation? LocateDefault() => Locate(new FfmpegLocateQuery(
        AppContext.BaseDirectory,
        DefaultInstallDirectory(),
        Environment.GetEnvironmentVariable("PATH"),
        OperatingSystem.IsWindows() ? ".exe" : ""));

    public static FfmpegLocation? Locate(FfmpegLocateQuery query)
    {
        var extension = query.ExecutableExtension ?? "";
        var ffmpegName = "ffmpeg" + extension;
        var probeName = "ffprobe" + extension;
        foreach (var directory in CandidateDirectories(query))
        {
            var found = Pair(directory, ffmpegName, probeName);
            if (found is not null)
            {
                return found;
            }
        }

        if (!string.IsNullOrWhiteSpace(query.PathVariable))
        {
            foreach (var directory in query.PathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var found = Pair(directory.Trim().Trim('"'), ffmpegName, probeName);
                if (found is not null)
                {
                    return found;
                }
            }
        }

        return null;
    }

    private static IEnumerable<string> CandidateDirectories(FfmpegLocateQuery query)
    {
        if (!string.IsNullOrWhiteSpace(query.AppDirectory))
        {
            yield return query.AppDirectory;
            yield return Path.Combine(query.AppDirectory, "ffmpeg");
        }

        if (!string.IsNullOrWhiteSpace(query.InstallDirectory))
        {
            yield return query.InstallDirectory;
        }
    }

    private static FfmpegLocation? Pair(string directory, string ffmpegName, string probeName)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                return null;
            }

            var ffmpeg = Path.Combine(directory, ffmpegName);
            var probe = Path.Combine(directory, probeName);
            if (File.Exists(ffmpeg) && File.Exists(probe))
            {
                return new FfmpegLocation(Path.GetFullPath(ffmpeg), Path.GetFullPath(probe), Path.GetFullPath(directory));
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }

        return null;
    }
}
