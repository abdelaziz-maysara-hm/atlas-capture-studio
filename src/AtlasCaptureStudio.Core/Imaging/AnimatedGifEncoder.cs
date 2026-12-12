using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Gif;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace AtlasCaptureStudio.Core.Imaging;

public sealed record GifEncodeOptions(int FramesPerSecond, int MaxWidth, int LoopCount)
{
    public static GifEncodeOptions Standard { get; } = new(10, 640, 0);

    public GifEncodeOptions Normalized()
    {
        var fps = Math.Clamp(FramesPerSecond, 1, 30);
        var width = Math.Clamp(MaxWidth, 16, 1920);
        var loop = Math.Clamp(LoopCount, 0, 65535);
        return new GifEncodeOptions(fps, width, loop);
    }
}

public static class AnimatedGifEncoder
{
    public static byte[] Encode(IReadOnlyList<byte[]> pngFrames, GifEncodeOptions options)
    {
        ArgumentNullException.ThrowIfNull(pngFrames);
        ArgumentNullException.ThrowIfNull(options);
        if (pngFrames.Count == 0)
        {
            throw new ArgumentException("At least one frame is required.", nameof(pngFrames));
        }

        var normalized = options.Normalized();
        var delay = Math.Clamp((int)Math.Round(100d / normalized.FramesPerSecond), 2, 200);
        using var first = LoadFrame(pngFrames[0], normalized.MaxWidth);
        var targetWidth = first.Width;
        var targetHeight = first.Height;
        using var gif = first.Clone();
        gif.Metadata.GetGifMetadata().RepeatCount = (ushort)normalized.LoopCount;
        gif.Frames.RootFrame.Metadata.GetGifMetadata().FrameDelay = delay;
        gif.Frames.RootFrame.Metadata.GetGifMetadata().DisposalMethod = GifDisposalMethod.RestoreToBackground;

        for (var i = 1; i < pngFrames.Count; i++)
        {
            using var frame = LoadFrame(pngFrames[i], normalized.MaxWidth);
            if (frame.Width != targetWidth || frame.Height != targetHeight)
            {
                frame.Mutate(ctx => ctx.Resize(targetWidth, targetHeight));
            }

            frame.Frames.RootFrame.Metadata.GetGifMetadata().FrameDelay = delay;
            frame.Frames.RootFrame.Metadata.GetGifMetadata().DisposalMethod = GifDisposalMethod.RestoreToBackground;
            gif.Frames.AddFrame(frame.Frames.RootFrame);
        }

        using var output = new MemoryStream();
        gif.Save(output, new GifEncoder { ColorTableMode = GifColorTableMode.Local });
        return output.ToArray();
    }

    private static Image<Rgba32> LoadFrame(byte[] png, int maxWidth)
    {
        var image = Image.Load<Rgba32>(png);
        if (image.Width > maxWidth)
        {
            var height = Math.Max(1, (int)Math.Round(image.Height * (maxWidth / (double)image.Width)));
            image.Mutate(ctx => ctx.Resize(maxWidth, height));
        }

        return image;
    }
}
