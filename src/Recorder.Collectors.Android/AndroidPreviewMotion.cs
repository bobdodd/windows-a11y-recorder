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

internal sealed class AndroidPreviewMotion(AndroidPreviewSample sample, bool[] tiles, long[]?[]? changes = null)
{
    public AndroidPreviewSample Sample { get; } = sample;

    /// <summary>
    /// Tiles that changed over a longer time are added as motion. <paramref name="ongoingChanges"/> gives each tile's change
    /// times over that time, for <see cref="ChangesAtSample"/> on tiles not in recurrent motion; a tile without any, such as
    /// one only filled in around a changing area, is never taken as changing in step with anything.
    /// </summary>
    public AndroidPreviewMotion With(bool[]? ongoing, IReadOnlyList<long[]>? ongoingChanges = null) =>
        ongoing is null ? this : new(Sample, tiles.Zip(ongoing, (recurrent, lasting) => recurrent || lasting).ToArray(),
            Enumerable.Range(0, tiles.Length).Select(tile => tiles[tile] ? changes?[tile] :
                ongoing[tile] && ongoingChanges?[tile] is { Length: > 0 } times ? times : null).ToArray());

    /// <summary>
    /// The phone times of the pictures in which a motion tile changed, over the short history <see cref="Detect"/> used for
    /// recurrent motion or over the longer time for ongoing change (<see cref="With"/>), for the tile that holds sample
    /// (<paramref name="col"/>, <paramref name="row"/>). Null for a tile not in motion or without its change times.
    /// </summary>
    public IReadOnlyList<long>? ChangesAtSample(int col, int row) =>
        changes?[row / AndroidPreviewSample.Side * AndroidPreviewSample.Columns + col / AndroidPreviewSample.Side];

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

    /// <summary>
    /// Recurrent motion in each tile over the short history. It must have been seen within 750 ms of
    /// <paramref name="shown"/>, the latest phone time this picture was shown, when later than its own time:
    /// a phone sends a still picture again instead of a new one, so a picture still for longer has no ongoing motion.
    /// </summary>
    public static AndroidPreviewMotion Detect(AndroidPreviewSample current, IReadOnlyList<AndroidPreviewSample> earlier, long? shown = null)
    {
        var now = Math.Max(current.Time, shown ?? 0);
        const int columns = AndroidPreviewSample.Columns, rows = AndroidPreviewSample.Rows;
        const int side = AndroidPreviewSample.Side, across = AndroidPreviewSample.Across;
        var tiles = new bool[columns * rows];
        var changes = new long[]?[columns * rows];
        var frames = earlier.Where(frame => frame.Width == current.Width && frame.Height == current.Height &&
            frame.Time > 0 && current.Time - frame.Time is >= AndroidPreviewSample.Interval and <= AndroidPreviewSample.History &&
            frame.Sequence < current.Sequence).Append(current).ToArray();
        if (frames.Length < 4)
        {
            return new(current, tiles);
        }
        Span<byte> directions = stackalloc byte[side * side];
        Span<long> times = stackalloc long[frames.Length];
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
                        times[transitions++] = frames[i].Time;
                        lastMotion = frames[i].Time;
                    }
                }
                if (transitions >= 3 && now - lastMotion <= 750_000_000)
                {
                    int reversals = 0;
                    foreach (var d in directions)
                    {
                        if ((d & (d >> 1) & 0b010101) != 0 && ++reversals >= 2)
                        {
                            // Multiple meaningful changes and a reversal distinguish
                            // recurrent motion from a cut or a monotonic fade.
                            tiles[row * columns + col] = true;
                            changes[row * columns + col] = times[..transitions].ToArray();
                            break;
                        }
                    }
                }
            }
        }
        return new(current, tiles, changes);

        static int Direction(int delta) => delta >= 18 ? 1 : delta <= -18 ? 2 : 0;
    }
}

/// <summary>Visual guard only. Updating accepted motion pixels never updates the proposal baseline.</summary>
internal sealed class AndroidInvestigationPicture(AndroidLivePreviewFrame start)
{
    private readonly byte[]? _reference = AndroidPreviewSample.Read(start)?.Rgb;

