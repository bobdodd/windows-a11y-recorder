using Recorder.Contracts;

namespace Recorder.Collectors.Android;

// A short, bounded history of samples from the existing preview, not another
// stream or report artifact. The original frame stays untouched.
internal sealed class AndroidPreviewSample
{
    internal const int Columns = 20;
    internal const int Rows = 32;
    internal const int Side = 4;
    internal const int Across = Columns * Side;
    internal const int Down = Rows * Side;
    internal const long Interval = 150_000_000;
    internal const long History = 2_200_000_000;

    private AndroidPreviewSample(AndroidLivePreviewFrame frame, byte[] rgb)
    {
        Sequence = frame.Sequence;
        Time = frame.PhoneNanoseconds.GetValueOrDefault();
        Width = frame.Width;
        Height = frame.Height;
        Rgb = rgb;
    }

    public ulong Sequence { get; }
    public long Time { get; }
    public int Width { get; }
    public int Height { get; }
    public byte[] Rgb { get; }

    public int X(int column) => (2 * column + 1) * Width / (2 * Across);
    public int Y(int row) => (2 * row + 1) * Height / (2 * Down);

    public static AndroidPreviewSample? Read(AndroidLivePreviewFrame frame)
    {
        if (frame.Width <= 0 || frame.Height <= 0 || frame.Rgb.Length != (long)frame.Width * frame.Height * 3)
        {
            return null;
        }
        var rgb = new byte[Across * Down * 3];
        var sample = new AndroidPreviewSample(frame, rgb);
        var original = frame.Rgb.Span;
        for (int row = 0; row < Down; row++)
        {
            int offset = sample.Y(row) * frame.Width * 3;
            for (int col = 0; col < Across; col++)
            {
                original.Slice(offset + sample.X(col) * 3, 3).CopyTo(rgb.AsSpan((row * Across + col) * 3, 3));
            }
        }
        return sample;
    }
}

internal sealed class AndroidPreviewMotion(AndroidPreviewSample sample, bool[] tiles)
{
    public AndroidPreviewSample Sample { get; } = sample;

    public AndroidPreviewMotion With(bool[]? ongoing) =>
        ongoing is null ? this : new(Sample, tiles.Zip(ongoing, (recurrent, lasting) => recurrent || lasting).ToArray());

    public bool AtPixel(int x, int y) =>
        x >= 0 && y >= 0 && x < Sample.Width && y < Sample.Height &&
        tiles[y * AndroidPreviewSample.Rows / Sample.Height * AndroidPreviewSample.Columns +
              x * AndroidPreviewSample.Columns / Sample.Width];

    public bool AtSample(int col, int row) =>
        tiles[row / AndroidPreviewSample.Side * AndroidPreviewSample.Columns + col / AndroidPreviewSample.Side];

    public bool Intersects(AndroidNodeBounds box)
    {
        for (int row = 0; row < AndroidPreviewSample.Rows; row++)
        {
            var top = row * Sample.Height / AndroidPreviewSample.Rows;
            var bottom = ((row + 1) * Sample.Height + AndroidPreviewSample.Rows - 1) / AndroidPreviewSample.Rows;
            if (bottom <= box.Top || top >= box.Bottom)
            {
                continue;
            }
            for (int col = 0; col < AndroidPreviewSample.Columns; col++)
            {
                var left = col * Sample.Width / AndroidPreviewSample.Columns;
                var right = ((col + 1) * Sample.Width + AndroidPreviewSample.Columns - 1) / AndroidPreviewSample.Columns;
                if (tiles[row * AndroidPreviewSample.Columns + col] && right > box.Left && left < box.Right)
                {
                    return true;
                }
            }
        }
        return false;
    }

