using System.Diagnostics;

namespace Recorder.Collectors.Android;

/// <summary>
/// Where the phone is, for app exploration (step 3 part 4c of docs/architecture/android-screen-understanding-plan.md): every
/// check and arrival asks the placement host of the run, through <see cref="AndroidExplorerPlaces"/>. With no model wired
/// the host's tree channel decides.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    private Func<AndroidPlacementQuestion, CancellationToken, Task<AndroidPlacementModelReply>>? _placeWith;
    private AndroidPlacementSettings _placementSettings = new();
    private Func<TimeSpan, CancellationToken, Task> _placementWait = Task.Delay;
    // Ticks a test's wait has added to the clock, so the settle wait passes in tests without waiting.
    private long _placementSkew;
    private AndroidExplorerPlaces? _places;
    // The screens put back to the state they were investigated in, with the content each was read in then and how far its
    // testing was, so the same state read again with testing no further on, which putting back did not change for good, is
    // not put back again: a no-progress guard.
    private readonly HashSet<(AndroidScreenNode Screen, string Content, AndroidScreenProgress Progress, AndroidInvestigationPasses Pending)> _putBack = [];
    // The put backs that left the content as it was, never tried again from that content, and the put back under way, judged
    // at the placing after it.
    private readonly HashSet<(AndroidScreenNode Screen, string Content)> _putBackFailed = [];
    private (AndroidScreenNode Screen, string Content)? _puttingBack;

    /// <summary>
    /// How the recorder asks the model where the phone is, at every placement decision in the app. Without it, the
    /// resolver's tree channel decides alone.
    /// </summary>
    public void PlaceScreensWith(Func<AndroidPlacementQuestion, CancellationToken, Task<AndroidPlacementModelReply>>? ask) => _placeWith = ask;

    /// <summary>The placement settings for later runs, and for tests, a wait that moves the placement clock on instead of waiting.</summary>
    internal void ConfigurePlacement(AndroidPlacementSettings settings) => _placementSettings = settings;

    private long PlacementNow() => AndroidLivePlacementSenses.Ticks(Stopwatch.GetTimestamp()) + Interlocked.Read(ref _placementSkew);

    private void VirtualPlacementWait() => _placementWait = (span, _) =>
    {
        Interlocked.Add(ref _placementSkew, span.Ticks);
        return Task.CompletedTask;
    };

    private AndroidPlacementObservation Observe(AndroidInteractionSnapshot snapshot) =>
        AndroidPlacementObservation.Of(snapshot.Tree.Index, snapshot.Tree, snapshot.Frame,
            AndroidLivePlacementSenses.Ticks(snapshot.CapturedAt) + Interlocked.Read(ref _placementSkew));

    /// <summary>The tree and picture now, or null when no observed tree is held.</summary>
    private AndroidPlacementObservation? ObserveNow()
    {
        var current = _tree.Current;
        return current.State != AndroidLiveTreeState.Observed ? null :
            AndroidPlacementObservation.Of(current.Index, current, _preview.Current.Frame, PlacementNow());
    }

    /// <summary>
    /// Starts the run's placement host and binds home to its first place; or, for a run that continues, starts it from the
    /// saved places and bindings, with the values put back and the controls learnt to hold a value.
    /// </summary>
    private async Task BeginPlacesAsync(AndroidNavigationGraph graph, AndroidInteractionSnapshot home, Func<string, bool> marker,
        IProgress<string>? progress, string tag, CancellationToken token, AndroidSavedExploration? continuing = null)
    {
        _putBack.Clear();
        _putBackFailed.Clear();
        _movedBackTo.Clear();
        _puttingBack = null;
        if (continuing is not null)
        {
            _putBack.UnionWith(continuing.PutBack);
            _putBackFailed.UnionWith(continuing.PutBackFailed);
            _movedBackTo.UnionWith(continuing.MovedBackTo);
            _valueControls.UnionWith(continuing.ValueControls);
        }
        var senses = new AndroidLivePlacementSenses(_placeWith, ObserveNow, (span, wait) => _placementWait(span, wait), PlacementNow,
            _placementSettings, _signals.WindowClass,
            _exploreModes is { } modes ? wait => modes.FrontTaskAsync(wait) : null);
        // With the model asked where the phone is, each new place is understood as soon as its arrival is recorded, so the
        // next question has its name and description; otherwise on its first visit, as before.
        Func<AndroidScreenNode, AndroidInteractionSnapshot, CancellationToken, Task>? name = _placeWith is null ? null :
            (node, shown, wait) => UnderstandAsync(graph, node, shown, null, marker, progress, tag, wait);
        _places = new(graph, home.PackageName, _placementSettings, senses, Observe, marker, tag, name,
            (outcome, arrival, reason, node, line) => Placed(outcome, arrival, reason, node, line), Capture,
            words => progress?.Report(words));
        if (continuing is null)
        {
            await _places.BeginAsync(home, token).ConfigureAwait(false);
        }
        else
        {
            _places.Restore(continuing);
        }
    }

    /// <summary>
    /// The phone as read once the placement of <paramref name="snapshot"/> ended: read again when the host waited for the
    /// place to load or move into place, so what follows uses the place loaded; else the snapshot itself.
    /// </summary>
    private AndroidInteractionSnapshot Loaded(AndroidInteractionSnapshot snapshot) => _places?.Now(snapshot) ?? snapshot;

    /// <summary>The node of the known screen the phone is on, in any state, or null; nothing is added.</summary>
    private async Task<AndroidScreenNode?> FindAsync(AndroidNavigationGraph graph, AndroidInteractionSnapshot snapshot, string package,
        string reason, CancellationToken token) =>
        _places is { } places ? await places.FindAsync(snapshot, reason, token).ConfigureAwait(false) : graph.Find(Sign(snapshot, package));

    /// <summary>The node for where the phone arrived, a new one for a new place; Found is true for a node made now.</summary>
    private async Task<(AndroidScreenNode Screen, bool Found)> ArriveAsync(AndroidNavigationGraph graph, AndroidInteractionSnapshot snapshot,
        string package, string reason, CancellationToken token, AndroidInWindowArrival? arrival = null, AndroidScreenNode? from = null) =>
        _places is { } places ? await places.ArriveAsync(snapshot, Label(snapshot, package), reason, token, arrival, from).ConfigureAwait(false) :
            graph.Arrive(Sign(snapshot, package), Label(snapshot, package));

    /// <summary>
    /// The node after a dialog closed: the host decides. When it places the tree on the screen below, the report says how the
    /// tree differed from that screen as first read; when Android's window says it is the screen below and the host does
    /// not, the marker says so.
    /// </summary>
    private async Task<(AndroidScreenNode Screen, bool Found)> ArriveAfterDialogAsync(AndroidNavigationGraph graph, AndroidScreenNode dialog,
        AndroidScreenNode? below, AndroidInteractionSnapshot snapshot, string package, Func<string, bool> marker, string tag, CancellationToken token)
    {
        if (_places is null)
        {
            return graph.ArriveAfterDialog(dialog, below, Sign(snapshot, package), Label(snapshot, package));
        }
        var signature = Sign(snapshot, package);
        var windowSays = AndroidNavigationGraph.WindowSaysBelow(dialog, below, signature);
        var arrived = await ArriveAsync(graph, snapshot, package, $"after {dialog.Name} closed", token).ConfigureAwait(false);
        if (below is not null && ReferenceEquals(arrived.Screen, below))
        {
            graph.HeldAfterDialog(dialog, below, signature);
        }
        else if (windowSays)
        {
            marker($"Recorder app exploration {tag}: after {dialog.Name} closed, Android listed the app in the window {below!.Name} was " +
                $"last read from, but the placement took the phone to be on {arrived.Screen.Name} (observation from the window list; " +
                "the placement decided).");
        }
        return arrived;
    }
}
