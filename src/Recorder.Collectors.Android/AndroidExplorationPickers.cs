using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// A picker a direct tap opened in a window of its own is cancelled, not explored (stage 3a, change 9 of
/// docs/architecture/android-screen-understanding-plan.md). The tree recognises Android's and Material's pickers; for any
/// other new window of the app the model is asked, since a picker the app draws itself may declare nothing. A picker is
/// closed with Back, which cancels a dialog without choosing a value, and no screen is recorded for it. The investigation
/// then checks the opening control's value as for any tap.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    private Func<AndroidPickerQuestion, CancellationToken, Task<AndroidPickerReply>>? _judgePickerWith;

    /// <summary>
    /// How the recorder asks the model whether a window a tap opened is a picker, when the tree does not show one. Without
    /// it, the tree decides alone.
    /// </summary>
    public void JudgePickerWith(Func<AndroidPickerQuestion, CancellationToken, Task<AndroidPickerReply>>? ask) => _judgePickerWith = ask;

    /// <summary>
    /// The picker <paramref name="opened"/>, a new window of the app after a tap on <paramref name="control"/> of
    /// <paramref name="screen"/>, shows, in words, with the evidence; null when neither the tree nor the model takes it for
    /// a picker. The model's reply is a marker.
    /// </summary>
    private async Task<(string Words, string Evidence)?> PickerAsync(AndroidScreenNode screen, AndroidNavigationControl control,
        AndroidInteractionSnapshot opened, Func<string, bool> marker, string tag, CancellationToken token)
    {
        if (AndroidPickers.FromTree(opened) is { } seen)
        {
            marker($"Recorder app exploration {tag}: the window a tap on {screen.Name} opened is {seen.Words}: {seen.Evidence}.");
            return seen;
        }
        if (_judgePickerWith is not { } ask || opened.Frame is not { } frame)
        {
            return null;
        }
        var windows = opened.Tree.Windows.Select(entry => entry.Window).ToArray();
        var rows = AndroidPictureArea.AppRows(windows) ?? (0, frame.Height, frame.Width, frame.Height);
        var place = _places?.PlaceOf(AndroidNavigationGraph.Shown(screen));
        var question = new AndroidPickerQuestion(AndroidPictureArea.AppPart(frame, windows), AndroidScreenBrief.Tree(opened.App), rows,
            $"\"{control.Label}\"", place is null ? screen.Name : $"{screen.Name} ({place.Named})", place?.Understanding?.DescriptionJson());
        var reply = await ask(question, token).ConfigureAwait(false);
        var words = reply.Answer?.Words;
        marker($"Recorder app exploration {tag}: asked the model whether the window a tap on {screen.Name} opened is a picker: " +
            (reply.Answer is { } said ? $"{said.Kind} ({said.Confidence} confidence), {said.Evidence}" : "no usable answer, " + reply.Problem) +
            $" (inference from the model). It is {(words is null ? "not taken as a picker" : $"taken as {words}")}. Reply: {reply.ToJson()}");
        return words is null ? null : (words, $"the model judged it {words} ({reply.Answer!.Confidence} confidence): {reply.Answer.Evidence} " +
            "(inference from the model)");
    }

    /// <summary>
    /// Closes <paramref name="opened"/>'s picker window with Back, which cancels it without choosing a value. While the
    /// window stays, Back is sent again only after a Back that closed another window, as the keyboard; otherwise the
    /// recorder does not return, and the tester is asked as for any return that fails.
    /// </summary>
    private async Task<AndroidReopenResult> CancelPickerAsync(IAndroidInvestigationModes modes, AndroidInteractionSnapshot opened,
        (string Words, string Evidence) picker, Func<string, bool> marker, string tag, CancellationToken token)
    {
        var window = opened.App.Window.Id;
        var shown = opened;
        var sent = 0;
        while (true)
        {
            if (await modes.BackAsync(token).ConfigureAwait(false) is { } problem)
            {
                return new(problem, "");
            }
            sent++;
            if (await SettledAsync(token).ConfigureAwait(false) is not { } now)
            {
                return new($"After Back on {picker.Words}, the screen could not be read, so the recorder did not return.", "");
            }
            if (!now.Tree.Windows.Any(entry => entry.Window.Id == window))
            {
                var backs = sent == 1 ? "Back" : $"Back {sent} times";
                marker($"Recorder app exploration {tag}: cancelled {picker.Words} with {backs}; no screen was recorded for it.");
                return new(null, $"It opened {picker.Words}: {picker.Evidence}. Android accepted the Back key, and the picker's window " +
                    "was gone (observation from the window list).")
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
                return new($"It opened {picker.Words}: {picker.Evidence}. After Back its window was still open and no other window had " +
                    "closed, so the recorder did not return (observation from the window list).", "");
            }
            shown = now;
        }
    }
}
