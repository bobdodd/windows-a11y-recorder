using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Stage 3a, slice 2 of docs/architecture/android-screen-understanding-plan.md: a slow drag is kept from going down and up
// on one control, which can be taken as a tap on it, and mapping stops when a step opens a panel inside the app's window,
// such as a dropdown's list, which is then closed.
public sealed partial class AndroidInteractionExplorationTests
{
    // Deep inside the list (60 to 440), further from its edges than any step of these lists moves its content.
    private static readonly AndroidNodeBounds Dropdown = new(40, 200, 260, 300);

    private static AndroidInteractionSnapshot OneButton(AndroidNodeBounds button, bool clickable = true, bool pageClickable = false,
        AndroidNodeBounds? other = null)
    {
        var rig = new Rig();
        rig.Publish(5, nodes: [
            Node(0, Viewport),
            Node(1, Viewport) with { Parent = 0, ClassName = "android.webkit.WebView", Scrollable = true, Clickable = pageClickable },
            Node(2, button) with { Parent = 1, ClassName = "android.widget.Button", Text = "Choose", Clickable = clickable },
            .. other is { } second ? [Node(3, second) with { Parent = 1, ClassName = "android.widget.Button", Text = "Other", Clickable = true }] :
                Array.Empty<AndroidTreeNode>()]);
        return rig.Service(() => throw new InvalidOperationException("No tap is sent.")).Capture()!;
    }

    // Drags do not move the list, so each step forward ends with a scroll action of 50 pixels, which Android reports with
    // its distance; the second opens a dropdown deep inside the list, further from its edges than the action moved it.
    private static ScrollingList OpensOnAShortStep() => new(items: 30)
    {
        Draggable = false, ActionStep = 50, ScrollEvents = true, ScrollDeltas = moved => moved,
        BeforeAction = (list, actions) => { if (actions == 2) list.OpenPanel(Dropdown); }
    };

    private static readonly AndroidScrollTarget Page = new([0], "android.webkit.WebView", null, Viewport);

    [Fact]
    public void ADragThatWouldStartAndEndOnOneControlIsMovedOffItKeepingItsLengthAndWay()
    {
        var current = OneButton(new(0, 40, 300, 200));
        var held = new List<string>();

        // Where the drag goes when nothing there responds to a touch.
        var free = AndroidInteractionExploration.MeasuredDragPoints(OneButton(new(0, 40, 300, 200), clickable: false), Page,
            AndroidScrollAxis.Vertical, finger: 60);
        var moved = AndroidInteractionExploration.MeasuredDragPoints(current, Page, AndroidScrollAxis.Vertical, finger: 60, held: held);

        Assert.NotNull(free);
        Assert.NotNull(moved);
        var (from, to) = moved.Value;
        Assert.Equal(free.Value.To.Y - free.Value.From.Y, to.Y - from.Y);
        Assert.True(free.Value.From.Y is >= 40 and < 200 && free.Value.To.Y is >= 40 and < 200, $"{free.Value.From.Y} to {free.Value.To.Y}");
        Assert.False(from.Y is >= 40 and < 200 && to.Y is >= 40 and < 200, $"{from.Y} to {to.Y}");
        // Up 23 pixels, to start just above the button, is nearer than down past its bottom.
        Assert.Equal(39, from.Y);
        Assert.Contains($"a slow drag was moved {Math.Abs(from.Y - free.Value.From.Y)} pixels", Assert.Single(held));
        Assert.Contains("the Button \"Choose\"", held[0]);
    }

    [Fact]
    public void ADragIsNotMovedOntoAnotherControl()
    {
        // Left alone, the drag starts at 62, on the button; moved up 23 pixels it would start on the control above, which
        // overlaps the button, so it is moved down to start just past the button's bottom instead.
        var held = new List<string>();

        var moved = AndroidInteractionExploration.MeasuredDragPoints(OneButton(new(0, 40, 300, 200), other: new(0, 0, 300, 100)), Page,
            AndroidScrollAxis.Vertical, finger: 60, held: held);

        Assert.NotNull(moved);
        Assert.Equal((200, 260), (moved.Value.From.Y, moved.Value.To.Y));
        Assert.Contains("moved 138 pixels", Assert.Single(held));
    }