    /// <summary>Samples once taken as TalkBack's speech output box (<see cref="SpeechBox"/>).</summary>
    private readonly bool[] _speechBox = new bool[AndroidPreviewSample.Across * AndroidPreviewSample.Down];

    public bool MotionAllowed { get; private set; }

    /// <summary>Largest share of sampled app points excluded as motion when motion changed the picture.</summary>
    public int MotionPercent { get; private set; }

    /// <summary>
    /// True once the picture changed in motion tiles that change in step with TalkBack's speech: each of their changes came
    /// within <see cref="SpeechLead"/> after TalkBack began speaking, as TalkBack's own speech output shown on screen does.
    /// Left out of the check like other motion, but not counted as <see cref="MotionAllowed"/>.
    /// </summary>
    public bool SpeechChangeAllowed { get; private set; }

    /// <summary>Largest share of sampled app points in tiles that change in step with TalkBack's speech, when they changed the picture.</summary>
    public int SpeechPercent { get; private set; }

    /// <summary>
    /// How soon after TalkBack began speaking a change counts as in step with it: TalkBack's speech output box changes about
    /// 0.3 s after its speech line at most, and pictures are sampled about 0.15 s apart.
    /// </summary>
    internal const long SpeechLead = 600_000_000;

    /// <summary>
    /// True when <paramref name="time"/> (phone time) came within <see cref="SpeechLead"/> after one of
    /// <paramref name="spoken"/>, the phone times at which TalkBack began speaking, oldest first.
    /// </summary>
    private static bool AllAfterSpeech(IReadOnlyList<long> spoken, IReadOnlyList<long>? changes)
    {
        if (changes is not { Count: > 0 })
        {
            return false;
        }
        foreach (var time in changes)
        {
            if (!AfterSpeech(spoken, time))
            {
                return false;
            }
        }
        return true;
    }

    internal static bool AfterSpeech(IReadOnlyList<long> spoken, long time) => After(spoken, time, SpeechLead);

    /// <summary>
    /// True once the picture changed in motion tiles that change in response to the recorder's own input: each of their
    /// changes came within <see cref="InputLead"/> after the recorder sent input, and they did not keep changing for longer
    /// than that, as press feedback, a selection highlight or a screen or panel transition does. Left out of the check like
    /// other motion, but not counted as <see cref="MotionAllowed"/>.
    /// </summary>
    public bool InputChangeAllowed { get; private set; }

    /// <summary>Largest share of sampled app points in tiles that change in response to the recorder's input, when they changed the picture.</summary>
    public int InputPercent { get; private set; }

    /// <summary>
    /// How soon after the recorder sent input a change counts as a response to it: Android's standard press, selection and
    /// window animations last about 0.5 s at most, the phone may act on input a little after it was sent, and pictures are
    /// sampled about 0.15 s apart.
    /// </summary>
    internal const long InputLead = 1_000_000_000;

    /// <summary>
    /// True when every one of <paramref name="changes"/> came within <see cref="InputLead"/> after one of
    /// <paramref name="inputs"/>, the phone times at which the recorder sent input, oldest first, and the changes never ran
    /// on without a pause for longer than <see cref="InputLead"/>. A pause is a gap of more than two sample intervals; video
    /// or an animation that runs by itself keeps changing without one, even when input is sent often.
    /// </summary>
    internal static bool InResponse(IReadOnlyList<long> inputs, IReadOnlyList<long>? changes)
    {
        if (changes is not { Count: > 0 })
        {
            return false;
        }
        long runStart = changes[0], previous = changes[0];
        foreach (var time in changes)
        {
            if (!After(inputs, time, InputLead))
            {
                return false;
            }
            if (time - previous > 2 * AndroidPreviewSample.Interval)
            {
                runStart = time;
            }
            if (time - runStart > InputLead)
            {
                return false;
            }
            previous = time;
        }
        return true;
    }

    private static bool After(IReadOnlyList<long> times, long time, long lead)
    {
        for (int i = times.Count - 1; i >= 0; i--)
        {
            if (times[i] <= time)
            {
                return time - times[i] <= lead;
            }
        }
        return false;
    }

