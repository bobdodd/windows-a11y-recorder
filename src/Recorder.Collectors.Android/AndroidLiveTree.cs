using Recorder.Contracts;

namespace Recorder.Collectors.Android;

public enum AndroidLiveTreeState { Waiting, Observed, Unreadable, Unavailable, Stopped }

public sealed record AndroidLiveTreeItems(
    long SnapshotIndex, long ReceivedAtNanoseconds, IReadOnlyList<AndroidTreeNode> Nodes,
    bool Truncated, int MissingChildren, long StartedPhoneNanoseconds = 0);

public sealed record AndroidLiveWindowSnapshot(AndroidAccessibilityWindow Window, AndroidLiveTreeItems? Items);

public sealed record AndroidLiveTreeSnapshot(
    AndroidLiveTreeState State, long? Index, long ReceivedAtNanoseconds,
    IReadOnlyList<AndroidLiveWindowSnapshot> Windows, string? Problem, bool EarlierUpdateMissing)
{
    public AndroidLiveFocus FocusFor(AndroidLiveWindowSnapshot? window)
    {
        if (State != AndroidLiveTreeState.Observed || window?.Items is not { } items)
        {
            return default;
        }

        if (items.SnapshotIndex == Index)
        {
            return new(AndroidLiveFocusKind.Input | AndroidLiveFocusKind.Accessibility, FromEarlierSnapshot: false);
        }

        // The window flags can disqualify older node focus but cannot tell
        // whether the very same node still has it. Label it as older evidence.
        var kinds = AndroidLiveFocus.KindsOf(window.Window.Focused, window.Window.AccessibilityFocused);
        return new(kinds, FromEarlierSnapshot: true);
    }
}

[Flags]
public enum AndroidLiveFocusKind { None = 0, Input = 1, Accessibility = 2 }

public readonly record struct AndroidLiveFocus(AndroidLiveFocusKind Allowed, bool FromEarlierSnapshot)
{
    public AndroidLiveFocusKind ForNode(AndroidTreeNode node) => KindsOf(node.Focused, node.AccessibilityFocused) & Allowed;

    internal static AndroidLiveFocusKind KindsOf(bool input, bool accessibility) =>
        (input ? AndroidLiveFocusKind.Input : AndroidLiveFocusKind.None) |
        (accessibility ? AndroidLiveFocusKind.Accessibility : AndroidLiveFocusKind.None);
}

/// <summary>
/// Read-only view of the latest reported windows and the last nodes taken
/// for each. No queue, protocol requests, archives, or calls into the UI.
/// </summary>
public sealed class AndroidLiveTree
{
    private readonly object _gate = new();
    private AndroidLiveTreeSnapshot _current = new(AndroidLiveTreeState.Waiting, null, 0, [], null, false);

    // Every window id any tree read since the start listed, and how many times trees were missed, under _gate.
    private readonly HashSet<int> _listed = [];
    private int _gaps;

    public AndroidLiveTreeSnapshot Current => Volatile.Read(ref _current);

    /// <summary>
    /// Whether any tree read since the live tree began listed a window with this id, and how many times trees were missed
    /// since then, as a window listed only in a missed tree is not known.
    /// </summary>
    internal (bool Listed, int Gaps) EverListed(int windowId)
    {
        lock (_gate)
        {
            return (_listed.Contains(windowId), _gaps);
        }
    }

    /// <summary>How many times trees were missed since the live tree began.</summary>
    internal int Gaps
    {
        get
        {
            lock (_gate)
            {
                return _gaps;
            }
        }
    }

    internal void Publish(AndroidAccessibilityTree tree)
    {
        lock (_gate)
        {
            var previous = _current;
            if (Ended || tree.Index <= 0 || (previous.Index is { } last && tree.Index <= last))
            {
                return;
            }

            var gap = previous.State == AndroidLiveTreeState.Unreadable ||
                (previous.Index is { } index && tree.Index - index > 1) ||
                (previous.Index is null && tree.Index > 1);
            if (gap)
            {
                _gaps++;
            }
            var old = new Dictionary<(int Display, int Id), AndroidLiveWindowSnapshot>();
            if (!tree.EveryWindow && !gap)
            {
                foreach (var entry in previous.Windows)
                {
                    old.TryAdd((entry.Window.DisplayId, entry.Window.Id), entry);
                }
            }

            var windows = new List<AndroidLiveWindowSnapshot>(tree.Windows.Count);
            foreach (var window in tree.Windows)
            {
                _listed.Add(window.Id);
                AndroidLiveTreeItems? items = null;
                if (window.Items is { } nodes)
                {
                    items = new(tree.Index, tree.ReceivedAtNanoseconds, nodes, window.Truncated, window.MissingChildren,
                        tree.StartedPhoneNanoseconds);
                }
                else if (old.TryGetValue((window.DisplayId, window.Id), out var existing) &&
                    existing.Window.Type == window.Type &&
                    existing.Window.TransitionTimeMilliseconds == window.TransitionTimeMilliseconds)
                {
                    items = existing.Items;
                }

                // Keep node lists only on Items, with their own provenance.
                windows.Add(new(window with { Items = null }, items));
            }

            Volatile.Write(ref _current, new(AndroidLiveTreeState.Observed, tree.Index, tree.ReceivedAtNanoseconds,
                windows.AsReadOnly(), tree.Problem, gap));
        }
    }

    internal void Unreadable()
    {
        lock (_gate)
        {
            if (!Ended)
            {
                Volatile.Write(ref _current, _current with { State = AndroidLiveTreeState.Unreadable });
            }
        }
    }

    internal void Unavailable(string reason) => End(AndroidLiveTreeState.Unavailable, reason);

    internal void Stop() => End(AndroidLiveTreeState.Stopped, null);

    private bool Ended => _current.State is AndroidLiveTreeState.Unavailable or AndroidLiveTreeState.Stopped;

    private void End(AndroidLiveTreeState state, string? reason)
    {
        lock (_gate)
        {
            if (!Ended || (state == AndroidLiveTreeState.Stopped && _current.State != AndroidLiveTreeState.Stopped))
            {
                Volatile.Write(ref _current, new(state, null, 0, [], reason, false));
            }
        }
    }
}
