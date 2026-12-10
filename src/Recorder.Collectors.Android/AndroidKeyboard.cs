using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// Android's on-screen keyboard, as Android itself reports it: every input method, whatever its maker, is shown in a window
/// Android lists with the input-method window type, and its window is the framework's soft input window class, which its
/// first window state change names. Neither depends on the app under test or on the keyboard's maker.
/// </summary>
internal static class AndroidKeyboard
{
    /// <summary>Android's window type for an input method's window (AccessibilityWindowInfo.TYPE_INPUT_METHOD).</summary>
    internal const int WindowType = 2;

    /// <summary>The framework class of every input method's window, which its window state change events name.</summary>
    internal const string SoftInputWindowClass = "android.inputmethodservice.SoftInputWindow";

    /// <summary>Android's layer and accessibility focus window changes: stack numbering, not a window opening or moving.</summary>
    private const int LayerOrAccessibilityFocus = 0x10 | 0x80;

    /// <summary>The keyboard windows Android lists in the tree.</summary>
    internal static IReadOnlyList<AndroidAccessibilityWindow> Windows(AndroidLiveTreeSnapshot tree) =>
        tree.Windows.Select(entry => entry.Window).Where(window => window.Type == WindowType).ToArray();

    /// <summary>
    /// The windows the events say are a keyboard's: those whose window state change names the soft input window class,
    /// which can come before Android lists the window.
    /// </summary>
    internal static IEnumerable<int> Named(IEnumerable<AndroidAccessibilityEvent> events) =>
        events.Where(entry => entry.ClassName == SoftInputWindowClass).Select(entry => entry.WindowId);

    /// <summary>
    /// Whether the event says a keyboard is opening: a window state change naming the soft input window class, as each
    /// input method's window gives when it shows.
    /// </summary>
    internal static bool Opening(AndroidAccessibilityEvent entry) =>
        entry.ClassName == SoftInputWindowClass && entry.EventTypeName == AndroidAccessibilityRecords.WindowStateChangedName;

    /// <summary>
    /// Whether the event is the keyboard's own: from a keyboard window, or, in a batch with the keyboard's events, a change
    /// of only the windows' layers or accessibility focus, as every window's stack number changes when one opens or closes.
    /// </summary>
    internal static bool Owns(AndroidAccessibilityEvent entry, IReadOnlySet<int> keyboards, bool keyboardInBatch) =>
        keyboards.Contains(entry.WindowId) || entry.ClassName == SoftInputWindowClass ||
        keyboardInBatch && entry.EventTypeName == AndroidAccessibilityRecords.WindowsChangedName && entry.WindowChanges != 0 &&
        (entry.WindowChanges & ~LayerOrAccessibilityFocus) == 0;

    /// <summary>
    /// What the app's tree said the keyboard was for, in words: the node with input focus, and whether Android reports it
    /// as editable, or that no node had input focus, with how many editable nodes there were.
    /// </summary>
    internal static string For(IReadOnlyList<AndroidTreeNode> nodes)
    {
        if (nodes.FirstOrDefault(node => node.Focused) is { } focused)
        {
            return $"Android reported input focus on {Describe(focused)}, " +
                (focused.Editable ? "which it reports as editable" : "which it does not report as editable") + " (observation from the tree).";
        }
        var editable = nodes.Count(node => node.Editable);
        return "No node in the app's tree had input focus" + editable switch
        {
            0 => " and none was reported as editable",
            1 => ", though 1 node was reported as editable",
            _ => $", though {editable} nodes were reported as editable",
        } + ", so the tree did not show what the keyboard was for (observation from the tree).";
    }

    private static string Describe(AndroidTreeNode node)
    {
        var kind = node.ClassName is { Length: > 0 } name ? name[(name.LastIndexOf('.') + 1)..] : "a node of unnamed class";
        var id = node.ViewId is { Length: > 0 } view ? $", view id {view[(view.IndexOf('/') + 1)..]}" : "";
        var words = node.Text is { Length: > 0 } text ? $", text \"{text}\"" :
            node.ContentDescription is { Length: > 0 } description ? $", description \"{description}\"" : "";
        return $"{kind}{id}{words}";
    }
}

public sealed partial class AndroidInteractionExploration
{
    /// <summary>How many settle times the recorder waits for the keyboard to show or to close; each also asks for a fresh tree.</summary>
    private const int KeyboardRounds = 4;

    private IAndroidInvestigationModes? _keyboardModes;
    private readonly HashSet<int> _keyboardWindows = [];
    private readonly HashSet<int> _keyboardAtStart = [];
    private readonly List<string> _keyboardNotes = [];
    private long _keyboardHandled = -1;

