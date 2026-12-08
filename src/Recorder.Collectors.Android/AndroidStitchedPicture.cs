using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// Where one segment's picture went in the stitched picture. <paramref name="From"/> and <paramref name="To"/> are the
/// lines along the way the container scrolls, in stitched pixels, that the segment drew first, or null when it drew none.
/// <paramref name="Overlap"/> is how many of its lines fell where an earlier segment had drawn already, and
/// <paramref name="Differing"/> the share of the points compared there that differ, or null when none was compared.
/// <paramref name="Frame"/> is null when the segment had no picture that lines up with the phone's screen.
/// </summary>
public sealed record AndroidPictureSeam(int Segment, ulong? Frame, int? From, int? To, int Overlap, double? Differing)
{
    /// <summary>Where the segment overlapped what was drawn before, its picture matched it.</summary>
    public bool? Agrees => Differing is { } share ? share <= AndroidStitchedPicture.SamePicture : null;
}

/// <summary>
/// The placed segments' pictures joined into one picture of the stitched screen, at the phone's pixels: the first
/// segment's screen with the container's content laid out at full length. Everything outside the container comes from
/// the first segment, with what lies below or right of it moved on by the stitched length. Each segment's band of the
/// screen across the container's span is drawn at its offset where no earlier segment drew, so an overlap is drawn
/// once, from the earlier segment, and is compared with the later one. Sticky nodes are drawn only from the first
/// segment. Lines that no segment drew are mid grey.
/// </summary>
/// <remarks><paramref name="Sideways"/> is true when the container scrolls across, so the picture is stitched along its width.</remarks>
public sealed record AndroidStitchedPicture(int Width, int Height, ReadOnlyMemory<byte> Rgb, bool Sideways, int ScreenLength,
    IReadOnlyList<AndroidPictureSeam> Seams, int Unseen)
{
    /// <summary>The share of compared points that may differ while two pictures still count as the same, as mapping uses.</summary>
    internal const double SamePicture = 0.05;

    private const byte Grey = 128;

    /// <summary>The stitched picture's length along the way the container scrolls.</summary>
    public int Length => Sideways ? Width : Height;

    /// <summary>The stitched picture in parts one screen long, from the start, as spans along the way the container scrolls.</summary>
    public IReadOnlyList<(int Start, int End)> Parts()
    {
        var parts = new List<(int, int)>();
        for (var start = 0; start < Length; start += ScreenLength)
        {
            parts.Add((start, Math.Min(Length, start + ScreenLength)));
        }
        return parts;
    }

    /// <summary>A span of the stitched picture along the way the container scrolls, as a picture of its own.</summary>
    public AndroidLivePreviewFrame Part(int start, int end)
    {
        var across = Sideways;
        var (width, height) = across ? (end - start, Height) : (Width, end - start);
        var pixels = new byte[width * height * 3];
        var source = Rgb.Span;
        for (var y = 0; y < height; y++)
        {
            var row = across ? (y * Width + start) * 3 : (start + y) * Width * 3;
            source.Slice(row, width * 3).CopyTo(pixels.AsSpan(y * width * 3));
        }
        return new(0, width, height, pixels);
    }

    /// <summary>One segment for joining: its number, picture, the container's bounds on its screen, its offset, and its sticky nodes.</summary>
    internal sealed record Source(int Number, AndroidLivePreviewFrame? Frame, AndroidNodeBounds Container, int Offset,
        IReadOnlyList<AndroidNodeBounds> Sticky);

    /// <summary>
    /// Joins the segments' pictures, the first segment's first. Null when the first segment has no picture: the
    /// stitched picture is laid out on its screen. A later segment's picture of another size is taken as none.
    /// </summary>
    internal static AndroidStitchedPicture? Join(IReadOnlyList<Source> sources, AndroidScrollAxis axis, int extra)
    {
        if (sources.Count == 0 || sources[0].Frame is not { } first || !Whole(first))
        {
            return null;
        }
        var across = axis == AndroidScrollAxis.Horizontal;
        var (screenLength, breadth) = across ? (first.Width, first.Height) : (first.Height, first.Width);
        extra = Math.Max(0, extra);
        var length = screenLength + extra;
        var (width, height) = across ? (length, breadth) : (breadth, length);
        var canvas = new byte[(long)width * height * 3 is var size && size <= int.MaxValue ? (int)size :
            throw new InvalidOperationException("The stitched picture is too large to hold.")];
        Array.Fill(canvas, Grey);
        var written = new bool[length];
        var (start, end) = Span(sources[0].Container, first, across);
        // Outside the container, from the first segment: before it in place, after it moved on by the stitched length.
        for (var line = 0; line < screenLength; line++)
        {
            if (line < start || line >= end)
            {
                var at = line < start ? line : line + extra;
                Copy(first, line, canvas, width, at, across, []);
                written[at] = true;
            }
        }
        var seams = new List<AndroidPictureSeam>();
        foreach (var source in sources)
        {
            if (source.Frame is not { } frame || frame.Width != first.Width || frame.Height != first.Height || !Whole(frame))
            {
                seams.Add(new(source.Number, null, null, null, 0, null));
                continue;
            }
            var (from, to) = Span(source.Container, frame, across);
            int? drewFrom = null, drewTo = null;
            var (overlap, compared, differing) = (0, 0L, 0L);
            for (var line = from; line < to; line++)
            {
                var at = line + source.Offset;
                // Content lands only on the content's lines: before the first segment's, or past the last, it has no place.
                if (at < start || at >= end + extra)
                {
                    continue;
                }
                var skip = Excluded(source.Sticky, line, across);
                if (written[at])
                {
                    overlap++;
                    var (points, differ) = Compare(frame, line, canvas, width, at, across, skip);
                    (compared, differing) = (compared + points, differing + differ);
                    continue;
                }
                Copy(frame, line, canvas, width, at, across, skip);
                written[at] = true;
                drewFrom ??= at;
                drewTo = at + 1;
            }
            seams.Add(new(source.Number, frame.Sequence, drewFrom, drewTo, overlap, compared > 0 ? (double)differing / compared : null));
        }
        return new(width, height, canvas, across, screenLength, seams, written.Count(line => !line));
    }

    private static bool Whole(AndroidLivePreviewFrame frame) =>
        frame.Width > 0 && frame.Height > 0 && frame.Rgb.Length >= (long)frame.Width * frame.Height * 3;

    // The container's span along the way it scrolls, cut to the picture.
    private static (int Start, int End) Span(AndroidNodeBounds container, AndroidLivePreviewFrame frame, bool across) => across ?
        (Math.Clamp(container.Left, 0, frame.Width), Math.Clamp(container.Right, 0, frame.Width)) :
        (Math.Clamp(container.Top, 0, frame.Height), Math.Clamp(container.Bottom, 0, frame.Height));

    // The spans across a line that sticky nodes cover on the screen.
    private static (int From, int To)[] Excluded(IReadOnlyList<AndroidNodeBounds> sticky, int line, bool across) =>
        [.. sticky.Where(box => across ? box.Left <= line && line < box.Right : box.Top <= line && line < box.Bottom)
            .Select(box => across ? (box.Top, box.Bottom) : (box.Left, box.Right))];

    private static int Index(int width, int along, int breadth, bool across) =>
        across ? (breadth * width + along) * 3 : (along * width + breadth) * 3;

    private static bool Skipped((int From, int To)[] skip, int breadth)
    {
        foreach (var (from, to) in skip)
        {
            if (from <= breadth && breadth < to)
            {
                return true;
            }
        }
        return false;
    }

    private static void Copy(AndroidLivePreviewFrame frame, int line, byte[] canvas, int width, int at, bool across, (int From, int To)[] skip)
    {
        var source = frame.Rgb.Span;
        var breadth = across ? frame.Height : frame.Width;
        if (!across && skip.Length == 0)
        {
            source.Slice(line * frame.Width * 3, frame.Width * 3).CopyTo(canvas.AsSpan(at * width * 3, frame.Width * 3));
            return;
        }
        for (var point = 0; point < breadth; point++)
        {
            if (Skipped(skip, point))
            {
                continue;
            }
            var (from, to) = (Index(frame.Width, line, point, across), Index(width, at, point, across));
            canvas[to] = source[from];
            canvas[to + 1] = source[from + 1];
            canvas[to + 2] = source[from + 2];
        }
    }

    // Points of a line compared with what was drawn there, and how many differ, by the rule mapping uses for pictures.
    private static (long Points, long Differ) Compare(AndroidLivePreviewFrame frame, int line, byte[] canvas, int width, int at, bool across,
        (int From, int To)[] skip)
    {
        var source = frame.Rgb.Span;
        var breadth = across ? frame.Height : frame.Width;
        var (points, differ) = (0L, 0L);
        for (var point = 0; point < breadth; point++)
        {
            if (Skipped(skip, point))
            {
                continue;
            }
            var (from, to) = (Index(frame.Width, line, point, across), Index(width, at, point, across));
            points++;
            if (Math.Abs(source[from] - canvas[to]) + Math.Abs(source[from + 1] - canvas[to + 1]) + Math.Abs(source[from + 2] - canvas[to + 2]) >= 30)
            {
                differ++;
            }
        }
        return (points, differ);
    }
}