    public static AndroidPreviewMotion Detect(AndroidPreviewSample current, IReadOnlyList<AndroidPreviewSample> earlier)
    {
        const int columns = AndroidPreviewSample.Columns, rows = AndroidPreviewSample.Rows;
        const int side = AndroidPreviewSample.Side, across = AndroidPreviewSample.Across;
        var tiles = new bool[columns * rows];
        var frames = earlier.Where(frame => frame.Width == current.Width && frame.Height == current.Height &&
            frame.Time > 0 && current.Time - frame.Time is >= AndroidPreviewSample.Interval and <= AndroidPreviewSample.History &&
            frame.Sequence < current.Sequence).Append(current).ToArray();
        if (frames.Length < 4)
        {
            return new(current, tiles);
        }
        Span<byte> directions = stackalloc byte[side * side];
        for (int row = 0; row < rows; row++)
        {
            for (int col = 0; col < columns; col++)
            {
                directions.Clear();
                int transitions = 0;
                long lastMotion = 0;
                for (int i = 1; i < frames.Length; i++)
                {
                    if (frames[i].Time - frames[i - 1].Time > 750_000_000)
                    {
                        continue;
                    }
                    var first = frames[i - 1].Rgb;
                    var next = frames[i].Rgb;
                    int changed = 0;
                    for (int y = 0; y < side; y++)
                    {
                        for (int x = 0; x < side; x++)
                        {
                            var offset = ((row * side + y) * across + col * side + x) * 3;
                            int r = next[offset] - first[offset], g = next[offset + 1] - first[offset + 1],
                                b = next[offset + 2] - first[offset + 2];
                            if (Math.Abs(r) + Math.Abs(g) + Math.Abs(b) < 60)
                            {
                                continue;
                            }
                            changed++;
                            directions[y * side + x] |= (byte)(Direction(r) | Direction(g) << 2 | Direction(b) << 4);
                        }
                    }
                    if (changed >= 4)
                    {
                        transitions++;
                        lastMotion = frames[i].Time;
                    }
                }
                if (transitions >= 3 && current.Time - lastMotion <= 750_000_000)
                {
                    int reversals = 0;
                    foreach (var d in directions)
                    {
                        if ((d & (d >> 1) & 0b010101) != 0 && ++reversals >= 2)
                        {
                            // Multiple meaningful changes and a reversal distinguish
                            // recurrent motion from a cut or a monotonic fade.
                            tiles[row * columns + col] = true;
                            break;
                        }
                    }
                }
            }
        }
        return new(current, tiles);

        static int Direction(int delta) => delta >= 18 ? 1 : delta <= -18 ? 2 : 0;
    }
}

/// <summary>Visual guard only. Updating accepted motion pixels never updates the proposal baseline.</summary>
internal sealed class AndroidInvestigationPicture(AndroidLivePreviewFrame start)
{
    private readonly byte[]? _reference = AndroidPreviewSample.Read(start)?.Rgb;

    public bool MotionAllowed { get; private set; }

    /// <summary>Largest share of sampled app points excluded as motion when motion changed the picture.</summary>
    public int MotionPercent { get; private set; }

    /// <summary>Changed share and area outside motion from the latest failed check.</summary>
    public (int Percent, AndroidNodeBounds Area)? LastChange { get; private set; }

    public bool Check(AndroidPreviewMotion? motion, AndroidNodeBounds window, AndroidNodeBounds? tapped)
    {
        if (_reference is null || motion is null)
        {
            return false;
        }
        var frame = motion.Sample;
        int samples = 0, changed = 0, moving = 0;
        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        bool ignoredChange = false;
        for (int row = 0; row < AndroidPreviewSample.Down; row++)
        {
            var y = frame.Y(row);
            if (y < window.Top || y >= window.Bottom)
            {
                continue;
            }
            for (int col = 0; col < AndroidPreviewSample.Across; col++)
            {
                var x = frame.X(col);
                if (x < window.Left || x >= window.Right || InTap(x, y, tapped))
                {
                    continue;
                }
                samples++;
                var inMotion = motion.AtSample(col, row);
                moving += inMotion ? 1 : 0;
                var i = (row * AndroidPreviewSample.Across + col) * 3;
                if (Math.Abs(_reference[i] - frame.Rgb[i]) + Math.Abs(_reference[i + 1] - frame.Rgb[i + 1]) +
                    Math.Abs(_reference[i + 2] - frame.Rgb[i + 2]) >= 60)
                {
                    if (inMotion)
                    {
                        ignoredChange = true;
                    }
                    else
                    {
                        changed++;
                        (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
                    }
                }
            }
        }
        if (changed >= 8 && changed * 100 >= samples * 6)
        {
            LastChange = ((changed * 100 + samples / 2) / samples, new(left, top, right, bottom));
            return false;
        }
        LastChange = null;
        if (ignoredChange && samples > 0)
        {
            MotionAllowed = true;
            MotionPercent = Math.Max(MotionPercent, Math.Max(1, (moving * 100 + samples / 2) / samples));
        }
        for (int row = 0; row < AndroidPreviewSample.Down; row++)
        {
            for (int col = 0; col < AndroidPreviewSample.Across; col++)
            {
                if (motion.AtSample(col, row) || InTap(frame.X(col), frame.Y(row), tapped))
                {
                    int i = (row * AndroidPreviewSample.Across + col) * 3;
                    frame.Rgb.AsSpan(i, 3).CopyTo(_reference.AsSpan(i, 3));
                }
            }
        }
        return true;

        static bool InTap(int x, int y, AndroidNodeBounds? box) => box is { } region &&
            x >= region.Left - 8 && x < region.Right + 8 && y >= region.Top - 8 && y < region.Bottom + 8;
    }
}

/// <summary>
/// Per-tile record of meaningful changes over the investigation, not a recording artifact.
/// A video with cuts or gradual movement never needs to flicker within the short history:
/// a tile counts as ongoing when it changed at least three times over at least one second.
/// A one-time replacement, a short fade or a single transition does not qualify.
/// </summary>
internal sealed class AndroidPreviewActivity
{
    internal const long Keep = 300_000_000_000;
    internal const long Span = 1_000_000_000;
    internal const int Changes = 3;
    // A larger ongoing area is not treated as a bounded player or animation.
    internal const int MaximumPercent = 50;
    private const int Tiles = AndroidPreviewSample.Columns * AndroidPreviewSample.Rows;
    private readonly byte[] _baseline;
    private readonly Queue<long>[] _changes = Enumerable.Range(0, Tiles).Select(_ => new Queue<long>()).ToArray();