    /// <summary>Starts an investigation's keyboard handling: keyboards already open are left as they are.</summary>
    private void BeginKeyboard(AndroidInteractionSnapshot start, IAndroidInvestigationModes? modes)
    {
        _keyboardModes = modes;
        _keyboardWindows.Clear();
        _keyboardAtStart.Clear();
        _keyboardNotes.Clear();
        _keyboardHandled = start.Cursor;
        foreach (var window in AndroidKeyboard.Windows(start.Tree))
        {
            _keyboardAtStart.Add(window.Id);
            _keyboardWindows.Add(window.Id);
        }
    }

    /// <summary>
    /// Closes a keyboard that opened since the investigation began, before the scope checks: a keyboard is Android's, not a
    /// screen of the app, so its window and the picture under it are not taken for a change of screen. The recorder notes what
    /// raised it and what the tree said it was for, sends Back, which Android gives to a shown keyboard first, and checks that
    /// the keyboard's window closed; the scope checks then run as usual. When the keyboard's events came before Android
    /// listed its window, the recorder waits for the window. Returns true when it closed one. Throws a stop when Back
    /// could not be sent or the keyboard stayed open.
    /// </summary>
    private async ValueTask<bool> CloseKeyboardAsync(long since, CancellationToken token)
    {
        if (Capture() is not { } current)
        {
            return false;
        }
        var batch = _signals.After(Math.Max(since, _keyboardHandled));
        var fresh = batch.Events.OfType<AndroidAccessibilityEvent>().ToArray();
        _keyboardWindows.UnionWith(AndroidKeyboard.Named(fresh));
        var shown = AndroidKeyboard.Windows(current.Tree).Where(window => !_keyboardAtStart.Contains(window.Id)).ToArray();
        var opening = fresh.Any(AndroidKeyboard.Opening);
        for (var round = 0; shown.Length == 0 && opening && round < KeyboardRounds; round++)
        {
            // The keyboard said it opened before Android listed its window.
            await KeyboardWaitAsync(token).ConfigureAwait(false);
            if (Capture() is not { } later)
            {
                return false;
            }
            current = later;
            shown = AndroidKeyboard.Windows(current.Tree).Where(window => !_keyboardAtStart.Contains(window.Id)).ToArray();
        }
        if (shown.Length == 0)
        {
            if (opening)
            {
                // Android never listed the window, so the keyboard did not show; its events are not waited for again.
                _keyboardHandled = Math.Max(_keyboardHandled, batch.Cursor);
            }
            return false;
        }
        _keyboardWindows.UnionWith(shown.Select(window => window.Id));
        var keyboard = shown[0];
        var box = keyboard.Bounds;
        var title = keyboard.Title is { Length: > 0 } named ? $"\"{named}\"" : "with no title";
        var after = _lastAction ?? "the recorder's input";
        var opened = $"After {after}, Android listed an input method window {title} over ({box.Left}, {box.Top}) to " +
            $"({box.Right}, {box.Bottom}): the on-screen keyboard (observation from Android's window list). " +
            AndroidKeyboard.For(current.App.Items?.Nodes ?? []);
        if (_keyboardModes is null)
        {
            throw new ScopeStop($"{opened} The recorder could not send Back to close it. Remaining input was not sent.", false, false, since);
        }
        Sending();
        var problem = await _keyboardModes.BackAsync(token).ConfigureAwait(false);
        Sent();
        if (problem is not null)
        {
            throw new ScopeStop($"{opened} The recorder could not close it: {problem} Remaining input was not sent.", false, false, since);
        }
        for (var round = 0; round < KeyboardRounds; round++)
        {
            await KeyboardWaitAsync(token).ConfigureAwait(false);
            if (Capture() is { } now && !AndroidKeyboard.Windows(now.Tree).Any(window => _keyboardWindows.Contains(window.Id)))
            {
                _keyboardHandled = _signals.After(since).Cursor;
                _keyboardNotes.Add($"{opened} The recorder sent Back, which Android gives to a shown keyboard first, and the " +
                    "keyboard's window closed (observation from Android's window list); testing went on from there. Back was " +
                    "setup, not test evidence.");
                return true;
            }
        }
        throw new ScopeStop($"{opened} The recorder sent Back, which Android gives to a shown keyboard first, but Android still " +
            "listed the keyboard's window after it. Remaining input was not sent.", false, false, since);
    }

    private async Task KeyboardWaitAsync(CancellationToken token)
    {
        await _settle(token).ConfigureAwait(false);
        if (_requestTrees is not null)
        {
            await _requestTrees(token).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Whether the event is the keyboard's own, which is not a change of the app's screen: see
    /// <see cref="AndroidKeyboard.Owns"/>. The keyboard windows the events name are noted.
    /// </summary>
    private bool KeyboardEvent(AndroidAccessibilityEvent entry, IReadOnlyList<AndroidAccessibilityEvent> batch)
    {
        _keyboardWindows.UnionWith(AndroidKeyboard.Named(batch));
        return AndroidKeyboard.Owns(entry, _keyboardWindows, batch.Any(other => _keyboardWindows.Contains(other.WindowId)));
    }
}
