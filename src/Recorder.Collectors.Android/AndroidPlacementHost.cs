using System.Globalization;
using Area = (int Left, int Top, int Right, int Bottom);
using System.Security.Cryptography;
using System.Text;

namespace Recorder.Collectors.Android;

/// <summary>
/// What the placement host reads at one decision: the tree channel's evidence from the app window in front and Android's
/// window list, the tree's content as the settle rule compares it, the windows, the whole picture and the app's part of it,
/// and the time in ticks. The evidence is read as not settled; whether it settled is judged only when it matters.
/// </summary>
public sealed record AndroidPlacementObservation
{
    public required AndroidPlaceEvidence Evidence { get; init; }
    public required string Content { get; init; }
    public AndroidLiveWindowSnapshot? Front { get; init; }
    public required IReadOnlyList<AndroidLiveWindowSnapshot> Windows { get; init; }
    public AndroidLivePreviewFrame? Whole { get; init; }

    /// <summary>The app's part of the picture, without Android's bars, or null with no picture.</summary>
    public AndroidLivePreviewFrame? Picture { get; init; }

    public required long Time { get; init; }

    /// <summary>
    /// Reads an observation from a tree snapshot and the picture shown with it: the app window in front as TalkBack's scope
    /// finds it, its package, and the evidence as <see cref="AndroidPlaceEvidence.Of"/> reads it, or another window's
    /// evidence when no app window with a package is in front.
    /// </summary>
    public static AndroidPlacementObservation Of(long? tree, AndroidLiveTreeSnapshot snapshot, AndroidLivePreviewFrame? whole, long time)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var front = AndroidTalkBackScope.ActiveApp(snapshot);
        var package = front?.Items?.Nodes.FirstOrDefault()?.PackageName;
        var evidence = front is null || package is null ? AndroidPlaceEvidence.Outside(tree, package, front?.Window.Id) :
            AndroidPlaceEvidence.Of(tree, front, package, snapshot.Windows, settled: false);
        return new()
        {
            Evidence = evidence,
            Content = AndroidSettle.ContentOf(front?.Items?.Nodes ?? []),
            Front = front,
            Windows = snapshot.Windows,
            Whole = whole,
            Picture = whole is null ? null : AndroidPictureArea.AppPart(whole, snapshot.Windows.Select(entry => entry.Window).ToArray()),
            Time = time
        };
    }
}

/// <summary>
/// What the placement host needs from the phone or from a recording: the model's answer to a placement question, whether a
/// tree settled and the picture stayed still over the settle wait, the tree and picture read again after the settle wait,
/// and the model's understanding of a new place. A live run waits and reads; a replay reads them from the recording and
/// stored answers. Nothing here knows any app.
/// </summary>
public interface IAndroidPlacementSenses
{
    /// <summary>The model's answer, or null when no model is wired, in which case the tree channel decides.</summary>
    Task<AndroidPlacementModelReply?> AskAsync(AndroidPlacementQuestion question, AndroidPlacementObservation seen, CancellationToken token);

    /// <summary>
    /// Whether the tree settled over the settle wait from the observation, and whether the app's part of the picture stayed
    /// still (null with no picture).
    /// </summary>
    Task<(bool Settled, bool? Still)> SettleAsync(AndroidPlacementObservation seen, CancellationToken token);

    /// <summary>The tree and picture read again after the settle wait, or null when they cannot be read again.</summary>
    Task<AndroidPlacementObservation?> AgainAsync(AndroidPlacementObservation seen, CancellationToken token);

    /// <summary>
    /// What Android says of the app window in front: the class it named the window by and the activity resumed in front, or
    /// null when Android said nothing that was read, as in a recording made before this was read.
    /// </summary>
    Task<AndroidWindowOrigin?> OriginAsync(AndroidPlacementObservation seen, CancellationToken token) => Task.FromResult<AndroidWindowOrigin?>(null);

    /// <summary>Understands and names a new place, as step 2 does, setting its understanding and name when the model answers.</summary>
    Task UnderstandAsync(AndroidPlace place, AndroidPlacementObservation seen, IReadOnlyList<AndroidPlace> places, CancellationToken token);
}

