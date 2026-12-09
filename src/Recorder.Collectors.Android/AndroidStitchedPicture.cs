using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// Where one segment's picture went in the stitched picture. <paramref name="From"/> and <paramref name="To"/> are the
/// lines along the way the container scrolls, in stitched pixels, that the segment drew first, or null when it drew none.
/// <paramref name="Overlap"/> is how many of its lines fell where an earlier segment had drawn already, and
/// <paramref name="Differing"/> the share of the points compared there that differ, or null when none was compared.
/// <paramref name="Frame"/> is null when the segment had no picture that lines up with the phone's screen.
/// <paramref name="Highlighted"/> names the node a screen reader's focus was on in the segment's tree, whose box was left
/// out of the comparison as the screen reader draws its focus highlight there, or is null for none; <paramref
/// name="HighlightDrawn"/> is whether some of that box was drawn from this segment, as no other segment showed it.
/// </summary>
public sealed record AndroidPictureSeam(int Segment, ulong? Frame, int? From, int? To, int Overlap, double? Differing,
    string? Highlighted = null, bool HighlightDrawn = false)
{
    /// <summary>Where the segment overlapped what was drawn before, its picture matched it.</summary>
    public bool? Agrees => Differing is { } share ? share <= AndroidStitchedPicture.SamePicture : null;
}

