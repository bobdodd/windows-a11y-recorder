using System.Globalization;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// One stop of a focus order, in the order focus first reached it: its number in that order, its label, and where it
/// lies in one frame for the whole screen, or null with the reason it cannot be compared. <paramref name="Region"/> puts
/// stops above a scrolled list (0), in its content (1) and below it (2) in that order; it is 0 for every stop of a
/// screen whose list did not scroll. <paramref name="Recovered"/> is true for a stop reached after the recorder put the
/// focus back where it was lost. <paramref name="Shown"/> is where it lay on the screen as testing began, for numbering it
/// on that picture, or null for a stop read after the list had scrolled it to another place. <paramref name="Cover"/> is
/// the content the tree says was drawn over the stop when focus reached it, and <paramref name="Outside"/> is true for a
/// stop outside the open panel the screen was investigated as (measurement from the tree, see <see cref="AndroidFocusReach"/>).
/// </summary>
public sealed record AndroidFocusStop(int Number, string Label, AndroidNodeBounds? Frame, int Region, string? NotCompared,
    bool Recovered = false, AndroidNodeBounds? Shown = null, AndroidFocusCover? Cover = null, bool Outside = false);

/// <summary>
/// A stop out of visual order: its number in focus order, its place in visual order, and the stops it lies between
/// on the screen, in words (measurement from the trees).
/// </summary>
public sealed record AndroidFocusDeparture(AndroidFocusStop Stop, int VisualPlace, AndroidFocusStop? VisualBefore,
    AndroidFocusStop? VisualAfter, string Words);