/// <summary>
/// One placement by the host: what was read, the tree channel's placement, the decision, the place (null when a check found
/// a new place and did not learn it), what was kept, the model's last reply, whether the tree settled and the picture
/// stayed still where that was judged, how many times the model was asked, and each ask again in words.
/// </summary>
public sealed record AndroidPlacementOutcome(AndroidPlacementObservation Seen, AndroidPlacement Tree, AndroidPlacementDecision Decision,
    AndroidPlace? Place, string Kept, AndroidPlacementModelReply? Reply, bool? Settled, bool? Still, int Asks, IReadOnlyList<string> Again)
{
    /// <summary>The wait for the place to load or move into place, or null when it was neither.</summary>
    public AndroidPlacementWait? Wait { get; init; }

    /// <summary>
    /// The model's reading of the place at this decision, from its last answer, with boxes in phone pixels: the layers it
    /// saw over the place's own content and the areas the app draws itself, marked map or not. Null when the answer carried
    /// no reading, as an answer to the question in the order before caching, when the model gave no usable answer, or
    /// when the windows do not give the app's rows. Phase 1, step 1 of docs/architecture/android-exploration-pre-retest-plan.md.
    /// </summary>
    public AndroidPlaceReading? Reading => Reply?.Answer is { } answer ?
        AndroidPlaceReading.Of(answer, [.. Seen.Windows.Select(entry => entry.Window)]) : null;

    /// <summary>Whether the phone is on <paramref name="place"/>, in any of its states.</summary>
    public bool On(AndroidPlace place) => Decision.Verdict == AndroidPlacementVerdict.Known && ReferenceEquals(Place, place);

    /// <summary>The placement in words, as one marker line.</summary>
    public string Line
    {
        get
        {
            var text = new StringBuilder("Recorder placement: ");
            text.Append(Place?.Named ?? "a new place, not learnt").Append("; ")
                .Append(Decision.Verdict.ToString().ToLowerInvariant()).Append(" by the ").Append(Decision.By).Append(" channel (")
                .Append(Decision.Agreement).Append("); the tree channel says ").Append(Tree.Verdict.ToString().ToLowerInvariant())
                .Append(Tree.Place is { } treePlace ? $" {treePlace.Label}" : "")
                .Append(CultureInfo.InvariantCulture, $", top {Tree.Top:0.000}, margin {Tree.Margin:0.000}");
            if (Seen.Evidence.FactLine is { Length: > 0 } facts)
            {
                text.Append("; state ").Append(facts);
            }
            if (Reply?.Answer is { } answer)
            {
                text.Append("; the model answered ").Append(answer.Summary);
                if (answer.Overlays.Count > 0)
                {
                    text.Append(", with overlays ").Append(string.Join(", ", answer.Overlays));
                }
                if (Reading is { } reading)
                {
                    text.Append("; ").Append(reading.Line);
                }
            }
            else if (Reply?.Problem is { } problem)
            {
                text.Append("; the model gave no usable answer (").Append(problem).Append(')');
            }
            if (Asks > 1)
            {
                text.Append(CultureInfo.InvariantCulture, $"; asked {Asks} times");
            }
            if (Settled is { } settled)
            {
                text.Append(settled ? "; the tree settled" : "; the tree did not settle");
            }
            if (Still is { } still)
            {
                text.Append(still ? ", the picture was still" : ", the picture moved");
            }
            if (Wait is { } waited)
            {
                text.Append(CultureInfo.InvariantCulture, $"; waited {waited.Lasted.TotalSeconds:0.#} s, {waited.Reads} reading(s), for it to ")
                    .Append(waited.Kind == "loading" ? "finish loading" : "move into place").Append(", until ").Append(waited.Ended)
                    .Append(waited.Loading is null ? "" : ", its loading state kept");
            }
            text.Append("; kept ").Append(Kept).Append(' ').Append(Decision.Reason);
            return text.ToString();
        }
    }
}

/// <summary>
/// A wait while a place loaded or moved into place: loading or transition, when it was first and last read, in ticks, how
/// many readings it took, how it ended, and the loading state kept on the place, or null for a transition.
/// </summary>
public sealed record AndroidPlacementWait(string Kind, long From, long To, int Reads, string Ended, AndroidPlaceLoading? Loading)
{
    public TimeSpan Lasted => TimeSpan.FromTicks(Math.Max(0, To - From));
}

