using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Recorder.Collectors.Android;

/// <summary>
/// The explorer's one answer to where the phone is (step 3 part 4c of docs/architecture/android-screen-understanding-plan.md):
/// the placement host for one run, with a node of the navigation graph for each place of the app, made together so a node
/// and its place always match. Another app keeps a node for its package. A check (<see cref="FindAsync"/>) answers with the
/// node of the known place the phone is on, in any state; an arrival (<see cref="ArriveAsync"/>) also learns, and a new place
/// makes its node. Each placement is one marker line. A tab the trees show as another tab of a known screen, which the host
/// places on that screen's place, is a state of the screen (step 3 part 4d), bound to the place and the tab selected.
/// </summary>
internal sealed class AndroidExplorerPlaces
{
    private readonly AndroidNavigationGraph graph;
    private readonly string package;
    private readonly Func<string, bool> marker;
    private readonly string tag;
    private readonly Func<AndroidInteractionSnapshot, AndroidPlacementObservation> observe;
    private readonly Dictionary<AndroidPlace, (AndroidScreenNode Node, string? Tabs)> nodes = [];
    private readonly Dictionary<(AndroidPlace Place, string Tabs), AndroidScreenNode> tabs = [];
    private readonly Dictionary<AndroidScreenNode, AndroidPlace> places = [];
    // Nodes made for new places, named once their arrival is recorded, before the next placement.
    private readonly List<(AndroidScreenNode Node, AndroidInteractionSnapshot Shown)> unnamed = [];
    private readonly Func<AndroidScreenNode, AndroidInteractionSnapshot, CancellationToken, Task>? name;
    // Takes each placement for the explorer's own records: the outcome, arrival or check, the reason, the node bound and the line.
    private readonly Action<AndroidPlacementOutcome, bool, string, string?, string>? placed;
    // Reads the phone again once the host waited for a place to load or move into place, so what follows uses the place as
    // it is now, not as it was while it loaded.
    private readonly Func<AndroidInteractionSnapshot?>? capture;
    private (AndroidInteractionSnapshot Given, AndroidInteractionSnapshot Now)? latest;

    internal AndroidExplorerPlaces(AndroidNavigationGraph graph, string package, AndroidPlacementSettings settings, IAndroidPlacementSenses senses,
        Func<AndroidInteractionSnapshot, AndroidPlacementObservation> observe, Func<string, bool> marker, string tag,
        Func<AndroidScreenNode, AndroidInteractionSnapshot, CancellationToken, Task>? name,
        Action<AndroidPlacementOutcome, bool, string, string?, string>? placed = null, Func<AndroidInteractionSnapshot?>? capture = null,
        Action<string>? report = null)
    {
        this.placed = placed;
        this.capture = capture;
        this.graph = graph;
        this.package = package;
        this.marker = marker;
        this.tag = tag;
        this.observe = observe;
        this.name = name;
        Host = new(package, settings, senses) { Report = report };
    }

    /// <summary>
    /// The phone as read once the last placement ended, for the snapshot that placement was given: read again after the host
    /// waited for the place to load or move into place, else the snapshot itself.
    /// </summary>
    public AndroidInteractionSnapshot Now(AndroidInteractionSnapshot given) =>
        latest is { } held && ReferenceEquals(held.Given, given) ? held.Now : given;

    public AndroidPlacementHost Host { get; }

    /// <summary>The last placement, for the caller's words and the relation of a node just made.</summary>
    public AndroidPlacementOutcome? Last { get; private set; }

    /// <summary>
    /// The last placement's reason for the report: each place named by the screen bound to it, as the report names screens,
    /// not by the placement's own numbering, and with no closing full stop, as the caller ends the sentence. Null when no
    /// placement was made.
    /// </summary>
    public string? LastReason => Last is { } last ? InNames(last.Decision.Reason,
        number => nodes.FirstOrDefault(entry => entry.Key.Number == number).Value.Node?.Name) : null;

    /// <summary>
    /// <paramref name="reason"/> with each "Place N" the placement wrote, with "(another app)" where it has it, put as the
    /// name <paramref name="name"/> gives place N; a place with no name stays as written. The closing full stop is left
    /// off, so the sentence it ends up in ends once.
    /// </summary>
    internal static string InNames(string reason, Func<int, string?> name)
    {
        var named = Regex.Replace(reason, @"\bPlace (\d+)\b( \(another app\))?", match =>
            int.TryParse(match.Groups[1].ValueSpan, out var number) && name(number) is { Length: > 0 } words ? words : match.Value);
        return named.TrimEnd().TrimEnd('.').TrimEnd();
    }

