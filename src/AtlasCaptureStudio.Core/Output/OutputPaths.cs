namespace AtlasCaptureStudio.Core.Output;

public static class OutputPaths
{
    public static string PicturesRoot()
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (string.IsNullOrWhiteSpace(pictures))
        {
            pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
        }

        return Path.Combine(pictures, "AtlasCaptureStudio");
    }

    public static string VideosRoot()
    {
        var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        if (string.IsNullOrWhiteSpace(videos))
        {
            videos = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Videos");
        }

        return Path.Combine(videos, "AtlasCaptureStudio");
    }

    public static string ForTool(string toolFolder, bool video)
    {
        var root = video ? VideosRoot() : PicturesRoot();
        return Path.Combine(root, toolFolder);
    }

    public static string NewFile(string directory, string prefix, string extension)
    {
        Directory.CreateDirectory(directory);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var candidate = Path.Combine(directory, prefix + "-" + stamp + extension);
        var index = 2;
        while (File.Exists(candidate))
        {
            candidate = Path.Combine(directory, prefix + "-" + stamp + "-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + extension);
            index++;
        }

        return candidate;
    }

    public static void DeleteQuiet(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            else if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