/// <summary>
/// The explorer's one answer to where the phone is, for one run: it places what was read with the resolver's tree channel,
/// asks the model at every decision in the app, decides, and learns, as a replay of a recording does with the same code.
/// The same question as the last one has the last answer, as nothing it depends on has changed. Loading and a transition
/// are states of the place decided: while either shows, the host keeps the place, reads again after the settle wait and
/// asks again only when what it reads changed, not for a spinner turning in place. Loading ends when the place has loaded,
/// or when the tester stops the run, or at <see cref="AndroidPlacementSettings.LoadingWaitCap"/> when set; the first
/// loading reading is kept on the place as its loading state. A transition ends when the tree and picture are still. When
/// the model answers unclear, it reads again after the settle wait and asks again, until the model repeats an answer while
/// the tree channel's verdict and place are the same as at an earlier ask, which is no progress, and the tree channel
/// decides; <see cref="AndroidPlacementSettings.AskAgainCap"/> caps the asks when set. An answer not in the form asked is
/// asked again at once, with that answer and the rule it broke with the exact fault named, until the model gives one in
/// the form asked or breaks a rule it broke before for the same reading, which is no progress, and the tree channel
/// decides; the same cap holds. Whether the tree settled and the
/// picture stayed still is judged only when a decision could keep something that depends on it. A check (not an arrival)
/// learns only from a known place, and does not make a new one.
/// </summary>
public sealed class AndroidPlacementHost(string appPackage, AndroidPlacementSettings settings, IAndroidPlacementSenses senses)
{
    private readonly AndroidPlacementResolver resolver = new(appPackage, settings);
    private (string Key, AndroidPlacementModelReply Reply)? last;

    public AndroidPlacementResolver Resolver => resolver;
    public IReadOnlyList<AndroidPlace> Places => resolver.Places;

    /// <summary>Questions sent to the model.</summary>
    public int Asked { get; private set; }

    /// <summary>Questions the same as the last one, which had its answer.</summary>
    public int Reused { get; private set; }