/// <summary>
/// The placed segments' pictures joined into one picture of the stitched screen, at the phone's pixels: the first
/// segment's screen with the container's content laid out at full length. Everything outside the container comes from
/// the first segment, with what lies below or right of it moved on by the stitched length. Each segment's band of the
/// screen across the container's span is drawn at its offset, point by point, where no earlier segment drew, so an
/// overlap is drawn once, from the earlier segment, and is compared with the later one. Sticky nodes are drawn only from
/// the first segment. Nodes drawn over the container's box, as an app's bars over a list are, are left out of every
/// segment, so what they hide comes from a segment that showed it clear, and are drawn once from the first segment,
/// over the content: at their place when they lie nearer the container's start, moved on by the stitched length when
/// nearer its end. The box of a node a screen reader's focus is on is left out of the comparison and drawn only where no
/// other segment showed it: Android draws the screen reader's focus highlight inside that box (View's accessibility
/// focus drawable, set to the view's bounds), at a colour and thickness the user can choose, so the box's points are
/// not the app's alone. Points that no segment drew are mid grey.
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

    /// <summary>
    /// One segment for joining: its number, picture, the container's bounds on its screen, its offset, its sticky nodes,
    /// the nodes drawn over the container's box on its screen, and the box of the node a screen reader's focus is on, cut
    /// to the container, with the node's name, or null for none.
    /// </summary>
    internal sealed record Source(int Number, AndroidLivePreviewFrame? Frame, AndroidNodeBounds Container, int Offset,
        IReadOnlyList<AndroidNodeBounds> Sticky, IReadOnlyList<AndroidNodeBounds> Overlays,
        (AndroidNodeBounds Box, string Name)? Highlight = null);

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
        // Which points of the stitched picture have been drawn, line by line along the way the container scrolls.
        var drawn = new bool[(long)length * breadth];
        var (start, end) = Span(sources[0].Container, first, across);
        // Outside the container, from the first segment: before it in place, after it moved on by the stitched length.
        for (var line = 0; line < screenLength; line++)
        {
            if (line < start || line >= end)
            {
                Draw(first, line, canvas, width, line < start ? line : line + extra, across, [], drawn, breadth);
            }
        }
        var seams = new AndroidPictureSeam?[sources.Count];
        var reach = new (int? From, int? To)[sources.Count];
        foreach (var (source, place) in sources.Select((source, place) => (source, place)))
        {
            if (source.Frame is not { } frame || frame.Width != first.Width || frame.Height != first.Height || !Whole(frame))
            {
                seams[place] = new(source.Number, null, null, null, 0, null);
                continue;
            }
            var (from, to) = Span(source.Container, frame, across);
            int? drewFrom = null, drewTo = null;
            var (overlap, compared, differing) = (0, 0L, 0L);
            AndroidNodeBounds[] left = [.. source.Sticky, .. source.Overlays, .. source.Highlight is { } lit ? [lit.Box] : Array.Empty<AndroidNodeBounds>()];
            for (var line = from; line < to; line++)
            {
                var at = line + source.Offset;
                // Content lands only on the content's lines: before the first segment's, or past the last, it has no place.
                if (at < start || at >= end + extra)
                {
                    continue;
                }
                var skip = Excluded(left, line, across);
                var (drew, landed, points, differ) = Lay(frame, line, canvas, width, at, across, skip, drawn, breadth);
                if (landed)
                {
                    overlap++;
                    (compared, differing) = (compared + points, differing + differ);
                }
                if (drew)
                {
                    drewFrom ??= at;
                    drewTo = at + 1;
                }
            }
            reach[place] = (drewFrom, drewTo);
            seams[place] = new(source.Number, frame.Sequence, drewFrom, drewTo, overlap, compared > 0 ? (double)differing / compared : null,
                source.Highlight?.Name);
        }
        // The boxes the screen reader's focus highlight is drawn in, from their own segment only where no segment showed
        // the point clear, after every segment has drawn what it showed clear.
        foreach (var (source, place) in sources.Select((source, place) => (source, place)))
        {
            if (source.Highlight is not { } lit || seams[place] is not { Frame: not null } seam)
            {
                continue;
            }
            var frame = source.Frame!;
            var (from, to) = Span(source.Container, frame, across);
            AndroidNodeBounds[] left = [.. source.Sticky, .. source.Overlays];
            var (boxStart, boxEnd) = across ? (lit.Box.Left, lit.Box.Right) : (lit.Box.Top, lit.Box.Bottom);
            var cover = across ? (lit.Box.Top, lit.Box.Bottom) : (lit.Box.Left, lit.Box.Right);
            var (drewFrom, drewTo) = reach[place];
            var filled = false;
            for (var line = Math.Max(from, boxStart); line < Math.Min(to, boxEnd); line++)
            {
                var at = line + source.Offset;
                if (at < start || at >= end + extra)
                {
                    continue;
                }
                if (Fill(frame, line, canvas, width, at, across, cover, Excluded(left, line, across), drawn, breadth))
                {
                    filled = true;
                    drewFrom = Math.Min(drewFrom ?? at, at);
                    drewTo = Math.Max(drewTo ?? at + 1, at + 1);
                }
            }
            seams[place] = seam with { From = drewFrom, To = drewTo, HighlightDrawn = filled };
        }
        // The nodes drawn over the container, once, from the first segment's picture, over the content.
        var container = sources[0].Container;
        foreach (var box in sources[0].Overlays)
        {
            var shift = AndroidScreenStitch.Leading(box, container, across) ? 0 : extra;
            var (boxStart, boxEnd) = across ? (box.Left, box.Right) : (box.Top, box.Bottom);
            var cover = new[] { across ? (box.Top, box.Bottom) : (box.Left, box.Right) };
            for (var line = Math.Max(start, boxStart); line < Math.Min(end, boxEnd); line++)
            {
                Paint(first, line, canvas, width, line + shift, across, cover, drawn, breadth);
            }
        }
        var unseen = 0;
        for (var line = 0; line < length; line++)
        {
            if (Array.IndexOf(drawn, true, (int)((long)line * breadth), breadth) < 0)
            {
                unseen++;
            }
        }
        return new(width, height, canvas, across, screenLength, [.. seams.OfType<AndroidPictureSeam>()], unseen);
    }

    private static bool Whole(AndroidLivePreviewFrame frame) =>
        frame.Width > 0 && frame.Height > 0 && frame.Rgb.Length >= (long)frame.Width * frame.Height * 3;

    // The container's span along the way it scrolls, cut to the picture.
    private static (int Start, int End) Span(AndroidNodeBounds container, AndroidLivePreviewFrame frame, bool across) => across ?
        (Math.Clamp(container.Left, 0, frame.Width), Math.Clamp(container.Right, 0, frame.Width)) :
        (Math.Clamp(container.Top, 0, frame.Height), Math.Clamp(container.Bottom, 0, frame.Height));

    // The spans across a line that the nodes left out cover on the screen.
    private static (int From, int To)[] Excluded(IReadOnlyList<AndroidNodeBounds> left, int line, bool across) =>
        [.. left.Where(box => across ? box.Left <= line && line < box.Right : box.Top <= line && line < box.Bottom)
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

    private static void Set(ReadOnlySpan<byte> source, int from, byte[] canvas, int to)
    {
        canvas[to] = source[from];
        canvas[to + 1] = source[from + 1];
        canvas[to + 2] = source[from + 2];
    }

    // Draws every point of a line, as the parts outside the container are.
    private static void Draw(AndroidLivePreviewFrame frame, int line, byte[] canvas, int width, int at, bool across, (int From, int To)[] skip,
        bool[] drawn, int breadth)
    {
        var source = frame.Rgb.Span;
        for (var point = 0; point < breadth; point++)
        {
            if (!Skipped(skip, point))
            {
                Set(source, Index(frame.Width, line, point, across), canvas, Index(width, at, point, across));
                drawn[(long)at * breadth + point] = true;
            }
        }
    }

    // Draws the points of a line inside the span given and outside those left out, where no segment drew; true when it drew any.
    private static bool Fill(AndroidLivePreviewFrame frame, int line, byte[] canvas, int width, int at, bool across, (int From, int To) span,
        (int From, int To)[] skip, bool[] drawn, int breadth)
    {
        var source = frame.Rgb.Span;
        var drew = false;
        for (var point = Math.Max(0, span.From); point < Math.Min(breadth, span.To); point++)
        {
            var place = (long)at * breadth + point;
            if (drawn[place] || Skipped(skip, point))
            {
                continue;
            }
            Set(source, Index(frame.Width, line, point, across), canvas, Index(width, at, point, across));
            drawn[place] = true;
            drew = true;
        }
        return drew;
    }

    // Draws the points of a line inside the spans given, over whatever was drawn there.
    private static void Paint(AndroidLivePreviewFrame frame, int line, byte[] canvas, int width, int at, bool across, (int From, int To)[] spans,
        bool[] drawn, int breadth)
    {
        var source = frame.Rgb.Span;
        foreach (var (from, to) in spans)
        {
            for (var point = Math.Max(0, from); point < Math.Min(breadth, to); point++)
            {
                Set(source, Index(frame.Width, line, point, across), canvas, Index(width, at, point, across));
                drawn[(long)at * breadth + point] = true;
            }
        }
    }

    /// <summary>
    /// Lays a line of a segment's content at its place: each point not left out is drawn where no segment drew before, and
    /// compared, by the rule mapping uses for pictures, where one did. <c>Landed</c> is whether any point of the line,
    /// left out or not, fell where a segment had drawn already.
    /// </summary>
    private static (bool Drew, bool Landed, long Points, long Differ) Lay(AndroidLivePreviewFrame frame, int line, byte[] canvas, int width,
        int at, bool across, (int From, int To)[] skip, bool[] drawn, int breadth)
    {
        var source = frame.Rgb.Span;
        var (drew, landed, points, differ) = (false, false, 0L, 0L);
        for (var point = 0; point < breadth; point++)
        {
            var place = (long)at * breadth + point;
            if (drawn[place])
            {
                landed = true;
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
                continue;
            }
            if (Skipped(skip, point))
            {
                continue;
            }
            Set(source, Index(frame.Width, line, point, across), canvas, Index(width, at, point, across));
            drawn[place] = true;
            drew = true;
        }
        return (drew, landed, points, differ);
    }
}