    /// <summary>The place a node is bound to, or null for another app, a slide or a node made before the host.</summary>
    public AndroidPlace? PlaceOf(AndroidScreenNode node) => places.GetValueOrDefault(node);

    /// <summary>
    /// Which node each place is bound to, and the reverse, for a saved state. Left out: the nodes waiting to be named
    /// (named on their first visit instead), the last reading and outcome, and the host's last answer and counts, which
    /// are this run's.
    /// </summary>
    internal (Dictionary<AndroidPlace, (AndroidScreenNode Node, string? Tabs)> Nodes, Dictionary<(AndroidPlace Place, string Tabs), AndroidScreenNode> Tabs,
        Dictionary<AndroidScreenNode, AndroidPlace> Places) Bindings() => (new(nodes), new(tabs), new(places));

    /// <summary>Starts from a saved state's places and bindings, for a run that continues from it.</summary>
    internal void Restore(AndroidSavedExploration saved)
    {
        Host.Resolver.Restore(saved.Places, saved.LastScreen);
        foreach (var (place, bound) in saved.PlaceNodes)
        {
            nodes[place] = bound;
        }
        foreach (var (key, node) in saved.PlaceTabs)
        {
            tabs[key] = node;
        }
        foreach (var (node, place) in saved.NodePlaces)
        {
            places[node] = place;
        }
    }

    /// <summary>Places the screen exploration started on and binds it to home.</summary>
    public async Task BeginAsync(AndroidInteractionSnapshot home, CancellationToken token)
    {
        var outcome = await PlaceAsync(home, arrive: true, "the screen exploration started on", token).ConfigureAwait(false);
        if (outcome.Place is { Kind: not AndroidPlaceKind.OtherApp } place && !nodes.ContainsKey(place))
        {
            Bind(place, graph.Home, Tabs(outcome.Seen.Evidence));
            place.Name ??= graph.Home.Given;
        }
    }

    /// <summary>
    /// The node of the known place the phone is on, in any state, or null when the host does not place it on a known place;
    /// nothing new is made. Another app is its package's node, when known.
    /// </summary>
    public async Task<AndroidScreenNode?> FindAsync(AndroidInteractionSnapshot snapshot, string reason, CancellationToken token)
    {
        var outcome = await PlaceAsync(snapshot, arrive: false, reason, token).ConfigureAwait(false);
        snapshot = Now(snapshot);
        var signature = AndroidInteractionExploration.Sign(snapshot, package);
        if (snapshot.PackageName != package || outcome.Place?.Kind == AndroidPlaceKind.OtherApp)
        {
            return snapshot.PackageName == package ? null : graph.Find(signature);
        }
        // An undecided check answers with the tree channel's own choice, the place an undecided arrival learns from: a state
        // the place was not seen in, as a slide turned or a list scrolled, scores between low and accept, and the phone is
        // still on it. Below the halfway mark the choice is none, as for a new place.
        var chosen = outcome.Decision.Verdict switch
        {
            AndroidPlacementVerdict.Known => outcome.Place,
            AndroidPlacementVerdict.Undecided => Host.Resolver.TreeOnlyChoice(outcome.Tree),
            _ => null
        };
        return chosen is { } place && NodeOf(place, outcome) is { } node ? AndroidNavigationGraph.Seen(node, signature) : null;
    }