/// <summary>
/// The focus order of one pass measured against the screen's visual order (WCAG 2.4.3, Focus Order): the stops in
/// focus order, those compared, the departures, the stops not compared with why, and the reading direction used.
/// </summary>
public sealed record AndroidFocusOrderResult(string Method, IReadOnlyList<AndroidFocusStop> Order, int Compared,
    IReadOnlyList<AndroidFocusDeparture> Departures, IReadOnlyList<AndroidFocusStop> NotCompared, bool RightToLeft)
{
    /// <summary>True for an order a later visit to the screen measured.</summary>
    public bool Later { get; init; }

    /// <summary>The recording a later visit measured this order in, when it is another than the screen's first visit's; null otherwise.</summary>
    public string? LaterIn { get; init; }

    /// <summary>The screen as the pass's testing began, for the model's question; null when no picture was kept.</summary>
    public AndroidFocusPicture? Picture { get; init; }

    /// <summary>
    /// The model's judgement on the departures, or why there is none; null when it was not asked. It never removes or
    /// changes a departure: each stays a failure of WCAG 2.4.3.
    /// </summary>
    public AndroidFocusJudging? Judging { get; set; }

    /// <summary>The model's judgement on <paramref name="departure"/>, or null with none.</summary>
    public AndroidFocusVerdict? VerdictOf(AndroidFocusDeparture departure) =>
        Judging?.Verdicts.FirstOrDefault(verdict => verdict.Stop == departure.Stop.Number);

    /// <summary>
    /// Why the pass did not run to its end, or null when it did: the swipes reached a stop past which a swipe moved the
    /// focus nowhere in each direction, or went round; the keys went round to a stop already reached. Unknown passes, as
    /// a replay's, say so here.
    /// </summary>
    public string? Ended { get; init; }

    /// <summary>The number of the stop the pass began on: for swipes, the focus as testing began, after the stops left swipes reached.</summary>
    public int Began { get; init; } = 1;

    /// <summary>For a swipe pass, check B: the visible text it never reached, or why that was not checked; null for Tab.</summary>
    public AndroidFocusReachResult? Reach { get; init; }

    /// <summary>
    /// The stops asked about as possibly hidden (check A): those under content drawn after them and those outside the open
    /// panel, each shown on the screen. A stop Android reported as not visible is listed elsewhere.
    /// </summary>
    public IReadOnlyList<AndroidFocusStop> Hidden =>
        [.. Order.Where(stop => (stop.Cover is not null || stop.Outside) && stop.NotCompared != NotVisible)];

    /// <summary>The reason a stop on content Android reported as not visible is not compared.</summary>
    internal const string NotVisible = "on content Android reported as not visible on screen";

    /// <summary>True when the model has something to be asked about on this pass.</summary>
    public bool Askable => Departures.Count > 0 || Hidden.Count > 0 || Reach?.Unreached.Count > 0;

    /// <summary>The model's judgement on <paramref name="stop"/> as possibly hidden, or null with none.</summary>
    public AndroidFocusHiddenVerdict? HiddenVerdictOf(AndroidFocusStop stop) =>
        Judging?.Hidden.FirstOrDefault(verdict => verdict.Stop == stop.Number);

    /// <summary>The model's judgement on <paramref name="text"/>, a text the swipes never reached, or null with none.</summary>
    public AndroidFocusTextVerdict? TextVerdictOf(AndroidUnreachedText text) =>
        Judging?.Unreached.FirstOrDefault(verdict => verdict.Item == text.Item);

    /// <summary>The reading direction in words.</summary>
    public string Direction => RightToLeft ? "top to bottom, right to left" : "top to bottom, left to right";

    /// <summary>The result in one paragraph, with its evidence status.</summary>
    public string Summary => (!Later ? "" : LaterIn is null ? "Later visit. " : $"Later visit, in recording {LaterIn}. ") + Measured;

    private string Measured
    {
        get
        {
            var notCompared = NotCompared.Count == 0 ? "" :
                $" {Count(NotCompared.Count, "stop was", "stops were")} not compared: " +
                string.Join("; ", NotCompared.GroupBy(stop => stop.NotCompared).Select(group => $"{group.Count()} {group.Key}")) + ".";
            var recovered = Order.Count(stop => stop.Recovered && stop.NotCompared is null && stop.Frame is not null);
            if (recovered > 0)
            {
                notCompared += $" {Count(recovered, "stop was", "stops were")} reached after the recorder put the focus back where " +
                    $"it was lost; {(recovered == 1 ? "it is" : "they are")} compared, as the app's order went on from there.";
            }
            if (Compared < 2)
            {
                return $"{Method}: fewer than 2 stops could be compared, so the focus order was not measured.{notCompared}";
            }
            return Departures.Count == 0
                ? $"{Method}: the focus order matched the visual order ({Direction}) over {Compared} stops (measurement from the trees).{notCompared}"
                : $"{Method}: {Count(Departures.Count, "stop is", "stops are")} out of the visual order ({Direction}) among {Compared} " +
                  $"stops compared (measurement from the trees). Each is a failure of WCAG 2.4.3 Focus Order.{notCompared}";
        }
    }

    private static string Count(int count, string one, string many) => count == 1 ? $"1 {one}" : $"{count} {many}";
}

/// <summary>
/// Measures a focus order against the visual order (plan: explorer on the timeline and focus order, feature 2). A stop
/// that holds another, such as a list reached after its items, is not compared: it has no place of its own. Two stops
/// are in one row when they overlap vertically by at least half the shorter one's height, rows joined through any stop
/// they share, except that a stop overlapping two stops that do not overlap each other spans rows: it goes before the
/// rows it spans when wholly on the side reading starts from, as a panel down that side, after them when wholly on the
/// other side, as a switch beside a label and its description, and otherwise by its top. Rows go top to bottom, the
/// taller first where two begin level, and, within a row, stops go in the reading direction, the larger first where two
/// begin level. The departures are the stops left out of the longest run whose visual places rise in focus
/// order: the fewest that would have to move for the two orders to match. Every departure is a failure; nothing here
/// judges whether it harms meaning.
/// </summary>
public static class AndroidFocusOrder
{
    /// <summary>Measures <paramref name="order"/>, stops in the order focus first reached them, for <paramref name="method"/>.</summary>
    public static AndroidFocusOrderResult Measure(string method, IReadOnlyList<AndroidFocusStop> order, bool rightToLeft)
    {
        // A stop that holds another, such as a list reached after its items, has no place of its own in the visual order.
        var framed = order.Where(stop => stop.Frame is not null && stop.NotCompared is null).ToList();
        order = [.. order.Select(stop => framed.Contains(stop) && framed.Any(other => other != stop && Holds(stop.Frame!, other.Frame!))
            ? stop with { NotCompared = "holding other stops, so it has no place of its own in the visual order" } : stop)];
        var compared = order.Where(stop => stop.Frame is not null && stop.NotCompared is null).ToList();
        var notCompared = order.Where(stop => !compared.Contains(stop)).ToList();
        var visual = Visual(compared, rightToLeft);
        var place = visual.Select((stop, index) => (stop, index)).ToDictionary(pair => pair.stop, pair => pair.index);
        var ranks = compared.Select(stop => place[stop]).ToArray();
        var kept = Longest(ranks);
        var departures = new List<AndroidFocusDeparture>();
        for (var index = 0; index < compared.Count; index++)
        {
            if (kept.Contains(index))
            {
                continue;
            }
            var stop = compared[index];
            var at = place[stop];
            var before = at > 0 ? visual[at - 1] : null;
            var after = at + 1 < visual.Count ? visual[at + 1] : null;
            departures.Add(new(stop, at + 1, before, after, Words(method, stop, at + 1, before, after, rightToLeft)));
        }
        return new(method, order, compared.Count, departures, notCompared, rightToLeft);
    }