    /// <summary>
    /// Takes the picture in <paramref name="areas"/> from <paramref name="frame"/> as the reference from now on, as after a
    /// confirmed return that showed a container's content a little away from where it was when testing began: the check that
    /// confirmed the return compared it with the old reference, and later checks compare it with how it came back.
    /// </summary>
    public void Rebase(AndroidLivePreviewFrame frame, IReadOnlyList<AndroidNodeBounds> areas)
    {
        if (_reference is null || AndroidPreviewSample.Read(frame) is not { } sample || sample.Rgb.Length != _reference.Length)
        {
            return;
        }
        for (int row = 0; row < AndroidPreviewSample.Down; row++)
        {
            for (int col = 0; col < AndroidPreviewSample.Across; col++)
            {
                var (x, y) = (sample.X(col), sample.Y(row));
                if (areas.Any(area => x >= area.Left && x < area.Right && y >= area.Top && y < area.Bottom))
                {
                    int i = (row * AndroidPreviewSample.Across + col) * 3;
                    sample.Rgb.AsSpan(i, 3).CopyTo(_reference.AsSpan(i, 3));
                }
            }
        }
    }

    /// <summary>Changed share and area outside motion from the latest failed check.</summary>
    public (int Percent, AndroidNodeBounds Area)? LastChange { get; private set; }

    /// <summary>True once a change was seen in an area the quiet watch saw changing by itself; not counted as motion.</summary>
    public bool WatchedChange { get; private set; }