    /// <summary>
    /// Places what was read. <paramref name="trees"/> is what the trees before and after a tap in the same window show, a
    /// panel over a place or another tab of it; it decides only where the model gives no answer
    /// (<see cref="AndroidPlacementResolver.WithTrees"/>).
    /// </summary>
    public async Task<AndroidPlacementOutcome> PlaceAsync(AndroidPlacementObservation seen, bool arrive, string reason, CancellationToken token,
        AndroidPlacementTrees? trees = null)
    {
        ArgumentNullException.ThrowIfNull(seen);
        var asks = 0;
        var again = new List<string>();
        var heard = new HashSet<(AndroidPlacementVerdict Said, AndroidPlacementVerdict Tree, int? Place)>();
        AndroidPlacementModelReply? reply = null;
        // The reading the model was last asked about, the reading before this one in a wait, the area of the picture that
        // moved from one reading to the next while the place stayed loading, as a spinner or loading animation does in its
        // own area, and the indicator's area as the model last gave it.
        AndroidPlacementObservation? asked = null, previous = null;
        Area? moving = null;
        IReadOnlyList<int>? indicated = null;
        Waited? wait = null;
        while (true)
        {
            var placement = resolver.Place(seen.Evidence);
            var waitingBefore = wait?.Kind;
            var step = previous?.Picture is { } last && seen.Picture is { } current ?
                AndroidPictureArea.Changed(last, current, settings.PictureTolerance) : null;
            if (asked is null || Changed(asked, previous, seen, moving, Scaled(indicated, seen.Picture), waitingBefore))
            {
                (reply, var used) = await AskUsableAsync(seen, placement, asks, token).ConfigureAwait(false);
                asks += used;
                asked = seen;
            }
            var decision = resolver.Decide(placement, reply);
            indicated = decision.IndicatorBox;
            if (decision.By != "model" && seen.Evidence.Package == appPackage && seen.Evidence.Facts.Any(fact => fact.Type == "loading"))
            {
                decision = decision with
                {
                    Waiting = "loading",
                    Reason = decision.Reason + " The tree shows a progress bar Android reports as visible, so it is still loading (observation from the tree)."
                };
            }
            if (decision.Waiting is { } waiting && decision.Verdict is AndroidPlacementVerdict.Known or AndroidPlacementVerdict.New)
            {
                wait ??= new(seen.Time);
                wait.Kind = waiting;
                wait.To = seen.Time;
                wait.Reads++;
                if (waiting == "loading")
                {
                    wait.Loading ??= (seen, decision);
                    // Still loading after this reading: what moved since the last one is the indicator's own movement.
                    moving = Union(moving, step);
                }
                if (waiting == "transition" && ReferenceEquals(asked, seen) && previous is not null && Same(previous, seen))
                {
                    // Asked again once the tree and picture were unchanged over the settle wait: the view is not moving, so it is in place.
                    decision = decision with
                    {
                        Waiting = null,
                        Reason = decision.Reason + " The tree and picture were unchanged over the settle wait (observation), so the view is taken as in place."
                    };
                    wait.Ended = "the view was still";
                }
                else if (waiting == "loading" && settings.LoadingWaitCap is { } cap && seen.Time - wait.From >= cap.Ticks)
                {
                    decision = decision with
                    {
                        Reason = decision.Reason + string.Create(CultureInfo.InvariantCulture,
                            $" It was still loading after {cap.TotalSeconds:0.#} s, the cap set for the loading wait, so the wait ended.")
                    };
                    wait.Ended = "the loading wait's cap";
                }
                else
                {
                    Report?.Invoke(Waiting(decision, waiting, seen.Time - wait.From));
                    var next = await senses.AgainAsync(seen, token).ConfigureAwait(false);
                    if (next is not null)
                    {
                        previous = seen;
                        seen = next;
                        continue;
                    }
                    wait.Ended = "the tree and picture could not be read again";
                }
            }
            else if (decision.By == "model" && decision.Verdict == AndroidPlacementVerdict.Undecided)
            {
                if (!heard.Add((decision.Verdict, placement.Verdict, placement.Place?.Number)))
                {
                    decision = AndroidPlacementResolver.NoProgress(placement, decision);
                }
                else if (settings.AskAgainCap is { } cap && asks >= cap)
                {
                    decision = decision with
                    {
                        Reason = decision.Reason + string.Create(CultureInfo.InvariantCulture,
                            $" The model was asked {asks} times, the cap set for asking again, so the decision stays open.")
                    };
                }
                else if (await senses.AgainAsync(seen, token).ConfigureAwait(false) is { } next)
                {
                    again.Add(decision.Reason);
                    previous = null;
                    asked = null;
                    moving = null;
                    seen = next;
                    continue;
                }
            }
            if (wait is not null && wait.Ended is null)
            {
                wait.To = seen.Time;
                wait.Ended = wait.Kind == "loading" ? "it loaded" : "the view was in place";
            }
            if (resolver.AsksWindow(decision, seen.Evidence))
            {
                decision = resolver.WithWindow(decision, seen.Evidence, await senses.OriginAsync(seen, token).ConfigureAwait(false));
            }
            decision = resolver.WithTrees(placement, decision, trees);
            var outcome = await FinishAsync(seen, placement, decision, reply, arrive, reason, asks, again, token).ConfigureAwait(false);
            if (wait is null)
            {
                return outcome;
            }
            var held = wait.Loading is var (loading, shown) && outcome.Place is { Kind: not AndroidPlaceKind.OtherApp } ?
                new AndroidPlaceLoading(loading.Evidence, loading.Picture, shown.Indicator, shown.IndicatorBox, ProgressBars(loading),
                    shown.By, loading.Time, wait.To, wait.Ended!) : null;
            if (held is not null)
            {
                outcome.Place!.Loaded(held);
            }
            return outcome with { Wait = new(wait.Loading is null ? "transition" : "loading", wait.From, wait.To, wait.Reads, wait.Ended!, held) };
        }
    }

    /// <summary>Takes the host's words while it waits for a place to load or move into place, for the tester to see.</summary>
    public Action<string>? Report { get; init; }

