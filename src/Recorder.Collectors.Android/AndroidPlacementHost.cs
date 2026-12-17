using System.Globalization;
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
            text.Append("; kept ").Append(Kept).Append(' ').Append(Decision.Reason);
            return text.ToString();
        }
    }
}

/// <summary>
/// The explorer's one answer to where the phone is, for one run: it places what was read with the resolver's tree channel,
/// asks the model at every decision in the app, decides, and learns, as a replay of a recording does with the same code.
/// The same question as the last one has the last answer, as nothing it depends on has changed. When the model answers
/// still loading or unclear, it reads again after the settle wait and asks again, until the model repeats an answer while
/// the tree channel's verdict and place are the same as at an earlier ask, which is no progress, and the tree channel
/// decides; <see cref="AndroidPlacementSettings.AskAgainCap"/> caps the asks when set. Whether the tree settled and the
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
        while (true)
        {
            var placement = resolver.Place(seen.Evidence);
            var reply = await AskAsync(seen, placement, token).ConfigureAwait(false);
            asks += reply is null ? 0 : 1;
            var decision = resolver.Decide(placement, reply);
            if (decision.By == "model" && decision.Verdict is AndroidPlacementVerdict.Loading or AndroidPlacementVerdict.Undecided)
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
                    seen = next;
                    continue;
                }
            }
            decision = resolver.WithTrees(placement, decision, trees);
            return await FinishAsync(seen, placement, decision, reply, arrive, reason, asks, again, token).ConfigureAwait(false);
        }
    }

    private async Task<AndroidPlacementModelReply?> AskAsync(AndroidPlacementObservation seen, AndroidPlacement placement, CancellationToken token)
    {
        if (seen.Picture is not { } picture || seen.Front is not { } front || seen.Evidence.Package != appPackage)
        {
            return null;
        }
        var question = resolver.Question(seen.Evidence, placement, picture, AndroidScreenBrief.Tree(front),
            AndroidPlacementQuestion.WindowsText(seen.Windows), AndroidScreenBrief.Titles(front));
        var key = Key(question);
        if (last is { } held && held.Key == key)
        {
            Reused++;
            return held.Reply;
        }
        var reply = await senses.AskAsync(question, seen, token).ConfigureAwait(false);
        if (reply is not null)
        {
            Asked++;
            last = (key, reply);
        }
        return reply;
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
    /// titles, the picture and every place with its name, understanding and reference picture.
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
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