    /// <summary>
    /// Compares the picture with the reference. Samples in <paramref name="watched"/>, the areas the quiet watch saw
    /// changing by themselves, are left out like the excluded areas, and on success their reference is brought up to
    /// date, so an area whose exclusion lapses is compared with how it last looked. On success the reference of a sample
    /// in motion is brought up to date only where this check compared it: a sample left out, such as one in a mapped list
    /// the recorder's input scrolled or in a band around the focus, keeps its reference, so once the list is back at the
    /// start or the focus has moved on, the area is compared with how it looked at the start, not with a picture of the
    /// scrolled list or of the focus outline taken while it was moving.
    /// </summary>
    /// <remarks>
    /// <paramref name="spoken"/>, the phone times at which TalkBack began speaking, oldest first, separates motion tiles whose
    /// every change came just after TalkBack began speaking (<see cref="SpeechChangeAllowed"/>) from other motion. Null when
    /// TalkBack's speech is not collected: all motion is then other motion. <paramref name="inputs"/>, the phone times at
    /// which the recorder sent input, oldest first, likewise separates motion tiles that change in response to that input
    /// (<see cref="InputChangeAllowed"/>); speech is tried first.
    /// </remarks>
    public bool Check(AndroidPreviewMotion? motion, AndroidNodeBounds window, AndroidNodeBounds? tapped,
        IReadOnlyList<AndroidPictureExclusion>? excluded = null, IReadOnlyList<AndroidNodeBounds>? watched = null,
        IReadOnlyList<long>? spoken = null, IReadOnlyList<long>? inputs = null)
    {
        if (_reference is null || motion is null)
        {
            return false;
        }
        var frame = motion.Sample;
        int samples = 0, changed = 0, moving = 0, paced = 0, responding = 0;
        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        bool ignoredChange = false, ignoredSpeech = false, ignoredInput = false, watchedChange = false;
        var still = new List<(int Index, int X, int Y)>();
        var compared = new bool[AndroidPreviewSample.Across * AndroidPreviewSample.Down];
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
                if (x < window.Left || x >= window.Right || InTap(x, y, tapped) ||
                    excluded?.Any(area => area.Contains(x, y)) == true)
                {
                    continue;
                }
                if (InWatched(x, y, watched))
                {
                    var w = (row * AndroidPreviewSample.Across + col) * 3;
                    watchedChange |= Math.Abs(_reference[w] - frame.Rgb[w]) + Math.Abs(_reference[w + 1] - frame.Rgb[w + 1]) +
                        Math.Abs(_reference[w + 2] - frame.Rgb[w + 2]) >= 60;
                    continue;
                }
                samples++;
                compared[row * AndroidPreviewSample.Across + col] = true;
                var inMotion = motion.AtSample(col, row);
                var withSpeech = inMotion && spoken is { Count: > 0 } && AllAfterSpeech(spoken, motion.ChangesAtSample(col, row));
                var withInput = inMotion && !withSpeech && inputs is { Count: > 0 } && InResponse(inputs, motion.ChangesAtSample(col, row));
                moving += inMotion && !withSpeech && !withInput ? 1 : 0;
                paced += withSpeech ? 1 : 0;
                responding += withInput ? 1 : 0;
                var i = (row * AndroidPreviewSample.Across + col) * 3;
                if (Math.Abs(_reference[i] - frame.Rgb[i]) + Math.Abs(_reference[i + 1] - frame.Rgb[i + 1]) +
                    Math.Abs(_reference[i + 2] - frame.Rgb[i + 2]) >= 60)
                {
                    if (withSpeech)
                    {
                        ignoredSpeech = true;
                    }
                    else if (withInput)
                    {
                        ignoredInput = true;
                    }
                    else if (inMotion)
                    {
                        ignoredChange = true;
                    }
                    else
                    {
                        still.Add((row * AndroidPreviewSample.Across + col, x, y));
                    }
                }
            }
        }
        var box = SpeechBox(still, window, spoken, frame.Time);
        foreach (var (index, x, y) in still)
        {
            if (box.Contains(index))
            {
                ignoredSpeech = true;
                paced++;
                continue;
            }
            changed++;
            (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
        }
        if (changed >= 8 && changed * 100 >= samples * 6)
        {
            LastChange = ((changed * 100 + samples / 2) / samples, new(left, top, right, bottom));
            return false;
        }
        LastChange = null;
        WatchedChange |= watchedChange;
        foreach (var index in box)
        {
            _speechBox[index] = true;
        }
        if (ignoredChange && samples > 0)
        {
            MotionAllowed = true;
            MotionPercent = Math.Max(MotionPercent, Math.Max(1, (moving * 100 + samples / 2) / samples));
        }
        if (ignoredSpeech && samples > 0)
        {
            SpeechChangeAllowed = true;
            SpeechPercent = Math.Max(SpeechPercent, Math.Max(1, (paced * 100 + samples / 2) / samples));
        }
        if (ignoredInput && samples > 0)
        {
            InputChangeAllowed = true;
            InputPercent = Math.Max(InputPercent, Math.Max(1, (responding * 100 + samples / 2) / samples));
        }
        for (int row = 0; row < AndroidPreviewSample.Down; row++)
        {
            for (int col = 0; col < AndroidPreviewSample.Across; col++)
            {
                if (motion.AtSample(col, row) && compared[row * AndroidPreviewSample.Across + col] ||
                    InTap(frame.X(col), frame.Y(row), tapped) || InWatched(frame.X(col), frame.Y(row), watched))
                {
                    int i = (row * AndroidPreviewSample.Across + col) * 3;
                    frame.Rgb.AsSpan(i, 3).CopyTo(_reference.AsSpan(i, 3));
                }
            }
        }
        return true;
    }

    /// <summary>
    /// The changed samples outside motion that are TalkBack's speech output box, which TalkBack draws at the bottom of the
    /// screen and grows upward with the text it speaks. A box drawn once does not change again while it shows, so the motion
    /// watch never takes it as motion. A sample once taken as the box stays the box while TalkBack's speech is collected.
    /// The other changed samples are the box only together and only when TalkBack began speaking within
    /// <see cref="SpeechLead"/> before this picture, every one of them lies in the lower half of <paramref name="window"/>,
    /// and the box, with the samples already taken as it, reaches its lowest quarter; otherwise none are. The box is drawn
    /// a little after its speech begins, so a check can pass on a picture between the two; and it grows upward from the
    /// bottom for a longer line, so a grown part need not reach the lowest quarter itself.
    /// </summary>
    private HashSet<int> SpeechBox(List<(int Index, int X, int Y)> still, AndroidNodeBounds window, IReadOnlyList<long>? spoken, long time)
    {
        var box = new HashSet<int>();
        if (spoken is null)
        {
            return box;
        }
        var fresh = new List<(int Index, int X, int Y)>();
        foreach (var sample in still)
        {
            if (_speechBox[sample.Index])
            {
                box.Add(sample.Index);
            }
            else
            {
                fresh.Add(sample);
            }
        }
        var height = window.Bottom - window.Top;
        if (fresh.Count > 0 && AfterSpeech(spoken, time) &&
            fresh.All(sample => (sample.Y - window.Top) * 2 >= height) &&
            (box.Count > 0 || fresh.Any(sample => (sample.Y - window.Top) * 4 >= height * 3)))
        {
            box.UnionWith(fresh.Select(sample => sample.Index));
        }
        return box;
    }

    private static bool InWatched(int x, int y, IReadOnlyList<AndroidNodeBounds>? areas) => areas is not null &&
            areas.Any(area => x >= area.Left && x < area.Right && y >= area.Top && y < area.Bottom);

    private static bool InTap(int x, int y, AndroidNodeBounds? box) => box is { } region &&
            x >= region.Left - 8 && x < region.Right + 8 && y >= region.Top - 8 && y < region.Bottom + 8;
}

