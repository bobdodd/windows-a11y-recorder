using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>One slide change of a followed item: when its transition started, when it settled and the slide it showed.</summary>
internal sealed record AndroidSlideCapture(long TransitionStart, long Settled, int Slide, double TransitionSeconds)
{
    /// <summary>
    /// True for the first slide taken after the screen came back to the front: it may differ from the one before, but
    /// when it changed is not known, so it is not a slide change.
    /// </summary>
    public bool Resumed { get; init; }
}

/// <summary>
/// What the slide tracker saw for one moving item of the quiet watch, copied out of the preview's lock.
/// <see cref="Pictures"/> holds one crop for each different slide, in the order first seen.
/// </summary>
internal sealed record AndroidSlideTrackState(int Item, AndroidNodeBounds Region, long Registered,
    IReadOnlyList<AndroidLivePreviewFrame?> Pictures, IReadOnlyList<AndroidSlideCapture> Captures)
{
    /// <summary>The phone time of the last change seen in the item's area.</summary>
    public long LastChange { get; init; }
    /// <summary>The phone time the tracker last saw a picture or a repeat of it.</summary>
    public long LastSeen { get; init; }
    public bool InTransition { get; init; }
    /// <summary>True when the area went on changing for more than 10 seconds without settling.</summary>
    public bool Continuous { get; init; }
    /// <summary>True when following stopped because the stream or picture size changed.</summary>
    public bool Lost { get; init; }
    /// <summary>Slide changes to a slide not kept, because 12 different slides were already kept.</summary>
    public int Unkept { get; init; }
    /// <summary>Settled pictures not taken as slides because other content covered the area then, by the tree.</summary>
    public int Covered { get; init; }
    /// <summary>The longest settle time used, in seconds.</summary>
    public double LongestSettle { get; init; }
    /// <summary>The capture at which a slide seen before was shown again, closing the cycle, or null.</summary>
    public int? ClosedAt { get; init; }
    /// <summary>True while the screen under test is not in front, after a tap left it; nothing is followed then.</summary>
    public bool Paused { get; init; }
    /// <summary>
    /// When the transition under way started, if the area already looks like a different slide from the last one
    /// taken; null when it is still or still looks like the same slide.
    /// </summary>
    public long? PendingChange { get; init; }

    public int Kept => Pictures.Count;

    /// <summary>
    /// Every start of motion in the area after it had been still for at least <see cref="AndroidSlideTracker.MotionStill"/>,
    /// once the motion repainted more than a tenth of its tiles, that took the area to a different slide: when the motion
    /// stopped, the area did not look the same as before it (see <see cref="AndroidSlideTracker.Same"/>). Oldest first.
    /// A motion still under way counts once it already looks different. Two page turns close together can end on the
    /// slide they started from with no slide taken between them; each went to a different slide, so each is a start here,
    /// and a tap can be credited with the motion that followed it. A focus highlight drawn inside the area, a press or
    /// its clearing can repaint more than a tenth of the tiles, but leaves the same slide, so it is not a start. These are
    /// not slide changes.
    /// </summary>
    public IReadOnlyList<long> Starts { get; init; } = [];
    /// <summary>The phone times at which the recorder sent input while the item was followed, oldest first.</summary>
    public IReadOnlyList<long> Inputs { get; init; } = [];

    /// <summary>The slide changes: captures whose slide differs from the one before.</summary>
    public IReadOnlyList<AndroidSlideCapture> Changes => Captures.Where((capture, index) => index > 0 && !capture.Resumed).ToArray();
}

/// <summary>
/// Follows the quiet watch's moving items in every picture the phone sends, for the stage 1 extension
/// (android-screen-understanding-plan.md, slide shows). A change in an item's area starts a transition; the slide is
/// taken once the area has stayed still for its settle time: at least 1 second, or twice the longest gap between
/// changes during the transition, up to 3 seconds. Each slide is compared, by a small picture signature, with the
/// slides seen before it; a slide that looks like an earlier one, other than the one just before it, closes the cycle.
/// Picture points on or near a control beside the item are left out of every comparison, so its press, focus tint or
/// TalkBack focus outline is not taken for a change. While the area is still, a change that repaints at most a tenth of
/// its tiles, such as a focus outline inside it, does not start a transition. Two slides are the same unless most of the
/// area's tiles are repainted, as most of the area changed when the quiet watch found it moving; a tile crossed only by a
/// thin line, such as the edge of a focus outline, is not repainted (see <see cref="Repainted"/>).
/// Not thread-safe: <see cref="AndroidLivePreview"/> calls it under its lock.
/// </summary>
internal sealed class AndroidSlideTracker
{
    internal const long MinimumSettle = 1_000_000_000;
    internal const long MaximumSettle = 3_000_000_000;
    internal const long ContinuousLimit = 10_000_000_000;
    internal const int SlideLimit = 12;
    /// <summary>How long the area must have been still for its next motion to be a start of its own (see <see cref="AndroidSlideTrackState.Starts"/>).</summary>
    internal const long MotionStill = 300_000_000;
    private const int CaptureLimit = 200;
    private const int StartLimit = 1000;
    private const int Tiles = AndroidPreviewSample.Columns * AndroidPreviewSample.Rows;
    private const int Side = AndroidPreviewSample.Side;

