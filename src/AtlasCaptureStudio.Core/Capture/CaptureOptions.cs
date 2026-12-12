namespace AtlasCaptureStudio.Core.Capture;

public enum ShotMode
{
    FullScreen,
    ActiveWindow,
    Region,
}

public enum ShotDelay
{
    None = 0,
    Three = 3,
    Five = 5,
    Ten = 10,
}

public enum ImageFormat
{
    Png,
    Jpeg,
    Webp,
}

public static class CaptureTiming
{
    public static readonly int[] SupportedSeconds = [0, 3, 5, 10];

    public static bool IsSupported(int seconds) => seconds is 0 or 3 or 5 or 10;

    public static int Seconds(ShotDelay delay) => (int)delay;

    public static ShotDelay FromSeconds(int seconds) => seconds switch
    {
        0 => ShotDelay.None,
        3 => ShotDelay.Three,
        5 => ShotDelay.Five,
        10 => ShotDelay.Ten,
        _ => throw new ArgumentOutOfRangeException(nameof(seconds), "Delay must be 0, 3, 5, or 10 seconds."),
    };
}

public static class ImageFormats
{
    public static string Extension(ImageFormat format) => format switch
    {
        ImageFormat.Png => ".png",
        ImageFormat.Jpeg => ".jpg",
        ImageFormat.Webp => ".webp",
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    public static ImageFormat FromExtension(string? pathOrExtension)
    {
        var ext = Path.GetExtension(pathOrExtension ?? "").Trim().ToLowerInvariant();
        return ext switch
        {
            ".png" => ImageFormat.Png,
            ".jpg" or ".jpeg" => ImageFormat.Jpeg,
            ".webp" => ImageFormat.Webp,
            ".gif" => throw new InvalidOperationException("GIF is produced by the GIF tools, not the still-image encoder."),
            _ => throw new ArgumentException("Use a .png, .jpg, or .webp file.", nameof(pathOrExtension)),
        };
    }
}