    /// <summary>
    /// The node for where the phone arrived, learnt by the host: the known place's node, or a node made for a new place.
    /// <paramref name="arrival"/> is what the trees before and after a tap in the same window as <paramref name="from"/> show:
    /// another tab of that screen, which the host takes as that place in another state where the model gives no answer, and
    /// which makes a state of the screen when the known place has another tab selected than its node's; or a panel over
    /// it, which the host takes as a new overlay where the model gives no answer. Found is true for a node made now.
    /// </summary>
    public async Task<(AndroidScreenNode Screen, bool Found)> ArriveAsync(AndroidInteractionSnapshot snapshot, string label, string reason,
        CancellationToken token, AndroidInWindowArrival? arrival = null, AndroidScreenNode? from = null)
    {
        var tab = arrival?.Relation == AndroidScreenRelation.Tab;
        var shownOn = arrival?.Relation is AndroidScreenRelation.Overlay or AndroidScreenRelation.Tab && from is not null ?
            PlaceOf(AndroidNavigationGraph.Shown(from)) : null;
        var trees = shownOn is null ? (AndroidPlacementTrees?)null : new(shownOn, tab, string.Join("; ", arrival!.Signals));
        var outcome = await PlaceAsync(snapshot, arrive: true, reason, token, trees).ConfigureAwait(false);
        if (!ReferenceEquals(Now(snapshot), snapshot))
        {
            snapshot = Now(snapshot);
            label = snapshot.PackageName == package ? AndroidScreenSignature.LabelOf(snapshot.App) : snapshot.PackageName;
        }
        var signature = AndroidInteractionExploration.Sign(snapshot, package);
        if (snapshot.PackageName != package || outcome.Place is not { } place || place.Kind == AndroidPlaceKind.OtherApp)
        {
            return graph.Arrive(signature, label);
        }
        var selected = Tabs(outcome.Seen.Evidence);
        if (nodes.TryGetValue(place, out var bound))
        {
            if (NodeOf(place, outcome) is { } known && (!tab || selected is null || !ReferenceEquals(known, bound.Node) || bound.Tabs == selected))
            {
                return (AndroidNavigationGraph.Seen(known, signature), false);
            }
            // Another tab of a known screen: a state of that screen, whose panel is investigated as a state visit of it.
            var made = graph.State(bound.Node, signature, label, selected!);
            tabs[(place, selected!)] = made;
            places[made] = place;
            marker($"Recorder app exploration {tag}: {made.Name} is a state of {bound.Node.Name}, the same place ({place.Named}) with " +
                $"\"{selected}\" selected; its panel is investigated as a state visit of that screen.");
            return (made, true);
        }
        var fresh = graph.Make(signature, label);
        Bind(place, fresh, selected);
        unnamed.Add((fresh, snapshot));
        return (fresh, true);
    }

    /// <summary>
    /// The relation of a node just made in the same window as the screen the tap was on: the model's kind when it answered
    /// for this new place, with the panel from the trees where they show one and the whole window otherwise; else the trees'
    /// relation, as before. Null for none.
    /// </summary>
    public AndroidInWindowArrival? Relation(AndroidInWindowArrival? arrival, AndroidInteractionSnapshot after)
    {
        if (Last is not { Decision: { By: "model", Verdict: AndroidPlacementVerdict.New, NewKind: { } kind } } || arrival?.Relation == AndroidScreenRelation.Tab)
        {
            return arrival;
        }
        if (kind == AndroidPlaceKind.Overlay)
        {
            if (arrival?.Relation == AndroidScreenRelation.Overlay)
            {
                return arrival;
            }
            return new(AndroidScreenRelation.Overlay, [.. arrival?.Signals ?? [],
                "the model judged it an overlay over the screen it opened from, and the trees showed no panel, so its area is the whole " +
                "window (inference from the model)"]) { Panel = after.App.Window.Bounds };
        }
        if (arrival?.Relation == AndroidScreenRelation.Overlay)
        {
            marker($"Recorder app exploration {tag}: the trees showed a panel over the screen, but the model judged a screen of its own; " +
                "it is taken as a screen (inference from the model).");
            return null;
        }
        return arrival;
    }

    /// <summary>
    /// The relation of a node just made in a new window of the app, not the window the tap was on: an overlay when the model
    /// answered for this new place that it is an overlay or a full-screen overlay, over the known screen it named beneath,
    /// or else over the screen the tap was on. Such a window has no panel of its own inside another window, so none is
    /// given. Null when the model did not judge it an overlay.
    /// </summary>
    public (AndroidInWindowArrival Arrival, AndroidScreenNode Over)? NewWindow(AndroidScreenNode from)
    {
        if (Last is not { Decision: { By: "model", Verdict: AndroidPlacementVerdict.New, NewKind: AndroidPlaceKind.Overlay } decision })
        {
            return null;
        }
        var named = decision.Over is { } number ? places.Where(entry => entry.Value.Number == number).Select(entry => entry.Key)
            .OrderBy(node => node.StateOf is null ? 0 : 1).FirstOrDefault() : null;
        var over = named is { Kind: AndroidScreenKind.Screen } ? named.StateOf ?? named : from;
        return (new(AndroidScreenRelation.Overlay, [
            $"it opened in a window of its own, and the model judged it an overlay over {over.Name}, which it closes back to " +
            "(inference from the model)"]), over);
    }

