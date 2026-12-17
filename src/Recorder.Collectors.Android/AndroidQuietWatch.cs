using System.Diagnostics;
using Recorder.Contracts;
using NodeKey = Recorder.Collectors.Android.AndroidTalkBackExploration.NodeKey;

namespace Recorder.Collectors.Android;

public enum AndroidSelfChangeKind
{
    /// <summary>A node whose text, description or state description changed.</summary>
    Text,
    /// <summary>A region of the picture that changed with no node's text changing there.</summary>
    Picture
}

/// <summary>
/// Something on the screen under test that changed with no input from the recorder, first seen by the quiet watch.
/// Each sentence states its evidence: a declaration of the app, an observation, or inference.
/// </summary>
public sealed record AndroidSelfChange(AndroidSelfChangeKind Kind, AndroidNodeBounds Bounds, int WatchChanges)
{
    /// <summary>The node's latest text, description or state description; null for a picture region.</summary>
    public string? Label { get; init; }
    public string? ClassName { get; init; }
    /// <summary>The values seen in order, starting with the value on the starting screen when it is known.</summary>
    public IReadOnlyList<string> Values { get; init; } = [];
    /// <summary>Changes seen after the watch, while testing went on.</summary>
    public int LaterChanges { get; init; }
    /// <summary>The middle gap between changes, in seconds, when at least two were seen.</summary>
    public double? PeriodSeconds { get; init; }
    /// <summary>True when most of the item's area changed in the picture at once, as a carousel's slide does.</summary>
    public bool Moving { get; init; }
    /// <summary>Android's live region setting: 0 none, 1 polite, 2 assertive; null for a picture region.</summary>
    public int? LiveRegion { get; init; }
    public string Declaration { get; init; } = "";
    public string Speech { get; init; } = "";
    public string AnnouncementEvent { get; init; } = "";
    /// <summary>Why the item is listed for review, or null.</summary>
    public string? Review { get; init; }

    /// <summary>
    /// Why the item is listed for review now: as moving content when it is listed and was followed as a slide show but is
    /// not named one (<see cref="AndroidSlideShowReport.Named"/>), as the model's judgement can come after the watch;
    /// otherwise <see cref="Review"/>.
    /// </summary>
    public string? ReviewFor => SlideShow is { Named: false } && Review is not null ? AndroidSlideShowReport.MovingReview : Review;
    /// <summary>A sentence on the item stopping after a tap, as timing, not proof of cause.</summary>
    public string? Stopped { get; init; }
    /// <summary>A sentence naming a proposed control that may pause the item, as inference.</summary>
    public string? PauseControl { get; init; }
    /// <summary>What following a moving item's slides found, or null when it was not followed.</summary>
    public AndroidSlideShowReport? SlideShow { get; init; }

    /// <summary>The item's name for the report: the text it was last read as, or where a picture region is.</summary>
    public string Name => Label is { Length: > 0 } label ? $"Text last read as \"{label}\"" :
        $"Picture region at {Bounds.Left},{Bounds.Top} to {Bounds.Right},{Bounds.Bottom}";
}

public sealed record AndroidQuietWatchReport(double Seconds, IReadOnlyList<AndroidSelfChange> Items, string Summary)
{
    /// <summary>Toasts the app showed during the watch, by Android's notification event.</summary>
    public IReadOnlyList<string> Toasts { get; init; } = [];
    /// <summary>Announcement events from the app during the watch, by their text.</summary>
    public IReadOnlyList<string> Announcements { get; init; } = [];
    /// <summary>
    /// One area for each moving thing on the screen: items whose changed picture tiles touch and that changed at the
    /// same moments are one moving content, as a pager's page text and the picture round it are, so the area joins
    /// them. The screen is matched again with what changes inside these areas left out.
    /// </summary>
    public IReadOnlyList<AndroidNodeBounds> MovingAreas { get; init; } = [];
    /// <summary>
    /// The screen whose quiet watch this screen took instead of watching again, as a slide takes its parent's; null when
    /// the screen was watched itself.
    /// </summary>
    public string? InheritedFrom { get; init; }
}

/// <summary>A window that came to the front while no activating input was in flight.</summary>
public sealed record AndroidWindowAppearance(double SinceArrival, double? SinceInput, string? LastInput, string Pass, string What)
{
    public string Sentence => $"{What} appeared without input about {Seconds(SinceArrival)} after the recorder arrived on the screen" +
        (SinceInput is { } input ? $" and {Seconds(input)} after its last input ({LastInput ?? "an input"})" : ", before any input") + ".";

    /// <summary>The timing alone, for the navigation section.</summary>
    public string Timing => $"about {Seconds(SinceArrival)} after the recorder arrived" +
        (SinceInput is { } input ? $" and {Seconds(input)} after its last input" : ", before any input") + $", during {Pass}";

    public static string Seconds(double value) => value < 10 ? $"{value:0.0} s" : $"{Math.Round(value):0} s";
}

/// <summary>
/// The quiet watch's evidence for one screen: the nodes whose text changed by themselves, by Android's content change
/// events in the app window and by the starting and later trees, and the picture regions that changed with no such
/// node. After the watch it goes on following the same nodes and regions, so their changes are never credited to an
/// input, and a region keeps its place out of the picture check while it goes on changing at the period seen.
/// </summary>
internal sealed class AndroidQuietWatch
{
    private const int Tiles = AndroidPreviewSample.Columns * AndroidPreviewSample.Rows;
    private const long Cluster = 500_000_000;

    internal sealed class Item(AndroidSelfChangeKind kind, AndroidNodeBounds bounds)
    {
        public AndroidSelfChangeKind Kind { get; } = kind;
        public AndroidNodeBounds Bounds { get; set; } = bounds;
        public NodeKey? Place { get; init; }
        public string? ClassName { get; set; }
        public int? LiveRegion { get; set; }
        public bool TreeOnly { get; init; }
        /// <summary>Text changes by event: phone time, event index, event time and the new value.</summary>
        public List<(long Time, long Event, long EventMilliseconds, string Value)> Changes { get; } = [];
        public List<string> Values { get; } = [];
        public bool[] Area { get; } = new bool[Tiles];
        public Dictionary<int, List<long>> TileTimes { get; } = [];
        public long LastChange { get; set; }
        /// <summary>
        /// The item's value in each tree read after the start: the tree's phone start time, the value, and whether its
        /// node was found once among the visible nodes. Its text when no change event was sent comes from these.
        /// </summary>
        public List<(long Time, string? Value, bool Found)> TreeReads { get; } = [];
        public int WatchChanges { get; set; }
        public bool Moving { get; set; }

        public IEnumerable<long> PictureTimes => Clusters(TileTimes.Values.SelectMany(times => times));

        public IReadOnlyList<long> Times => Kind == AndroidSelfChangeKind.Text && Changes.Count > 0 ?
            Changes.Select(change => change.Time).ToArray() : PictureTimes.ToArray();

        public void Note(string value)
        {
            if (Values.Count == 0 || Values[^1] != value)
            {
                Values.Add(value);
            }
        }
    }

    private long _eventSeen;
    private long _pictureSeen;
    private long _treeSeen = -1;
    private (int Width, int Height)? _picture;
    private readonly List<(long From, long? Until)> _away = [];

    /// <summary>The fewest picture tiles inside an item's bounds, with points to compare, for its slides to be followed.</summary>
    internal const int MinimumSlideTiles = 4;

    /// <summary>Moving items not followed for slides, by item index, with the reason for the report.</summary>
    public Dictionary<int, string> Unfollowed { get; } = [];

    /// <summary>
    /// Picture tiles that changed during the watch outside every node of this window, where a window behind this one
    /// is listed or this window with the windows above it does not cover the display, as a dialog's transparent edge
    /// shows the screen below: left out, as that screen's content.
    /// </summary>
    public int BehindTiles { get; private set; }

    private readonly bool[] _behind = new bool[Tiles];

    private readonly bool[] _scrollbar = new bool[Tiles];

    /// <summary>
    /// The strips along scrolling lists' edges that changed during the watch only as a scrollbar does (see
    /// <see cref="ScrollbarStrip"/>): not items, but left out of picture comparisons as moving items are.
    /// </summary>
    public List<AndroidNodeBounds> Scrollbars { get; } = [];

    /// <summary>The bounds of the tiles in <see cref="BehindTiles"/>, left out of picture comparisons as moving items are.</summary>
    public AndroidNodeBounds? BehindBounds { get; private set; }

    /// <summary>
    /// The strips of this window round its nodes, other than its root and others as large as the window, when a window
    /// behind it is listed or it does not cover the display with the windows above it: a dialog's transparent edge,
    /// which shows the screen below whether or not that screen changed during the watch. Left out of picture comparisons
    /// as <see cref="BehindBounds"/> is.
    /// </summary>
    public IReadOnlyList<AndroidNodeBounds> Margins { get; private set; } = [];

    private AndroidQuietWatch(TimeSpan length, AndroidInteractionSnapshot start, long startPhone, long endPhone)
    {
        Length = length;
        Start = start;
        StartPhone = startPhone;
        EndPhone = endPhone;
    }

    public TimeSpan Length { get; }
    public AndroidInteractionSnapshot Start { get; }
    public long StartPhone { get; }
    public long EndPhone { get; }
    public List<Item> Items { get; } = [];
    public HashSet<NodeKey> Places { get; } = [];
    public List<(long Time, string Text)> Toasts { get; } = [];
    public List<(long Time, string Text)> Announcements { get; } = [];
    public bool EventsComplete { get; private set; } = true;
    /// <summary>Taps on controls whose label suggests they pause moving content, with what followed.</summary>
    public List<AndroidPauseCheck> PauseChecks { get; } = [];

