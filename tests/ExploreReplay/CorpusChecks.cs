using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Recorder.Collectors.Android;
using Recorder.Contracts;
using Recorder.Database.RecordingFiles;

namespace Recorder.ExploreReplay;

/// <summary>
/// Checks every input an exploration recording holds against the trees and Android events recorded with it, to find
/// faults of a kind before a phone round shows them (docs/architecture/android-exploration-issue-groups.md). Each check
/// is general: it uses Android's own touch routing, the tree, the click events and the explorer's own records, and
/// knows no app. The routing here is written apart from the recorder's, so a fault in the recorder's routing is not
/// shared by the check. Every finding comes from the tree and events only; content with no node is not seen, and the
/// report says so.
/// </summary>
public static partial class CorpusChecks
{
    private const string Trees = "accessibility.android.tree";
    private const string Events = "accessibility.android.events";
    private const string Explorer = AndroidExplorerRecords.Channel;
    private const int Clicked = 1;

    /// <summary>How long after a tap began, on the phone's clock, its click event is taken to belong to it.</summary>
    private const long ClickWindow = 2_000_000_000;

    /// <summary>Checks one recording and writes the findings and their counts. Usage: checks RECORDING OUTPUT [--allowance PIXELS].</summary>
    public static int Run(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("Usage: ExploreReplay checks RECORDING_FILE OUTPUT_FILE [--allowance PIXELS]");
            return 2;
        }
        var allowance = 8;
        for (var at = 2; at < args.Length - 1; at++)
        {
            if (args[at] == "--allowance")
            {
                allowance = int.Parse(args[at + 1], CultureInfo.InvariantCulture);
            }
        }
        var recording = Read(args[0]);
        var findings = Check(recording, allowance);
        using var output = new StreamWriter(args[1], false, new UTF8Encoding(false));
        output.WriteLine($"Recording: {Path.GetFileName(args[0])}");
        output.WriteLine($"Steps: {recording.Steps.Count}; with a point: {recording.Steps.Count(step => step.X is not null)}; trees: {recording.Snapshots.Count}; clicks: {recording.Clicks.Count}");
        output.WriteLine($"Put-back allowance (a setting of this check, not the recorder's): {allowance} pixels");
        var video = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0])) ?? ".", "android", "screen.h264");
        output.WriteLine(File.Exists(video) ?
            "Picture checks: not built; the recording's video is present." :
            "Picture checks: not run; the recording's video (android/screen.h264 beside the recording) is not present.");
        output.WriteLine();
        output.WriteLine("Counts by check and kind:");
        foreach (var group in findings.GroupBy(finding => (finding.Check, finding.Kind)).OrderBy(group => group.Key.Check, StringComparer.Ordinal)
            .ThenBy(group => group.Key.Kind, StringComparer.Ordinal))
        {
            var activities = string.Join(", ", group.GroupBy(finding => finding.Activity ?? "none").OrderByDescending(entry => entry.Count())
                .Select(entry => $"{entry.Key} {entry.Count()}"));
            output.WriteLine($"  {group.Key.Check} {group.Key.Kind}: {group.Count()} ({activities})");
        }
        output.WriteLine();
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        foreach (var finding in findings.OrderBy(finding => finding.Seconds))
        {
            output.WriteLine(JsonSerializer.Serialize(finding, options));
        }
        Console.WriteLine($"FINDINGS={findings.Count}");
        return 0;
    }

    /// <summary>One finding: the check, its kind, the step it is about and what was found, with its evidence.</summary>
    public sealed record Finding(string Check, string Kind, double Seconds, int Step, string Input, string? Activity, string? Place,
        int? X, int? Y, string? Target, string Detail);

    /// <summary>One input the explorer recorded, with the tree shown just before it began.</summary>
    public sealed record Step(int Number, double Seconds, string Input, string? Activity, bool Evidence, string? Intent, string? Place,
        string? Target, int? X, int? Y, long? PhoneStarted, bool InInvestigation, string? Investigation, bool Returning, AndroidLiveTreeSnapshot? Before);
    // Investigation is the one under way, or after its end the latest one, whose start layout a put-back restores;
    // Returning is whether the investigation was returning after a direct tap left the screen under test.

    /// <summary>A click event Android sent, with its source.</summary>
    public sealed record Click(long Phone, int WindowId, string? ClassName, string? ViewId, AndroidNodeBounds? Bounds);

    /// <summary>What a recording holds for the checks.</summary>
    public sealed record Recording(IReadOnlyList<Step> Steps, IReadOnlyList<AndroidLiveTreeSnapshot> Snapshots, IReadOnlyList<Click> Clicks,
        IReadOnlyDictionary<string, AndroidLiveTreeSnapshot> InvestigationStarts);

    [GeneratedRegex(@"^Recorder screen investigation (\w+): started; window (\d+), tree (\d+)")]
    private static partial Regex Started();

    [GeneratedRegex(@"^Recorder screen investigation (\w+): ended")]
    private static partial Regex Ended();

    [GeneratedRegex("^\"(.*)\" \\(([^()]+)\\)$")]
    private static partial Regex NamedTarget();

    private static Recording Read(string path)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        using var reader = RecordingFileReader.Open(path);
        var live = new AndroidLiveTree();
        var snapshots = new List<(long Finished, double Seconds, AndroidLiveTreeSnapshot Snapshot)>();
        var byIndex = new Dictionary<long, AndroidLiveTreeSnapshot>();
        var raw = new List<(double Seconds, JsonElement Payload, bool InInvestigation, string? Investigation, bool Returning)>();
        var clicks = new List<Click>();
        var starts = new Dictionary<string, AndroidLiveTreeSnapshot>();
        var startTrees = new Dictionary<string, long>();
        string? investigation = null;
        string? latest = null;
        var returning = false;
        foreach (var message in reader.ReadAll().OrderBy(message => message.LogTime))
        {
            var topic = message.Channel.Topic;
            if (topic is not (Trees or Events or Explorer))
            {
                continue;
            }
            JsonElement payload;
            try
            {
                using var document = JsonDocument.Parse(message.Data);
                if (!document.RootElement.TryGetProperty("event", out var envelope) || !envelope.TryGetProperty("payload", out var inner))
                {
                    continue;
                }
                payload = inner.Clone();
            }
            catch (JsonException)
            {
                continue;
            }
            var seconds = message.LogTime / 1e9;
            if (topic == Trees)
            {
                if (payload.Deserialize<AndroidAccessibilityTree>(options) is { } tree)
                {
                    live.Publish(tree);
                    snapshots.Add((tree.FinishedPhoneNanoseconds, seconds, live.Current));
                    byIndex[tree.Index] = live.Current;
                }
                continue;
            }
            if (topic == Events)
            {
                if (payload.TryGetProperty("eventType", out var type) && type.ValueKind == JsonValueKind.Number && type.TryGetInt32(out var kind) && kind == Clicked &&
                    payload.TryGetProperty("receivedPhoneNanoseconds", out var phone) && phone.ValueKind == JsonValueKind.Number && phone.TryGetInt64(out var received))
                {
                    var source = payload.TryGetProperty("source", out var node) && node.ValueKind == JsonValueKind.Object ? node : (JsonElement?)null;
                    clicks.Add(new Click(received,
                        payload.TryGetProperty("windowId", out var window) && window.ValueKind == JsonValueKind.Number && window.TryGetInt32(out var id) ? id : -1,
                        Text(source, "className") ?? Text(payload, "className"), Text(source, "viewId"),
                        source is { } holder && holder.TryGetProperty("bounds", out var box) && box.ValueKind == JsonValueKind.Object ? box.Deserialize<AndroidNodeBounds>(options) : null));
                }
                continue;
            }
            if (Text(payload, "note") is { } note)
            {
                if (Started().Match(note) is { Success: true } started)
                {
                    investigation = latest = started.Groups[1].Value;
                    returning = false;
                    startTrees[investigation] = long.Parse(started.Groups[3].Value, CultureInfo.InvariantCulture);
                }
                else if (Ended().Match(note) is { Success: true })
                {
                    investigation = null;
                    returning = false;
                }
                else if (investigation is not null && note.StartsWith($"Recorder screen investigation {investigation}: ", StringComparison.Ordinal))
                {
                    // From the note that a direct tap left the screen under test until the note on how the return ended.
                    if (note.Contains("returning to it", StringComparison.Ordinal))
                    {
                        returning = true;
                    }
                    else if (note.Contains("after the return", StringComparison.Ordinal) || note.Contains("was not returned to", StringComparison.Ordinal))
                    {
                        returning = false;
                    }
                }
                continue;
            }
            if (payload.TryGetProperty("step", out _))
            {
                // A put-back after an investigation's end puts back the layout that investigation began on.
                raw.Add((seconds, payload, investigation is not null, investigation ?? latest, returning));
            }
        }
        foreach (var (name, index) in startTrees)
        {
            if (byIndex.TryGetValue(index, out var snapshot))
            {
                starts[name] = snapshot;
            }
        }
        var finished = snapshots.Select(entry => entry.Finished).ToArray();
        var logged = snapshots.Select(entry => entry.Seconds).ToArray();
        var steps = new List<Step>();
        foreach (var (seconds, payload, inInvestigation, name, back) in raw)
        {
            long? phoneStarted = payload.TryGetProperty("phoneStartedNanoseconds", out var started) && started.ValueKind == JsonValueKind.Number && started.TryGetInt64(out var value) ? value : null;
            // The tree shown just before the input began: by the phone's clock where the step has it, otherwise the last
            // tree logged before the step was recorded, which can hold the input's first effect.
            var at = phoneStarted is { } phone ? Before(finished, phone) : Before(logged, seconds);
            steps.Add(new Step(
                payload.GetProperty("step").GetInt32(), seconds, Text(payload, "input") ?? "", Text(payload, "activity"),
                payload.TryGetProperty("evidence", out var evidence) && evidence.ValueKind == JsonValueKind.True,
                Text(payload, "intent"), Text(payload, "place"), Text(payload, "target"), Int(payload, "x"), Int(payload, "y"), phoneStarted,
                inInvestigation, name, back, at >= 0 ? snapshots[at].Snapshot : null));
        }
        clicks.Sort((a, b) => a.Phone.CompareTo(b.Phone));
        return new Recording(steps, snapshots.Select(entry => entry.Snapshot).ToList(), clicks, starts);
    }

    private static int Before<T>(T[] times, T time) where T : IComparable<T>
    {
        var index = Array.BinarySearch(times, time);
        return index >= 0 ? index : ~index - 1;
    }

    /// <summary>Runs every check over a recording.</summary>
    public static List<Finding> Check(Recording recording, int allowance)
    {
        var findings = new List<Finding>();
        var steps = recording.Steps;
        var seen = new Dictionary<(string? Place, string Input, int X, int Y), List<(Step Step, string Item)>>();
        for (var at = 0; at < steps.Count; at++)
        {
            var step = steps[at];
            var after = at + 1 < steps.Count ? steps[at + 1].Before : null;
            Finding Make(string check, string kind, string detail) =>
                new(check, kind, Math.Round(step.Seconds, 1), step.Number, step.Input, step.Activity, step.Place, step.X, step.Y, step.Target, detail);

            // K7: an input whose activity is not known.
            if (string.IsNullOrEmpty(step.Activity) || step.Activity == AndroidExplorerRecords.ActivityNotKnown)
            {
                findings.Add(Make("K7", "activity-not-known", "The step names no activity."));
            }
            // K6: an input marked as evidence, or as testing, outside any investigation.
            if (!step.InInvestigation && (step.Evidence || (step.Activity ?? "").StartsWith("testing-", StringComparison.Ordinal)))
            {
                findings.Add(Make("K6", "evidence-outside-investigation",
                    $"Marked {(step.Evidence ? "evidence" : "not evidence")}, activity {step.Activity}, with no investigation started."));
            }
            if (step.Returning && (step.Evidence || (step.Activity ?? "").StartsWith("testing-", StringComparison.Ordinal)))
            {
                findings.Add(Make("K6", "evidence-while-returning",
                    $"Marked {(step.Evidence ? "evidence" : "not evidence")}, activity {step.Activity}, while the investigation was returning to the screen under test."));
            }
            if (step.X is not { } x || step.Y is not { } y || step.Before is not { } before)
            {
                continue;
            }
            var window = WindowAt(before, x, y);
            var nodes = window?.Items?.Nodes ?? [];
            var drag = step.Input == "drag";
            var touched = Touched(nodes, x, y, drag);
            var top = Topmost(nodes, x, y);
            var targets = TargetNodes(nodes, step.Target);
            var where = $"window {window?.Window.Id} {window?.Window.TypeName}; reaches {Describe(touched)}; on top {Describe(top)}";

            if (drag)
            {
                // K1: a drag whose start reaches nothing that can scroll.
                if (touched is null)
                {
                    findings.Add(Make("K1", "drag-reaches-nothing", $"Nothing at the start takes a touch. {where}"));
                }
                else if (!Chain(nodes, touched).Any(node => node.Scrollable))
                {
                    findings.Add(Make("K1", "drag-reaches-unscrollable", $"The start reaches a node that takes the touch with nothing scrollable above it. {where}"));
                }
                // K2: a drag after which nothing in the app's window moved, by the tree.
                if (after is not null && window is not null && Moved(nodes, After(after, window.Window.Id)) is false)
                {
                    findings.Add(Make("K2", "drag-moved-nothing", $"No node of window {window.Window.Id} moved or changed by the next step's tree. {where}"));
                }
            }
            if (step.Input == "tap")
            {
                // K4: a tap reaching a drawing surface, or another control than its target.
                if (IsDrawingSurface(touched ?? top) && !targets.Any(IsDrawingSurface))
                {
                    findings.Add(Make("K4", "tap-on-drawing-surface", where));
                }
                if (targets.Count > 0 && touched is not null && !targets.Any(target => Related(nodes, target, touched)))
                {
                    findings.Add(Make("K4", "tap-reaches-other-control", $"The target is in the tree at {Describe(targets[0])}. {where}"));
                }
                if (step.Target is not null && NamedTarget().IsMatch(step.Target) && targets.Count == 0)
                {
                    findings.Add(Make("K4", "target-not-in-tree", $"No node named as the target in the tree before the tap. {where}"));
                }
                // K5: the click a direct-touch tap gave came from another control than the target.
                if (step.Activity == AndroidExplorerRecords.TestingByDirectTouch && step.PhoneStarted is { } began)
                {
                    var next = at + 1 < steps.Count && steps[at + 1].PhoneStarted is { } later ? later : began + ClickWindow;
                    var click = recording.Clicks.FirstOrDefault(item => item.Phone >= began && item.Phone < Math.Min(next, began + ClickWindow));
                    var source = click is null ? null : nodes.FirstOrDefault(node => Same(node, click));
                    if (click is null)
                    {
                        findings.Add(Make("K5", "no-click", where));
                    }
                    else if (click.Bounds is null)
                    {
                        // Android sent the click with no source, as when the view was gone by the time it was sent.
                        findings.Add(Make("K5", "click-source-not-given", $"Click event with no source node, class {click.ClassName}. {where}"));
                    }
                    else if (source is null)
                    {
                        findings.Add(Make("K5", "click-source-not-in-tree",
                            $"Click from {click.ClassName} {click.ViewId} {Box(click.Bounds)}, which the tree before the tap does not hold. {where}"));
                    }
                    else
                    {
                        if (targets.Count > 0 && !targets.Any(target => Related(nodes, target, source)))
                        {
                            findings.Add(Make("K5", "click-from-other-control",
                                $"The click came from {Describe(source)}; the target is {Describe(targets[0])}. {where}"));
                        }
                        // The routing here is checked against Android's own: the click's source should be the node the
                        // touch reaches or one holding it.
                        findings.Add(Make("K5", touched is not null && Related(nodes, source, touched) ? "routing-agrees" : "routing-differs",
                            $"Click from {Describe(source)}. {where}"));
                    }
                }
            }
            // K3: the same point on the same place reaching different items on different steps.
            if (step.Input is "tap" or "drag")
            {
                var key = (step.Place, step.Input, x, y);
                if (!seen.TryGetValue(key, out var list))
                {
                    seen[key] = list = [];
                }
                list.Add((step, Describe(touched)));
            }
        }
        foreach (var ((place, input, x, y), list) in seen)
        {
            var items = list.Select(entry => entry.Item).Distinct(StringComparer.Ordinal).ToList();
            if (items.Count > 1)
            {
                var first = list[0].Step;
                findings.Add(new Finding("K3", "same-point-different-item", Math.Round(first.Seconds, 1), first.Number, input, first.Activity, place,
                    x, y, first.Target, string.Join("; ", list.Select(entry => $"step {entry.Step.Number} ({entry.Step.Activity}) reaches {entry.Item}"))));
            }
        }
        findings.AddRange(PutBacks(recording, allowance));
        return findings;
    }

    /// <summary>
    /// K8: each run of put-back steps, measured after every step against the layout it puts back: the investigation's
    /// start tree for putting content back, and the first tree of the mapping for mapping's returns to the screen as
    /// first seen. A run that came within the allowance and went on, or ended further than its closest, is reported.
    /// </summary>
    private static IEnumerable<Finding> PutBacks(Recording recording, int allowance)
    {
        var steps = recording.Steps;
        AndroidLiveTreeSnapshot? mappingStart = null;
        for (var at = 0; at < steps.Count; at++)
        {
            var step = steps[at];
            if (step.Activity == AndroidExplorerRecords.MappingScreen && (at == 0 || steps[at - 1].Activity != AndroidExplorerRecords.MappingScreen))
            {
                mappingStart = step.Before;
            }
            if (!IsPutBack(step))
            {
                continue;
            }
            var end = at;
            while (end + 1 < steps.Count && IsPutBack(steps[end + 1]) && steps[end + 1].Activity == step.Activity)
            {
                end++;
            }
            var reference = step.Activity == AndroidExplorerRecords.PuttingContentBack ?
                (step.Investigation is { } name && recording.InvestigationStarts.TryGetValue(name, out var start) ? start : null) : mappingStart;
            var run = steps.Skip(at).Take(end - at + 1).ToList();
            at = end;
            if (reference is null || run[0].Before is not { } first || AndroidTalkBackScope.ActiveApp(reference) is not { } app)
            {
                continue;
            }
            var startNodes = app.Items?.Nodes ?? [];
            var offsets = new List<int?> { Offset(startNodes, After(first, app.Window.Id)) };
            for (var index = 0; index < run.Count; index++)
            {
                var after = end + 1 < steps.Count && index == run.Count - 1 ? steps[end + 1].Before :
                    index + 1 < run.Count ? run[index + 1].Before : null;
                offsets.Add(after is null ? null : Offset(startNodes, After(after, app.Window.Id)));
            }
            var shown = string.Join(", ", offsets.Select(off => off is { } value ? value.ToString(CultureInfo.InvariantCulture) : "far"));
            var detail = $"Run of {run.Count} steps {run[0].Number} to {run[^1].Number}; offsets in pixels before and after each step: {shown}.";
            var reached = offsets.Take(offsets.Count - 1).Select((off, index) => (off, index)).FirstOrDefault(entry => entry.off is { } value && value <= allowance && entry.index < offsets.Count - 1);
            var head = run[0];
            Finding Make(string kind, string text) =>
                new("K8", kind, Math.Round(head.Seconds, 1), head.Number, head.Input, head.Activity, head.Place, head.X, head.Y, null, text);
            if (reached.off is not null)
            {
                yield return Make("went-on-after-close-enough",
                    $"{(reached.index == 0 ? "Within the allowance before the run's first step" : "Within the allowance after step " + run[reached.index - 1].Number.ToString(CultureInfo.InvariantCulture))}, then {run.Count - reached.index} more. {detail}");
            }
            var best = offsets.Where(off => off is not null).Select(off => off!.Value).DefaultIfEmpty(int.MaxValue).Min();
            var last = offsets[^1] ?? int.MaxValue;
            if (best != int.MaxValue && last > best + 1)
            {
                yield return Make("ended-further-than-closest", $"Closest {best}, last {(offsets[^1] is { } value ? value.ToString(CultureInfo.InvariantCulture) : "far")}. {detail}");
            }
            yield return Make("run", detail);
        }
    }

    private static bool IsPutBack(Step step) =>
        step.Activity == AndroidExplorerRecords.PuttingContentBack ||
        (step.Activity == AndroidExplorerRecords.MappingScreen && (step.Intent ?? "").Contains("back to the screen as first seen", StringComparison.Ordinal));

    private static IReadOnlyList<AndroidTreeNode> After(AndroidLiveTreeSnapshot snapshot, int window) =>
        snapshot.Windows.FirstOrDefault(entry => entry.Window.Id == window)?.Items?.Nodes ?? [];

    /// <summary>The window a touch at the point goes to: the highest layer whose bounds hold it, leaving out accessibility overlays, which take no touches.</summary>
    public static AndroidLiveWindowSnapshot? WindowAt(AndroidLiveTreeSnapshot snapshot, int x, int y) =>
        snapshot.Windows.Where(entry => entry.Window.TypeName != "TYPE_ACCESSIBILITY_OVERLAY" && Inside(entry.Window.Bounds, x, y))
            .OrderByDescending(entry => entry.Window.Layer).FirstOrDefault();

    /// <summary>
    /// The node a touch at the point goes to, as Android routes it: from the root, into the children drawn last first,
    /// to the deepest node shown at the point that takes the touch. A node takes a tap when it is clickable or long
    /// clickable, and a drag also when it scrolls. Null when nothing at the point takes it.
    /// </summary>
    public static AndroidTreeNode? Touched(IReadOnlyList<AndroidTreeNode> nodes, int x, int y, bool drag)
    {
        var children = Children(nodes);
        AndroidTreeNode? Hit(AndroidTreeNode node)
        {
            if (!node.VisibleToUser || !Inside(node.Bounds, x, y))
            {
                return null;
            }
            foreach (var child in Order(children, node.Index))
            {
                if (Hit(child) is { } found)
                {
                    return found;
                }
            }
            return node.Clickable || node.LongClickable || (drag && node.Scrollable) ? node : null;
        }
        foreach (var root in nodes.Where(node => node.Parent is null))
        {
            if (Hit(root) is { } found)
            {
                return found;
            }
        }
        return null;
    }

    /// <summary>The deepest node shown on top at the point, whether or not it takes touches.</summary>
    public static AndroidTreeNode? Topmost(IReadOnlyList<AndroidTreeNode> nodes, int x, int y)
    {
        var children = Children(nodes);
        AndroidTreeNode? Hit(AndroidTreeNode node)
        {
            if (!node.VisibleToUser || !Inside(node.Bounds, x, y))
            {
                return null;
            }
            foreach (var child in Order(children, node.Index))
            {
                if (Hit(child) is { } found)
                {
                    return found;
                }
            }
            return node;
        }
        return nodes.Where(node => node.Parent is null).Select(Hit).FirstOrDefault(found => found is not null);
    }

    /// <summary>The node and the nodes holding it, from the root.</summary>
    public static List<AndroidTreeNode> Chain(IReadOnlyList<AndroidTreeNode> nodes, AndroidTreeNode node)
    {
        var byIndex = nodes.ToDictionary(item => item.Index);
        var chain = new List<AndroidTreeNode>();
        for (AndroidTreeNode? at = node; at is not null; at = at.Parent is { } parent && byIndex.TryGetValue(parent, out var up) ? up : null)
        {
            chain.Insert(0, at);
        }
        return chain;
    }

    /// <summary>Whether one node holds the other, or they are the same.</summary>
    public static bool Related(IReadOnlyList<AndroidTreeNode> nodes, AndroidTreeNode a, AndroidTreeNode b) =>
        Chain(nodes, a).Any(node => node.Index == b.Index) || Chain(nodes, b).Any(node => node.Index == a.Index);

    /// <summary>
    /// Whether any node of the window moved or changed between two trees: a node shown in one and not the other, or a
    /// node whose bounds differ. Null when either tree has no nodes for the window.
    /// </summary>
    public static bool? Moved(IReadOnlyList<AndroidTreeNode> before, IReadOnlyList<AndroidTreeNode> after)
    {
        if (before.Count == 0 || after.Count == 0)
        {
            return null;
        }
        static List<string> Shown(IReadOnlyList<AndroidTreeNode> nodes) =>
            nodes.Where(node => node.VisibleToUser).Select(node => $"{Key(node)}@{Box(node.Bounds)}").Order(StringComparer.Ordinal).ToList();
        return !Shown(before).SequenceEqual(Shown(after), StringComparer.Ordinal);
    }

    /// <summary>
    /// How far a layout is from a start layout, by the tree, for content that scrolls: for each scrolling container of
    /// the start, the largest move, across or down, of the nodes inside it that are shown in both trees, unique in
    /// each and of the same size, and the largest of those across containers. A container none of whose nodes is
    /// found again is "far", null: its content has moved out of view. Nodes outside any scrolling container are left
    /// out, as they do not scroll.
    /// </summary>
    public static int? Offset(IReadOnlyList<AndroidTreeNode> start, IReadOnlyList<AndroidTreeNode> current)
    {
        static Dictionary<string, AndroidTreeNode> Unique(IEnumerable<AndroidTreeNode> nodes) =>
            nodes.Where(node => node.VisibleToUser).GroupBy(Sized, StringComparer.Ordinal).Where(group => group.Count() == 1)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var now = Unique(current);
        var largest = 0;
        var children = Children(start);
        foreach (var container in start.Where(node => node.Scrollable && node.VisibleToUser))
        {
            var inside = new List<AndroidTreeNode>();
            var queue = new Queue<int>([container.Index]);
            while (queue.Count > 0)
            {
                foreach (var child in children.TryGetValue(queue.Dequeue(), out var list) ? list : [])
                {
                    inside.Add(child);
                    queue.Enqueue(child.Index);
                }
            }
            var first = Unique(inside);
            if (first.Count == 0)
            {
                continue;
            }
            var matched = first.Keys.Where(now.ContainsKey).ToList();
            if (matched.Count == 0)
            {
                return null;
            }
            largest = Math.Max(largest, matched.Max(key => Math.Max(Math.Abs(first[key].Bounds.Left - now[key].Bounds.Left),
                Math.Abs(first[key].Bounds.Top - now[key].Bounds.Top))));
        }
        return largest;
    }

    private static string Sized(AndroidTreeNode node) =>
        $"{Key(node)}|{node.Bounds.Right - node.Bounds.Left}x{node.Bounds.Bottom - node.Bounds.Top}";

    /// <summary>Whether a node is a surface the app draws on itself, such as a map or video, by Android's drawing view classes.</summary>
    public static bool IsDrawingSurface(AndroidTreeNode? node) =>
        node?.ClassName is { } name && (name.EndsWith("TextureView", StringComparison.Ordinal) || name.EndsWith("SurfaceView", StringComparison.Ordinal));

    /// <summary>The nodes a step's target names, where it names a label and a class, as the explorer writes targets.</summary>
    public static List<AndroidTreeNode> TargetNodes(IReadOnlyList<AndroidTreeNode> nodes, string? target)
    {
        if (target is null || NamedTarget().Match(target) is not { Success: true } match)
        {
            return [];
        }
        var label = match.Groups[1].Value;
        var kind = match.Groups[2].Value;
        return nodes.Where(node => node.VisibleToUser && (node.Text == label || node.ContentDescription == label) &&
            (node.ClassName ?? "").Split('.')[^1].Split('$')[^1] == kind.Split('$')[^1]).ToList();
    }

    private static bool Same(AndroidTreeNode node, Click click) =>
        node.ClassName == click.ClassName && node.ViewId == click.ViewId && click.Bounds is { } box && node.Bounds == box;

    private static Dictionary<int, List<AndroidTreeNode>> Children(IReadOnlyList<AndroidTreeNode> nodes)
    {
        var children = new Dictionary<int, List<AndroidTreeNode>>();
        foreach (var node in nodes.Where(node => node.Parent is not null))
        {
            if (!children.TryGetValue(node.Parent!.Value, out var list))
            {
                children[node.Parent.Value] = list = [];
            }
            list.Add(node);
        }
        return children;
    }

    // Children drawn last are on top: by drawing order, then by their place among the parent's children.
    private static IEnumerable<AndroidTreeNode> Order(Dictionary<int, List<AndroidTreeNode>> children, int parent) =>
        children.TryGetValue(parent, out var list) ? list.OrderByDescending(node => node.DrawingOrder).ThenByDescending(node => node.Index) : [];

    private static bool Inside(AndroidNodeBounds box, int x, int y) => x >= box.Left && x < box.Right && y >= box.Top && y < box.Bottom;

    private static string Key(AndroidTreeNode node) => $"{node.ClassName}|{node.ViewId}|{node.Text}|{node.ContentDescription}";

    private static string Box(AndroidNodeBounds? box) => box is null ? "(no bounds)" : $"({box.Left},{box.Top},{box.Right},{box.Bottom})";

    private static string Describe(AndroidTreeNode? node) => node is null ? "nothing" :
        $"{(node.ClassName ?? "").Split('.')[^1]} {node.ViewId?.Split('/')[^1]} \"{node.Text ?? node.ContentDescription}\" {Box(node.Bounds)}" +
        (node.Clickable ? " clickable" : "") + (node.Scrollable ? " scrollable" : "");

    private static string? Text(JsonElement? element, string name) =>
        element is { ValueKind: JsonValueKind.Object } value && value.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.String ? field.GetString() : null;

    private static int? Int(JsonElement element, string name) =>
        element.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.Number && field.TryGetInt32(out var value) ? value : null;
}