    /// <summary>
    /// Keeps a picker the tap opened as an overlay over the place it opened over, as the graph keeps it, so later questions
    /// see it as one (stage 3a, change 9).
    /// </summary>
    public void Picker(AndroidScreenNode node, AndroidScreenNode over, string evidence)
    {
        if (places.TryGetValue(node, out var place) && place.Kind == AndroidPlaceKind.Screen &&
            PlaceOf(AndroidNavigationGraph.Shown(over)) is { } under && !ReferenceEquals(place, under))
        {
            place.Overlay(under.Number, $"it is a picker that opened over {under.Label}: {evidence}");
            marker($"Recorder app exploration {tag}: {place.Label} is kept as an overlay over {under.Label}, as it is a picker.");
        }
    }

    /// <summary>The state facts the placement's tree channel reads in a tree, such as the tab selected, in words; empty when none.</summary>
    public string Facts(AndroidInteractionSnapshot snapshot) => observe(snapshot).Evidence.FactLine;

    /// <summary>Null when the two trees show the same tabs selected, else the tabs selected in <paramref name="now"/>, in words.</summary>
    public string? SameTabs(AndroidInteractionSnapshot start, AndroidInteractionSnapshot now)
    {
        var then = Tabs(observe(start).Evidence);
        var selected = Tabs(observe(now).Evidence);
        return then == selected ? null : selected is null ? "no tab" : $"\"{selected}\"";
    }

    /// <summary>Keeps a node's name and understanding on its place, once the model gave them.</summary>
    public void Named(AndroidScreenNode node)
    {
        // A state is its screen's place: the screen's understanding names the place, not the state's.
        if (node.StateOf is null && places.TryGetValue(node, out var place) && node.Understanding is { } understanding)
        {
            place.Understanding = understanding;
            place.Name = node.Given ?? understanding.Name;
        }
    }

    private async Task<AndroidPlacementOutcome> PlaceAsync(AndroidInteractionSnapshot snapshot, bool arrive, string reason, CancellationToken token,
        AndroidPlacementTrees? trees = null)
    {
        await NameAsync(token).ConfigureAwait(false);
        var outcome = await Host.PlaceAsync(observe(snapshot), arrive, reason, token, trees).ConfigureAwait(false);
        Last = outcome;
        latest = outcome.Wait is not null && capture?.Invoke() is { } now ? (snapshot, now) : null;
        var boundName = outcome.Place is { } place && NodeOf(place, outcome) is { } bound ? bound.Name : null;
        var node = boundName is null ? "" : $"; node {boundName}";
        marker($"{outcome.Line}{node}; {(arrive ? "arrival" : "check")}: {reason}.");
        placed?.Invoke(outcome, arrive, reason, boundName, outcome.Line);
        if (outcome.Reply is { } reply)
        {
            marker($"Recorder placement answer: {reply.ToJson()}");
        }
        return outcome;
    }

    /// <summary>Names the nodes made for new places, so the next question already has their names and descriptions.</summary>
    private async Task NameAsync(CancellationToken token)
    {
        if (name is null)
        {
            unnamed.Clear();
            return;
        }
        while (unnamed.Count > 0)
        {
            var (node, shown) = unnamed[0];
            unnamed.RemoveAt(0);
            await name(node, shown, token).ConfigureAwait(false);
            Named(node);
            if (node.Understanding is null)
            {
                // Asked again on its first visit, with its mapped pictures.
                node.UnderstandingAsked = false;
                node.UnderstandingProblem = null;
            }
        }
    }

    /// <summary>
    /// The model's reading of the place from the last placement, when that placement put the phone on
    /// <paramref name="screen"/>; null when it put the phone elsewhere or carried no reading, so no screen is given another's.
    /// </summary>
    public AndroidPlaceReading? ReadingOn(AndroidScreenNode screen) =>
        Last is { Place: { } place } outcome && NodeOf(place, outcome) is { } node && ReferenceEquals(node, screen) ? outcome.Reading : null;

    private AndroidScreenNode? NodeOf(AndroidPlace place, AndroidPlacementOutcome outcome) =>
        Tabs(outcome.Seen.Evidence) is { } selected && tabs.TryGetValue((place, selected), out var tab) ? tab :
            nodes.TryGetValue(place, out var bound) ? bound.Node : null;

    private void Bind(AndroidPlace place, AndroidScreenNode node, string? selected)
    {
        nodes[place] = (node, selected);
        places[node] = place;
    }

    /// <summary>
    /// The tabs selected, in words, or null when the tree shows no tab row. Each is the chosen tab's label alone: a row
    /// that content slid over or scrolled off the screen still has that tab chosen, so the phone is still in that state.
    /// </summary>
    private static string? Tabs(AndroidPlaceEvidence evidence) =>
        evidence.Tabs.Count == 0 ? null : string.Join("; ", evidence.Tabs.Select(tab => tab.Chosen));
}