    /// <summary>
    /// The moving items to follow for slide shows in pictures of <paramref name="width"/> by <paramref name="height"/>:
    /// each by the tiles of its area whose centre is inside its bounds, so a neighbouring control's label is left out,
    /// or by all its area's tiles when none is. Each item also gets the picture points to leave out: those on or near a
    /// node of <paramref name="nodes"/> beside it, one whose centre is outside the item and that does not hold the item's
    /// centre, so a neighbouring control's press, focus tint or TalkBack focus outline is not taken for a slide change.
    /// </summary>
    internal IReadOnlyList<(int Item, int[] Tiles, long LastChange, bool[]? Ignored)> SlideItems(int width, int height,
        IEnumerable<AndroidNodeBounds>? nodes = null)
    {
        var items = new List<(int, int[], long, bool[]?)>();
        var others = nodes?.ToArray() ?? [];
        var margin = Math.Max(4, Math.Min(width, height) / 100);
        for (var index = 0; index < Items.Count; index++)
        {
            var item = Items[index];
            if (!item.Moving)
            {
                continue;
            }
            var area = Enumerable.Range(0, Tiles).Where(tile => item.Area[tile]).ToArray();
            var tiles = area.Where(tile => TileBounds(tile, width, height) is var box &&
                Within(item.Bounds, (box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2)).ToArray();
            var (cx, cy) = ((item.Bounds.Left + item.Bounds.Right) / 2, (item.Bounds.Top + item.Bounds.Bottom) / 2);
            var beside = others.Where(node => node.Right > node.Left && node.Bottom > node.Top &&
                !Within(item.Bounds, (node.Left + node.Right) / 2, (node.Top + node.Bottom) / 2) && !Within(node, cx, cy))
                .Select(node => new AndroidNodeBounds(node.Left - margin, node.Top - margin, node.Right + margin, node.Bottom + margin))
                .ToArray();
            var ignored = beside.Length == 0 || tiles.Length == 0 ? null : AndroidSlideTracker.Ignored(tiles, width, height, beside);
            var comparable = ignored is null ? tiles.Length : Enumerable.Range(0, tiles.Length)
                .Count(tile => Enumerable.Range(0, 16).Count(point => !ignored[tile * 16 + point]) >= 2);
            if (comparable < MinimumSlideTiles)
            {
                // A thin strip, such as the edge of a sliding page caught mid-slide, cannot show one slide from another:
                // its few points may never change, which would read as a slide show that stopped.
                Unfollowed[index] = $"Its slides were not followed: {(comparable == 1 ? "1 picture tile" : $"{comparable} picture tiles")} " +
                    $"inside its bounds, {item.Bounds.Right - item.Bounds.Left} by {item.Bounds.Bottom - item.Bounds.Top} px, could be compared, " +
                    $"fewer than the {MinimumSlideTiles} needed to tell one slide from another (observation from the picture's tiles). " +
                    "Whether it stops, and what each slide shows, is not known from it.";
                continue;
            }
            items.Add((index, tiles, item.LastChange, ignored));
        }
        return items;
    }

    /// <summary>The areas left out of picture comparisons, live or not.</summary>
    public IReadOnlyList<AndroidNodeBounds> Areas => Items.Select(PictureArea).Concat(Behind()).ToArray();

    /// <summary>
    /// The picture an item changes: its bounds and the picture tiles it changed in. A changing node's tiles are its
    /// own, so a pager's page text, a strip across rows of tiles, has the page picture round it in those tiles too.
    /// </summary>
    private AndroidNodeBounds PictureArea(Item item) => _picture is not { } picture || item.TileTimes.Count == 0 ? item.Bounds :
        Join(item.TileTimes.Keys.Select(tile => TileBounds(tile, picture.Width, picture.Height)).Append(item.Bounds));

    private IEnumerable<AndroidNodeBounds> Behind() => (BehindBounds is { } bounds ? [bounds] : Array.Empty<AndroidNodeBounds>()).Concat(Margins)
        .Concat(Scrollbars);

    /// <summary>The areas of items still changing at the period the watch saw, at phone time <paramref name="now"/>.</summary>
    public IReadOnlyList<AndroidNodeBounds> LiveAreas(long now) => Items
        .Where(item => now - item.LastChange <= Hold(item)).Select(PictureArea).Concat(Behind()).ToArray();

    public bool[] AllTiles()
    {
        var tiles = (bool[])_behind.Clone();
        for (var tile = 0; tile < Tiles; tile++)
        {
            tiles[tile] |= _scrollbar[tile];
        }
        foreach (var item in Items)
        {
            for (var tile = 0; tile < Tiles; tile++)
            {
                tiles[tile] |= item.Area[tile];
            }
        }
        return tiles;
    }

    private long Hold(Item item) => Math.Max(Length.Ticks * 100, 2 * (long)((Period(item.Times) ?? 0) * 1e9));

    internal static NodeKey PlaceOf(AndroidAccessibilityNode node) => NodeKey.Of(node) with { Text = null, Description = null };

    internal static string? Value(AndroidAccessibilityNode? node, int types = 0) => node is null || node.Password ? null :
        (types & 0x2) != 0 ? node.Text :
        (types & 0x4) != 0 ? node.ContentDescription :
        (types & 0x40) != 0 ? node.StateDescription :
        node.Text ?? node.ContentDescription ?? node.StateDescription;

    private static string Joined(AndroidTreeNode node) => string.Join(" | ", node.Text, node.ContentDescription, node.StateDescription);

    /// <summary>
    /// Builds the watch from the starting snapshot, the snapshot at the end of the watch, the changes Android reported
    /// after the start and the picture tiles' change times. <paramref name="scrolls"/> are Android's scroll events kept,
    /// from before the watch too, for telling a list's scrollbar from content that changes by itself (see
    /// <see cref="ScrollbarStrip"/>).
    /// </summary>
    internal static AndroidQuietWatch Build(TimeSpan length, AndroidInteractionSnapshot start, AndroidInteractionSnapshot end,
        (AndroidAccessibilityEvent[] Events, bool Complete) changes, (int Width, int Height, long[][] Times)? tiles,
        IReadOnlyList<AndroidAccessibilityEvent>? scrolls = null)
    {
        var startPhone = start.Frame?.PhoneNanoseconds ?? 0;
        var endPhone = Math.Max(startPhone, end.Frame?.PhoneNanoseconds ?? startPhone);
        var watch = new AndroidQuietWatch(length, start, startPhone, endPhone)
        {
            _eventSeen = start.EventIndex,
            _pictureSeen = endPhone,
            EventsComplete = changes.Complete
        };
        var window = start.App.Window;
        var startNodes = Unique(start.App.Items?.Nodes ?? []);
        var endNodes = Unique(end.App.Items?.Nodes ?? []);
        var byPlace = new Dictionary<NodeKey, Item>();

        foreach (var entry in changes.Events)
        {
            watch._eventSeen = Math.Max(watch._eventSeen, entry.Index);
            if (watch.Other(entry))
            {
                continue;
            }
            if (!Mine(entry, start) || entry.Source is not { } source || Value(source, entry.ContentChangeTypes) is not { } value)
            {
                continue;
            }
            var place = PlaceOf(source);
            if (!byPlace.TryGetValue(place, out var item))
            {
                item = new Item(AndroidSelfChangeKind.Text, Clip(source.Bounds, window.Bounds))
                {
                    Place = place,
                    ClassName = source.ClassName,
                    LiveRegion = source.LiveRegion
                };
                if (startNodes.TryGetValue(place, out var before) && Value(before, entry.ContentChangeTypes) is { } first)
                {
                    item.Note(first);
                }
                byPlace[place] = item;
            }
            item.LiveRegion = Math.Max(item.LiveRegion ?? 0, source.LiveRegion);
            if (item.Values.Count == 0 || item.Values[^1] != value)
            {
                item.Note(value);
                item.Changes.Add((entry.ReceivedPhoneNanoseconds, entry.Index, entry.EventTimeMilliseconds, value));
            }
        }
        foreach (var (place, node) in startNodes)
        {
            if (!byPlace.ContainsKey(place) && endNodes.TryGetValue(place, out var later) && !node.Password &&
                Joined(node) != Joined(later) && Value(later) is { } now)
            {
                var item = new Item(AndroidSelfChangeKind.Text, Clip(later.Bounds, window.Bounds))
                {
                    Place = place,
                    ClassName = later.ClassName,
                    LiveRegion = later.LiveRegion,
                    TreeOnly = true
                };
                if (Value(node) is { } first)
                {
                    item.Note(first);
                }
                item.Note(now);
                byPlace[place] = item;
            }
        }
        foreach (var item in byPlace.Values.Where(item => item.Changes.Count > 0 || item.TreeOnly))
        {
            item.WatchChanges = item.TreeOnly ? 1 : item.Changes.Count;
            item.LastChange = item.TreeOnly ? endPhone : item.Changes[^1].Time;
            watch.Items.Add(item);
            watch.Places.Add(item.Place!);
        }
        // The starting and ending trees are reads too; their values are already in the items.
        watch.NoteTree(start.App.Items, note: false);
        watch.NoteTree(end.App.Items, note: false);
        // The window's own nodes, other than its root and others as large as the window, and the windows behind it.
        var drawn = start.App.Items?.Nodes.Concat(end.App.Items?.Nodes ?? []).Where(node => node.VisibleToUser &&
            !(node.Bounds.Left <= window.Bounds.Left && node.Bounds.Top <= window.Bounds.Top &&
              node.Bounds.Right >= window.Bounds.Right && node.Bounds.Bottom >= window.Bounds.Bottom))
            .Select(node => node.Bounds).ToArray() ?? [];
        var behind = start.Tree.Windows.Concat(end.Tree.Windows).Where(entry => entry.Window.DisplayId == window.DisplayId &&
            entry.Window.Id != window.Id && entry.Window.Layer < window.Layer).Select(entry => entry.Window.Bounds).ToArray();

        if (tiles is { } picture && picture.Width > 0 && picture.Height > 0)
        {
            watch._picture = (picture.Width, picture.Height);
            // Android lists only the windows above a modal window, not the screen beneath it, yet a window that with the
            // windows above it does not cover the display leaves that screen showing round it and through its
            // transparent parts: the screen beneath is there whether or not a window for it is listed.
            var above = start.Tree.Windows.Concat(end.Tree.Windows).Where(entry => entry.Window.DisplayId == window.DisplayId &&
                entry.Window.Id != window.Id && entry.Window.Layer > window.Layer).Select(entry => entry.Window.Bounds).ToArray();
            var uncovered = Enumerable.Range(0, Tiles).Select(tile => TileBounds(tile, picture.Width, picture.Height))
                .Select(box => ((box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2))
                .Any(point => !Within(window.Bounds, point.Item1, point.Item2) &&
                    !above.Any(area => Within(area, point.Item1, point.Item2)));
            if (uncovered || behind.Length > 0)
            {
                watch.Margins = EdgeStrips(window.Bounds, drawn);
            }
            foreach (var item in watch.Items)
            {
                new AndroidPictureExclusion(item.Bounds).Mark(item.Area, picture.Width, picture.Height);
            }
            var unassigned = new bool[Tiles];
            var times = new List<long>[Tiles];
            for (var tile = 0; tile < Tiles; tile++)
            {
                var seen = picture.Times[tile].Where(time => time > startPhone && time <= endPhone).ToList();
                if (seen.Count == 0)
                {
                    continue;
                }
                var box = TileBounds(tile, picture.Width, picture.Height);
                var (x, y) = ((box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2);
                if (!Within(window.Bounds, x, y) || start.Occluders.Concat(end.Occluders).Any(area => Within(area, x, y)))
                {
                    continue;
                }
                // A tile that a changing node overlaps is that node's, as text that grows into the next tile row is.
                var owner = watch.Items.Where(item => Overlap(item.Bounds, box) > 0)
                    .OrderByDescending(item => Overlap(item.Bounds, box))
                    .ThenBy(item => (long)(item.Bounds.Right - item.Bounds.Left) * (item.Bounds.Bottom - item.Bounds.Top))
                    .FirstOrDefault();
                if (owner is not null)
                {
                    owner.TileTimes[tile] = seen;
                }
                else if ((uncovered || behind.Any(area => Within(area, x, y))) && !drawn.Any(node => Within(node, x, y)))
                {
                    // Not drawn by this window: the screen below, seen through its transparent edge.
                    watch.BehindTiles++;
                    watch._behind[tile] = true;
                    watch.BehindBounds = watch.BehindBounds is { } so
                        ? new(Math.Min(so.Left, box.Left), Math.Min(so.Top, box.Top), Math.Max(so.Right, box.Right), Math.Max(so.Bottom, box.Bottom))
                        : box;
                }
                else
                {
                    unassigned[tile] = true;
                    times[tile] = seen;
                }
            }
            var containers = AndroidScrollContainers.Find(start.App.Items?.Nodes ?? []);
            foreach (var region in Regions(unassigned))
            {
                if (ScrollbarStrip(region, picture, containers, scrolls ?? [], startPhone, endPhone) is { } strip)
                {
                    // A list's scrollbar showing and fading after the list scrolled or changed: left out of the picture
                    // check, as it shows again whenever the list moves, but not a change of the screen's own.
                    foreach (var tile in strip)
                    {
                        watch._scrollbar[tile] = true;
                    }
                    watch.Scrollbars.Add(Join(strip.Select(tile => TileBounds(tile, picture.Width, picture.Height))));
                    continue;
                }
                var bounds = region.Select(tile => TileBounds(tile, picture.Width, picture.Height))
                    .Aggregate((a, b) => new(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom)));
                var item = new Item(AndroidSelfChangeKind.Picture, Clip(bounds, window.Bounds)) { Moving = true };
                foreach (var tile in region)
                {
                    item.Area[tile] = true;
                    item.TileTimes[tile] = times[tile];
                }
                item.WatchChanges = item.PictureTimes.Count();
                item.LastChange = item.PictureTimes.Max();
                watch.Items.Add(item);
            }
            foreach (var item in watch.Items.Where(item => item.Kind == AndroidSelfChangeKind.Text))
            {
                item.Moving = Moves(item);
                if (item.TileTimes.Count > 0)
                {
                    item.LastChange = Math.Max(item.LastChange, item.TileTimes.Values.SelectMany(seen => seen).Max());
                }
            }
        }
        return watch;
    }

    /// <summary>
    /// Follows the watched nodes and regions after the watch: their text changes by Android's events, and their picture
    /// by the tiles' change times, through phone time <paramref name="until"/>. Toasts and announcements are kept too. A
    /// tile change that came with one of <paramref name="moves"/> after one of <paramref name="inputs"/> is not kept (see
    /// <see cref="AndroidSlideTracker.Caused"/>).
    /// </summary>
    public void Refresh((AndroidAccessibilityEvent[] Events, bool Complete) changes, (int Width, int Height, long[][] Times)? tiles, long until,
        IReadOnlyList<(long Time, AndroidNodeBounds Area)>? moves = null, IReadOnlyList<long>? inputs = null)
    {
        EventsComplete &= changes.Complete;
        foreach (var entry in changes.Events.Where(entry => entry.Index > _eventSeen))
        {
            _eventSeen = entry.Index;
            if (Other(entry) || !Mine(entry, Start) || entry.Source is not { } source ||
                Value(source, entry.ContentChangeTypes) is not { } value)
            {
                continue;
            }
            var place = PlaceOf(source);
            if (Items.FirstOrDefault(item => item.Place == place) is { } item && (item.Values.Count == 0 || item.Values[^1] != value))
            {
                item.Note(value);
                item.Changes.Add((entry.ReceivedPhoneNanoseconds, entry.Index, entry.EventTimeMilliseconds, value));
                item.LastChange = Math.Max(item.LastChange, entry.ReceivedPhoneNanoseconds);
            }
        }
        if (tiles is { } picture && until > _pictureSeen)
        {
            foreach (var item in Items)
            {
                for (var tile = 0; tile < Tiles; tile++)
                {
                    if (!item.Area[tile])
                    {
                        continue;
                    }
                    // A change that came with a move caused by input over the tile, such as the list scrolling under it or
                    // TalkBack's focus outline crossing it, is the input's, not one of the item's own changes.
                    var box = TileBounds(tile, picture.Width, picture.Height);
                    var seen = picture.Times[tile].Where(time => time > _pictureSeen && time <= until && !Away(time) &&
                        !(moves is not null && inputs is not null && AndroidSlideTracker.Caused(time, box, moves, inputs))).ToArray();
                    if (seen.Length == 0)
                    {
                        continue;
                    }
                    if (!item.TileTimes.TryGetValue(tile, out var list))
                    {
                        item.TileTimes[tile] = list = [];
                    }
                    list.AddRange(seen);
                    item.LastChange = Math.Max(item.LastChange, seen.Max());
                }
            }
            _pictureSeen = until;
        }
    }

    /// <summary>
    /// Takes the item values in a tree read of the window, once per tree snapshot: a text item's node, found once among
    /// the visible nodes by its place. With <paramref name="note"/>, a value read for an item Android sent no change
    /// event for is added to its values seen.
    /// </summary>
    internal void NoteTree(AndroidLiveTreeItems? items, bool note = true)
    {
        if (items is null || items.SnapshotIndex == _treeSeen || items.StartedPhoneNanoseconds <= 0)
        {
            return;
        }
        _treeSeen = items.SnapshotIndex;
        var nodes = Unique(items.Nodes);
        foreach (var item in Items.Where(item => item.Kind == AndroidSelfChangeKind.Text && item.Place is not null))
        {
            var found = nodes.TryGetValue(item.Place!, out var node);
            var value = found ? Value(node) : null;
            item.TreeReads.Add((items.StartedPhoneNanoseconds, value, found));
            if (note && found && value is not null && item.Changes.Count == 0)
            {
                item.Note(value);
            }
        }
    }

    /// <summary>
    /// The screen under test left the front at phone time <paramref name="from"/>, after a tap: the picture shows another
    /// screen until <see cref="Returned"/>, so its changes are not this screen's.
    /// </summary>
    internal void Left(long from)
    {
        if (_away.Count == 0 || _away[^1].Until is not null)
        {
            _away.Add((from, null));
        }
    }

    internal void Returned(long at)
    {
        if (_away.Count > 0 && _away[^1].Until is null)
        {
            _away[^1] = (_away[^1].From, at);
        }
    }

    private bool Away(long time) => _away.Any(span => time >= span.From && time < (span.Until ?? long.MaxValue));

    /// <summary>A toast or announcement from the app, kept for the report; true when the event is one of those.</summary>
    private bool Other(AndroidAccessibilityEvent entry)
    {
        if (entry.PackageName != Start.PackageName)
        {
            return entry.EventTypeName is AndroidTalkBackSignals.Announcement or AndroidTalkBackSignals.Notification;
        }
        if (entry.EventTypeName == AndroidTalkBackSignals.Announcement)
        {
            Announcements.Add((entry.ReceivedPhoneNanoseconds, string.Join(" ", entry.Text).Trim()));
            return true;
        }
        if (entry.EventTypeName == AndroidTalkBackSignals.Notification)
        {
            if (IsToast(entry))
            {
                Toasts.Add((entry.ReceivedPhoneNanoseconds, string.Join(" ", entry.Text).Trim()));
            }
            return true;
        }
        return false;
    }

    internal static bool IsToast(AndroidAccessibilityEvent entry) =>
        entry.EventTypeName == AndroidTalkBackSignals.Notification && entry.ClassName?.Contains("Toast", StringComparison.Ordinal) == true;

    /// <summary>The class name Android's own toasts give their notification event.</summary>
    internal const string AndroidToastClass = "android.widget.Toast";

    /// <summary>
    /// A notification event with the class name Android's own toasts give it. Only these are taken to follow Android's
    /// toast queue and times; an app's own toast-like message can send a notification event with any class name, and an
    /// app can give its own event this name too, so the name is the evidence, not proof.
    /// </summary>
    internal static bool IsAndroidToast(AndroidAccessibilityEvent entry) =>
        entry.EventTypeName == AndroidTalkBackSignals.Notification && entry.ClassName == AndroidToastClass;

    private static bool Mine(AndroidAccessibilityEvent entry, AndroidInteractionSnapshot start) =>
        entry.EventTypeName == AndroidTalkBackSignals.ContentChanged && entry.WindowId == start.App.Window.Id &&
        entry.PackageName == start.PackageName;

    private static Dictionary<NodeKey, AndroidTreeNode> Unique(IEnumerable<AndroidTreeNode> nodes) => nodes
        .Where(node => node.VisibleToUser).GroupBy(PlaceOf).Where(group => group.Count() == 1)
        .ToDictionary(group => group.Key, group => group.Single());

    // Most of the item's area changing at once is a slide or colour change, not new text in the same place.
    private static bool Moves(Item item)
    {
        var area = item.Area.Count(value => value);
        if (area == 0 || item.TileTimes.Count == 0)
        {
            return false;
        }
        return item.PictureTimes.Any(time => item.TileTimes.Values.Count(times =>
            times.Any(seen => Math.Abs(seen - time) <= Cluster)) * 2 >= area);
    }

    /// <summary>The first time of each run of times no more than half a second apart.</summary>
    internal static IEnumerable<long> Clusters(IEnumerable<long> times)
    {
        long? last = null;
        foreach (var time in times.Order())
        {
            if (last is null || time - last > Cluster)
            {
                yield return time;
            }
            last = time;
        }
    }

    /// <summary>
    /// The picture tiles of a scrolling container's scrollbar strip, when every tile of <paramref name="region"/> lies in
    /// it and Android reported the container scrolled with each of the region's changes during the watch: a thin strip
    /// along the container's side edge for a vertical list (right or left, as a right-to-left layout or the app can put
    /// it either side) or its bottom edge for a horizontal list, about 2.8% of the shorter picture side wide, where
    /// Android draws the scrollbar that shows when a list scrolls or its content changes and fades a little later. A
    /// change is explained when a scroll event from the container came no earlier than half a second before the region's
    /// change before it, from the tiles' whole kept history, and no later than half a second after the change itself;
    /// or, with no change before it, within half a second of it. The half second before allows for the picture's
    /// sampling: the live preview keeps pictures at least 150 ms apart, so the bar's appearance can be dated after the
    /// scroll that showed it. A fade comes a second or more after the scroll that showed
    /// the bar, with no scroll event of its own. Null otherwise, and the region is followed as content that changes by
    /// itself: a strip that changes with no scroll before it, as content drawn along a list's edge can, is not a
    /// scrollbar by this rule. Content that a list moves by scrolling itself changes more than this strip.
    /// </summary>
    internal static int[]? ScrollbarStrip(IReadOnlyList<int> region, (int Width, int Height, long[][] Times) picture,
        IReadOnlyList<AndroidScrollContainer> containers, IReadOnlyList<AndroidAccessibilityEvent> scrolls, long startPhone, long endPhone)
    {
        if (region.Count == 0 || scrolls.Count == 0)
        {
            return null;
        }
        var all = Clusters(region.SelectMany(tile => picture.Times[tile])).ToArray();
        var watched = all.Where(time => time > startPhone && time <= endPhone).ToArray();
        if (watched.Length == 0)
        {
            return null;
        }
        var band = Math.Max(16, Math.Min(picture.Width, picture.Height) / 36);
        foreach (var container in containers)
        {
            var box = container.Target.Bounds;
            if (box.Right - box.Left < 3 * band || box.Bottom - box.Top < 3 * band)
            {
                continue;
            }
            var own = scrolls.Where(entry => entry.EventTypeName == AndroidTalkBackSignals.Scrolled && entry.Source is { } source &&
                    source.ClassName == container.Target.ClassName &&
                    AndroidScrollContainers.Area(AndroidScrollContainers.Intersect(source.Bounds, box)) > 0)
                .Select(entry => entry.ReceivedPhoneNanoseconds).ToArray();
            if (own.Length == 0 || !watched.All(time => Array.FindLast(all, earlier => earlier < time) is var before &&
                    own.Any(scroll => before > 0 ? scroll >= before - Cluster && scroll <= time + Cluster : Math.Abs(scroll - time) <= Cluster)))
            {
                continue;
            }
            var vertical = container.Axis != AndroidScrollAxis.Horizontal;
            var horizontal = container.Axis != AndroidScrollAxis.Vertical;
            AndroidNodeBounds[] strips =
            [
                .. vertical ? new AndroidNodeBounds[] { new(box.Right - band, box.Top, box.Right, box.Bottom), new(box.Left, box.Top, box.Left + band, box.Bottom) } : [],
                .. horizontal ? new AndroidNodeBounds[] { new(box.Left, box.Bottom - band, box.Right, box.Bottom) } : [],
            ];
            foreach (var strip in strips)
            {
                var tiles = Enumerable.Range(0, Tiles).Where(tile => Overlap(TileBounds(tile, picture.Width, picture.Height), strip) > 0).ToArray();
                if (region.All(tiles.Contains))
                {
                    return tiles;
                }
            }
        }
        return null;
    }

    /// <summary>The middle gap between changes, in seconds, or null with fewer than two.</summary>
    internal static double? Period(IReadOnlyList<long> times)
    {
        var ordered = times.Order().ToArray();
        if (ordered.Length < 2)
        {
            return null;
        }
        var gaps = ordered.Zip(ordered.Skip(1), (a, b) => (b - a) / 1e9).Order().ToArray();
        return gaps.Length % 2 == 1 ? gaps[gaps.Length / 2] : (gaps[gaps.Length / 2 - 1] + gaps[gaps.Length / 2]) / 2;
    }

    /// <summary>
    /// One area for each moving thing: moving items, joined with the items whose changed tiles touch theirs (next to
    /// each other, corners included) and that changed at the same moments, at least half the moments of the one that
    /// changed less often. Android reports a pager's page text as a node of its own while the picture round it changes
    /// with no node, so the two are one moving content and the area is both, with their changed tiles.
    /// </summary>
    internal IReadOnlyList<AndroidNodeBounds> MovingAreas()
    {
        var count = Items.Count;
        var parent = Enumerable.Range(0, count).ToArray();
        int Root(int item) => parent[item] == item ? item : parent[item] = Root(parent[item]);
        var times = Items.Select(item => item.PictureTimes.ToArray()).ToArray();
        for (var a = 0; a < count; a++)
        {
            for (var b = a + 1; b < count; b++)
            {
                if (Touch(Items[a], Items[b]) && Together(times[a], times[b]))
                {
                    parent[Root(a)] = Root(b);
                }
            }
        }
        return Enumerable.Range(0, count).GroupBy(Root).Where(group => group.Any(item => Items[item].Moving))
            .Select(group => group.Count() == 1 || _picture is not { } picture ? Join(group.Select(item => Items[item].Bounds)) :
                Join(group.SelectMany(item => Items[item].TileTimes.Keys.Select(tile => TileBounds(tile, picture.Width, picture.Height))
                    .Append(Items[item].Bounds))))
            .ToArray();
    }

    private static AndroidNodeBounds Join(IEnumerable<AndroidNodeBounds> areas) => areas.Aggregate((a, b) =>
        new(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom)));

    private static bool Touch(Item a, Item b)
    {
        const int columns = AndroidPreviewSample.Columns;
        return a.TileTimes.Keys.Any(one => b.TileTimes.Keys.Any(other =>
            Math.Abs(one / columns - other / columns) <= 1 && Math.Abs(one % columns - other % columns) <= 1));
    }

    private static bool Together(long[] a, long[] b)
    {
        var (fewer, more) = a.Length <= b.Length ? (a, b) : (b, a);
        var shared = fewer.Count(time => more.Any(other => Math.Abs(other - time) <= Cluster));
        return shared > 0 && shared * 2 >= fewer.Length;
    }

    internal static AndroidNodeBounds TileBounds(int tile, int width, int height)
    {
        const int columns = AndroidPreviewSample.Columns, rows = AndroidPreviewSample.Rows;
        int row = tile / columns, col = tile % columns;
        return new(col * width / columns, row * height / rows, (col + 1) * width / columns, (row + 1) * height / rows);
    }

    private static IEnumerable<int[]> Regions(bool[] tiles)
    {
        const int columns = AndroidPreviewSample.Columns, rows = AndroidPreviewSample.Rows;
        var seen = new bool[Tiles];
        for (var first = 0; first < Tiles; first++)
        {
            if (!tiles[first] || seen[first])
            {
                continue;
            }
            var region = new List<int>();
            var pending = new Stack<int>();
            seen[first] = true;
            pending.Push(first);
            while (pending.TryPop(out var tile))
            {
                region.Add(tile);
                int row = tile / columns, col = tile % columns;
                for (var dy = -1; dy <= 1; dy++)
                {
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        int r = row + dy, c = col + dx;
                        if (r >= 0 && r < rows && c >= 0 && c < columns && tiles[r * columns + c] && !seen[r * columns + c])
                        {
                            seen[r * columns + c] = true;
                            pending.Push(r * columns + c);
                        }
                    }
                }
            }
            yield return region.ToArray();
        }
    }

