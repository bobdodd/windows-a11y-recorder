using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// L40, under Rule A of docs/architecture/android-exploration-pre-retest-plan.md: drags in mapping and put-backs start
// only on the sheet that holds what they move, never on the map beside it or on a card over it, and the content is still
// put back from a start that is allowed. Offline on the F6 recording, the rule refuses each of the four starts that went
// off the sheet, and a start on the sheet lies along each drag's line (checked by replay on recorded data); these tests
// check the live search of a whole exploration on the same shapes. Everything here is synthetic: the sliding panel's
// screen, 300 by 500, with the map drawn under its see-through container.
public sealed partial class AndroidInteractionExplorationTests
{
    // Each drag's start that was not on the panel 12 pixels or more inside its top edge, or was on the card.
    private static string[] OffThePanel(SlidingPanel panel, AndroidNodeBounds? card)
    {
        var off = new List<string>();
        for (var index = 0; index < panel.Drags.Count; index++)
        {
            var (from, _) = panel.Drags[index];
            var top = panel.Starts[index].Top;
            if (from.Y < top + AndroidDragStarts.LayerEdge)
            {
                off.Add($"drag {index + 1} from {from.X},{from.Y}, above the panel's top at {top} or within {AndroidDragStarts.LayerEdge} px of it");
            }
            else if (card is { } over && from.X >= over.Left && from.X < over.Right && from.Y >= over.Top && from.Y < over.Bottom)
            {
                off.Add($"drag {index + 1} from {from.X},{from.Y}, on the card [{over.Left},{over.Top},{over.Right},{over.Bottom}]");
            }
        }
        return [.. off];
    }

    private static string Said(SlidingPanel panel, (AndroidAppExplorationReport Report, List<string> Asked, IReadOnlyList<string> Markers,
        int Swipes, int Tabs, int Taps) run) =>
        string.Join("\n", panel.Inputs) + "\n\n" + string.Join("\n", run.Report.Screens.Select(visit => visit.Map?.Summary ?? "")) +
        "\n\n" + string.Join("\n", run.Markers);

    /// <summary>
    /// F6 step 152: a card of the screen's own over the map and the panel, across the lines a drag is placed on, which the
    /// model read as a card on top, not modal. No drag starts on the card, where a finger moves nothing under it, or off the
    /// panel; a start the reading refuses is moved along its line, or to another line, onto the panel. The content is put
    /// back where it was first seen. The card is left out of the tree, as a card an app draws without views is, so only the
    /// picture and the model's reading show it; and, as a guard, it is in the tree too. On the F6 build every row fails, with
    /// starts on the card and above the panel; on the current code every row passes (checked by test).
    /// </summary>
    [Theory(Timeout = 240_000)]
    [InlineData(140, 400, false)]
    [InlineData(140, 440, false)]
    [InlineData(140, 400, true)]
    public async Task NoDragStartsOnACardOverTheSheetAndThePutBackStillPutsTheSheetBack(int cardTop, int cardBottom, bool inTree)
    {
        var card = new AndroidNodeBounds(120, cardTop, 300, cardBottom);
        var panel = new SlidingPanel { Skips = true, SeeThrough = true, Card = card, CardInTree = inTree };
        var run = await ExploreStoppedAsync(panel, swipe: _ => { },
            configure: PanelReadingOf(panel, mapWhereShown: true, withSheet: true, card: card));

        var said = Said(panel, run);
        Assert.True(panel.Drags.Count > 0, "no drag was sent\n\n" + said);
        var off = OffThePanel(panel, card);
        Assert.True(off.Length == 0, $"{off.Length} of {panel.Drags.Count} drags started off the panel:\n" + string.Join("\n", off) + "\n\n" + said);
        Assert.True(panel.Top == SlidingPanel.Half, $"the panel was left with its top at {panel.Top}, not {SlidingPanel.Half} where it was first seen\n\n" + said);
    }

    /// <summary>
    /// F6 steps 437, 440 and 442: the panel was read in one place and mapping then moved it, so the next drag's start,
    /// placed from the container's edge, lies above the panel's top, on the map. No drag starts there; each starts on the
    /// panel, 12 pixels or more inside its top edge, and the content is put back where it was first seen. The reading's
    /// sheet must be followed to where the panel is now. In the first row the panel is read fully open and mapping lowers it
    /// to closed, where only its heading shows: the picture cannot find the sheet's top band, which is taller than what
    /// shows of it, and the tree's words must then tell its move. On the F6 build and on the current code alike, the drag
    /// after the panel was lowered started on the map just above it (checked by test). The other rows are guards that pass
    /// on both builds: read half open or closed, mapping raises the panel first.
    /// </summary>
    [Theory(Timeout = 240_000)]
    [InlineData(SlidingPanel.Full, false)]
    [InlineData(SlidingPanel.Half, false)]
    [InlineData(SlidingPanel.Closed, true)]
    [InlineData(SlidingPanel.Closed, false)]
    public async Task ADragAfterTheSheetWasMovedStartsOnTheSheetAndTheSheetIsPutBack(int firstSeen, bool mapWhereShown)
    {
        var panel = new SlidingPanel { Skips = true, SeeThrough = true };
        panel.Slide(firstSeen);
        var run = await ExploreStoppedAsync(panel, swipe: _ => { },
            configure: PanelReadingOf(panel, mapWhereShown: mapWhereShown, withSheet: true));

        var said = Said(panel, run);
        Assert.True(panel.Drags.Count > 0, "no drag was sent\n\n" + said);
        var off = OffThePanel(panel, null);
        Assert.True(off.Length == 0, $"{off.Length} of {panel.Drags.Count} drags started off the panel:\n" + string.Join("\n", off) + "\n\n" + said);
        Assert.True(panel.Top == firstSeen, $"the panel was left with its top at {panel.Top}, not {firstSeen} where it was first seen\n\n" + said);
    }
}
