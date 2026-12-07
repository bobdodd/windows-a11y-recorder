using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// What Android's scroll events from a list show about how it moved during one step or input (fixes after run 092252 in
/// docs/architecture/android-screen-understanding-plan.md): pulled past its scrolling range at an edge, moved the other
/// way from the step, or run on past a page.
/// </summary>
internal static class AndroidListMotion
{
    /// <summary>
    /// The first event that shows the container pulled past its scrolling range, as at an edge: a scroll position below 0,
    /// above the range Android gives, or, for a list that scrolls by item positions and gives no range, any position but 0,
    /// since such a list moves its view off 0 only when it is pulled at an edge. Null when no event shows that.
    /// </summary>
    internal static AndroidAccessibilityEvent? Pulled(IEnumerable<AndroidAccessibilityEvent> scrolls, AndroidScrollAxis axis) =>
        scrolls.FirstOrDefault(entry => IsPulled(entry, axis));

    internal static bool IsPulled(AndroidAccessibilityEvent entry, AndroidScrollAxis axis)
    {
        var (position, range) = axis == AndroidScrollAxis.Horizontal ? (entry.ScrollX, entry.MaxScrollX) : (entry.ScrollY, entry.MaxScrollY);
        return position < 0 || (range > 0 ? position > range : Positions(entry) && position > 0);
    }

    /// <summary>The pull in words, from the event.</summary>
    internal static string PulledWords(AndroidAccessibilityEvent entry, AndroidScrollAxis axis)
    {
        var (position, range) = axis == AndroidScrollAxis.Horizontal ? (entry.ScrollX, entry.MaxScrollX) : (entry.ScrollY, entry.MaxScrollY);
        return $"Android's scroll event {entry.Index} gave the list a scroll position of {position}, " +
            (range > 0 || !Positions(entry) ? $"outside its range of 0 to {Math.Max(0, range)}" :
                "where a list that scrolls by item positions is at 0 unless it is pulled") +
            ", as when a list is pulled past its edge";
    }

    /// <summary>The event gives the list's item positions: a first item in view and a count of items.</summary>
    internal static bool Positions(AndroidAccessibilityEvent entry) => entry.ItemCount > 0 && entry.FromIndex >= 0;

    /// <summary>The first and last events with item positions; null when there are fewer than two.</summary>
    internal static (AndroidAccessibilityEvent First, AndroidAccessibilityEvent Last)? Span(IEnumerable<AndroidAccessibilityEvent> scrolls)
    {
        var positioned = scrolls.Where(Positions).ToArray();
        return positioned.Length < 2 ? null : (positioned[0], positioned[^1]);
    }

    /// <summary>
    /// For a step back (<paramref name="forward"/> false) or forward: the events in words when Android's first item in
    /// view moved the other way from the step, or null.
    /// </summary>
    internal static string? WrongWay(IEnumerable<AndroidAccessibilityEvent> scrolls, bool forward) =>
        Span(scrolls) is { } span && Math.Sign(span.Last.FromIndex - span.First.FromIndex) == (forward ? -1 : 1) ?
            $"Android's scroll events {span.First.Index} to {span.Last.Index} showed the list's first item in view going from position " +
            $"{span.First.FromIndex} to position {span.Last.FromIndex} in its item order, the other way from the step" : null;
}