    private static long Overlap(AndroidNodeBounds a, AndroidNodeBounds b) =>
        AndroidInteractionInventory.Intersection(a, b) is { } shared ? (long)(shared.Right - shared.Left) * (shared.Bottom - shared.Top) : 0;

    /// <summary>
    /// The strips of <paramref name="window"/> outside the box that holds all of <paramref name="drawn"/>, clipped to the
    /// window: up to four, left, right, above and below. None when nothing is drawn, as nothing then says where the
    /// window's content is.
    /// </summary>
    internal static AndroidNodeBounds[] EdgeStrips(AndroidNodeBounds window, IReadOnlyCollection<AndroidNodeBounds> drawn)
    {
        var inside = drawn.Select(node => AndroidInteractionInventory.Intersection(node, window)).OfType<AndroidNodeBounds>()
            .Where(node => node.Right > node.Left && node.Bottom > node.Top).ToArray();
        if (inside.Length == 0)
        {
            return [];
        }
        var content = new AndroidNodeBounds(inside.Min(node => node.Left), inside.Min(node => node.Top),
            inside.Max(node => node.Right), inside.Max(node => node.Bottom));
        AndroidNodeBounds[] strips =
        [
            new(window.Left, window.Top, content.Left, window.Bottom),
            new(content.Right, window.Top, window.Right, window.Bottom),
            new(content.Left, window.Top, content.Right, content.Top),
            new(content.Left, content.Bottom, content.Right, window.Bottom)
        ];
        return strips.Where(strip => strip.Right > strip.Left && strip.Bottom > strip.Top).ToArray();
    }

