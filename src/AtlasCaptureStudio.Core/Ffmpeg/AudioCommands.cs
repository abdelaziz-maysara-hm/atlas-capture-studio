namespace AtlasCaptureStudio.Core.Ffmpeg;

public enum AudioSaveFormat
{
    Wav,
    Mp3,
    M4a,
}

public static class AudioEncodeCommands
{
    public static bool RequiresFfmpeg(AudioSaveFormat format) => format != AudioSaveFormat.Wav;

    public static string Extension(AudioSaveFormat format) => format switch
    {
        AudioSaveFormat.Wav => ".wav",
        AudioSaveFormat.Mp3 => ".mp3",
        AudioSaveFormat.M4a => ".m4a",
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    public static CommandResult BuildTranscode(string wavPath, string outputPath, AudioSaveFormat format)
    {
        if (string.IsNullOrWhiteSpace(wavPath) || string.IsNullOrWhiteSpace(outputPath))
        {
            return CommandResult.Fail("A WAV source and an output path are required.");
        }

        if (format == AudioSaveFormat.Wav)
        {
            return CommandResult.Fail("WAV is written directly and does not need FFmpeg.");
        }

        var args = new List<string> { "-y", "-hide_banner", "-i", wavPath, "-vn" };
        switch (format)
        {
            case AudioSaveFormat.Mp3:
                args.Add("-c:a");
                args.Add("libmp3lame");
                args.Add("-q:a");
                args.Add("2");
                break;
            case AudioSaveFormat.M4a:
                args.Add("-c:a");
                args.Add("aac");
                args.Add("-b:a");
                args.Add("192k");
                break;
            default:
                return CommandResult.Fail("Unsupported audio format.");
        }

        args.Add(outputPath);
        return CommandResult.Success(args);
    }
}
