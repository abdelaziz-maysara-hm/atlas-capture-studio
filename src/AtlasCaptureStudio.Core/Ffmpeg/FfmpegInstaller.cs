using System.IO.Compression;

namespace AtlasCaptureStudio.Core.Ffmpeg;

public static class FfmpegInstaller
{
    public static FfmpegLocation InstallFromZip(string zipPath, string destinationDirectory)
    {
        if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
        {
            throw new FileNotFoundException("The FFmpeg archive was not found.", zipPath);
        }

        if (string.IsNullOrWhiteSpace(destinationDirectory))
        {
            throw new ArgumentException("A destination folder is required.", nameof(destinationDirectory));
        }

        var temp = Path.Combine(Path.GetTempPath(), "atlas-capture-ffmpeg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            using (var archive = ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in archive.Entries)
                {
                    if (!IsToolName(entry.Name) || entry.FullName.Contains("..", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var target = Path.GetFullPath(Path.Combine(temp, entry.Name.ToLowerInvariant()));
                    var tempRoot = Path.GetFullPath(temp) + Path.DirectorySeparatorChar;
                    if (!target.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException("The archive contains an unsafe path.");
                    }

                    entry.ExtractToFile(target, overwrite: true);
                }
            }

            var ffmpeg = Path.Combine(temp, "ffmpeg.exe");
            var ffprobe = Path.Combine(temp, "ffprobe.exe");
            if (!File.Exists(ffmpeg) || !File.Exists(ffprobe))
            {
                throw new InvalidDataException("The archive does not contain ffmpeg.exe and ffprobe.exe.");
            }

            Directory.CreateDirectory(destinationDirectory);
            var destFfmpeg = Path.Combine(destinationDirectory, "ffmpeg.exe");
            var destProbe = Path.Combine(destinationDirectory, "ffprobe.exe");
            File.Copy(ffmpeg, destFfmpeg, overwrite: true);
            File.Copy(ffprobe, destProbe, overwrite: true);
            return new FfmpegLocation(Path.GetFullPath(destFfmpeg), Path.GetFullPath(destProbe), Path.GetFullPath(destinationDirectory));
        }
        finally
        {
            try
            {
                Directory.Delete(temp, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private static bool IsToolName(string? name) =>
        name is not null &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        (name.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase) ||
         name.Equals("ffprobe.exe", StringComparison.OrdinalIgnoreCase));
}
