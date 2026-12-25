using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// A route's control found again (see docs/architecture/android-screen-understanding-plan.md, "routes that restore their
/// state"). Each step's control was seen on its screen in the state that screen was first read in. When the tree does not
/// hold it, the screen is first brought back to that state, as mapping does, and looked at again; when the tree still does
/// not hold it and a model is wired, the model is asked where it is, from the picture and the tree together, as badly
/// built screens leave controls out of the tree. Only then is the control counted as not found.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    private Func<AndroidControlQuestion, CancellationToken, Task<AndroidControlReply>>? _findControlWith;

    /// <summary>
    /// How the recorder asks the model where a route's control is when the tree of its screen does not hold it, after the
    /// screen was brought back to the state the control was seen in. Without it, the tree alone decides.
    /// </summary>
    public void FindControlsWith(Func<AndroidControlQuestion, CancellationToken, Task<AndroidControlReply>>? ask) => _findControlWith = ask;

    /// <summary>
    /// The control looked for again: the screen as read last, the box to tap, or null when it is still not found, whether
    /// the model gave the box, and whether the phone is no longer on the screen, as when a move back opened something.
    /// </summary>
    internal sealed record ControlAgain(AndroidInteractionSnapshot? Snapshot, AndroidNodeBounds? Box, bool ByModel, bool Left);

    /// <summary>
    /// Looks for a route's control again on <paramref name="top"/>, where the tree of <paramref name="snapshot"/> does not
    /// hold it at a point that can be tapped. First, by the trees: content of a container moved since the screen was first
    /// read is moved back, or else a list scrolled past what was seen there is scrolled back to its start, and the tree is
    /// read again. Then, with a model wired, the model is asked; a box it gives is tapped, and content it says is moved or
    /// scrolled away is brought back by the way not yet tried. Each input here is setup, not test evidence.
    /// </summary>
    internal async Task<ControlAgain> ControlAgainAsync(AndroidNavigationGraph graph, AndroidScreenNode top, AndroidNavigationControl control,
        string action, AndroidInteractionSnapshot snapshot, string package, Func<string, bool> marker, IProgress<string>? progress,
        string tag, CancellationToken token)
    {
        Doing(AndroidExplorerRecords.PuttingContentBack, "to restore the state a route step needs");
        var moved = false;
        var scrolled = false;
        var reference = top.Signature.Nodes;
        if (snapshot.App.Items is { } items && reference.Count > 0 && AndroidScrollMovement.Moving(reference, items.Nodes) is { } move)
        {
            moved = true;
            marker($"Recorder app exploration {tag}: {action} on {top.Name} was not in the tree at a point that can be tapped, and " +
                $"content moved since {top.Name} was first read, where the control was seen ({move.Words}); moving it back as " +
                "mapping does before looking again; this input is setup, not test evidence.");
            progress?.Report($"Moving content back on {top.Name} to find {action} again.");
            var back = await MoveBackAsync(graph, top, snapshot, move.Target, move.Axis, package, marker, tag, token).ConfigureAwait(false);
            if (back.Left || back.Snapshot is null)
            {
                return new(back.Snapshot, null, false, true);
            }
            snapshot = back.Snapshot;
        }
        else if (AndroidNavigationGraph.ScrolledPast(top, Sign(snapshot, package)))
        {
            scrolled = true;
            marker($"Recorder app exploration {tag}: {action} on {top.Name} was not in the tree at a point that can be tapped, and " +
                $"its list shows none of the items seen there; scrolling it back to the start before looking again; this input is " +
                "setup, not test evidence.");
            progress?.Report($"Scrolling the list back on {top.Name} to find {action} again.");
            var back = await ScrollBackAsync(graph, top, snapshot, package, marker, tag, token).ConfigureAwait(false);
            if (back.Left || back.Snapshot is null)
            {
                return new(back.Snapshot, null, false, true);
            }
            snapshot = back.Snapshot;
        }
        if ((moved || scrolled) && Tappable(snapshot, control) is { } found)
        {
            marker($"Recorder app exploration {tag}: {action} on {top.Name} was found again after the content was brought back " +
                "(observation from the tree).");
            return new(snapshot, found, false, false);
        }
        if (_findControlWith is not { } ask || ControlQuestion(top, control, snapshot) is not { } question)
        {
            return new(snapshot, null, false, false);
        }
        progress?.Report($"Asking the model where {action} is on {top.Name}.");
        var reply = await AskInFormAsync(ask, question, $"about where {action} is on {top.Name}", marker, tag, token).ConfigureAwait(false);
        marker($"Recorder app exploration {tag}: asked the model where {action} is on {top.Name}, as the tree does not hold it at a " +
            $"point that can be tapped: {(reply.Answer is { } said ? said.Summary + ", " + said.Evidence : "no usable answer, " + reply.Problem)} " +
            $"(inference from the model). Reply: {reply.ToJson()}");
        switch (reply.Answer)
        {
            case { Answer: "shown", Where: { } where } when TryPoint(snapshot, where, out _):
                marker($"Recorder app exploration {tag}: tapping {action} on {top.Name} where the model located it, at " +
                    $"[{where.Left},{where.Top},{where.Right},{where.Bottom}]; the tree does not hold it there (inference from the model).");
                return new(snapshot, where, true, false);
            case { Answer: "shown" }:
                marker($"Recorder app exploration {tag}: the box the model gave for {action} cannot be tapped, as it is outside the app's " +
                    "window or under a window in front of it.");
                return new(snapshot, null, false, false);
            case { Answer: "hidden", HiddenBy: "moved_content" } when !moved && (top.LayoutTarget ?? top.StateOf?.LayoutTarget) is { } target:
            {
                var axis = top.LayoutTarget is not null ? top.LayoutAxis : top.StateOf!.LayoutAxis;
                marker($"Recorder app exploration {tag}: moving back the container {top.Name}'s mapping found to change its layout, as the " +
                    "model judged the control hidden by moved content; this input is setup, not test evidence.");
                var back = await MoveBackAsync(graph, top, snapshot, target, axis, package, marker, tag, token).ConfigureAwait(false);
                return Again(back, control, action, top, marker, tag);
            }
            case { Answer: "hidden", HiddenBy: "scrolled_away" } when !scrolled:
            {
                marker($"Recorder app exploration {tag}: scrolling {top.Name}'s list back to the start, as the model judged the control " +
                    "scrolled away; this input is setup, not test evidence.");
                var back = await ScrollBackAsync(graph, top, snapshot, package, marker, tag, token).ConfigureAwait(false);
                return Again(back, control, action, top, marker, tag);
            }
            default:
                return new(snapshot, null, false, false);
        }
    }

    private static ControlAgain Again((AndroidInteractionSnapshot? Snapshot, bool Left) back, AndroidNavigationControl control, string action,
        AndroidScreenNode top, Func<string, bool> marker, string tag)
    {
        if (back.Left || back.Snapshot is null)
        {
            return new(back.Snapshot, null, false, true);
        }
        var found = Tappable(back.Snapshot, control);
        marker($"Recorder app exploration {tag}: {action} on {top.Name} was " + (found is null ? "still not found" : "found again") +
            " after that (observation from the tree).");
        return new(back.Snapshot, found, false, false);
    }

    /// <summary>The control's box in the tree when it can be tapped there, else null.</summary>
    private static AndroidNodeBounds? Tappable(AndroidInteractionSnapshot snapshot, AndroidNavigationControl control) =>
        Locate(snapshot, control) is { } box && TryPoint(snapshot, box, out _) ? box : null;

    /// <summary>Moves a container's content back to where it was when the screen was first read, and checks the phone is still on it.</summary>
    private async Task<(AndroidInteractionSnapshot? Snapshot, bool Left)> MoveBackAsync(AndroidNavigationGraph graph, AndroidScreenNode top,
        AndroidInteractionSnapshot snapshot, AndroidScrollTarget target, AndroidScrollAxis axis, string package, Func<string, bool> marker,
        string tag, CancellationToken token)
    {
        Doing(AndroidExplorerRecords.PuttingContentBack, "to move content back for a route step");
        var (_, restored, ended, inputs, steps, off) = await RestoreLayoutAsync(snapshot, top.Signature.Nodes, target, axis, token)
            .ConfigureAwait(false);
        var near = off is { } pixels ? $", with the items first seen {(pixels == 1 ? "1 pixel" : $"{pixels} pixels")} from where " +
            "they were, as close as the drags had landed them during the move back" : "";
        marker($"Recorder app exploration {tag}: the move back ended after {(inputs == 1 ? "1 input" : $"{inputs} inputs")}" + near +
            (restored ? "" : ended is null ? "" : $", as {ended}") + "." + StepsSent(steps));
        return await StillOnAsync(graph, top, package, marker, tag, token).ConfigureAwait(false);
    }

    /// <summary>Scrolls the screen's list back to its start, and checks the phone is still on the screen.</summary>
    private async Task<(AndroidInteractionSnapshot? Snapshot, bool Left)> ScrollBackAsync(AndroidNavigationGraph graph, AndroidScreenNode top,
        AndroidInteractionSnapshot snapshot, string package, Func<string, bool> marker, string tag, CancellationToken token)
    {
        Doing(AndroidExplorerRecords.PuttingContentBack, "to scroll back for a route step");
        var overlay = top.Relation == AndroidScreenRelation.Overlay;
        var (_, steps) = await ToStartAsync(snapshot, overlay ? top.Panel : null, token, overlay ? top.PanelNode : null).ConfigureAwait(false);
        marker($"Recorder app exploration {tag}: the scroll back to the start ended.{StepsSent(steps)}");
        return await StillOnAsync(graph, top, package, marker, tag, token).ConfigureAwait(false);
    }

    private async Task<(AndroidInteractionSnapshot? Snapshot, bool Left)> StillOnAsync(AndroidNavigationGraph graph, AndroidScreenNode top,
        string package, Func<string, bool> marker, string tag, CancellationToken token)
    {
        var now = await SettledAsync(token).ConfigureAwait(false);
        if (now is null || await FindAsync(graph, now, package, $"the check after content was brought back on {top.Name}", token)
            .ConfigureAwait(false) is not { } where || !ReferenceEquals(where, AndroidNavigationGraph.Shown(top)))
        {
            marker($"Recorder app exploration {tag}: after the content was brought back, the phone was no longer on {top.Name}.");
            return (now, true);
        }
        return (now, false);
    }

    /// <summary>
    /// The question for the model: the app's part of the screen now with its tree, the place's own description and reference
    /// picture with the control outlined, and the control as recorded. Null with no picture now.
    /// </summary>
    private AndroidControlQuestion? ControlQuestion(AndroidScreenNode top, AndroidNavigationControl control, AndroidInteractionSnapshot snapshot)
    {
        if (snapshot.Frame is not { } frame)
        {
            return null;
        }
        var windows = snapshot.Tree.Windows.Select(entry => entry.Window).ToArray();
        var rows = AndroidPictureArea.AppRows(windows) ?? (0, frame.Height, frame.Width, frame.Height);
        var place = _places?.PlaceOf(top) ?? (top.StateOf is { } of ? _places?.PlaceOf(of) : null);
        var reference = place?.Picture is { } picture ? AndroidPictureMark.Outlined(picture, control.Box, rows.Top, rows.Width) : null;
        return new(AndroidPictureArea.AppPart(frame, windows), AndroidScreenBrief.Tree(snapshot.App), rows,
            place is null ? top.Name : $"{top.Name} ({place.Named})", place?.Understanding?.DescriptionJson(), reference,
            AndroidControlQuestion.ControlText(control), snapshot.App.Window.Bounds);
    }
}
