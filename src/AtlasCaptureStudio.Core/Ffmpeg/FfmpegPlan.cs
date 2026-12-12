namespace AtlasCaptureStudio.Core.Ffmpeg;

public sealed record CommandResult(bool Ok, IReadOnlyList<string> Arguments, string? Error)
{
    public static CommandResult Success(IReadOnlyList<string> arguments)
    {
        EncoderPolicy.EnsureAllowed(arguments);
        return new CommandResult(true, arguments, null);
    }

    public static CommandResult Fail(string error) => new(false, [], error);
}

public static class EncoderPolicy
{
    public static readonly string[] ForbiddenCodecs = ["libx264", "libx265", "libxvid", "x264", "x265"];

    public static readonly string[] AllowedVideo = ["libopenh264", "libvpx-vp9"];

    public static readonly string[] AllowedAudio = ["aac", "libmp3lame", "libopus", "libvorbis"];

    public static void EnsureAllowed(IReadOnlyList<string> arguments)
    {
        for (var i = 0; i < arguments.Count - 1; i++)
        {
            if (arguments[i] is not ("-c:v" or "-codec:v" or "-c:a" or "-codec:a"))
            {
                continue;
            }

            var codec = arguments[i + 1];
            if (ForbiddenCodecs.Contains(codec, StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("GPL codecs such as " + codec + " are not used. Atlas Capture Studio stays on OpenH264, VP9, AAC, Opus, and LAME.");
            }

            var video = arguments[i] is "-c:v" or "-codec:v";
            var allowed = video ? AllowedVideo : AllowedAudio;
            if (!allowed.Contains(codec, StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Codec " + codec + " is not in the LGPL/BSD allow list.");
            }
        }
    }
}