/// <summary>
/// The placement host's senses on the phone: the model through the app, and the tree and picture read through the settle
/// wait. Times are in ticks of a clock that a test can drive.
/// </summary>
internal sealed class AndroidLivePlacementSenses(Func<AndroidPlacementQuestion, CancellationToken, Task<AndroidPlacementModelReply>>? ask,
    Func<AndroidPlacementObservation?> read, Func<TimeSpan, CancellationToken, Task> wait, Func<long> now, AndroidPlacementSettings settings,
    Func<int, string?>? windowClass = null, Func<CancellationToken, Task<AndroidFrontTask?>>? frontTask = null)
    : IAndroidPlacementSenses
{
    /// <summary>
    /// The class Android named the window in front by when it showed it, and the activity its activity manager lists as
    /// resumed in front, read once the window's class is known; null when Android named no class for the window.
    /// </summary>
    public async Task<AndroidWindowOrigin?> OriginAsync(AndroidPlacementObservation seen, CancellationToken token)
    {
        if (seen.Evidence.WindowId is not { } window || windowClass?.Invoke(window) is not { Length: > 0 } named)
        {
            return null;
        }
        AndroidFrontTask? task = null;
        try
        {
            task = frontTask is null ? null : await frontTask(token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !token.IsCancellationRequested)
        {
            task = null;
        }
        return new(named, task?.TopActivity);
    }

    public async Task<AndroidPlacementModelReply?> AskAsync(AndroidPlacementQuestion question, AndroidPlacementObservation seen, CancellationToken token)
    {
        if (ask is null)
        {
            return null;
        }
        try
        {
            return await ask(question, token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !token.IsCancellationRequested)
        {
            return new("the model question failed", null);
        }
    }

    /// <summary>
    /// Reads the tree and picture every <see cref="AndroidPlacementSettings.ReadEvery"/> through the settle wait, then
    /// judges the tree with <see cref="AndroidSettle.Settled"/> and the picture with <see cref="AndroidPictureArea.Still"/>.
    /// </summary>
    public async Task<(bool Settled, bool? Still)> SettleAsync(AndroidPlacementObservation seen, CancellationToken token)
    {
        var readings = new List<AndroidSettle.Reading> { Reading(seen) };
        var pictures = new List<(long Time, AndroidLivePreviewFrame Picture)>();
        if (seen.Picture is { } first)
        {
            pictures.Add((seen.Time, first));
        }
        var last = seen.Whole;
        var waited = TimeSpan.Zero;
        while (waited < settings.SettleWait)
        {
            var step = settings.ReadEvery < settings.SettleWait - waited ? settings.ReadEvery : settings.SettleWait - waited;
            await wait(step, token).ConfigureAwait(false);
            waited += step;
            if (read() is not { } next)
            {
                // No app tree to read: what was seen did not settle.
                return (false, seen.Picture is null ? null : false);
            }
            readings.Add(Reading(next));
            if (next.Picture is { } picture && !ReferenceEquals(next.Whole, last))
            {
                pictures.Add((next.Time, picture));
                last = next.Whole;
            }
        }
        var settled = AndroidSettle.Settled(readings, 0, settings.SettleWait, now());
        bool? still = seen.Picture is null ? null :
            AndroidPictureArea.Still(pictures, seen.Time, settings.SettleWait, settings.PictureShare, settings.PictureTolerance);
        return (settled, still);
    }

    public async Task<AndroidPlacementObservation?> AgainAsync(AndroidPlacementObservation seen, CancellationToken token)
    {
        await wait(settings.SettleWait, token).ConfigureAwait(false);
        return read();
    }

    /// <summary>The explorer names a new place's node once its arrival is recorded (see <see cref="AndroidExplorerPlaces"/>).</summary>
    public Task UnderstandAsync(AndroidPlace place, AndroidPlacementObservation seen, IReadOnlyList<AndroidPlace> places, CancellationToken token) =>
        Task.CompletedTask;

    private static AndroidSettle.Reading Reading(AndroidPlacementObservation seen) =>
        new(seen.Time, seen.Content, seen.Evidence.Keyboard, seen.Evidence.Partial);

    /// <summary>The host's clock in ticks, from the Stopwatch.</summary>
    internal static long Ticks(long stopwatch) => (long)(stopwatch * ((double)TimeSpan.TicksPerSecond / Stopwatch.Frequency));
}