    private sealed class Track(int item, int[] tiles, AndroidNodeBounds region, long registered, long lastChange, bool[]? ignored)
    {
        public int Item { get; } = item;
        public int[] Tiles { get; } = tiles;
        /// <summary>The picture points left out, 16 for each tile in tile order, or null when none is.</summary>
        public bool[]? Ignored { get; } = ignored;
        /// <summary>The tiles with at least 2 points not left out: the ones that can count as changed.</summary>
        public int Comparable { get; } = Math.Max(1, Enumerable.Range(0, tiles.Length)
            .Count(tile => ignored is null || Enumerable.Range(0, Side * Side).Count(point => !ignored[tile * Side * Side + point]) >= 2));
        public AndroidNodeBounds Region { get; } = region;
        public long Registered { get; } = registered;
        public byte[]? Baseline { get; set; }
        public long LastChange { get; set; } = lastChange;
        public long TransitionStart { get; set; } = lastChange;
        public long LongestGap { get; set; }
        public bool Settled { get; set; }
        public bool Continuous { get; set; }
        public long LastSeen { get; set; } = registered;
        public long LongestSettle { get; set; }
        public int Unkept { get; set; }
        public int Covered { get; set; }
        public int? ClosedAt { get; set; }
        /// <summary>True from a return to the screen until the first slide after it is taken.</summary>
        public bool Resumed { get; set; }
        public List<byte[]> Signatures { get; } = [];
        public List<AndroidLivePreviewFrame?> Pictures { get; } = [];
        public List<AndroidSlideCapture> Captures { get; } = [];
        /// <summary>
        /// The motion under way: when it started, the area before it, whether it repainted enough to be a start, and
        /// whether it is still to be judged by where it ends.
        /// </summary>
        public long RunStart { get; set; }
        public byte[]? RunBase { get; set; }
        public bool RunCounted { get; set; }
        public bool RunPending { get; set; }
        public List<long> Starts { get; } = [];
        /// <summary>
        /// The area as a transition caused by input left it, such as a list scroll or TalkBack's focus outline crossing it:
        /// compared with in place of the slide taken last, so the next change is judged from there. Null after a slide
        /// is taken.
        /// </summary>
        public byte[]? Reference { get; set; }

        /// <summary>The signature the next change is judged against: the area as input left it, or the slide taken last.</summary>
        public byte[]? Last => Reference ?? (Captures.Count > 0 ? Signatures[Captures[^1].Slide] : null);

        /// <summary>
        /// Judges the motion under way by where it ended, the area as last accepted: a start when it left a different
        /// slide from the one before it.
        /// </summary>
        public void EndRun(bool byInput = false)
        {
            if (RunPending && !byInput && RunBase is { } before && Baseline is { } after && !Same(before, after, Comparable) &&
                Starts.Count < StartLimit)
            {
                Starts.Add(RunStart);
            }
            RunPending = false;
        }
    }

    private readonly List<Track> _tracks = [];
    private readonly List<long> _inputs = [];
    private readonly Func<IReadOnlyList<(long Time, AndroidNodeBounds Area)>>? _moves;
    private readonly Func<AndroidNodeBounds, bool>? _covered;
    private bool _lost;
    private bool _paused;