    [Fact]
    public void ADragBesideAControlIsNotMoved()
    {
        var free = AndroidInteractionExploration.MeasuredDragPoints(OneButton(new(0, 40, 60, 200), clickable: false), Page,
            AndroidScrollAxis.Vertical, finger: 60);
        var held = new List<string>();

        // The button runs the drag's length, but at the page's side, clear of the drag's line across it.
        var drag = AndroidInteractionExploration.MeasuredDragPoints(OneButton(new(0, 40, 60, 200)), Page, AndroidScrollAxis.Vertical,
            finger: 60, held: held);

        Assert.Equal(free, drag);
        Assert.Empty(held);
    }

    [Fact]
    public void ADragGoesWhereItCrossesTheFewestControlsBeforeItIsMovedOffOne()
    {
        var held = new List<string>();

        // A narrow button down the middle of the page: the drag's first place across, the middle, would be on it, and the
        // next place, a third of the way across, crosses nothing.
        var drag = AndroidInteractionExploration.MeasuredDragPoints(OneButton(new(120, 40, 180, 450)), Page, AndroidScrollAxis.Vertical,
            finger: 60, held: held);

        Assert.NotNull(drag);
        Assert.Equal(100, drag.Value.From.X);
        Assert.Empty(held);
    }

    [Fact]
    public void AContainerThatRespondsToATouchIsNotAControlTheDragIsKeptOff()
    {
        var free = AndroidInteractionExploration.MeasuredDragPoints(OneButton(new(0, 40, 300, 200), clickable: false), Page,
            AndroidScrollAxis.Vertical, finger: 60);
        var held = new List<string>();

        var drag = AndroidInteractionExploration.MeasuredDragPoints(OneButton(new(0, 40, 300, 200), clickable: false, pageClickable: true),
            Page, AndroidScrollAxis.Vertical, finger: 60, held: held);

        Assert.NotNull(drag);
        Assert.Equal(free, drag);
        Assert.Empty(held);
    }