    /// <summary>
    /// The focus order of one pass from the stops it first reached (see <see cref="AndroidFocusCapture"/>): stops a left
    /// swipe reached first come before the starting focus, nearest last, and the rest follow in the order reached. While
    /// the screen's list never scrolled, every stop is where Android reported it. Once it had, a stop in the list's content
    /// is placed along the joined list, by the offset of the view it was read in (<paramref name="viewAt"/>, from the
    /// stitch, relative to the list as testing began); along a horizontal list that is the whole frame, and along a
    /// vertical one the stops outside the list's content go before it when above it and after it when below, a stop over
    /// or beside it by whether its centre is nearer the list's top or bottom. A stop whose view could not be placed is not
    /// compared.
    /// </summary>
    internal static AndroidFocusOrderResult FromCaptures(string method, IReadOnlyList<AndroidFocusCapture> captures,
        IReadOnlyList<(int X, int Y)?> viewAt, AndroidScrollAxis axis, bool rightToLeft)
    {
        var ordered = captures.Where(stop => !stop.Forward).Reverse().Concat(captures.Where(stop => stop.Forward)).ToArray();
        var scrolled = captures.Any(stop => stop.Scrolled);
        var across = axis == AndroidScrollAxis.Horizontal;
        var stops = new List<AndroidFocusStop>();
        foreach (var (capture, index) in ordered.Select((capture, index) => (capture, index)))
        {
            var number = index + 1;
            AndroidNodeBounds? frame = capture.Bounds;
            var region = 0;
            var why = capture.NotCompared;
            if (why is null && scrolled)
            {
                if (capture.InList)
                {
                    (int X, int Y)? offset = !capture.Scrolled ? (0, 0) :
                        capture.View is >= 0 and var view && view < viewAt.Count ? viewAt[view] : null;
                    if (offset is { } shift)
                    {
                        var box = capture.Bounds;
                        frame = new(box.Left + shift.X, box.Top + shift.Y, box.Right + shift.X, box.Bottom + shift.Y);
                        region = across ? 0 : 1;
                    }
                    else
                    {
                        why = "read after the list had scrolled to a place the recorder could not work out";
                    }
                }
                else if (!across)
                {
                    if (capture.Container is { } list)
                    {
                        var centre = (capture.Bounds.Top + capture.Bounds.Bottom) / 2.0;
                        region = capture.Bounds.Bottom <= list.Top ? 0 : capture.Bounds.Top >= list.Bottom ? 2 :
                            centre - list.Top <= list.Bottom - centre ? 0 : 2;
                    }
                    else
                    {
                        why = "outside the list on a screen where the list could not be found, after the list had scrolled";
                    }
                }
            }
            // Content outside the list stays where it was as the list scrolls; the list's content moves.
            var shown = !capture.Scrolled || !capture.InList ? capture.Bounds : (AndroidNodeBounds?)null;
            stops.Add(new(number, capture.Label, why is null ? frame : null, region, why, capture.Recovered, shown, capture.Cover, capture.Outside));
        }
        return Measure(method, stops, rightToLeft) with { Began = captures.Count(stop => !stop.Forward) + 1 };
    }

