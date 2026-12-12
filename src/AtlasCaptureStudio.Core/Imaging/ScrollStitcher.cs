using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace AtlasCaptureStudio.Core.Imaging;

public readonly record struct OverlapMatch(int OverlapRows, double MeanAbsoluteError, bool Confident)
{
    public int NewRows(int nextHeight) => Math.Max(0, nextHeight - OverlapRows);
}

public sealed record StitchReport(
    int SourceCount,
    int OutputWidth,
    int OutputHeight,
    IReadOnlyList<int> OverlapRows,
    bool AllConfident);

public static class ScrollStitcher
{
    public const double ConfidentError = 18d;

    public static OverlapMatch DetectOverlap(Image<Rgba32> previous, Image<Rgba32> next)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(next);
        if (previous.Width != next.Width)
        {
            throw new ArgumentException("Overlap detection requires equal widths. Resize first.");
        }

        if (previous.Height == 0 || next.Height == 0 || previous.Width == 0)
        {
            return new OverlapMatch(0, 255, false);
        }

        var prevRows = Snapshot(previous);
        var nextRows = Snapshot(next);
        var band = Math.Min(32, next.Height);
        var bestOverlap = 0;
        var best = double.MaxValue;

        for (var overlap = 0; overlap <= next.Height && overlap <= previous.Height; overlap++)
        {
            var rows = Math.Min(band, overlap);
            var score = rows == 0
                ? (overlap == 0 ? 64d : 0d)
                : MeanError(prevRows, nextRows, previous.Height - overlap, rows);
            var better = score < best - 0.05;
            var tiePrefersLarger = Math.Abs(score - best) <= 0.05 && overlap > bestOverlap;
            if (better || tiePrefersLarger)
            {
                best = score;
                bestOverlap = overlap;
            }
        }

        var confident = best <= ConfidentError && bestOverlap > 0;
        if (!confident && bestOverlap == next.Height && best <= ConfidentError)
        {
            confident = true;
        }

        return new OverlapMatch(confident ? bestOverlap : 0, best == double.MaxValue ? 255 : best, confident);
    }

    public static (byte[] Png, StitchReport Report) Stitch(IReadOnlyList<byte[]> pngFrames)
    {
        ArgumentNullException.ThrowIfNull(pngFrames);
        if (pngFrames.Count == 0)
        {
            throw new ArgumentException("Add at least one capture before stitching.", nameof(pngFrames));
        }

        var images = new List<Image<Rgba32>>(pngFrames.Count);
        try
        {
            foreach (var png in pngFrames)
            {
                images.Add(Image.Load<Rgba32>(png));
            }

            var width = images[0].Width;
            for (var i = 1; i < images.Count; i++)
            {
                if (images[i].Width != width)
                {
                    var height = Math.Max(1, (int)Math.Round(images[i].Height * (width / (double)images[i].Width)));
                    images[i].Mutate(ctx => ctx.Resize(width, height));
                }
            }

            var overlaps = new List<int>(Math.Max(0, images.Count - 1));
            var matches = new List<OverlapMatch>(Math.Max(0, images.Count - 1));
            var allConfident = true;
            var totalHeight = images[0].Height;
            for (var i = 1; i < images.Count; i++)
            {
                var match = DetectOverlap(images[i - 1], images[i]);
                matches.Add(match);
                overlaps.Add(match.OverlapRows);
                allConfident &= match.Confident || images.Count == 1;
                totalHeight += images[i].Height - match.OverlapRows;
            }

            using var output = new Image<Rgba32>(width, Math.Max(1, totalHeight));
            var cursor = CopyRows(output, images[0], 0, images[0].Height, 0);
            for (var i = 1; i < images.Count; i++)
            {
                var skip = matches[i - 1].OverlapRows;
                cursor = CopyRows(output, images[i], skip, images[i].Height - skip, cursor);
            }

            using var stream = new MemoryStream();
            output.SaveAsPng(stream);
            return (stream.ToArray(), new StitchReport(images.Count, output.Width, output.Height, overlaps, allConfident));
        }
        finally
        {
            foreach (var image in images)
            {
                image.Dispose();
            }
        }
    }

    private static int CopyRows(Image<Rgba32> destination, Image<Rgba32> source, int sourceY, int rows, int destinationY)
    {
        if (rows <= 0)
        {
            return destinationY;
        }

        var width = Math.Min(destination.Width, source.Width);
        for (var y = 0; y < rows && destinationY < destination.Height; y++)
        {
            var from = sourceY + y;
            if ((uint)from >= (uint)source.Height)
            {
                break;
            }

            var src = sourceY;
            var dst = destinationY;
            source.ProcessPixelRows(destination, (srcAccessor, destAccessor) =>
            {
                srcAccessor.GetRowSpan(from).Slice(0, width).CopyTo(destAccessor.GetRowSpan(dst));
            });
            destinationY++;
            _ = src;
        }

        return destinationY;
    }

    private static Rgba32[][] Snapshot(Image<Rgba32> image)
    {
        var rows = new Rgba32[image.Height][];
        var step = Math.Max(1, image.Width / 48);
        image.ProcessPixelRows(accessor =>
        {
            for (var y = 0; y < accessor.Height; y++)
            {
                var span = accessor.GetRowSpan(y);
                var sampleCount = (span.Length + step - 1) / step;
                var sample = new Rgba32[sampleCount];
                var index = 0;
                for (var x = 0; x < span.Length; x += step)
                {
                    sample[index++] = span[x];
                }

                rows[y] = sample;
            }
        });
        return rows;
    }

    private static double MeanError(Rgba32[][] previous, Rgba32[][] next, int previousStart, int rows)
    {
        long total = 0;
        long count = 0;
        for (var i = 0; i < rows; i++)
        {
            var a = previous[previousStart + i];
            var b = next[i];
            var n = Math.Min(a.Length, b.Length);
            for (var x = 0; x < n; x++)
            {
                total += Math.Abs(a[x].R - b[x].R);
                total += Math.Abs(a[x].G - b[x].G);
                total += Math.Abs(a[x].B - b[x].B);
                count += 3;
            }
        }

        return count == 0 ? 255 : total / (double)count;
    }
}