    // The smallest area holding both, or either alone.
    private static Area? Union(Area? first, Area? second) =>
        first is not { } a ? second : second is not { } b ? a :
            (Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));

    // The indicator's area the model gave, in thousandths, in the picture's own pixels, with a margin of a fiftieth of the
    // picture on each side, as a model's box is not exact.
    private static Area? Scaled(IReadOnlyList<int>? box, AndroidLivePreviewFrame? picture)
    {
        if (box is not [var left, var top, var right, var bottom] || picture is null)
        {
            return null;
        }
        var (w, h) = (picture.Width, picture.Height);
        var (mx, my) = (Math.Max(1, w / 50), Math.Max(1, h / 50));
        return (Math.Max(0, left * w / 1000 - mx), Math.Max(0, top * h / 1000 - my), Math.Min(w, (right * w + 999) / 1000 + mx),
            Math.Min(h, (bottom * h + 999) / 1000 + my));
    }

    // Whether the reading is worth asking about again during a wait: in a transition, only once the view is still, as the
    // tree and picture are unchanged over the settle wait; while loading, once the tree's content changed since the ask, the
    // picture changed outside both the area seen moving and the indicator's area the model gave, or what was seen moving
    // stopped, as when a spinner goes. A spinner turning in place, or a loading message standing still, asks nothing new.
    private bool Changed(AndroidPlacementObservation asked, AndroidPlacementObservation? previous, AndroidPlacementObservation seen,
        Area? moving, Area? indicator, string? waiting)
    {
        if (waiting is null)
        {
            return !ReferenceEquals(asked, seen);
        }
        if (waiting == "transition")
        {
            return previous is not null && Same(previous, seen);
        }
        if (asked.Content != seen.Content)
        {
            return true;
        }
        if (asked.Picture is not { } then || seen.Picture is not { } now)
        {
            return false;
        }
        if (!AndroidPictureArea.SameOutside(then, now, Union(moving, indicator), settings.PictureShare, settings.PictureTolerance))
        {
            return true;
        }
        return moving is not null && previous?.Picture is { } before && AndroidPictureArea.Same(before, now, settings.PictureShare, settings.PictureTolerance);
    }

    // Whether two readings show the same: the tree's content and, where both have one, the picture.
    private bool Same(AndroidPlacementObservation first, AndroidPlacementObservation second) =>
        first.Content == second.Content && (first.Picture is not { } a || second.Picture is not { } b ||
            AndroidPictureArea.Same(a, b, settings.PictureShare, settings.PictureTolerance));

    private static string Waiting(AndroidPlacementDecision decision, string waiting, long ticks)
    {
        var name = decision.Place?.Named ?? (decision.NewKind == AndroidPlaceKind.Screen ? "the new screen" : "the new overlay");
        var seconds = TimeSpan.FromTicks(Math.Max(0, ticks)).TotalSeconds;
        return waiting == "loading" ?
            string.Create(CultureInfo.InvariantCulture, $"Waiting for {name} to finish loading, {seconds:0} s so far.") :
            $"Waiting for {name} to finish moving into place.";
    }

    // The progress bars the tree reports visible, by node index.
    private static int[] ProgressBars(AndroidPlacementObservation seen) =>
        [.. (seen.Front?.Items?.Nodes ?? []).Where(node => node.VisibleToUser && node.ClassName?.Split('.').LastOrDefault() == "ProgressBar")
            .Select(node => node.Index)];

    // A wait while a place loads or moves into place: when it began and was last read, how many readings, what it was
    // waiting on last, the first reading that showed loading with its decision, and how it ended.
    private sealed class Waited(long from)
    {
        public long From { get; } = from;
        public long To { get; set; } = from;
        public int Reads { get; set; }
        public string Kind { get; set; } = "";
        public (AndroidPlacementObservation Seen, AndroidPlacementDecision Decision)? Loading { get; set; }
        public string? Ended { get; set; }
    }

    // Asks the model about one reading until it gives an answer in the form asked. An answer that is not is asked again,
    // with the answer and the rule it broke with the exact fault named, until the model breaks a rule it broke before for
    // this reading, which is no progress, or the cap set for asking again is reached; then the tree channel decides, and
    // the problem says why. Nothing in an answer is repaired. Returns the last reply and how many times the model was asked.
    private async Task<(AndroidPlacementModelReply? Reply, int Asks)> AskUsableAsync(AndroidPlacementObservation seen, AndroidPlacement placement,
        int before, CancellationToken token)
    {
        var (reply, reused) = await AskAsync(seen, placement, null, token).ConfigureAwait(false);
        var asks = reply is null || reused ? 0 : 1;
        if (reused)
        {
            return (reply, asks);
        }
        var broken = new HashSet<string>(StringComparer.Ordinal);
        var again = false;
        while (reply is { Answer: null, Malformed: true, Content: { } content, Problem: { } problem })
        {
            if (!broken.Add(AndroidPlacementModelAnswer.Rule(problem)))
            {
                reply = reply with
                {
                    Problem = problem + "; asked again with its answer and the problem named, it broke the same rule again, which is no progress"
                };
                break;
            }
            if (settings.AskAgainCap is { } cap && before + asks >= cap)
            {
                reply = reply with
                {
                    Problem = problem + string.Create(CultureInfo.InvariantCulture,
                        $"; the model was asked {before + asks} times, the cap set for asking again, so it was not asked again")
                };
                break;
            }
            var (next, _) = await AskAsync(seen, placement, new(content, problem), token).ConfigureAwait(false);
            if (next is null)
            {
                break;
            }
            asks++;
            again = true;
            reply = next;
        }
        if (again && reply is not null && Question(seen, placement, null) is { } plain)
        {
            // The same reading asked again later has this answer, as nothing it depends on has changed.
            last = (Key(plain), reply);
        }
        return (reply, asks);
    }

    private AndroidPlacementQuestion? Question(AndroidPlacementObservation seen, AndroidPlacement placement, AndroidPlacementCorrection? correction) =>
        seen.Picture is not { } picture || seen.Front is not { } front || seen.Evidence.Package != appPackage ? null :
            resolver.Question(seen.Evidence, placement, picture, AndroidScreenBrief.Tree(front),
                AndroidPlacementQuestion.WindowsText(seen.Windows), AndroidScreenBrief.Titles(front)) with { Correction = correction };

    private async Task<(AndroidPlacementModelReply? Reply, bool Reused)> AskAsync(AndroidPlacementObservation seen, AndroidPlacement placement,
        AndroidPlacementCorrection? correction, CancellationToken token)
    {
        if (Question(seen, placement, correction) is not { } question)
        {
            return (null, false);
        }
        var key = Key(question);
        if (last is { } held && held.Key == key)
        {
            Reused++;
            return (held.Reply, true);
        }
        var reply = await senses.AskAsync(question, seen, token).ConfigureAwait(false);
        if (reply is not null)
        {
            Asked++;
            last = (key, reply);
        }
        return (reply, false);
    }

    private async Task<AndroidPlacementOutcome> FinishAsync(AndroidPlacementObservation seen, AndroidPlacement placement,
        AndroidPlacementDecision decision, AndroidPlacementModelReply? reply, bool arrive, string reason, int asks, IReadOnlyList<string> again,
        CancellationToken token)
    {
        var learns = arrive || decision.Verdict == AndroidPlacementVerdict.Known;
        bool? settled = null, still = null;
        if (learns && resolver.Keeps(placement, decision, seen.Evidence, seen.Picture is not null))
        {
            (var isSettled, still) = await senses.SettleAsync(seen, token).ConfigureAwait(false);
            settled = isSettled;
        }
        var evidence = seen.Evidence with { Settled = settled == true };
        if (!learns)
        {
            return new(seen, placement, decision, decision.Place, "nothing: a check learns only from a known place.", reply, settled, still, asks, again);
        }
        var before = resolver.Places.Count;
        var (place, kept) = resolver.Learn(placement, decision, evidence, seen.Time, reason, seen.Picture, still);
        if (resolver.Places.Count > before && place.Kind != AndroidPlaceKind.OtherApp && seen.Front is not null)
        {
            await senses.UnderstandAsync(place, seen, resolver.Places, token).ConfigureAwait(false);
        }
        return new(seen, placement, decision, place, kept, reply, settled, still, asks, again);
    }

    /// <summary>
    /// The question's key: everything the model is given that can change within a run, the tree brief, the windows, the
    /// titles, the picture and every place with its name, understanding and reference picture, and for a question asked
    /// again after an answer not in the form asked, that answer and its problem.
    /// </summary>
    internal static string Key(AndroidPlacementQuestion question)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Text(string? value)
        {
            var bytes = Encoding.UTF8.GetBytes(value ?? "\u0000");
            hash.AppendData(BitConverter.GetBytes(bytes.Length));
            hash.AppendData(bytes);
        }
        void Picture(AndroidLivePreviewFrame? frame)
        {
            Text(frame is null ? null : string.Create(CultureInfo.InvariantCulture, $"{frame.Width}x{frame.Height}"));
            if (frame is not null)
            {
                hash.AppendData(frame.Rgb.Span);
            }
        }
        Text(question.Tree);
        Text(question.Windows);
        Text(string.Join("\n", question.Titles));
        Picture(question.Picture);
        foreach (var candidate in question.Candidates)
        {
            Text(string.Create(CultureInfo.InvariantCulture, $"{candidate.Number} {candidate.Kind} {candidate.Over}"));
            Text(candidate.Name);
            Text(candidate.Understanding?.DescriptionJson());
            Text(candidate.PictureFacts);
            Picture(candidate.Picture);
        }
        if (question.Correction is { } correction)
        {
            Text(correction.Content);
            Text(correction.Problem);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