    /// <summary>The stops in visual order: by region, then row, then reading direction.</summary>
    internal static List<AndroidFocusStop> Visual(IReadOnlyList<AndroidFocusStop> stops, bool rightToLeft)
    {
        var result = new List<AndroidFocusStop>();
        foreach (var region in stops.GroupBy(stop => stop.Region).OrderBy(group => group.Key))
        {
            var members = region.ToList();
            var parent = Enumerable.Range(0, members.Count).ToArray();
            int Find(int at) => parent[at] == at ? at : parent[at] = Find(parent[at]);
            // A stop that spans rows, such as a panel down one side or a switch beside a label and its description,
            // would join those rows into one; it is placed with them instead.
            var spans = new bool[members.Count];
            for (var x = 0; x < members.Count; x++)
            {
                for (var a = 0; a < members.Count && !spans[x]; a++)
                {
                    for (var b = a + 1; b < members.Count && !spans[x]; b++)
                    {
                        spans[x] = a != x && b != x && SameRow(members[x].Frame!, members[a].Frame!) &&
                            SameRow(members[x].Frame!, members[b].Frame!) && Apart(members[a].Frame!, members[b].Frame!);
                    }
                }
            }
            for (var a = 0; a < members.Count; a++)
            {
                for (var b = a + 1; b < members.Count; b++)
                {
                    if (!spans[a] && !spans[b] && SameRow(members[a].Frame!, members[b].Frame!))
                    {
                        parent[Find(a)] = Find(b);
                    }
                }
            }
            var rows = Enumerable.Range(0, members.Count).Where(index => !spans[index]).GroupBy(Find)
                .Select(group => group.Select(index => members[index]).ToList())
                .OrderBy(row => row.Min(stop => stop.Frame!.Top)).ThenByDescending(row => row.Max(stop => Area(stop.Frame!)))
                .ThenBy(row => row.Min(stop => stop.Number)).ToList();
            // A stop that spans rows goes with them as a column would be read: before them when it lies wholly on the
            // side reading starts from, as a panel down that side; after them when wholly on the other side, as a switch
            // beside a label and its description; otherwise by its top.
            bool Before(AndroidNodeBounds a, AndroidNodeBounds b) => rightToLeft ? a.Left >= b.Right : a.Right <= b.Left;
            var placed = rows.Select((row, index) => (Key: (double)index, Stops: row)).ToList();
            foreach (var span in Enumerable.Range(0, members.Count).Where(index => spans[index]).Select(index => members[index]))
            {
                var spanned = rows.Select((row, index) => (row, index))
                    .Where(pair => pair.row.Any(stop => SameRow(span.Frame!, stop.Frame!))).ToList();
                var beside = spanned.SelectMany(pair => pair.row).ToList();
                double key = spanned.Count > 0 && beside.All(stop => Before(span.Frame!, stop.Frame!)) ? spanned.Min(pair => pair.index) - 0.5 :
                    spanned.Count > 0 && beside.All(stop => Before(stop.Frame!, span.Frame!)) ? spanned.Max(pair => pair.index) + 0.5 :
                    rows.FindIndex(row => row.Min(stop => stop.Frame!.Top) > span.Frame!.Top) is var next and >= 0 ? next - 0.5 : rows.Count;
                placed.Add((key, [span]));
            }
            foreach (var (_, row) in placed.OrderBy(entry => entry.Key).ThenBy(entry => entry.Stops.Min(stop => stop.Frame!.Top))
                .ThenBy(entry => entry.Stops.Min(stop => stop.Number)))
            {
                result.AddRange(row
                    .OrderBy(stop => rightToLeft ? -stop.Frame!.Right : stop.Frame!.Left)
                    .ThenByDescending(stop => Area(stop.Frame!))
                    .ThenBy(stop => stop.Frame!.Top)
                    .ThenBy(stop => stop.Number));
            }
        }
        return result;
    }