    /// <summary>
    /// Starts following <paramref name="items"/>, each by the motion tiles of its area, in pictures of
    /// <paramref name="width"/> by <paramref name="height"/>, from <paramref name="frame"/> on. <paramref name="covered"/>
    /// says whether other content covers an area by the tree now, as a sheet that slid over it does; a picture settled then
    /// is the layout covering the area, not a slide (see <see cref="AndroidMovingContent.Covered"/>).
    /// </summary>
    public AndroidSlideTracker(int width, int height, AndroidLivePreviewFrame frame,
        IEnumerable<(int Item, int[] Tiles, long LastChange, bool[]? Ignored)> items,
        Func<IReadOnlyList<(long Time, AndroidNodeBounds Area)>>? moves = null, Func<AndroidNodeBounds, bool>? covered = null)
    {
        _moves = moves;
        _covered = covered;
        Width = width;
        Height = height;
        var now = frame.ShownPhoneNanoseconds ?? 0;
        foreach (var (item, tiles, lastChange, ignored) in items.Where(entry => entry.Tiles.Length > 0))
        {
            var region = tiles.Select(tile => AndroidQuietWatch.TileBounds(tile, width, height))
                .Aggregate((a, b) => new(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom)));
            _tracks.Add(new(item, tiles, region, now, Math.Min(lastChange, now),
                ignored?.Length == tiles.Length * Side * Side ? ignored : null));
        }
        if (AndroidPreviewSample.Read(frame) is { } sample)
        {
            foreach (var track in _tracks)
            {
                track.Baseline = Signature(sample, track);
            }
            Settle(frame, sample, now);
        }
    }

    public int Width { get; }
    public int Height { get; }

    /// <summary>A new picture from the phone at <paramref name="time"/>.</summary>
    public void Frame(AndroidLivePreviewFrame frame, long time)
    {
        if (_lost || _paused || _tracks.Count == 0)
        {
            return;
        }
        if (frame.Width != Width || frame.Height != Height || AndroidPreviewSample.Read(frame) is not { } sample)
        {
            Lose();
            return;
        }
        foreach (var track in _tracks)
        {
            track.LastSeen = Math.Max(track.LastSeen, time);
            var signature = Signature(sample, track);
            if (track.Baseline is null)
            {
                track.Baseline = signature;
                continue;
            }
            var differing = Differing(track.Baseline, signature);
            if (differing == 0)
            {
                continue;
            }
            if (track.Settled && Repainted(track.Baseline, signature) * 10 <= track.Comparable &&
                (track.Last is not { } last || Repainted(last, signature) * 10 <= track.Comparable))
            {
                // A small change while the area is still, such as a focus outline: not a transition. Only the tiles that
                // changed are taken in, so a slow fade elsewhere still adds up. A thin outline counts for nothing here,
                // however wide it is, as it repaints no tile. Small changes that together take the area away from the
                // slide taken last, as a page sliding in a column of tiles at a time does, are a transition.
                Absorb(track.Baseline, signature);
                continue;
            }
            // A motion after a still spell is a start of its own, once it has repainted more than a tenth of the area since
            // it began, so two page turns close together are two starts even when the area never settles between them.
            if (track.Settled || time - track.LastChange >= MotionStill)
            {
                // The motion before ended when the area went still; the baseline is still the picture it ended on.
                track.EndRun();
                track.RunStart = time;
                track.RunBase = track.Baseline.ToArray();
                track.RunCounted = false;
            }
            if (!track.RunCounted && track.RunBase is { } before && Repainted(before, signature) * 10 > track.Comparable)
            {
                track.RunCounted = true;
                track.RunPending = true;
            }
            // Compare with the last accepted state, so a slow fade adds up to a change.
            track.Baseline = signature;
            if (track.Settled)
            {
                track.Settled = false;
                track.TransitionStart = time;
                track.LongestGap = 0;
            }
            else
            {
                track.LongestGap = Math.Max(track.LongestGap, time - track.LastChange);
            }
            track.LastChange = time;
            if (time - track.TransitionStart > ContinuousLimit)
            {
                track.Continuous = true;
            }
        }
        Settle(frame, sample, time);
    }

    /// <summary>The phone sent the current picture again at <paramref name="time"/>: it still looked like this then.</summary>
    public void Repeat(AndroidLivePreviewFrame frame, long time)
    {
        if (_lost || _paused || _tracks.Count == 0 || frame.Width != Width || frame.Height != Height ||
            _tracks.All(track => track.Settled) || AndroidPreviewSample.Read(frame) is not { } sample)
        {
            return;
        }
        foreach (var track in _tracks)
        {
            track.LastSeen = Math.Max(track.LastSeen, time);
        }
        Settle(frame, sample, time);
    }

    public void Lose() => _lost = true;

    /// <summary>
    /// The recorder sent input at phone time <paramref name="time"/>. A slide change that starts within
    /// <see cref="AndroidInvestigationPicture.InputLead"/> after it may be the input's doing, as a tap on a previous
    /// or next control steps the slides, so it does not close the cycle: a step back to a slide seen before says
    /// nothing about how many slides the show has. Nor does the first slide taken after the screen came back to the front,
    /// as the app may have started its slides again.
    /// </summary>
    public void Input(long time)
    {
        if (time > 0)
        {
            _inputs.Add(time);
        }
    }

    /// <summary>
    /// True when the motion that began at <paramref name="start"/> came with a move caused by the recorder's input (see
    /// <see cref="Caused"/>): a TalkBack focus outline arriving or leaving, or a list scrolling, over the item's area. A
    /// list that scrolls by itself, or a pager that turns its own pages, sends such events with no input before them, so
    /// its changes stay its own.
    /// </summary>
    private bool ByInput(Track track, long start) => _moves is not null && start > 0 && Caused(start, track.Region, _moves(), _inputs);

    /// <summary>How close in time a move caused by input must be to a change for the change to be the move's.</summary>
    internal const long ByInputWindow = 500_000_000;

    /// <summary>
    /// True when a change at <paramref name="time"/> in <paramref name="area"/> came with one of <paramref name="moves"/>
    /// in an overlapping area within <see cref="ByInputWindow"/>, the move sent within
    /// <see cref="AndroidInvestigationPicture.InputLead"/> after one of <paramref name="inputs"/>.
    /// </summary>
    internal static bool Caused(long time, AndroidNodeBounds area, IReadOnlyList<(long Time, AndroidNodeBounds Area)> moves,
        IReadOnlyList<long> inputs) =>
        moves.Any(move => Math.Abs(move.Time - time) <= ByInputWindow &&
            move.Area.Left < area.Right && move.Area.Right > area.Left && move.Area.Top < area.Bottom && move.Area.Bottom > area.Top &&
            inputs.Any(input => move.Time >= input && move.Time - input <= AndroidInvestigationPicture.InputLead));

    private bool AfterInput(long start) => _inputs.Any(time => start >= time && start - time <= AndroidInvestigationPicture.InputLead);

    /// <summary>
    /// The screen under test left the front at phone time <paramref name="since"/>: slides taken from then on were of
    /// another screen, so they are dropped, with the slides first seen in them, and pictures are not followed until
    /// <see cref="Resume"/>.
    /// </summary>
    public void Pause(long since)
    {
        _paused = true;
        foreach (var track in _tracks)
        {
            var keep = track.Captures.Count(capture => capture.Settled < since);
            track.Captures.RemoveRange(keep, track.Captures.Count - keep);
            var slides = keep == 0 ? 0 : track.Captures.Max(capture => capture.Slide) + 1;
            if (track.Signatures.Count > slides)
            {
                track.Signatures.RemoveRange(slides, track.Signatures.Count - slides);
                track.Pictures.RemoveRange(slides, track.Pictures.Count - slides);
            }
            if (track.ClosedAt >= keep)
            {
                track.ClosedAt = null;
            }
            track.EndRun();
            track.Starts.RemoveAll(start => start >= since);
            track.RunBase = null;
            track.RunCounted = true;
            track.Settled = true;
            track.LastChange = Math.Min(track.LastChange, since);
        }
    }

    /// <summary>
    /// The screen under test is in front again at phone time <paramref name="now"/>: the next settled picture is taken as
    /// its slide, with no slide change counted for it.
    /// </summary>
    public void Resume(long now)
    {
        if (!_paused)
        {
            return;
        }
        _paused = false;
        foreach (var track in _tracks)
        {
            track.Baseline = null;
            track.Settled = false;
            track.Resumed = true;
            track.TransitionStart = track.LastChange = now;
            track.LongestGap = 0;
            track.RunBase = null;
            track.RunCounted = true;
            track.RunPending = false;
        }
    }

    public IReadOnlyList<AndroidSlideTrackState> States() => _tracks.Select(track => new AndroidSlideTrackState(track.Item,
        track.Region, track.Registered, track.Pictures.ToArray(), track.Captures.ToArray())
    {
        LastChange = track.LastChange,
        LastSeen = track.LastSeen,
        InTransition = !track.Settled,
        Continuous = track.Continuous,
        Lost = _lost,
        Unkept = track.Unkept,
        Covered = track.Covered,
        LongestSettle = track.LongestSettle / 1e9,
        ClosedAt = track.ClosedAt,
        Paused = _paused,
        Starts = track.RunPending && !ByInput(track, track.RunStart) && track.RunBase is { } runBase && track.Baseline is { } now && !Same(runBase, now, track.Comparable) &&
            track.Starts.Count < StartLimit ? [.. track.Starts, track.RunStart] : track.Starts.ToArray(),
        Inputs = _inputs.Order().ToArray(),
        PendingChange = !_paused && !track.Settled && track.Baseline is { } baseline && track.Last is { } last &&
            !Same(last, baseline, track.Comparable) && !ByInput(track, track.TransitionStart) ? track.TransitionStart : null
    }).ToArray();

    /// <summary>The time an area must stay still before its slide is taken, for a transition with this longest gap.</summary>
    internal static long SettleTime(long longestGap) => Math.Clamp(2 * longestGap, MinimumSettle, MaximumSettle);

    private void Settle(AndroidLivePreviewFrame frame, AndroidPreviewSample sample, long time)
    {
        foreach (var track in _tracks.Where(track => !track.Settled))
        {
            // A change that still leaves the slide taken last, such as a focus outline or a press inside the area, ends
            // after the shortest settle time, so it does not lengthen the wait for the next slide.
            var same = track.Baseline is { } now && track.Last is { } last && Same(last, now, track.Comparable);
            var settle = same ? MinimumSettle : SettleTime(track.LongestGap);
            if (time - track.LastChange < settle || track.Baseline is not { } baseline ||
                Differing(baseline, Signature(sample, track)) > 0)
            {
                continue;
            }
            track.Settled = true;
            var resumed = track.Resumed;
            var byInput = !resumed && ByInput(track, track.TransitionStart);
            track.EndRun(byInput || ByInput(track, track.RunStart));
            track.Resumed = false;
            if (byInput)
            {
                // The input moved the area, as a list scroll or TalkBack's focus outline crossing it does: no slide is taken,
                // and the next change is judged from where the input left it.
                track.Reference = baseline.ToArray();
                continue;
            }
            if (track.Reference is { } reference && Same(reference, baseline, track.Comparable))
            {
                // Back to the area as input left it after a small change: not a slide change.
                continue;
            }
            if (!same && _covered?.Invoke(track.Region) == true)
            {
                // Other content covers the area by the tree, as a sheet that slid over it does: the picture is that content,
                // not a slide. The next change is judged from here, so the area coming back to its slide is no slide change.
                track.Covered++;
                track.Reference = baseline.ToArray();
                continue;
            }
            track.Reference = null;
            if (!same)
            {
                track.LongestSettle = Math.Max(track.LongestSettle, settle);
            }
            var slide = track.Signatures.FindIndex(earlier => Same(earlier, baseline, track.Comparable));
            if (slide < 0)
            {
                if (track.Signatures.Count >= SlideLimit)
                {
                    track.Unkept++;
                    continue;
                }
                slide = track.Signatures.Count;
                // A copy, as the baseline takes in small changes from then on.
                track.Signatures.Add(baseline.ToArray());
                track.Pictures.Add(AndroidInvestigationPictures.Pixels(frame, track.Region));
            }
            if (track.Captures.Count > 0 && track.Captures[^1].Slide == slide)
            {
                // The same slide after a small change in its area is not a slide change.
                continue;
            }
            if (track.Captures.Count >= CaptureLimit)
            {
                continue;
            }
            var seenBefore = track.Captures.Any(capture => capture.Slide == slide);
            track.Captures.Add(new(track.TransitionStart, time, slide, resumed ? 0 : (track.LastChange - track.TransitionStart) / 1e9)
                { Resumed = resumed });
            if (seenBefore && track.ClosedAt is null && !resumed && !AfterInput(track.TransitionStart))
            {
                track.ClosedAt = track.Captures.Count - 1;
            }
        }
    }

    /// <summary>The item's pixels in the motion sample: 16 for each tile, in tile order, with the points left out as black.</summary>
    private static byte[] Signature(AndroidPreviewSample sample, Track track)
    {
        var signature = Signature(sample, track.Tiles);
        if (track.Ignored is { } ignored)
        {
            for (var point = 0; point < ignored.Length; point++)
            {
                if (ignored[point])
                {
                    signature.AsSpan(point * 3, 3).Clear();
                }
            }
        }
        return signature;
    }

    /// <summary>
    /// The picture points of <paramref name="tiles"/>, 16 for each in tile order, in pictures of <paramref name="width"/>
    /// by <paramref name="height"/>, that lie inside any of <paramref name="boxes"/>.
    /// </summary>
    internal static bool[] Ignored(int[] tiles, int width, int height, IReadOnlyList<AndroidNodeBounds> boxes)
    {
        const int columns = AndroidPreviewSample.Columns, across = AndroidPreviewSample.Across, down = AndroidPreviewSample.Down;
        var ignored = new bool[tiles.Length * Side * Side];
        var at = 0;
        foreach (var tile in tiles)
        {
            int row = tile / columns, col = tile % columns;
            for (var y = 0; y < Side; y++)
            {
                var py = (2 * (row * Side + y) + 1) * height / (2 * down);
                for (var x = 0; x < Side; x++)
                {
                    var px = (2 * (col * Side + x) + 1) * width / (2 * across);
                    ignored[at++] = boxes.Any(box => px >= box.Left && px < box.Right && py >= box.Top && py < box.Bottom);
                }
            }
        }
        return ignored;
    }

    /// <summary>Takes into <paramref name="baseline"/> the tiles of <paramref name="signature"/> that differ clearly.</summary>
    private static void Absorb(byte[] baseline, byte[] signature)
    {
        const int size = Side * Side * 3;
        for (var tile = 0; tile < baseline.Length / size; tile++)
        {
            if (TileDiffers(baseline, signature, tile))
            {
                signature.AsSpan(tile * size, size).CopyTo(baseline.AsSpan(tile * size));
            }
        }
    }

    private static bool TileDiffers(byte[] a, byte[] b, int tile)
    {
        var changed = 0;
        for (var pixel = 0; pixel < Side * Side; pixel++)
        {
            var i = (tile * Side * Side + pixel) * 3;
            if (Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) >= 60)
            {
                changed++;
            }
        }
        return changed >= 2;
    }

    private static byte[] Signature(AndroidPreviewSample sample, int[] tiles)
    {
        const int columns = AndroidPreviewSample.Columns, across = AndroidPreviewSample.Across;
        var signature = new byte[tiles.Length * Side * Side * 3];
        var at = 0;
        foreach (var tile in tiles)
        {
            int row = tile / columns, col = tile % columns;
            for (var y = 0; y < Side; y++)
            {
                var i = ((row * Side + y) * across + col * Side) * 3;
                sample.Rgb.AsSpan(i, Side * 3).CopyTo(signature.AsSpan(at));
                at += Side * 3;
            }
        }
        return signature;
    }

    /// <summary>Tiles in which at least 2 of the 16 pixels differ clearly, as the preview's motion rule counts a change.</summary>
    internal static int Differing(byte[] a, byte[] b)
    {
        var differing = 0;
        for (var tile = 0; tile < a.Length / (Side * Side * 3); tile++)
        {
            differing += TileDiffers(a, b, tile) ? 1 : 0;
        }
        return differing;
    }

    /// <summary>
    /// Tiles repainted: tiles in which at least 2 of the 16 pixels differ clearly and the pixels that differ are not all on
    /// one row or one column of the tile's pixels. A focus outline, keyboard focus ring or selection frame is a thin line,
    /// so where it crosses a tile it changes the pixels of at most one row or column; a slide change repaints the tile.
    /// A wide outline round a node as wide as the area, as TalkBack draws, can cross half the area's tiles, so counting
    /// those tiles as changed would take the outlined slide for a new one.
    /// </summary>
    internal static int Repainted(byte[] a, byte[] b)
    {
        var repainted = 0;
        for (var tile = 0; tile < a.Length / (Side * Side * 3); tile++)
        {
            int changed = 0, rows = 0, columns = 0;
            for (var pixel = 0; pixel < Side * Side; pixel++)
            {
                var i = (tile * Side * Side + pixel) * 3;
                if (Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) >= 60)
                {
                    changed++;
                    rows |= 1 << (pixel / Side);
                    columns |= 1 << (pixel % Side);
                }
            }
            repainted += changed >= 2 && !IsPowerOfTwo(rows) && !IsPowerOfTwo(columns) ? 1 : 0;
        }
        return repainted;

        static bool IsPowerOfTwo(int bits) => (bits & (bits - 1)) == 0;
    }

    /// <summary>
    /// Two slides look the same unless most of the area's <paramref name="tiles"/> that can change are repainted: a slide
    /// change repaints most of the area, while a focus outline, a pressed button or a focus tint changes only part of it
    /// or only thin lines across it.
    /// </summary>
    internal static bool Same(byte[] a, byte[] b, int tiles) => Repainted(a, b) * 2 <= tiles;
}
