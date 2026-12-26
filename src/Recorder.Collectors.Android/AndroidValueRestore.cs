using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// A value a direct tap changed, and what the recorder did about it (stage 3a, rule 3 of
/// docs/architecture/android-screen-understanding-plan.md). Target is the tapped target's name, Change the change in words,
/// Restored whether the trees then showed the value as before, and Detail the whole sequence with its evidence.
/// </summary>
public sealed record AndroidValueReport(string Target, string Change, bool Restored, string Detail);

/// <summary>
/// Putting back a value a test input changed (stage 3a, rule 3 and change 7 of
/// docs/architecture/android-screen-understanding-plan.md). After each direct tap, once the screen under test is confirmed,
/// the values of the controls that hold one are compared with the tree read before the tap. A two-state control that
/// changed, as a switch, check box, toggle or filter chip, is put back with a second tap at the same point; an option
/// chosen in place of another, as a radio button or segment, by tapping the one chosen before. The result is read from the
/// tree and reported, and a value left changed is an item for manual review. A value of another kind, such as a field's
/// text or a slider's position, is reported as left changed: the recorder does not put those back yet.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    private readonly List<AndroidValueReport> _values = [];

    /// <summary>
    /// Compares the values of <paramref name="before"/> with those of <paramref name="current"/>, the screen under test
    /// confirmed after the tap at <paramref name="point"/>, and puts back each two-state control that changed. Returns the
    /// screen as it is after any input sent. <paramref name="picker"/> names a picker the tap opened and the recorder
    /// cancelled, whose opening control's value is checked the same way.
    /// </summary>
    private async Task<AndroidInteractionSnapshot> PutBackAsync(InvestigationViewport viewport, AndroidInteractionSnapshot before,
        AndroidInteractionSnapshot current, AndroidInteractionPoint point, AndroidNodeBounds box, IReadOnlyList<Finding> targets,
        string? picker, string tag, Func<string, bool> marker, CancellationToken token)
    {
        var name = TargetName(targets[0]);
        var was = before.App.Items?.SnapshotIndex;
        var changes = AndroidValueControls.Changes(before.App.Items?.Nodes ?? [], current.App.Items?.Nodes ?? [], viewport.WatchedAreas);
        if (changes.Count == 0)
        {
            if (picker is not null)
            {
                Note(targets, $"After {picker} was cancelled, tree {current.App.Items?.SnapshotIndex} showed every control's value as tree " +
                    $"{was}, read before the tap (observation from the trees).");
            }
            return current;
        }
        var cause = picker is null ? $"the direct tap at ({point.X}, {point.Y})" : $"the direct tap at ({point.X}, {point.Y}) and the cancelling of {picker}";
        foreach (var change in changes.Where(change => !change.TwoState))
        {
            Left(targets, name, change, $"Between tree {was}, read before {cause}, and tree {current.App.Items?.SnapshotIndex}, " +
                $"{change.Words} (observation from the trees). The recorder puts back only two-state controls so far, so it was left changed.");
        }
        if (AndroidValueControls.Plan(changes) is not { } plan)
        {
            return current;
        }
        var flipped = changes.Where(change => change.TwoState).ToArray();
        var words = string.Join("; ", flipped.Select(change => change.Words));
        var seen = $"Between tree {was}, read before {cause}, and tree {current.App.Items?.SnapshotIndex}, {words} (observation from the trees).";
        var at = point;
        if (plan.Box is { } place && !TryPoint(current, place, out at))
        {
            foreach (var change in flipped)
            {
                Left(targets, name, change, $"{seen} It was to be put back by {plan.How}, but that control was not inside the app's " +
                    "window on the screen, so no input was sent and it was left changed.");
            }
            return current;
        }
        marker($"Recorder screen investigation {tag}: {cause} changed {words}; putting it back by {plan.How}.");
        _lastAction = $"putting back {plan.Control} at ({at.X}, {at.Y})";
        _activating = true;
        var putBack = new AndroidInputDecision(AndroidExplorerRecords.PuttingValueBack, $"to put back {words}", AndroidExplorerRules.ValueBack,
            new AndroidPlannedTarget(plan.Control, plan.Box ?? box, plan.Box is null ? "the tapped control, by the value change it made" :
                "the control the value change names, in the tree read after the tap"));
        var reply = await SendAsync(current, at, AndroidInvestigationInput.Tap, putBack, token).ConfigureAwait(false);
        if (reply.Status != "dispatched" || reply.Started <= 0)
        {
            var unavailable = InputProblem(reply.Status);
            foreach (var change in flipped)
            {
                Left(targets, name, change, $"{seen} It was to be put back by {plan.How}, but the tap was not sent: {unavailable}");
            }
            if (UnsafeReply(reply))
            {
                throw new InvestigationStop(unavailable);
            }
            return current;
        }
        _taps.Add((reply.Started, $"putting back {plan.Control}", at.X, at.Y));
        await _settle(token).ConfigureAwait(false);
        var tapped = plan.Box ?? box;
        // The put-back is a tap on a control, so Android reports its click as for any tap: the one click whose source covers
        // the point is the put-back's own response, and the check that follows expects it, as it expects a test tap's.
        var clicks = Events(current).Where(entry => MatchesClick(entry, current.Scope, reply.Started, at.X, at.Y)).Take(2).ToArray();
        var click = clicks.Length == 1 ? clicks[0].Index : (long?)null;
        var restored = await VerifyAsync(viewport, current.Cursor, token, afterTap: true, expectedClick: click,
            pictureBaseline: current.Frame, tappedBox: tapped).ConfigureAwait(false);
        var still = AndroidValueControls.Changes(before.App.Items?.Nodes ?? [], restored.App.Items?.Nodes ?? [], viewport.WatchedAreas)
            .Where(change => change.TwoState).ToArray();
        var after = restored.App.Items?.SnapshotIndex;
        foreach (var change in flipped)
        {
            var left = still.FirstOrDefault(other => other.Before.Index == change.Before.Index);
            var sent = $"{seen} The recorder put it back by {plan.How}, at ({at.X}, {at.Y}), and Android accepted the tap" +
                (click is { } clicked ? $" and reported its click (event {clicked})." : ".");
            if (left is null)
            {
                Put(targets, name, change, $"{sent} Tree {after} then showed {AndroidInteractionExploration.Named(change.Before)} as " +
                    $"{change.Was}, as before the tap (observation from the trees).");
            }
            else
            {
                Left(targets, name, change, $"{sent} Tree {after} still showed {AndroidInteractionExploration.Named(left.After)} as " +
                    $"{left.Now}, not {change.Was} as before the tap, so the value was not put back (observation from the trees). The app " +
                    "was left with that value.");
            }
        }
        Judged(putBack, still.Length == 0 ? $"put back, as tree {after} shows" :
            $"not put back: tree {after} still shows {string.Join("; ", still.Select(change => change.Words))}");
        marker($"Recorder screen investigation {tag}: " + (still.Length == 0 ? $"{words}: put back, as tree {after} shows." :
            $"not put back: tree {after} still shows {string.Join("; ", still.Select(change => change.Words))}."));
        return restored;
    }

    private void Put(IReadOnlyList<Finding> targets, string name, AndroidValueChange change, string detail)
    {
        _values.Add(new(name, change.Words, true, detail));
        Note(targets, detail);
    }

    private void Left(IReadOnlyList<Finding> targets, string name, AndroidValueChange change, string detail)
    {
        _values.Add(new(name, change.Words, false, detail));
        Note(targets, detail);
    }

    private static void Note(IReadOnlyList<Finding> targets, string detail)
    {
        foreach (var target in targets)
        {
            target.Touch.Add(detail);
        }
    }
}