    /// <summary>True when two boxes overlap vertically by at least half the shorter one's height.</summary>
    /// <summary>True when <paramref name="outer"/> holds all of <paramref name="inner"/> and is larger.</summary>
    internal static bool Holds(AndroidNodeBounds outer, AndroidNodeBounds inner) =>
        outer.Left <= inner.Left && outer.Top <= inner.Top && outer.Right >= inner.Right && outer.Bottom >= inner.Bottom &&
        Area(outer) > Area(inner);

    /// <summary>True when <paramref name="a"/> and <paramref name="b"/> do not overlap vertically at all.</summary>
    internal static bool Apart(AndroidNodeBounds a, AndroidNodeBounds b) => a.Bottom <= b.Top || b.Bottom <= a.Top;

    internal static bool SameRow(AndroidNodeBounds a, AndroidNodeBounds b)
    {
        var overlap = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
        var shorter = Math.Min(a.Bottom - a.Top, b.Bottom - b.Top);
        return shorter > 0 && overlap * 2 >= shorter;
    }

    private static long Area(AndroidNodeBounds box) => (long)Math.Max(0, box.Right - box.Left) * Math.Max(0, box.Bottom - box.Top);

    /// <summary>
    /// The indexes of a longest strictly rising run of <paramref name="ranks"/>; of runs as long, the one that keeps the
    /// earliest stops in focus order.
    /// </summary>
    internal static HashSet<int> Longest(IReadOnlyList<int> ranks)
    {
        var count = ranks.Count;
        var length = new int[count];
        var next = new int[count];
        // From the end, so each stop's run is the longest that starts at it, ties going to the earliest next stop.
        for (var index = count - 1; index >= 0; index--)
        {
            (length[index], next[index]) = (1, -1);
            for (var later = index + 1; later < count; later++)
            {
                if (ranks[later] > ranks[index] && length[later] + 1 > length[index])
                {
                    (length[index], next[index]) = (length[later] + 1, later);
                }
            }
        }
        var kept = new HashSet<int>();
        if (count == 0)
        {
            return kept;
        }
        var best = 0;
        for (var index = 1; index < count; index++)
        {
            if (length[index] > length[best])
            {
                best = index;
            }
        }
        for (var at = best; at >= 0; at = next[at])
        {
            kept.Add(at);
        }
        return kept;
    }

    private static string Words(string method, AndroidFocusStop stop, int visualPlace, AndroidFocusStop? before, AndroidFocusStop? after,
        bool rightToLeft)
    {
        var lies = (before, after) switch
        {
            ({ } a, { } b) => $"it lies after \"{a.Label}\" (stop {a.Number}) and before \"{b.Label}\" (stop {b.Number})",
            ({ } a, null) => $"it lies last, after \"{a.Label}\" (stop {a.Number})",
            (null, { } b) => $"it lies first, before \"{b.Label}\" (stop {b.Number})",
            _ => "it is the only stop"
        };
        var reading = rightToLeft ? "top to bottom, right to left" : "top to bottom, left to right";
        return $"{method} stop {stop.Number.ToString(CultureInfo.InvariantCulture)}, \"{stop.Label}\", is reached {Ordinal(stop.Number)} " +
            $"but is {Ordinal(visualPlace)} in visual order ({reading}): on the screen {lies} (measurement from the trees).";
    }

    private static string Ordinal(int number)
    {
        var suffix = (number % 100) is 11 or 12 or 13 ? "th" : (number % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return number.ToString(CultureInfo.InvariantCulture) + suffix;
    }

    /// <summary>
    /// True when most of the letters in <paramref name="texts"/> are of a right-to-left script, as Hebrew or Arabic, so
    /// the screen is read right to left (measurement from the trees' text).
    /// </summary>
    public static bool RightToLeft(IEnumerable<string?> texts)
    {
        int right = 0, left = 0;
        foreach (var text in texts)
        {
            if (string.IsNullOrEmpty(text))
            {
                continue;
            }
            foreach (var character in text)
            {
                if (character is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFF')
                {
                    right++;
                }
                else if (char.IsLetter(character))
                {
                    left++;
                }
            }
        }
        return right > left;
    }
}