    private static bool Within(AndroidNodeBounds box, int x, int y) => x >= box.Left && x < box.Right && y >= box.Top && y < box.Bottom;

    private static AndroidNodeBounds Clip(AndroidNodeBounds box, AndroidNodeBounds window) =>
        AndroidInteractionInventory.Intersection(box, window) ?? box;

    /// <summary>
    /// The report's view of the watch at the end of testing. <paramref name="speech"/> is null when TalkBack's speech
    /// was not collected; <paramref name="talkBackOn"/> holds the phone times the recorder had TalkBack on.
    /// </summary>
    internal AndroidQuietWatchReport Report(IReadOnlyList<AndroidTalkBackFragment>? speech,
        IReadOnlyList<(long From, long? Until)> talkBackOn, long endPhone,
        IReadOnlyList<(long Time, string Target, int X, int Y)> taps, IReadOnlyList<string> pauseControls,
        IReadOnlyList<AndroidSlideTrackState>? slides = null, IReadOnlyList<(long Time, AndroidNodeBounds? Focused)>? focus = null,
        IReadOnlyList<(long Time, AndroidNavigationControl Control)>? controls = null)
    {
        var items = new List<AndroidSelfChange>();
        for (var index = 0; index < Items.Count; index++)
        {
            var item = Items[index];
            var times = item.Times;
            var period = Period(times);
            var later = times.Count(time => time > EndPhone);
            var label = LabelOf(item);
            var change = new AndroidSelfChange(item.Kind, item.Bounds, item.WatchChanges)
            {
                Label = label,
                ClassName = item.ClassName,
                Values = item.Values.ToArray(),
                LaterChanges = later,
                PeriodSeconds = period,
                Moving = item.Moving,
                LiveRegion = item.LiveRegion
            };
            if (item.Kind == AndroidSelfChangeKind.Text)
            {
                change = change with
                {
                    Declaration = item.LiveRegion switch
                    {
                        1 => "Declared a polite live region (declaration).",
                        2 => "Declared an assertive live region (declaration).",
                        _ => "Declared no live region (declaration)."
                    },
                    Speech = SpeechSentence(item, speech, talkBackOn, endPhone, out var spoken, out var knownOn),
                    AnnouncementEvent = AnnouncementSentence(item, out var announced)
                };
                var unannounced = spoken == 0 && announced == 0;
                var heard = speech is { Count: > 0 } && item.Changes.Count > 0 && knownOn > 0;
                // With no live region and no announcement event, nothing tells a TalkBack user elsewhere on the screen;
                // TalkBack speaking it now and then, as when its focus is on it, does not change that.
                change = change with
                {
                    Review = item.Moving ? null :
                        announced == 0 && item.LiveRegion is null or 0 ? (spoken > 0 ?
                            "it changed without input with no live region and no announcement event; TalkBack spoke some of its " +
                            "changes, but nothing declared them for a TalkBack user whose focus is elsewhere" :
                            heard ?
                            "it changed without input and was not announced: no live region, no TalkBack speech of it and no announcement event" :
                            "it changed without input with no live region and no announcement event; whether TalkBack spoke it is unavailable") :
                        unannounced && knownOn > 0 ?
                            "it declared a live region, but TalkBack did not speak it while TalkBack was known to be on" : null
                };
            }
            if (item.Moving && period is { } every)
            {
                change = change with
                {
                    PauseControl = pauseControls.Count == 0 ? "The model proposed no control whose label suggests it pauses or stops this content (inference from the labels)." :
                        $"The model proposed {string.Join(" and ", pauseControls.Select(label => $"\"{label}\""))}, matched to the Android tree, " +
                        "whose label suggests it pauses or stops moving content (inference from the label).",
                    Stopped = StoppedSentence(times, every, endPhone, taps, _away)
                };
            }
            if (item.Moving && Unfollowed.TryGetValue(index, out var unfollowed))
            {
                change = change with { SlideShow = new([], [unfollowed], []) };
            }
            else if (item.Moving && slides?.FirstOrDefault(state => state.Item == index) is { } state)
            {
                var checks = PauseChecks.Where(check => check.Item == index).ToArray();
                // The pause checks that stopped other moving items, by those items' names, so a tap that stopped another
                // show but not this one is reported as such.
                var others = PauseChecks.Where(check => check.Item != index && check.ChangedAfter is null)
                    .Select(check => (check, NameOf(Items[check.Item]))).ToArray();
                var show = AndroidSlideShow.Describe(item, state, StartPhone, endPhone, taps, checks,
                    FocusSpans(item, focus ?? [], talkBackOn, endPhone), controls, others);
                if (show.Region is { } area && Start.App.Items?.Nodes is { } nodes)
                {
                    show = show with { Drawing = AndroidMovingContent.Drawing(area, nodes) };
                }
                change = change with
                {
                    SlideShow = show,
                    PeriodSeconds = AndroidSlideShow.Period(state) ?? change.PeriodSeconds,
                    Stopped = checks.Length > 0 ? null : change.Stopped,
                    Review = show.Reviews.Count > 0 ? string.Join("; ", show.Reviews) : change.Review
                };
            }
            items.Add(change);
        }
        var seconds = Math.Round(Length.TotalSeconds, 1);
        var count = items.Count;
        var summary = $"The screen was watched for {seconds:0.#} s before any input. " +
            (count == 0 ? "Nothing on it changed by itself." :
                $"{(count == 1 ? "1 item" : $"{count} items")} changed by {(count == 1 ? "itself" : "themselves")}, so " +
                "their changes are not credited to any input and their areas were left out of the picture check while they went on changing.") +
            (BehindTiles > 0 ? " Content also changed in the picture around this window, where this window has no node and either a " +
                "window behind it is listed or this window does not cover the screen, so it is taken to be the screen below " +
                "showing through, and is left out here and reported with that screen (observation from the picture; inference " +
                "from the windows and the tree)." : "") +
            (Margins.Count > 0 ? " This window's edge round its content, where it has no node, is left out of the picture check " +
                "too, as the screen below shows through it there (inference from the windows and the tree)." : "") +
            string.Concat(Scrollbars.Select(strip => $" A thin strip along the edge of a scrolling list, from {strip.Left},{strip.Top} to " +
                $"{strip.Right},{strip.Bottom}, changed during the watch only after Android reported that the list scrolled, so it is " +
                "taken to be the list's scrollbar showing and fading, not content changing by itself, and the strip is left out of the " +
                "picture check (observation from the picture and the events; that it is the scrollbar is inference).")) +
            (EventsComplete ? "" : " Some of Android's change events were missed, so the list may be incomplete.");
        return new(seconds, items, summary)
        {
            Toasts = Toasts.Where(toast => toast.Time <= EndPhone).Select(toast => toast.Text).ToArray(),
            Announcements = Announcements.Where(entry => entry.Time <= EndPhone).Select(entry => entry.Text).ToArray(),
            MovingAreas = MovingAreas()
        };
    }

    /// <summary>The text an item was last read as, or null for a picture region.</summary>
    private static string? LabelOf(Item item) => item.Kind == AndroidSelfChangeKind.Text ? item.Values.LastOrDefault() : null;

    /// <summary>An item's name for the report, as <see cref="AndroidSelfChange.Name"/> gives it.</summary>
    private static string NameOf(Item item) => new AndroidSelfChange(item.Kind, item.Bounds, item.WatchChanges) { Label = LabelOf(item) }.Name;

    /// <summary>
    /// The times TalkBack's focus was on a node inside the item: from a focus event on it to the next focus or focus
    /// cleared event, or until TalkBack was turned off or testing ended.
    /// </summary>
    internal static IReadOnlyList<(long From, long Until)> FocusSpans(Item item, IReadOnlyList<(long Time, AndroidNodeBounds? Focused)> focus,
        IReadOnlyList<(long From, long? Until)> talkBackOn, long endPhone)
    {
        var spans = new List<(long, long)>();
        var ordered = focus.OrderBy(entry => entry.Time).ToArray();
        for (var i = 0; i < ordered.Length; i++)
        {
            if (ordered[i].Focused is not { } box || !Within(item.Bounds, (box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2))
            {
                continue;
            }
            var from = ordered[i].Time;
            var until = i + 1 < ordered.Length ? ordered[i + 1].Time : endPhone;
            foreach (var (_, off) in talkBackOn.Where(period => period.Until is { } end && end > from && end < until))
            {
                until = off!.Value;
            }
            if (until > from)
            {
                spans.Add((from, until));
            }
        }
        return spans;
    }

    private static string SpeechSentence(Item item, IReadOnlyList<AndroidTalkBackFragment>? speech,
        IReadOnlyList<(long From, long? Until)> talkBackOn, long endPhone, out int spoken, out int knownOn)
    {
        spoken = knownOn = 0;
        if (speech is null)
        {
            return "Whether TalkBack spoke it is unavailable: TalkBack's speech was not collected.";
        }
        if (speech.Count == 0)
        {
            return "Whether TalkBack spoke it is unavailable: no TalkBack speech lines were read, as when TalkBack is off " +
                "or its log level is not Verbose.";
        }
        if (item.Changes.Count == 0)
        {
            return "Whether TalkBack spoke it is unavailable: Android sent no change event for it, so there is no time to compare speech with.";
        }
        var read = 0;
        foreach (var (time, _, milliseconds, value) in item.Changes)
        {
            var on = talkBackOn.Any(period => time >= period.From && time <= (period.Until ?? endPhone)) ||
                speech.Any(line => Math.Abs(line.PhoneMicroseconds * 1000 - time) <= 3_000_000_000);
            var lines = speech.Where(line => line.CausePhoneMilliseconds == milliseconds && Same(line.Text, value) ||
                line.PhoneMicroseconds * 1000 >= time - 500_000_000 && line.PhoneMicroseconds * 1000 <= time + 8_000_000_000 &&
                Same(line.Text, value)).ToArray();
            // TalkBack reading the text because its focus or a touch reached it is not speech of the change.
            var said = lines.Any(line => !Reading(line));
            spoken += said ? 1 : 0;
            read += !said && lines.Length > 0 ? 1 : 0;
            knownOn += on || lines.Length > 0 ? 1 : 0;
        }
        var changes = item.Changes.Count;
        var reading = read == 0 ? "" : $" TalkBack read its text after {Times(read)} only because its focus or a touch reached it, " +
            "which is not speech of the change (observation from TalkBack's log).";
        return (spoken > 0 ? $"TalkBack spoke the new text after {spoken} of its {Times(changes)} (observation from TalkBack's log)." :
            knownOn > 0 ? $"TalkBack did not speak the new text after any of the {Times(knownOn)} it was known to be on for " +
                "(observation from TalkBack's log)." :
            "Not observed: TalkBack was not known to be on during any of its changes.") + reading;

        static string Times(int count) => count == 1 ? "1 change" : $"{count} changes";
    }

    private string AnnouncementSentence(Item item, out int announced)
    {
        var values = item.Changes.Count > 0 ? item.Changes.Select(change => change.Value).ToArray() : item.Values.Skip(1).ToArray();
        announced = Announcements.Count(entry => values.Any(value => Same(entry.Text, value)));
        return announced > 0 ? $"An announcement event from the app carried its new text {announced} time{(announced == 1 ? "" : "s")} (observation)." :
            "No announcement event from the app carried its new text (observation).";
    }

    /// <summary>
    /// Whether the item stopped changing, by timing. Time after its last change when the screen under test was away from
    /// the front, <paramref name="awaySpans"/>, from <see cref="Left"/> to <see cref="Returned"/>, was not watched and
    /// does not count as quiet. When the screen left the front after its last change and watching did not start again
    /// before testing ended, the sentence says its changes were not watched from that tap on, not that it stopped.
    /// </summary>
    internal static string? StoppedSentence(IReadOnlyList<long> times, double period, long endPhone,
        IReadOnlyList<(long Time, string Target, int X, int Y)> taps, IReadOnlyList<(long From, long? Until)> awaySpans)
    {
        if (times.Count == 0)
        {
            return null;
        }
        var last = times.Max();
        var unwatched = awaySpans.Sum(span => Math.Max(0, Math.Min(span.Until ?? endPhone, endPhone) - Math.Max(span.From, last)));
        var quiet = (endPhone - last - unwatched) / 1e9;
        if (quiet < 2 * period + 1)
        {
            if (awaySpans.Where(span => span.Until is null && span.From >= last && span.From < endPhone).Select(span => (long?)span.From)
                .FirstOrDefault() is { } from)
            {
                var away = taps.Where(tap => tap.Time <= from).OrderByDescending(tap => tap.Time).FirstOrDefault();
                var by = away.Target is not null ? $"the direct tap at ({away.X}, {away.Y}) on {away.Target}" : "a tap";
                return $"Its changes were not watched after {by}, which was taken as leaving the screen under test, because " +
                    "watching did not start again before testing ended, so whether it stopped changing is unknown (observation of " +
                    "the recorder's watch, not of the content).";
            }
            return null;
        }
        var later = unwatched > 0 ? $"in {AndroidWindowAppearance.Seconds(quiet)} of watching when testing ended; the " +
            $"{AndroidWindowAppearance.Seconds(unwatched / 1e9)} while the phone was away from the screen under test after a tap " +
            "were not watched and are not counted" : $"{AndroidWindowAppearance.Seconds(quiet)} later when testing ended";
        return taps.Where(tap => tap.Time > last).OrderBy(tap => tap.Time).FirstOrDefault() is { Target: not null } tap ?
            $"It stopped changing after the direct tap at ({tap.X}, {tap.Y}) on {tap.Target}, and had not changed again " +
            $"{later} (timing, not proof that the tap stopped it)." :
            null;
    }

    /// <summary>Speech caused by focus, a touch, a click or a selection: TalkBack reading the item, not telling of a change.</summary>
    private static bool Reading(AndroidTalkBackFragment line) => line.CauseSubtype is "TYPE_VIEW_ACCESSIBILITY_FOCUSED" or
        "TYPE_VIEW_FOCUSED" or "TYPE_VIEW_HOVER_ENTER" or "TYPE_VIEW_HOVER_EXIT" or "TYPE_VIEW_CLICKED" or "TYPE_VIEW_LONG_CLICKED" or
        "TYPE_VIEW_SELECTED" or "TYPE_TOUCH_INTERACTION_START" or "TYPE_TOUCH_INTERACTION_END" or "TYPE_WINDOW_STATE_CHANGED";

    /// <summary>
    /// The same words, or one inside the other as whole words, so "Download progress: 10%" is not found in
    /// "Download progress: 100%".
    /// </summary>
    private static bool Same(string? spoken, string? value)
    {
        static string Plain(string? text) => string.Join(' ', (text ?? "").ToLowerInvariant()
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var (a, b) = (Plain(spoken), Plain(value));
        return a.Length >= 3 && b.Length >= 3 && (Inside(a, b) || Inside(b, a));

        static bool Inside(string text, string part)
        {
            for (var at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + 1, StringComparison.Ordinal))
            {
                var end = at + part.Length;
                if ((at == 0 || !char.IsLetterOrDigit(text[at - 1]) || !char.IsLetterOrDigit(part[0])) &&
                    (end == text.Length || !char.IsLetterOrDigit(text[end]) || !char.IsLetterOrDigit(part[^1])))
                {
                    return true;
                }
            }
            return false;
        }
    }
}

