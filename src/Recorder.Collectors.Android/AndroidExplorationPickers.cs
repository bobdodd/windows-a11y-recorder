using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// A picker a direct tap opened, in a window of its own or as a panel inside the app's window, is cancelled, not explored
/// (stage 3a, change 9 of docs/architecture/android-screen-understanding-plan.md). The tree recognises Android's and
/// Material's pickers; for any other new window of the app, and any new panel taken as an overlay, the model is asked, since
/// a picker the app draws itself may declare nothing. The picker is kept as an overlay of the screen it opened over, named
/// by the model as any place, and closed with Back, which cancels it without choosing a value. The investigation then
/// checks the opening control's value as for any tap.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    private Func<AndroidPickerQuestion, CancellationToken, Task<AndroidPickerReply>>? _judgePickerWith;

    /// <summary>
    /// How the recorder asks the model whether a window or panel a tap opened is a picker, when the tree does not show one.
    /// Without it, the tree decides alone.
    /// </summary>
    public void JudgePickerWith(Func<AndroidPickerQuestion, CancellationToken, Task<AndroidPickerReply>>? ask) => _judgePickerWith = ask;

    /// <summary>
    /// The picker <paramref name="opened"/> shows after a tap on <paramref name="control"/> of <paramref name="screen"/>, in
    /// words, with the evidence; null when neither the tree nor the model takes it for a picker. Without
    /// <paramref name="before"/>, the app's window in <paramref name="opened"/> is a new window; with it, the tap opened a
    /// panel in the same window, at <paramref name="panel"/> where known, and only the nodes it added count for the tree.
    /// The model's reply is a marker.
    /// </summary>
    private async Task<(string Words, string Evidence)?> PickerAsync(AndroidScreenNode screen, AndroidNavigationControl control,
        AndroidInteractionSnapshot opened, AndroidInteractionSnapshot? before, AndroidNodeBounds? panel, Func<string, bool> marker,
        string tag, CancellationToken token)
    {
        var what = before is null ? "the window" : "the panel";
        if (AndroidPickers.FromTree(opened, before, panel) is { } seen)
        {
            marker($"Recorder app exploration {tag}: {what} a tap on {screen.Name} opened is {seen.Words}: {seen.Evidence}.");
            return seen;
        }
        if (_judgePickerWith is not { } ask || opened.Frame is not { } frame)
        {
            return null;
        }
        var windows = opened.Tree.Windows.Select(entry => entry.Window).ToArray();
        var rows = AndroidPictureArea.AppRows(windows) ?? (0, frame.Height, frame.Width, frame.Height);
        var place = _places?.PlaceOf(AndroidNavigationGraph.Shown(screen));
        var area = before is null ? null : panel ?? opened.App.Window.Bounds;
        var question = new AndroidPickerQuestion(AndroidPictureArea.AppPart(frame, windows), AndroidScreenBrief.Tree(opened.App), rows,
            $"\"{control.Label}\"", place is null ? screen.Name : $"{screen.Name} ({place.Named})", place?.Understanding?.DescriptionJson(),
            area is { } box ? $"[{box.Left},{box.Top},{box.Right},{box.Bottom}]" : null);
        var reply = await AskInFormAsync(ask, question, $"about whether {what} a tap on {screen.Name} opened is a picker", marker, tag, token)
            .ConfigureAwait(false);
        var words = reply.Answer?.Words;
        marker($"Recorder app exploration {tag}: asked the model whether {what} a tap on {screen.Name} opened is a picker: " +
            (reply.Answer is { } said ? $"{said.Kind} ({said.Confidence} confidence), {said.Evidence}" : "no usable answer, " + reply.Problem) +
            $" (inference from the model). It is {(words is null ? "not taken as a picker" : $"taken as {words}")}. Reply: {reply.ToJson()}");
        return words is null ? null : (words, $"the model judged it {words} ({reply.Answer!.Confidence} confidence): {reply.Answer.Evidence} " +
            "(inference from the model)");
    }

    /// <summary>
    /// Closes the picker <paramref name="opened"/> shows with Back, which cancels it without choosing a value: its window,
    /// or with <paramref name="before"/>, the nodes the tap added to the app's window. While it stays,
    /// Back is sent again only after a Back that closed another window, as the keyboard; otherwise the recorder does not
    /// return, and the tester is asked as for any return that fails.
    /// </summary>
    private async Task<AndroidReopenResult> CancelPickerAsync(IAndroidExplorerInputs modes, AndroidInteractionSnapshot opened,
        AndroidInteractionSnapshot? before, AndroidNodeBounds? panel, (string Words, string Evidence) picker, Func<string, bool> marker,
        string tag, CancellationToken token)
    {
        var cancel = Decide(AndroidExplorerRecords.CancellingPicker, AndroidExplorerRules.PickerBack, $"to cancel {picker.Words}");
        var window = opened.App.Window.Id;
        // In the app's window, the picker is open while any node it added is still there.
        var added = before is null ? null : AndroidPickers.Added(opened, before, panel).Select(AndroidPickers.Key).ToHashSet();
        bool Open(AndroidInteractionSnapshot now) => added is null ? now.Tree.Windows.Any(entry => entry.Window.Id == window) :
            now.App.Window.Id == window && (now.App.Items?.Nodes ?? []).Any(node => node.VisibleToUser && added.Contains(AndroidPickers.Key(node)));
        var how = added is null ? "the picker's window was gone (observation from the window list)" :
            "the nodes the picker added to the app's window were gone (observation from the tree)";
        var shown = opened;
        var sent = 0;
        while (true)
        {
            if (await modes.BackAsync(cancel, token).ConfigureAwait(false) is { } problem)
            {
                return new(problem, "");
            }
            sent++;
            if (await SettledAsync(token).ConfigureAwait(false) is not { } now)
            {
                return new($"After Back on {picker.Words}, the screen could not be read, so the recorder did not return.", "");
            }
            if (!Open(now))
            {
                var backs = sent == 1 ? "Back" : $"Back {sent} times";
                marker($"Recorder app exploration {tag}: cancelled {picker.Words} with {backs}.");
                Judged(cancel, $"{picker.Words} was cancelled: {how}");
                return new(null, $"It opened {picker.Words}: {picker.Evidence}. Android accepted the Back key, and {how}.")
                {
                    Way = $"cancelled {picker.Words} with {backs}",
                    Then = $"{char.ToUpperInvariant(picker.Words[0])}{picker.Words[1..]} was then cancelled with {backs}, without choosing a value",
                    ByBack = true,
                    Picker = picker.Words
                };
            }
            // Still open: another Back only when this one closed some other window, as the keyboard, so it made progress.
            var gone = shown.Tree.Windows.Where(entry => now.Tree.Windows.All(other => other.Window.Id != entry.Window.Id)).ToArray();
            if (gone.Length == 0)
            {
                Judged(cancel, $"{picker.Words} was still open and no other window had closed");
                return new($"It opened {picker.Words}: {picker.Evidence}. After Back it was still open and no other window had closed, so " +
                    "the recorder did not return (observation from the window list and the tree).", "");
            }
            shown = now;
        }
    }
}