    [Fact]
    public async Task AMapSaysWhereNoDragCouldBeSentAndTheNextMappingStartsAfresh()
    {
        var token = TestContext.Current.CancellationToken;
        // A control over the whole list, which no drag along it can be moved off.
        var list = new ScrollingList(items: 30) { Cover = new(10, 60, 290, 440) };
        var service = list.Build();

        var (covered, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        list.Cover = null;
        // Shows the screen again, now without the control.
        list.ClosePanel();
        var (clear, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);

        Assert.NotNull(covered);
        Assert.Contains(covered.Drags, note => note.StartsWith("no slow drag was sent where it would have started and ended on", StringComparison.Ordinal));
        Assert.Contains("A finger that goes down on a control can be taken as a tap on it, even when it lifts off elsewhere, and so " +
            "can one that goes down and up on one control", covered.Summary);
        Assert.NotNull(clear);
        // The list's rows each respond to a touch and abut, so its drags start on them, which the map says; nothing of the
        // mapping before is carried over.
        Assert.Equal(["where no place along the container was clear of every control that responds to a touch, a slow drag started on one"],
            clear.Drags);
    }

    [Fact]
    public async Task ADialogWithinTheFingersTravelIsNotTakenForAPanel()
    {
        // The list moves 100 pixels less than the finger, so a forward drag of 253 pixels moves it 153. The dialog, 160 pixels
        // from each of the list's edges, is further than the content moved but within the finger's travel, which bounds what
        // a drag can have brought in; it opens before the first drag forward.
        var list = new ScrollingList(items: 30)
        {
            Slop = 100,
            Before = (list, count) => { if (count == 2) list.OpenPanel(new(40, 220, 260, 280)); }
        };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.True(map.End != AndroidMapEnd.PanelOpened, map.Detail);
        Assert.NotNull(list.Panel);
    }

    [Fact]
    public void NoDragIsSentWhereEveryPlaceWouldStartAndEndOnOneControl()
    {
        // The button runs the page's whole height, so no move along it takes the drag off it.
        var current = OneButton(new(10, 0, 290, 500));
        var held = new List<string>();

        Assert.Null(AndroidInteractionExploration.MeasuredDragPoints(current, Page, AndroidScrollAxis.Vertical, finger: 60, held: held));
        Assert.Contains("no slow drag was sent", Assert.Single(held));
        Assert.Null(AndroidInteractionExploration.DragPoints(current, Page, AndroidScrollAxis.Vertical, forward: true, held: held));
    }

    [Fact]
    public void ADragThatWouldStartOnAControlAndEndPastItIsMovedOffItsStart()
    {
        var current = OneButton(new(0, 40, 300, 200));
        var held = new List<string>();

        // A long drag from 62 starts on the button but ends past it; a finger that goes down on a control can be taken as a
        // tap on it even when it lifts off elsewhere, so it is moved up the least, 23 pixels, to start just above it.
        var drag = AndroidInteractionExploration.MeasuredDragPoints(current, Page, AndroidScrollAxis.Vertical, finger: 300, held: held);

        Assert.NotNull(drag);
        Assert.Equal((39, 339), (drag.Value.From.Y, drag.Value.To.Y));
        Assert.StartsWith("a slow drag was moved 23 pixels along the container, so it did not start on the Button \"Choose\" at", Assert.Single(held),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 200, 60, 200, 260)]
    [InlineData(300, 500, -60, 299, 239)]
    public void ADragIsNotMovedOutOfTheContainerToStartOffAControl(int top, int bottom, int finger, int from, int to)
    {
        // The nearest start off the button, just past the page's top or bottom edge, is outside the page, so the drag is moved
        // the other way, past the button's other end.
        var drag = AndroidInteractionExploration.MeasuredDragPoints(OneButton(new(0, top, 300, bottom)), Page, AndroidScrollAxis.Vertical,
            finger: finger);

        Assert.NotNull(drag);
        Assert.Equal((from, to), (drag.Value.From.Y, drag.Value.To.Y));
    }

    [Fact]
    public void ADragDoesNotStartOnAControlInsideALargerOneThatRespondsToATouch()
    {
        // A button inside a larger control that also responds to a touch, as a web page's dropdown inside a clickable
        // section: the drag from 62 starts on the larger one, and the start is moved past both.
        var held = new List<string>();

        var drag = AndroidInteractionExploration.MeasuredDragPoints(OneButton(new(0, 100, 300, 160), other: new(0, 0, 300, 250)), Page,
            AndroidScrollAxis.Vertical, finger: 60, held: held);

        Assert.NotNull(drag);
        Assert.Equal((250, 310), (drag.Value.From.Y, drag.Value.To.Y));
        Assert.Contains("so it did not start on the Button \"Other\"", Assert.Single(held));
    }

    [Fact]
    public void WhereNoPlaceIsClearOfEveryControlADragStartsOnOneButNotToEndOnItAndSaysSo()
    {
        // Two controls that abut and cover the whole page, as rows of a list that each respond to a touch: no start is clear
        // of both, so the drag starts on one, kept from going down and up on it, and the map says so.
        var held = new List<string>();

        var drag = AndroidInteractionExploration.MeasuredDragPoints(OneButton(new(0, 0, 300, 250), other: new(0, 250, 300, 500)), Page,
            AndroidScrollAxis.Vertical, finger: 60, held: held);

        Assert.NotNull(drag);
        var (from, to) = (drag.Value.From.Y, drag.Value.To.Y);
        Assert.Equal(60, to - from);
        Assert.True(from < 250 && to >= 250, $"{from} to {to}");
        Assert.Equal("where no place along the container was clear of every control that responds to a touch, a slow drag started on one",
            held[^1]);
    }

    [Fact]
    public void ADragMovedOffAControlStillStartsOnContentThatMoves()
    {
        // The drag from 62 starts on the button; moved up, its start at 39 would be on a heading that stays put, so it is
        // moved down past the button's bottom, where the content moves.
        var held = new List<string>();
        (IReadOnlyList<AndroidNodeBounds>, IReadOnlyList<AndroidNodeBounds>) parts = ([new(0, 40, 300, 500)], [new(0, 0, 300, 40)]);

        var drag = AndroidInteractionExploration.MeasuredDragPoints(OneButton(new(0, 40, 300, 200)), Page, AndroidScrollAxis.Vertical,
            finger: 60, parts: parts, held: held);

        Assert.NotNull(drag);
        Assert.Equal(200, drag.Value.From.Y);
        Assert.Contains("moved 138 pixels", Assert.Single(held));
    }

    // A page whose content is a sheet holding a row near its foot that responds to a touch, with, when asked, a card that
    // does not, a later child of the page drawn over the sheet's foot, as an app's alert bar is.
    private static AndroidInteractionSnapshot SheetWithCard(bool card, int cardOrder = 0, bool cardShown = true, AndroidNodeBounds? row = null,
        AndroidNodeBounds? cardAt = null)
    {
        var rig = new Rig();
        rig.Publish(5, nodes: [
            Node(0, Viewport),
            Node(1, Viewport) with { Parent = 0, ClassName = "android.webkit.WebView", Scrollable = true },
            Node(2, Viewport) with { Parent = 1, ClassName = "android.view.ViewGroup" },
            Node(3, row ?? new(0, 400, 300, 450)) with { Parent = 2, ClassName = "android.widget.Button", Text = "Row", Clickable = true },
            .. card ? [Node(4, cardAt ?? new(0, 445, 300, 500)) with
                {
                    Parent = 1, ClassName = "android.widget.FrameLayout", DrawingOrder = cardOrder, VisibleToUser = cardShown
                }] :
                Array.Empty<AndroidTreeNode>()]);
        return rig.Service(() => throw new InvalidOperationException("No tap is sent.")).Capture()!;
    }

    [Fact]
    public void ADragMovedOffAControlDoesNotStartOnACardDrawnOverTheContent()
    {
        // A drag up from 438 starts on the row. Without the card it is moved down the least, 12 pixels, to start just below
        // the row. With the card there, a touch at 450 is offered to the card first, so the drag would move the card, not
        // the content: it is moved up past the row's top instead.
        var held = new List<string>();

        var open = AndroidInteractionExploration.MeasuredDragPoints(SheetWithCard(card: false), Page, AndroidScrollAxis.Vertical, finger: -60);
        var covered = AndroidInteractionExploration.MeasuredDragPoints(SheetWithCard(card: true), Page, AndroidScrollAxis.Vertical, finger: -60,
            held: held);

        Assert.NotNull(open);
        Assert.Equal((450, 390), (open.Value.From.Y, open.Value.To.Y));
        Assert.NotNull(covered);
        Assert.Equal((399, 339), (covered.Value.From.Y, covered.Value.To.Y));
        Assert.StartsWith("a slow drag was moved 39 pixels along the container, so it did not start on the Button \"Row\"", Assert.Single(held),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    public void ACardBehindTheContentOrNotShownDoesNotKeepAMovedDragOffIt(int cardOrder, bool cardShown)
    {
        // The same card drawn before the sheet, behind it, or one Android reports as not visible to the user: a touch at 450
        // is offered to the sheet first, so the drag moved just below the row starts on the content.
        var drag = AndroidInteractionExploration.MeasuredDragPoints(SheetWithCard(card: true, cardOrder, cardShown), Page,
            AndroidScrollAxis.Vertical, finger: -60);

        Assert.NotNull(drag);
        Assert.Equal(450, drag.Value.From.Y);
    }

    [Fact]
    public void AContainerWhoseBoundsHaveChangedStillKeepsAMovedDragOffACardDrawnOverIt()
    {
        // The list's bounds as mapped reach past the window, as a list's do while a bar above it collapses: the container
        // is still found, and the drag is still kept off the card.
        var drag = AndroidInteractionExploration.MeasuredDragPoints(SheetWithCard(card: true), Page with { Bounds = new(0, 0, 300, 520) },
            AndroidScrollAxis.Vertical, finger: -60);

        Assert.NotNull(drag);
        Assert.Equal((399, 339), (drag.Value.From.Y, drag.Value.To.Y));
    }

    [Fact]
    public void ASetupDragMovedOffAControlDoesNotStartOnACardDrawnOverTheContent()
    {
        // A setup drag up from three quarters of the page starts on the row. Moved down the least, it would start on the card.
        var open = AndroidInteractionExploration.DragPoints(SheetWithCard(card: false, row: new(0, 360, 300, 380)), Page,
            AndroidScrollAxis.Vertical, forward: true);
        var covered = AndroidInteractionExploration.DragPoints(SheetWithCard(card: true, row: new(0, 360, 300, 380),
            cardAt: new(0, 378, 300, 500)), Page, AndroidScrollAxis.Vertical, forward: true);

        Assert.NotNull(open);
        Assert.NotNull(covered);
        Assert.Equal(380, open.Value.From.Y);
        Assert.Equal(359, covered.Value.From.Y);
    }

    [Fact]
    public void WhereEveryStartIsOnAControlOrACardDrawnOverTheContentNoDragIsSent()
    {
        // The row covers the page down to the card at its foot. A drag up from 438 starts on the row and cannot be moved off it
        // within the page except onto the card, where it would move the card and not the content, so no drag is sent.
        var held = new List<string>();
        var open = AndroidInteractionExploration.MeasuredDragPoints(SheetWithCard(card: false, row: new(0, 0, 300, 450)), Page,
            AndroidScrollAxis.Vertical, finger: -60);
        var covered = AndroidInteractionExploration.MeasuredDragPoints(SheetWithCard(card: true, row: new(0, 0, 300, 450)), Page,
            AndroidScrollAxis.Vertical, finger: -60, held: held);

        Assert.NotNull(open);
        Assert.Equal(450, open.Value.From.Y);
        Assert.Null(covered);
        Assert.Contains(held, note => note.StartsWith("no slow drag was sent", StringComparison.Ordinal));
    }

    [Fact]
    public void AMovedDragIsSaidInTheMapsSummary()
    {
        var map = new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "the page", [], []) { Drags = ["a slow drag was moved 41 pixels along the container"] };

        Assert.Contains("A finger that goes down on a control can be taken as a tap on it, even when it lifts off elsewhere, and so " +
            "can one that goes down and up on one control, so a slow drag was moved 41 pixels", map.Summary);
        Assert.DoesNotContain("goes down", new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "the page", [], []).Summary);
    }

    [Fact]
    public async Task MappingStopsWhenAStepOpensADialogInsideTheContainersContent()
    {
        var list = OpensOnAShortStep();

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.PanelOpened, map.End);
        Assert.Equal(list.Actions + list.Drags.Count, map.Steps.Count);
        Assert.Contains("names a dialog (declaration)", map.Steps[^1].Stop);
        Assert.Contains("a step opened a panel inside the app's window rather than scrolling", map.Summary);
        Assert.Contains("at (40, 200) to (260, 300)", map.Summary);
        Assert.Equal(Dropdown, map.OpenedPanel?.Bounds);
    }