    public AndroidPreviewActivity(AndroidPreviewSample first)
    {
        Width = first.Width;
        Height = first.Height;
        _baseline = (byte[])first.Rgb.Clone();
    }

    public int Width { get; }
    public int Height { get; }

    public void Observe(AndroidPreviewSample sample)
    {
        const int columns = AndroidPreviewSample.Columns, side = AndroidPreviewSample.Side, across = AndroidPreviewSample.Across;
        for (int tile = 0; tile < Tiles; tile++)
        {
            int row = tile / columns, col = tile % columns, changed = 0;
            for (int y = 0; y < side; y++)
            {
                for (int x = 0; x < side; x++)
                {
                    var i = ((row * side + y) * across + col * side + x) * 3;
                    if (Math.Abs(_baseline[i] - sample.Rgb[i]) + Math.Abs(_baseline[i + 1] - sample.Rgb[i + 1]) +
                        Math.Abs(_baseline[i + 2] - sample.Rgb[i + 2]) >= 60)
                    {
                        changed++;
                    }
                }
            }
            var queue = _changes[tile];
            while (queue.TryPeek(out var oldest) && (sample.Time - oldest > Keep || queue.Count >= 256))
            {
                queue.Dequeue();
            }
            if (changed < 2)
            {
                continue;
            }
            // Compare with the tile's last accepted state, so slow movement accumulates.
            queue.Enqueue(sample.Time);
            for (int y = 0; y < side; y++)
            {
                var i = ((row * side + y) * across + col * side) * 3;
                sample.Rgb.AsSpan(i, side * 3).CopyTo(_baseline.AsSpan(i, side * 3));
            }
        }
    }

    /// <summary>Ongoing tiles in the period, filled to the rectangle around each connected area.</summary>
    public bool[]? Active(long since, long until)
    {
        const int columns = AndroidPreviewSample.Columns, rows = AndroidPreviewSample.Rows;
        var active = new bool[Tiles];
        var any = false;
        for (int tile = 0; tile < Tiles; tile++)
        {
            long first = 0, last = 0;
            int count = 0;
            foreach (var time in _changes[tile])
            {
                if (time <= since || time > until)
                {
                    continue;
                }
                first = count++ == 0 ? time : first;
                last = time;
            }
            any |= active[tile] = count >= Changes && last - first >= Span;
        }
        if (!any)
        {
            return null;
        }
        var filled = new bool[Tiles];
        var seen = new bool[Tiles];
        var pending = new Stack<int>();
        for (int tile = 0; tile < Tiles; tile++)
        {
            if (!active[tile] || seen[tile])
            {
                continue;
            }
            int left = columns, top = rows, right = -1, bottom = -1;
            seen[tile] = true;
            pending.Push(tile);
            while (pending.TryPop(out var next))
            {
                int row = next / columns, col = next % columns;
                (left, right, top, bottom) = (Math.Min(left, col), Math.Max(right, col), Math.Min(top, row), Math.Max(bottom, row));
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int r = row + dy, c = col + dx;
                        if (r >= 0 && r < rows && c >= 0 && c < columns && active[r * columns + c] && !seen[r * columns + c])
                        {
                            seen[r * columns + c] = true;
                            pending.Push(r * columns + c);
                        }
                    }
                }
            }
            for (int row = top; row <= bottom; row++)
            {
                for (int col = left; col <= right; col++)
                {
                    filled[row * columns + col] = true;
                }
            }
        }
        return filled.Count(value => value) * 100 > Tiles * MaximumPercent ? null : filled;
    }
}
