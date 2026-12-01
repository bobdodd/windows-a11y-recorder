using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>One slide change of a followed item: when its transition started, when it settled and the slide it showed.</summary>
internal sealed record AndroidSlideCapture(long TransitionStart, long Settled, int Slide, double TransitionSeconds);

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
    /// <summary>The longest settle time used, in seconds.</summary>
    public double LongestSettle { get; init; }
    /// <summary>The capture at which a slide seen before was shown again, closing the cycle, or null.</summary>
    public int? ClosedAt { get; init; }

    public int Kept => Pictures.Count;

    /// <summary>The slide changes: captures whose slide differs from the one before.</summary>
    public IReadOnlyList<AndroidSlideCapture> Changes => Captures.Where((capture, index) => index > 0).ToArray();
}

/// <summary>
/// Follows the quiet watch's moving items in every picture the phone sends, for the stage 1 extension
/// (android-screen-understanding-plan.md, slide shows). A change in an item's area starts a transition; the slide is
/// taken once the area has stayed still for its settle time: at least 1 second, or twice the longest gap between
/// changes during the transition, up to 3 seconds. Each slide is compared, by a small picture signature, with the
/// slides seen before it; a slide that looks like an earlier one, other than the one just before it, closes the cycle.
/// Not thread-safe: <see cref="AndroidLivePreview"/> calls it under its lock.
/// </summary>
internal sealed class AndroidSlideTracker
{
    internal const long MinimumSettle = 1_000_000_000;
    internal const long MaximumSettle = 3_000_000_000;
    internal const long ContinuousLimit = 10_000_000_000;
    internal const int SlideLimit = 12;
    private const int CaptureLimit = 200;
    private const int Tiles = AndroidPreviewSample.Columns * AndroidPreviewSample.Rows;
    private const int Side = AndroidPreviewSample.Side;

    private sealed class Track(int item, int[] tiles, AndroidNodeBounds region, long registered, long lastChange)
    {
        public int Item { get; } = item;
        public int[] Tiles { get; } = tiles;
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
        public int? ClosedAt { get; set; }
        public List<byte[]> Signatures { get; } = [];
        public List<AndroidLivePreviewFrame?> Pictures { get; } = [];
        public List<AndroidSlideCapture> Captures { get; } = [];
    }

    private readonly List<Track> _tracks = [];
    private bool _lost;

    /// <summary>
    /// Starts following <paramref name="items"/>, each by the motion tiles of its area, in pictures of
    /// <paramref name="width"/> by <paramref name="height"/>, from <paramref name="frame"/> on.
    /// </summary>
    public AndroidSlideTracker(int width, int height, AndroidLivePreviewFrame frame,
        IEnumerable<(int Item, int[] Tiles, long LastChange)> items)
    {
        Width = width;
        Height = height;
        var now = frame.ShownPhoneNanoseconds ?? 0;
        foreach (var (item, tiles, lastChange) in items.Where(entry => entry.Tiles.Length > 0))
        {
            var region = tiles.Select(tile => AndroidQuietWatch.TileBounds(tile, width, height))
                .Aggregate((a, b) => new(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom)));
            _tracks.Add(new(item, tiles, region, now, Math.Min(lastChange, now)));
        }
        if (AndroidPreviewSample.Read(frame) is { } sample)
        {
            foreach (var track in _tracks)
            {
                track.Baseline = Signature(sample, track.Tiles);
            }
            Settle(frame, sample, now);
        }
    }

    public int Width { get; }
    public int Height { get; }

    /// <summary>A new picture from the phone at <paramref name="time"/>.</summary>
    public void Frame(AndroidLivePreviewFrame frame, long time)
    {
        if (_lost || _tracks.Count == 0)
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
            var signature = Signature(sample, track.Tiles);
            if (track.Baseline is null)
            {
                track.Baseline = signature;
                continue;
            }
            if (Differing(track.Baseline, signature) == 0)
            {
                continue;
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
        if (_lost || _tracks.Count == 0 || frame.Width != Width || frame.Height != Height ||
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

    public IReadOnlyList<AndroidSlideTrackState> States() => _tracks.Select(track => new AndroidSlideTrackState(track.Item,
        track.Region, track.Registered, track.Pictures.ToArray(), track.Captures.ToArray())
    {
        LastChange = track.LastChange,
        LastSeen = track.LastSeen,
        InTransition = !track.Settled,
        Continuous = track.Continuous,
        Lost = _lost,
        Unkept = track.Unkept,
        LongestSettle = track.LongestSettle / 1e9,
        ClosedAt = track.ClosedAt
    }).ToArray();

    /// <summary>The time an area must stay still before its slide is taken, for a transition with this longest gap.</summary>
    internal static long SettleTime(long longestGap) => Math.Clamp(2 * longestGap, MinimumSettle, MaximumSettle);

    private void Settle(AndroidLivePreviewFrame frame, AndroidPreviewSample sample, long time)
    {
        foreach (var track in _tracks.Where(track => !track.Settled))
        {
            var settle = SettleTime(track.LongestGap);
            if (time - track.LastChange < settle || track.Baseline is not { } baseline ||
                Differing(baseline, Signature(sample, track.Tiles)) > 0)
            {
                continue;
            }
            track.Settled = true;
            track.LongestSettle = Math.Max(track.LongestSettle, settle);
            var slide = track.Signatures.FindIndex(earlier => Same(earlier, baseline, track.Tiles.Length));
            if (slide < 0)
            {
                if (track.Signatures.Count >= SlideLimit)
                {
                    track.Unkept++;
                    continue;
                }
                slide = track.Signatures.Count;
                track.Signatures.Add(baseline);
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
            track.Captures.Add(new(track.TransitionStart, time, slide, (track.LastChange - track.TransitionStart) / 1e9));
            if (seenBefore && track.ClosedAt is null)
            {
                track.ClosedAt = track.Captures.Count - 1;
            }
        }
    }

    /// <summary>The item's pixels in the motion sample: 16 for each tile, in tile order.</summary>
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
            var changed = 0;
            for (var pixel = 0; pixel < Side * Side; pixel++)
            {
                var i = (tile * Side * Side + pixel) * 3;
                if (Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) >= 60)
                {
                    changed++;
                }
            }
            differing += changed >= 2 ? 1 : 0;
        }
        return differing;
    }

    /// <summary>Two slides look the same when at most a tenth of the area's tiles differ.</summary>
    internal static bool Same(byte[] a, byte[] b, int tiles) => Differing(a, b) * 10 <= tiles;
}