    [Fact]
    public async Task ALayerTheScreenShowedWhenFirstSeenThatComesBackWhenTheListReturnsIsNotTakenForAPanel()
    {
        // The layer is hidden while the list is scrolled, so against the step before, the step that brings the list back
        // shows it as new; against the screen as first seen, it is the screen coming back.
        var list = new ScrollingList(items: 30) { ScrollEvents = true, HidingLayer = true };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.True(map.End != AndroidMapEnd.PanelOpened, map.Detail);
        Assert.Null(map.OpenedPanel);
        Assert.True(map.BackAtStart);
    }

    [Fact]
    public async Task ALayerTheScreenShowedWhenFirstSeenThatComesBackHoldingSomethingNewIsStillAPanel()
    {
        var list = new ScrollingList(items: 30) { ScrollEvents = true, HidingLayer = true, LayerGains = true };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.PanelOpened, map.End);
    }

    [Fact]
    public async Task MappingStopsWhenAStepOpensAPanelOverTheScreenOutsideTheContainer()
    {
        var list = new ScrollingList(items: 30)
        {
            ScrollEvents = true, PanelOutside = true,
            Before = (list, count) => { if (count == 3) list.OpenPanel(new(0, 440, 300, 500)); }
        };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.PanelOpened, map.End);
        Assert.Contains("dismissable", map.Steps[^1].Stop);
    }

    [Fact]
    public async Task APanelThatOpensAfterTheLastStepWasReadIsFoundWhenMappingEnds()
    {
        var opened = false;
        var settledAfter = -1;
        var list = new ScrollingList(items: 12)
        {
            ScrollEvents = true, ScrollDeltas = moved => moved,
            // Opens on a second settle with no input between, back at the start: the one before the screen is read once
            // more after the scrolling, a moment after the last step was read.
            Settled = list =>
            {
                var sent = list.Actions + list.Drags.Count;
                if (!opened && list.Offset == 0 && sent > 2 && sent == settledAfter)
                {
                    opened = true;
                    list.OpenPanel(Dropdown);
                }
                settledAfter = sent;
            }
        };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.True(opened);
        Assert.Equal(AndroidMapEnd.PanelOpened, map.End);
        Assert.Contains("names a dialog", map.Detail);
    }

    [Fact]
    public async Task AnItemWhoseClassNamesADialogScrolledInAtTheListsEdgeDoesNotStopMapping()
    {
        var list = new ScrollingList(items: 30) { ScrollEvents = true, Classes = item => item == 12 ? "android.app.AlertDialog" : null };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
    }

    [Fact]
    public async Task AfterAScrollActionThatMovedTheContentAnUnknownDistanceNoNewItemIsTakenForAPanel()
    {
        // Drags do not move the list, so it moves by scroll actions of its whole height with no scroll event: no item is seen
        // on both sides of a step, and items whose class names a dialog arrive deep inside it.
        var list = new ScrollingList(items: 30) { Draggable = false, Classes = item => item % 8 == 4 ? "android.app.AlertDialog" : null };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.True(map.End != AndroidMapEnd.PanelOpened, map.Detail);
    }

    [Theory]
    [InlineData(-1, -1, 0, null)]
    [InlineData(40, -1, 0, 40)]
    [InlineData(-1, 300, 0, null)]
    [InlineData(-1, -1, 120, 120)]
    public void HowFarAStepCanHaveMovedTheContentIsFromTheFingerTheItemsAndTheEvents(int delta, int position, int finger, int? reach)
    {
        var current = new ScrollingList(items: 30).Build().Capture()!;
        var target = new AndroidScrollTarget([0], "android.widget.ListView", null, ListBox);
        AndroidAccessibilityEvent Scroll(int scrollY, int deltaY) => new()
        {
            Index = 1, EventType = 4096, EventTimeMilliseconds = 0, HandledPhoneNanoseconds = 0, ReceivedPhoneNanoseconds = 0,
            EventTypeName = "TYPE_VIEW_SCROLLED", PackageName = PackageName, WindowId = App.Id, ScrollY = scrollY, ScrollX = -1,
            ScrollDeltaY = deltaY, ScrollDeltaX = -1
        };
        IReadOnlyList<AndroidAccessibilityEvent> scrolls = delta == -1 && position == -1 && finger > 0 ? [] : [Scroll(position, delta)];

        Assert.Equal(reach, AndroidInteractionExploration.Reach(current, current, target, scrolls, finger > 0 ? finger : null));
    }

    [Fact]
    public void AStepsReachCountsTheShiftOfTheItemsSeenOnBothSides()
    {
        var before = new ScrollingList(items: 30).Build().Capture()!;
        var after = new ScrollingList(items: 30) { Offset = 120 }.Build().Capture()!;
        var target = new AndroidScrollTarget([0], "android.widget.ListView", null, ListBox);

        Assert.Equal(120, AndroidInteractionExploration.Reach(before, after, target, [], null));
        // With no tree of the list's items before the step, nothing is seen on both sides.
        var unread = new AndroidInteractionSnapshot(before.Tree, before.App with { Items = null }, before.Scope, before.Preview,
            before.Display, before.Input, before.Cursor);
        Assert.Null(AndroidInteractionExploration.Reach(unread, after, target, [], null));
    }

    [Theory]
    [InlineData(120, -1, 120)]
    [InlineData(120, 200, 200)]
    [InlineData(0, -1, 0)]
    [InlineData(null, 200, null)]
    [InlineData(null, -1, null)]
    public void WithNoItemSeenOnBothSidesASlowDragsReachIsStillItsTravelAndItsEvents(int? finger, int delta, int? reach)
    {
        // The list is read before the step at its start and after it far down, so no item is in both trees, as when a panel
        // that opened hid the content from the tree. A slow drag, or no input at all, moved the content no further than the
        // finger and the events say; a scroll action, with no finger, can have jumped it any distance.
        var before = new ScrollingList(items: 30).Build().Capture()!;
        var after = new ScrollingList(items: 30) { Offset = 1000 }.Build().Capture()!;
        var target = new AndroidScrollTarget([0], "android.widget.ListView", null, ListBox);
        AndroidAccessibilityEvent Scroll(int deltaY) => new()
        {
            Index = 1, EventType = 4096, EventTimeMilliseconds = 0, HandledPhoneNanoseconds = 0, ReceivedPhoneNanoseconds = 0,
            EventTypeName = "TYPE_VIEW_SCROLLED", PackageName = PackageName, WindowId = App.Id, ScrollY = -1, ScrollX = -1,
            ScrollDeltaY = deltaY, ScrollDeltaX = -1
        };

        Assert.Equal(reach, AndroidInteractionExploration.Reach(before, after, target, delta == -1 ? [] : [Scroll(delta)], finger));
    }

    [Fact]
    public async Task APanelThatHidesTheContentFromTheTreeWhenItOpensIsFoundAndClosed()
    {
        // As a web page's dropdown list can, the panel hides every item of the list from the tree, so no item is seen on both
        // sides; it opens a moment after the last step was read, with no input between.
        var opened = false;
        var settledAfter = -1;
        var list = new ScrollingList(items: 12)
        {
            ScrollEvents = true, ScrollDeltas = moved => moved, PanelHides = true,
            Settled = list =>
            {
                var sent = list.Actions + list.Drags.Count;
                if (!opened && list.Offset == 0 && sent > 2 && sent == settledAfter)
                {
                    opened = true;
                    list.OpenPanel(Dropdown);
                }
                settledAfter = sent;
            }
        };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.True(opened);
        Assert.Equal(AndroidMapEnd.PanelOpened, map.End);
        Assert.Contains("names a dialog", map.Detail);
        Assert.Equal(Dropdown, map.OpenedPanel?.Bounds);
    }

    [Fact]
    public void AStepsReachCountsTheChangeOfPositionBetweenEventsWithoutDeltas()
    {
        var current = new ScrollingList(items: 30).Build().Capture()!;
        var target = new AndroidScrollTarget([0], "android.widget.ListView", null, ListBox);
        AndroidAccessibilityEvent Scroll(int scrollY, int deltaY) => new()
        {
            Index = 1, EventType = 4096, EventTimeMilliseconds = 0, HandledPhoneNanoseconds = 0, ReceivedPhoneNanoseconds = 0,
            EventTypeName = "TYPE_VIEW_SCROLLED", PackageName = PackageName, WindowId = App.Id, ScrollY = scrollY, ScrollX = -1,
            ScrollDeltaY = deltaY, ScrollDeltaX = -1
        };

        Assert.Equal(70, AndroidInteractionExploration.Reach(current, current, target, [Scroll(100, 30), Scroll(140, -1)], 10));
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, true, false)]
    public async Task APanelMappingOpenedInTheAppsWindowIsClosedByATapOutsideItThenBackOffHome(bool onHome, bool tapLeavesIt, bool backCloses)
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30);
        AndroidNavigationGraph graph;
        AndroidScreenNode screen;
        if (onHome)
        {
            var built = list.Build();
            var first = built.Capture()!;
            graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(first, PackageName), "The list");
            screen = graph.Home;
        }
        else
        {
            list.Rig.Publish(2, nodes: [Node(0, Viewport) with { Text = "Elsewhere" }]);
            var home = list.Rig.Service(() => throw new InvalidOperationException("No tap is sent.")).Capture()!;
            graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(home, PackageName), "Elsewhere");
            screen = null!;
        }
        var service = list.Build();
        var before = service.Capture()!;
        if (!onHome)
        {
            screen = graph.Arrive(AndroidInteractionExploration.Sign(before, PackageName), "The list").Screen;
        }
        var modes = new ModeRig { OnBack = () => { if (backCloses) list.ClosePanel(); } };
        var taps = new List<AndroidInteractionPoint>();
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap)
            {
                taps.Add(point);
                if (!tapLeavesIt)
                {
                    list.ClosePanel();
                }
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
        }, () => modes, _ => Task.CompletedTask, settleMotion: _ => Task.CompletedTask);
        list.OpenPanel(Dropdown);
        var opened = service.Capture()!;
        var key = opened.App.Items!.Nodes.Single(node => node.ClassName == "android.app.AlertDialog");
        var map = new AndroidScreenMap(AndroidMapEnd.PanelOpened, "the list", [], [new("to scroll forward", "slow drag up", "dispatched",
            AndroidScrollOutcome.Stopped, 0, 0, 0, 0, null, null, true)]) { OpenedPanel = (Dropdown, key.Bounds, key.ClassName) };

        var undo = await service.UndoSetupWindowAsync(graph, screen, before, map, service.Recorded(modes), PackageName, () => { }, token);

        var tap = Assert.Single(taps);
        Assert.False(tap.X >= Dropdown.Left && tap.X < Dropdown.Right && tap.Y >= Dropdown.Top && tap.Y < Dropdown.Bottom, $"tap at {tap.X}, {tap.Y}");
        Assert.Equal(!onHome && tapLeavesIt ? 1 : 0, modes.Backs);
        var closed = !tapLeavesIt || !onHome && backCloses;
        Assert.Equal(closed, undo is not null);
        Assert.Equal(closed, list.Panel is null);
        if (undo is not null)
        {
            Assert.Contains("a panel in the app's window at (40, 200) to (260, 300)", undo);
            Assert.Contains("A tap outside it at (", undo);
            Assert.Equal(tapLeavesIt, undo.Contains("with the panel still open, Back was sent", StringComparison.Ordinal));
            Assert.Null(service.SetupWindowProblem);
        }
        else
        {
            Assert.Contains("but the panel was still open afterwards (observation from the tree)", service.SetupWindowProblem);
        }
    }

    [Fact]
    public async Task NothingIsClosedWhenThePanelMappingOpenedHasAlreadyGone()
    {
        var list = new ScrollingList(items: 30);
        var service = list.Build();
        var before = service.Capture()!;
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(before, PackageName), "The list");
        var modes = new ModeRig();
        var map = new AndroidScreenMap(AndroidMapEnd.PanelOpened, "the list", [], []) { OpenedPanel = (Dropdown, Dropdown, "android.app.AlertDialog") };

        Assert.Null(await service.UndoSetupWindowAsync(graph, graph.Home, before, map, service.Recorded(modes), PackageName, () => { },
            TestContext.Current.CancellationToken));
        Assert.Equal(0, modes.Backs);
        Assert.Null(service.SetupWindowProblem);
    }

    [Theory]
    [InlineData("item")]
    [InlineData("class")]
    [InlineData("hidden")]
    public async Task APanelIsOpenOnlyWhileAVisibleNodeHasTheAreaAndClassItWasKnownBy(string unlike)
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30) { PanelHidden = unlike == "hidden" };
        var service = list.Build();
        var before = service.Capture()!;
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(before, PackageName), "The list");
        var taps = 0;
        service.ConfigureInvestigation((_, _, _, _) =>
        {
            taps++;
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
        }, () => new ModeRig(), _ => Task.CompletedTask, settleMotion: _ => Task.CompletedTask);
        var item = before.App.Items!.Nodes.First(node => node.Parent == 1).Bounds;
        if (unlike == "hidden")
        {
            list.OpenPanel(Dropdown);
        }
        // An item has the area but another class, or no node has the area, though the items have the class; or the panel's
        // node is there but not visible.
        var key = unlike switch { "item" => (item, "android.app.AlertDialog"), "class" => (Dropdown, (string?)null), _ => (Dropdown, "android.app.AlertDialog") };
        var map = new AndroidScreenMap(AndroidMapEnd.PanelOpened, "the list", [], []) { OpenedPanel = (Dropdown, key.Item1, key.Item2) };

        Assert.Null(await service.UndoSetupWindowAsync(graph, graph.Home, before, map, service.Recorded(new ModeRig()), PackageName, () => { }, token));
        Assert.Equal(0, taps);
        Assert.Null(service.SetupWindowProblem);
    }

    [Fact]
    public async Task WhenAnotherWindowIsInFrontAfterAPanelStopItIsTheWindowThatIsClosed()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30);
        var service = list.Build();
        var before = service.Capture()!;
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(before, PackageName), "The list");
        var taps = 0;
        service.ConfigureInvestigation((_, _, _, _) =>
        {
            taps++;
            list.ClosePopup();
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
        }, () => new ModeRig(), _ => Task.CompletedTask, settleMotion: _ => Task.CompletedTask);
        list.OpenPopup(new(40, 200, 260, 300));
        var map = new AndroidScreenMap(AndroidMapEnd.PanelOpened, "the list", [], []) { OpenedPanel = (Dropdown, Dropdown, "android.app.AlertDialog") };

        var undo = await service.UndoSetupWindowAsync(graph, graph.Home, before, map, service.Recorded(new ModeRig()), PackageName, () => { }, token);

        Assert.Equal(1, taps);
        Assert.Contains("a window titled \"Choices\"", undo);
    }

    [Fact]
    public async Task AppExplorationClosesAPanelMappingOpenedAndFinishesTheScreenPartly()
    {
        var token = TestContext.Current.CancellationToken;
        var list = OpensOnAShortStep();
        var service = list.Build();
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap && list.Panel is { } panel &&
                (point.X < panel.Left || point.X >= panel.Right || point.Y < panel.Top || point.Y >= panel.Bottom))
            {
                list.ClosePanel();
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
        }, () => modes, _ => Task.CompletedTask, settleMotion: _ => Task.CompletedTask);

        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (_, _) => Task.FromResult(new AndroidScreenDiscovery([], null, null)),
            (_, _, _) => Task.FromResult<AndroidProposalTreeReport?>(null), (_, _) => Task.FromResult(false), list.Rig.Marker, null, token));

        var visit = Assert.Single(report.Screens);
        Assert.NotNull(visit.Map);
        Assert.Equal(AndroidMapEnd.PanelOpened, visit.Map.End);
        Assert.True(visit.MappingStopped);
        Assert.Equal(visit.Map.Summary, visit.InputUnavailable);
        Assert.Null(list.Panel);
        Assert.Contains("a panel in the app's window", visit.Map.Undo);
        Assert.Contains("every control's value as before mapping", visit.Map.Summary);
    }
}