/// <summary>
/// Picture area left out of the screen-change check: a system window above the app,
/// or the band around a focused node where TalkBack or the app draws a focus indicator.
/// The inside of a band stays checked.
/// </summary>
internal sealed record AndroidPictureExclusion(AndroidNodeBounds Outer, AndroidNodeBounds? Inner = null)
{
    public bool Contains(int x, int y) => Within(Outer, x, y) && !(Inner is { } inner && Within(inner, x, y));

    /// <summary>The focus band, as wide as about 2.5% of the shorter picture side, at least 16 pixels.</summary>
    public static AndroidPictureExclusion Band(AndroidNodeBounds bounds, int width, int height)
    {
        var margin = Math.Max(16, Math.Min(width, height) / 40);
        var inner = new AndroidNodeBounds(bounds.Left + margin, bounds.Top + margin, bounds.Right - margin, bounds.Bottom - margin);
        return new(new(bounds.Left - margin, bounds.Top - margin, bounds.Right + margin, bounds.Bottom + margin),
            inner.Right > inner.Left && inner.Bottom > inner.Top ? inner : null);
    }

    /// <summary>Marks every motion tile the area touches.</summary>
    public void Mark(bool[] tiles, int width, int height)
    {
        const int columns = AndroidPreviewSample.Columns, rows = AndroidPreviewSample.Rows;
        for (int row = 0; row < rows; row++)
        {
            int top = row * height / rows, bottom = (row + 1) * height / rows;
            for (int col = 0; col < columns; col++)
            {
                int left = col * width / columns, right = (col + 1) * width / columns;
                if (Overlaps(Outer, left, top, right, bottom) &&
                    !(Inner is { } inner && inner.Left <= left && inner.Top <= top && inner.Right >= right && inner.Bottom >= bottom))
                {
                    tiles[row * columns + col] = true;
                }
            }
        }
    }

    private static bool Within(AndroidNodeBounds box, int x, int y) =>
        x >= box.Left && x < box.Right && y >= box.Top && y < box.Bottom;

    private static bool Overlaps(AndroidNodeBounds box, int left, int top, int right, int bottom) =>
        box.Left < right && box.Right > left && box.Top < bottom && box.Bottom > top;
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

    /// <summary>Each tile's change times, oldest first, as kept for the last five minutes.</summary>
    public long[][] ChangeTimes() => _changes.Select(queue => queue.ToArray()).ToArray();

    /// <summary>
    /// Ongoing tiles in the period, filled to the rectangle around each connected area.
    /// When <paramref name="later"/> is given, changes after <paramref name="until"/> and up to it
    /// also count, except in <paramref name="laterExcluded"/> tiles.
    /// </summary>
    public bool[]? Active(long since, long until, long? later = null, bool[]? laterExcluded = null)
    {
        const int columns = AndroidPreviewSample.Columns, rows = AndroidPreviewSample.Rows;
        var active = new bool[Tiles];
        var any = false;
        for (int tile = 0; tile < Tiles; tile++)
        {
            long first = 0, last = 0;
            int count = 0;
            var end = later is { } extended && laterExcluded?[tile] != true ? Math.Max(until, extended) : until;
            foreach (var time in _changes[tile])
            {
                if (time <= since || time > end)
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