public sealed partial class AndroidInteractionExploration
{
    private const string ExplorePass = "the TalkBack Explore by Touch pass";
    private const string SwipePass = "the TalkBack swipe pass";
    private const string TabPass = "the keyboard Tab pass";
    private const string TouchPass = "the direct touch pass";

    /// <summary>
    /// Waits, with no input, until the quiet watch's length has passed since the starting picture, checking the scope
    /// as it goes; the time the model took counts. Then builds the watch and gives it to the viewport.
    /// </summary>
    private async Task WatchAsync(InvestigationViewport viewport, AndroidInteractionSnapshot start, IProgress<string>? progress,
        CancellationToken token)
    {
        if (_quietWatch <= TimeSpan.Zero)
        {
            return;
        }
        _pass = "the quiet watch";
        if (Stopwatch.GetElapsedTime(start.CapturedAt) < _quietWatch)
        {
            progress?.Report($"Watching the screen for changes without input ({_quietWatch.TotalSeconds:0} seconds). Leave the phone untouched.");
        }
        var current = VerifyScope(viewport, start.Cursor, false, null, null)!;
        while (Stopwatch.GetElapsedTime(start.CapturedAt) < _quietWatch)
        {
            await _watchWait(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            current = VerifyScope(viewport, start.Cursor, false, null, null)!;
        }
        var watch = AndroidQuietWatch.Build(_quietWatch, start, current, _signals.ChangesAfter(start.EventIndex),
            _preview.TileChanges(current.Preview), _signals.ScrollsAfter(0));
        viewport.SetWatch(watch);
        if (current.Frame is { } frame)
        {
            _preview.TrackSlides(watch.SlideItems(frame.Width, frame.Height,
                current.App.Items?.Nodes.Where(node => node.VisibleToUser).Select(node => node.Bounds)),
                () => InputMoves(watch, frame.Width, frame.Height), region => CoveredNow(watch, region));
        }
    }

    /// <summary>
    /// Whether other content covers <paramref name="region"/> in the latest tree of the watched window, compared with the
    /// tree the watch started on (see <see cref="AndroidMovingContent.Covered"/>). False with no tree of that window now.
    /// </summary>
    private bool CoveredNow(AndroidQuietWatch watch, AndroidNodeBounds region)
    {
        var start = watch.Start.App;
        return start.Items?.Nodes is { } first && _tree.Current.Windows.FirstOrDefault(entry => entry.Window.Id == start.Window.Id)
            ?.Items?.Nodes is { } now && AndroidMovingContent.Covered(region, start.Window.Bounds, first, now);
    }

    /// <summary>
    /// The moves input can cause over moving items after the watch began, each with when Android sent it: TalkBack's focus
    /// arriving at or leaving a node of the window, as the band round it where the outline is drawn, and a container of
    /// the window scrolling, as its bounds. Whether one followed the recorder's input is judged where it is used.
    /// </summary>
    private IReadOnlyList<(long Time, AndroidNodeBounds Area)> InputMoves(AndroidQuietWatch watch, int width, int height)
    {
        var window = watch.Start.App.Window.Id;
        var focus = _signals.FocusAfter(watch.Start.EventIndex).Where(entry => entry.WindowId == window && entry.Source is not null)
            .Select(entry => (entry.ReceivedPhoneNanoseconds, AndroidPictureExclusion.Band(entry.Source!.Bounds, width, height).Outer));
        var scrolls = _signals.ScrollsAfter(watch.Start.EventIndex).Where(entry => entry.WindowId == window && entry.Source is not null)
            .Select(entry => (entry.ReceivedPhoneNanoseconds, entry.Source!.Bounds));
        return focus.Concat(scrolls).ToArray();
    }

    /// <summary>Brings the watch up to date and returns the areas still changing at its period, for the picture check.</summary>
    private IReadOnlyList<AndroidNodeBounds>? RefreshWatch(InvestigationViewport viewport, AndroidInteractionSnapshot current)
    {
        if (viewport.Watch is not { } watch)
        {
            return null;
        }
        var now = current.Frame?.PhoneNanoseconds ?? 0;
        watch.Refresh(_signals.ChangesAfter(viewport.Start.EventIndex), _preview.TileChanges(current.Preview), now,
            InputMoves(watch, current.Frame?.Width ?? 0, current.Frame?.Height ?? 0), InputTimes());
        return watch.LiveAreas(now);
    }

    /// <summary>
    /// A stop for a window that came to the front, or began to, with no tap, return or route in flight, as a timer's
    /// dialog does. Null while such an input is in flight: the existing checks then say what the input did.
    /// </summary>
    private WindowAppearedStop? Appeared(InvestigationViewport viewport, string what, long? at = null)
    {
        if (_activating)
        {
            return null;
        }
        var now = at ?? Stopwatch.GetTimestamp();
        var arrival = Stopwatch.GetElapsedTime(viewport.Start.CapturedAt, now).TotalSeconds;
        double? input = _lastInputAt == 0 ? null : Stopwatch.GetElapsedTime(_lastInputAt, now).TotalSeconds;
        return new(new(arrival, input, input is null ? null : _lastAction, _pass, what));
    }

    /// <summary>
    /// After a scope check stopped with no tap, return or route in flight and for a cause inside the app, looks for a
    /// window of the app that came by itself, whichever check fired first. While a window opens Android can list no app
    /// window as active for a moment, or two at once, or redraw the picture before the tree says why; each stops a
    /// different check. The evidence is Android's own: a window event from the app for a window other than the one under
    /// test since the check's cursor, or a window of the app listed in the tree that was not listed when the screen was
    /// read. With none yet, the tree is read again for a short time, with no input, until a window of the app other than
    /// the one under test is active, or the window under test is active and complete again. Null when no such window was
    /// found: the stop then stands as it was.
    /// </summary>
    private async Task<WindowAppearedStop?> WindowWithoutInputAsync(InvestigationViewport viewport, ScopeStop stop,
        CancellationToken token)
    {
        if (stop.External || stop.InFlight)
        {
            return null;
        }
        var start = viewport.Start;
        var known = start.Tree.Windows.Select(entry => entry.Window.Id).ToHashSet();
        bool Evidence(AndroidInteractionSnapshot? current)
        {
            var toasts = ToastTimes(start);
            var batch = _signals.After(stop.Since);
            if (batch.Events.OfType<AndroidAccessibilityEvent>().Any(entry => entry.PackageName == start.PackageName &&
                entry.WindowId != start.App.Window.Id && entry.EventTypeName is
                    AndroidAccessibilityRecords.WindowStateChangedName or AndroidAccessibilityRecords.WindowsChangedName &&
                !ToastWindow(entry, start, toasts)))
            {
                return true;
            }
            return _tree.Current.Windows.Any(entry => entry.Window is { Type: 1 } window && !known.Contains(window.Id) &&
                window.DisplayId == start.App.Window.DisplayId &&
                entry.Items?.Nodes.FirstOrDefault()?.PackageName == start.PackageName);
        }
        try
        {
            for (var round = 0; ; round++)
            {
                var current = Capture();
                var other = current is not null && current.PackageName == start.PackageName &&
                    current.App.Window.Id != start.App.Window.Id;
                var evidence = other || Evidence(current);
                var settled = current is not null && current.Tree.Problem is null && !current.Tree.EarlierUpdateMissing &&
                    current.App.Items is { Truncated: false, MissingChildren: 0 };
                if (other && settled || !evidence && settled && current!.App.Window.Id == start.App.Window.Id && round > 0 ||
                    round >= WindowLookRounds)
                {
                    return evidence ? Appeared(viewport, "Another window of this app", stop.At) : null;
                }
                await _watchWait(token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>How many quiet-watch waits a stop looks for a window of the app that came by itself, about 2 seconds.</summary>
    private const int WindowLookRounds = 8;

    private void Sent(long started = 0)
    {
        _lastInputAt = Stopwatch.GetTimestamp();
        Sending(started);
    }

    /// <summary>
    /// Notes when the recorder sent input, on the phone's clock: <paramref name="started"/> when the phone reported when it
    /// began the input; otherwise the latest time a picture was shown, which is the closest phone time the recorder has for
    /// input that the phone does not time, such as a key, Back or a change of TalkBack mode.
    /// </summary>
    private void Sending(long started = 0)
    {
        if (started > 0)
        {
            _inputTimes.Add(started);
            _preview.SlideInput(started);
        }
        else if (_preview.Current.Frame?.ShownPhoneNanoseconds is > 0 and var shown)
        {
            _inputTimes.Add(shown);
            _preview.SlideInput(shown);
        }
    }

    /// <summary>The phone times (ns), oldest first, at which the recorder sent input during this investigation.</summary>
    private IReadOnlyList<long> InputTimes() => _inputTimes.Order().ToArray();

    private long PhoneNow() => _preview.Current.Frame?.PhoneNanoseconds ?? 0;

    private static string TargetName(Finding target) =>
        $"\"{(target.Candidate.VisionLabel is { Length: > 0 } label ? label : target.Candidate.Item.Label)}\"";

    /// <summary>The phone times of the toasts the app showed since the screen's starting picture.</summary>
    private long[] ToastTimes(AndroidInteractionSnapshot start) => _signals.ChangesAfter(start.EventIndex).Events
        .Where(entry => entry.PackageName == start.PackageName && AndroidQuietWatch.IsToast(entry))
        .Select(entry => entry.ReceivedPhoneNanoseconds).ToArray();

    /// <summary>
    /// A window change of another package's window shortly before or after the app showed a toast, which Android draws
    /// in a window of its own. Inference from timing: the window itself is not identified as the toast.
    /// </summary>
    internal static bool ToastWindow(AndroidAccessibilityEvent entry, AndroidInteractionSnapshot start, IReadOnlyList<long> toasts) =>
        entry.EventTypeName == AndroidAccessibilityRecords.WindowsChangedName && entry.WindowId != start.App.Window.Id &&
        entry.PackageName != start.PackageName && toasts.Any(time =>
            entry.ReceivedPhoneNanoseconds >= time - 1_000_000_000 && entry.ReceivedPhoneNanoseconds <= time + 6_000_000_000);

    /// <summary>The app's first toast within 4 s after <paramref name="started"/>, or null.</summary>
    private AndroidAccessibilityEvent? ToastEventAfter(AndroidInteractionSnapshot before, long started) =>
        _signals.ChangesAfter(before.EventIndex).Events.FirstOrDefault(entry => entry.PackageName == before.PackageName &&
            AndroidQuietWatch.IsToast(entry) && entry.ReceivedPhoneNanoseconds >= started &&
            entry.ReceivedPhoneNanoseconds - started <= 4_000_000_000);

    /// <summary>Android's longer toast duration, 3.5 s.</summary>
    internal const long LongToastNanoseconds = 3_500_000_000;

    /// <summary>About the time a toast takes to come and go.</summary>
    internal const long ToastFadeNanoseconds = 500_000_000;

    /// <summary>The phone setting Android uses to keep toasts on screen longer.</summary>
    internal const string MessageTimeoutSetting = "secure/accessibility_non_interactive_ui_timeout_ms";

    /// <summary>How long an Android toast can stay on screen on this phone, and a sentence saying where that came from.</summary>
    internal readonly record struct ToastTime(long Nanoseconds, string Basis)
    {
        public string Seconds => AndroidInteractionExploration.Seconds(Nanoseconds);
    }

    internal static string Seconds(long nanoseconds) =>
        (nanoseconds / 1e9).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// How long an Android toast can stay on screen: the longer of Android's longer toast duration, 3.5 s, and the
    /// phone's "Time to take action" setting for messages, which Android uses for a toast when it is longer, and about
    /// 0.5 s for the toast to come and go. When the setting was not read, or is not a time, 4 s is used and the sentence
    /// says that a toast the setting keeps longer is not allowed for.
    /// </summary>
    internal static ToastTime ToastTimeOf(bool read, string? value)
    {
        const long fallback = LongToastNanoseconds + ToastFadeNanoseconds;
        var fallbackWords = $"so Android's toasts were taken to stay up to {Seconds(fallback)} s: its longer toast time, 3.5 s, and " +
            "about 0.5 s to come and go. A toast that setting keeps on screen longer is not allowed for.";
        if (!read)
        {
            return new(fallback, $"The phone's Time to take action setting ({MessageTimeoutSetting}) was not read, {fallbackWords}");
        }
        if (value is null || value.Trim() == "0")
        {
            return new(fallback, $"Android's toasts were taken to stay up to {Seconds(fallback)} s: the phone's Time to take action " +
                $"setting ({MessageTimeoutSetting}) is {(value is null ? "not set" : "0, the default")}, so a toast stays for its own " +
                "time, at most 3.5 s, and about 0.5 s is allowed for it to come and go (observation from the phone's settings).");
        }
        if (!long.TryParse(value.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture,
            out var milliseconds) || milliseconds > long.MaxValue / 2_000_000)
        {
            return new(fallback, $"The phone's Time to take action setting ({MessageTimeoutSetting}) is \"{value}\", not a time in " +
                $"milliseconds, {fallbackWords}");
        }
        var setting = milliseconds * 1_000_000;
        var shown = Math.Max(LongToastNanoseconds, setting) + ToastFadeNanoseconds;
        return new(shown, $"Android's toasts were taken to stay up to {Seconds(shown)} s: the phone's Time to take action setting " +
            $"({MessageTimeoutSetting}) is {Seconds(setting)} s, Android keeps a toast on screen for the longer of that and the " +
            "toast's own time, at most 3.5 s, and about 0.5 s is allowed for it to come and go (observation from the phone's " +
            "settings).");
    }

    /// <summary>The toast time from the phone's setting as last read, or 4 s when it is not read.</summary>
    private ToastTime ReadToastTime()
    {
        var (read, value) = _messageTimeout?.Invoke() ?? (false, null);
        return ToastTimeOf(read, value);
    }

    /// <summary>
    /// The app's last Android toast shown less than the toast time before <paramref name="toast"/>, or null. Android
    /// shows an app's toasts one at a time and holds the next until the one shown has gone, so a toast that follows
    /// another this closely may have waited for it and come from earlier input. Only Android's own toasts are judged so:
    /// another class's queue and times are not known.
    /// </summary>
    private AndroidAccessibilityEvent? ToastShownBefore(AndroidAccessibilityEvent? toast, ToastTime time) =>
        toast is null || !AndroidQuietWatch.IsAndroidToast(toast) ? null : _signals.ChangesAfter(0).Events.LastOrDefault(entry =>
            entry.PackageName == toast.PackageName && AndroidQuietWatch.IsAndroidToast(entry) && entry.Index < toast.Index &&
            toast.ReceivedPhoneNanoseconds - entry.ReceivedPhoneNanoseconds < time.Nanoseconds);

    /// <summary>
    /// Before a direct tap, waits with no input until the app's latest Android toast has had time to go (the toast time
    /// after it was shown), so that a toast the tap brings is shown at once and can be tied to it. Android shows an app's
    /// toasts one at a time and holds the next until the one shown has gone, and a toast's window is not in Android's
    /// window list, so the time it was shown is the only sign of when it has gone. A toast shown during the wait is
    /// waited for too, while the app's Android toasts after event <paramref name="fromIndex"/> are no more than the
    /// <paramref name="taps"/> sent since then, as toasts held back from those taps are. More toasts than taps show that
    /// the app shows toasts without input, which waiting cannot tell from a tap's own: Unexplained is then true and the
    /// wait ends. Notification events of other classes are not waited for, as their queue and times are not known. A
    /// wait that would pass <paramref name="cap"/> in all waits for the cap and ends with Capped true, so the tap is sent.
    /// </summary>
    private async Task<(bool Waited, bool Capped, bool Unexplained)> ToastGoneAsync(string package, long fromIndex, int taps,
        ToastTime time, TimeSpan? cap, CancellationToken token)
    {
        var waited = false;
        long spent = 0;
        long? waitedFor = null;
        while (true)
        {
            var events = _signals.ChangesAfter(0).Events;
            var toasts = events.Where(entry => entry.PackageName == package && AndroidQuietWatch.IsAndroidToast(entry)).ToArray();
            if (toasts.Count(entry => entry.Index > fromIndex) > taps)
            {
                return (waited, false, true);
            }
            // Each further wait needs a toast not waited for already, so the wait ends when no new toast comes.
            if (toasts.LastOrDefault() is not { } last || last.Index == waitedFor)
            {
                return (waited, false, false);
            }
            var now = Math.Max(PhoneNow(), events.Max(entry => entry.ReceivedPhoneNanoseconds));
            var left = Math.Min(time.Nanoseconds, last.ReceivedPhoneNanoseconds + time.Nanoseconds - now);
            if (left <= 0)
            {
                return (waited, false, false);
            }
            if (cap is { } most && left > most.Ticks * 100 - spent)
            {
                var room = most.Ticks * 100 - spent;
                if (room > 0)
                {
                    await _toastWait(TimeSpan.FromTicks(room / 100), token).ConfigureAwait(false);
                }
                return (waited || room > 0, true, false);
            }
            waitedFor = last.Index;
            waited = true;
            spent += left;
            await _toastWait(TimeSpan.FromTicks(left / 100), token).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// A sentence for a toast from the app that followed a tap within its response time, or empty. When another Android
    /// toast from the app was shown less than the toast time before it, the toast is reported without being tied to the
    /// tap. A notification event of another class is reported with its class, and Android's toast queue and times are
    /// not applied to it.
    /// </summary>
    private static string ToastNote(AndroidAccessibilityEvent? toast, AndroidAccessibilityEvent? earlier, ToastTime time)
    {
        if (toast is null)
        {
            return "";
        }
        var words = $"\"{string.Join(" ", toast.Text).Trim()}\" (event {toast.Index})";
        if (!AndroidQuietWatch.IsAndroidToast(toast))
        {
            return $" A message from the app followed the tap: {words}, a notification event of class {toast.ClassName}. That is " +
                $"not the class Android's own toasts give, {AndroidQuietWatch.AndroidToastClass}, so it may be the app's own " +
                "message, and Android's toast queue and times are not known to apply to it: it was not waited for, or judged " +
                "against earlier messages (observation from the event's class).";
        }
        if (earlier is null)
        {
            return $" A toast from the app followed the tap: {words}.";
        }
        var gap = Seconds(toast.ReceivedPhoneNanoseconds - earlier.ReceivedPhoneNanoseconds);
        return $" A toast from the app was shown after the tap: {words}. The app had shown another toast " +
            $"{gap} s before it (event {earlier.Index}), less than the {time.Seconds} s an Android toast can stay on this phone, and " +
            "Android shows an app's toasts one at a time, so this one may have waited for that one to go and come from earlier " +
            "input. It is not tied to this tap (inference from the times).";
    }

    private AndroidQuietWatchReport WatchReport(AndroidQuietWatch watch, IReadOnlyList<Finding> rows)
    {
        var current = _preview.Current;
        var now = current.Frame?.PhoneNanoseconds ?? watch.EndPhone;
        watch.Refresh(_signals.ChangesAfter(watch.Start.EventIndex), _preview.TileChanges(current), now,
            InputMoves(watch, current.Frame?.Width ?? 0, current.Frame?.Height ?? 0), InputTimes());
        var pause = rows.Where(row => row.Candidate.Item.NodeIndex is not null &&
                PauseWords.Any(word => (row.Candidate.VisionLabel ?? row.Candidate.Item.Label ?? "")
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(part => part.Trim('.', ',', '"').Equals(word, StringComparison.OrdinalIgnoreCase))))
            .Select(row => row.Candidate.VisionLabel ?? row.Candidate.Item.Label ?? "").Distinct().ToArray();
        var slides = _preview.Slides();
        _preview.StopSlides();
        var focus = _signals.FocusAfter(watch.Start.EventIndex).Where(entry => entry.PackageName == watch.Start.PackageName ||
                entry.EventTypeName == AndroidTalkBackSignals.FocusCleared)
            .Select(entry => (entry.ReceivedPhoneNanoseconds, entry.EventTypeName == AndroidTalkBackSignals.Focus &&
                entry.WindowId == watch.Start.App.Window.Id ? entry.Source?.Bounds : null)).ToArray();
        return watch.Report(_speech?.Invoke(), _talkBackOn.ToArray(), now, _taps.ToArray(), pause, slides, focus, _tapControls.ToArray());
    }

    private static readonly string[] PauseWords = ["pause", "stop", "play", "resume", "freeze"];
}
