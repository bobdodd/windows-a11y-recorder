using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// A window event from another app for a window that no window list Android gave showed: Android reported a window state
/// change or a change of windows for it, and never listed it, as for a system service's window that is never drawn. Such
/// an event is not taken for a change of the screen under test when a tree read after it does not list the window either and
/// the picture of the app's window passes the same check it gets after every input; the event is described with the layout
/// notes. With no tree read after the event, over the rounds a fresh tree is given, it still stops testing. A window Android lists, from any tree read
/// since the recording began, keeps the usual rules, as do toasts, bars, panes, the keyboard and the app's own windows.
/// The rule is used only where the picture is checked on every round, as in model-led investigations.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    // How many times trees were missed when the investigation began: a window listed only in a missed tree is not known.
    private int _windowGapsAtStart;

    private void BeginUnlistedWindows() => _windowGapsAtStart = _tree.Gaps;

    /// <summary>
    /// Words for <paramref name="entry"/> when it is a window event from an app other than the one under test, for a known
    /// window id that no tree read since the recording began listed, with no tree missed since the investigation began,
    /// on an investigation whose picture is checked on every round; null otherwise.
    /// </summary>
    private string? UnlistedWindow(InvestigationViewport viewport, AndroidAccessibilityEvent entry, AndroidInteractionSnapshot current)
    {
        if (viewport.Picture is null || entry.WindowId < 0 || entry.PackageName is not { Length: > 0 } package ||
            package == viewport.Start.PackageName || package == current.PackageName ||
            entry.EventTypeName is not (AndroidAccessibilityRecords.WindowStateChangedName or AndroidAccessibilityRecords.WindowsChangedName))
        {
            return null;
        }
        var (listed, gaps) = _tree.EverListed(entry.WindowId);
        if (listed || gaps != _windowGapsAtStart)
        {
            return null;
        }
        var kind = entry.EventTypeName == AndroidAccessibilityRecords.WindowStateChangedName ? "a window state change" :
            entry.WindowChangeNames is { Count: > 0 } names ? $"a change of windows ({string.Join(", ", names)})" : "a change of windows";
        var named = entry.ClassName is { Length: > 0 } className ? $", class {className[(className.LastIndexOf('.') + 1)..]}," : "";
        return $"After {_lastAction ?? "the recorder's input"}, Android reported {kind} from another app, {package}{named} for " +
            $"window {entry.WindowId}, which no window list Android gave since the recording began showed, including one read " +
            "after the event, and the picture of the app's window then passed the same check as after every input (observation from Android's events, its window " +
            "lists and the picture). A window no list shows that leaves the picture as it was is not a change of the screen " +
            "under test, so testing went on.";
    }
}
