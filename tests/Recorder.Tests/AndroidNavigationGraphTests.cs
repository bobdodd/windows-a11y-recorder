using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

public sealed class AndroidNavigationGraphTests
{
    private const string PackageName = "org.example.synthetic";
    private static readonly AndroidNodeBounds Display = new(0, 0, 1080, 2400);

    [Fact]
    public void TheSameShapeWithOtherWordsAndAnotherWindowNumberIsTheSameScreen()
    {
        var first = Window(1, "Fixture app", Display, Root(), Heading(1, "Item 1"), Button(2, "Open"));
        var second = Window(7, "Fixture app", Display, Root(), Heading(1, "Item 2"), Button(2, "Open") with { Enabled = false, Checked = "checked" });
        Assert.Equal(Signature(first).Key, Signature(second).Key);
        Assert.Equal("Item 1", AndroidScreenSignature.LabelOf(first));
        Assert.False(Signature(first).Partial);
    }

    [Fact]
    public void AnotherStructureOrTitleIsAnotherScreen()
    {
        var home = Signature(Window(1, "Fixture app", Display, Root(), Heading(1, "Start"), Button(2, "Open")));
        Assert.NotEqual(home.Key, Signature(Window(1, "Fixture app", Display, Root(), Heading(1, "Start"),
            Button(2, "Open"), Button(3, "More"))).Key);
        Assert.NotEqual(home.Key, Signature(Window(1, "Fixture app", Display, Root(), Heading(1, "Start"),
            Button(2, "Open") with { ViewId = PackageName + ":id/next" })).Key);
        Assert.NotEqual(home.Key, Signature(Window(1, "Fixture other", Display, Root(), Heading(1, "Start"), Button(2, "Open"))).Key);
    }

    [Fact]
    public void TheSameLayoutWithItemsAndroidHidesFromAccessibilityIsAnotherScreen()
    {
        // A modal panel hides the screen behind it from accessibility services, a reachable one does not: the same
        // nodes in the same places are another screen when Android reports their importance differently.
        var open = Button(2, "Open");
        var shown = Signature(Window(1, "Fixture app", Display, Root(), Heading(1, "Start"), open));
        var hidden = Signature(Window(1, "Fixture app", Display, Root(), Heading(1, "Start"),
            open with { ImportantForAccessibility = !open.ImportantForAccessibility }));
        Assert.NotEqual(shown.Key, hidden.Key);
    }

    [Fact]
    public void AListWithMoreItemsOfTheSameShapeIsTheSameScreen()
    {
        AndroidTreeNode[] Rows(int count) => [Root(), List(1), .. Enumerable.Range(0, count).Select(at => Button(2 + at, $"Row {at}", parent: 1))];
        Assert.Equal(Signature(Window(1, "Fixture app", Display, Rows(3))).Key, Signature(Window(1, "Fixture app", Display, Rows(8))).Key);
        // Outside a list, another item is another screen.
        Assert.NotEqual(Signature(Window(1, "Fixture app", Display, Root(), Button(1, "A"))).Key,
            Signature(Window(1, "Fixture app", Display, Root(), Button(1, "A"), Button(2, "B"))).Key);
    }

    [Fact]
    public void AWindowOverTheAppOrNarrowerThanTheDisplayIsADialog()
    {
        var app = Window(1, "Fixture app", Display, Root(), Button(1, "Open"));
        var dialog = Window(2, "Fixture dialog", new(0, 1600, 1080, 2400), Root(2), Button(1, "OK", window: 2)) with
        {
            Window = Window(2, "Fixture dialog", new(0, 1600, 1080, 2400)).Window with { Layer = 5 }
        };
        Assert.Equal(AndroidScreenKind.Dialog, AndroidScreenSignature.Of(dialog, PackageName, [app, dialog]).Kind);
        var inset = Window(3, "Fixture dialog", new(60, 900, 1020, 1500), Root(3));
        Assert.Equal(AndroidScreenKind.Dialog, AndroidScreenSignature.Of(inset, PackageName, [inset, Window(9, null, Display)]).Kind);
        Assert.Equal(AndroidScreenKind.Screen, AndroidScreenSignature.Of(app, PackageName, [app]).Kind);
    }

    [Fact]
    public void AScreenShowingAnotherSlideIsTheSameScreenOnceItsSlideShowAreaIsKnown()
    {
        var card = new AndroidNodeBounds(0, 300, 1080, 700);
        AndroidLiveWindowSnapshot Slide(bool button, bool extraOutside = false) => Window(1, "Fixture app", Display,
            [Root(), Heading(1, "Dynamic fixture"),
             Node(2, 0, "android.widget.FrameLayout") with { Bounds = card },
             Node(3, 2, "android.widget.TextView") with { Bounds = card, Text = button ? "Slide 2 of 4" : "" },
             .. button ? [Button(4, "See events", parent: 2) with { Bounds = new(400, 600, 680, 690) }] : Array.Empty<AndroidTreeNode>(),
             .. extraOutside ? [Button(5, "More") with { Bounds = new(0, 900, 1080, 990) }] : Array.Empty<AndroidTreeNode>()]);

        // The home screen was first seen on a slide with a button, and comes back on one without.
        var graph = new AndroidNavigationGraph(Signature(Slide(button: true)), "Dynamic fixture");
        Assert.NotEqual(Signature(Slide(button: true)).Key, Signature(Slide(button: false)).Key);
        Assert.Null(graph.Find(Signature(Slide(button: false))));

        graph.Moving(graph.Home, [card]);
        Assert.Same(graph.Home, graph.Find(Signature(Slide(button: false))));
        var (back, found) = graph.Arrive(Signature(Slide(button: false)), "Dynamic fixture");
        Assert.Same(graph.Home, back);
        Assert.False(found);
        Assert.True(graph.Home.MatchedWithoutMoving);
        Assert.Contains(graph.Describe(), line => line.Contains("matched with the nodes inside those areas left out (inference)"));

        // A change outside the slide show's area is still another screen.
        Assert.Null(graph.Find(Signature(Slide(button: false, extraOutside: true))));
        // So is a dialog with the same shape.
        var steady = Signature(Slide(button: false));
        var dialog = new AndroidScreenSignature(PackageName, AndroidScreenKind.Dialog, steady.WindowType, steady.WindowTitle,
            steady.Shape, Partial: false) { Nodes = steady.Nodes };
        Assert.Null(graph.Find(dialog));
    }

    /// <summary>
    /// A pager keeps its visible page's text node in one place while the picture round it moves, and keeps its other
    /// pages next to it in the tree off the screen, marked not visible, each with what it holds. The text node's area
    /// and the picture region beside it do not hold the pager's hidden pages, but the pager holds nodes inside them and
    /// nodes Android reports as not visible, and nothing visible outside them, so it is left out whole, as it is when the
    /// area of the one moving thing holds the whole pager. A change outside the pager is still another screen.
    /// </summary>
    [Fact]
    public void AScreenOnAnotherPagerPageIsTheSameScreenWithThePagersPartsOrItsWholeMovingArea()
    {
        var pager = new AndroidNodeBounds(39, 1219, 1041, 1487);
        var text = new AndroidNodeBounds(39, 1248, 1041, 1307);
        AndroidNodeBounds Shift(AndroidNodeBounds box, int by) => new(box.Left + by * 1002, box.Top, box.Right + by * 1002, box.Bottom);
        AndroidLiveWindowSnapshot Page(int shown) => Window(1, "Fixture app", Display,
            [Root(), Heading(1, "Dynamic fixture"),
             Node(2, 0, "android.widget.FrameLayout") with { Bounds = pager },
             .. Enumerable.Range(1, 3).Where(page => Math.Abs(page - shown) <= 1).SelectMany(page => new[]
             {
                 Node(10 + page, 2, "android.widget.LinearLayout") with { Bounds = Shift(pager, page - shown), VisibleToUser = page == shown },
                 Node(20 + page, 10 + page, "android.widget.TextView") with
                 {
                     Bounds = Shift(text, page - shown), Text = $"Offer {page} of 3", VisibleToUser = page == shown
                 }
             }),
             Button(30, "See events", parent: 12) with { Bounds = Shift(new(401, 1370, 678, 1487), 2 - shown), VisibleToUser = shown == 2 }]);

        var parts = new AndroidNavigationGraph(Signature(Page(1)), "Dynamic fixture");
        parts.Moving(parts.Home, [text, new(0, 1352, 1080, 1502)]);
        Assert.Same(parts.Home, parts.Find(Signature(Page(2))));
        Assert.Same(parts.Home, parts.Find(Signature(Page(3))));
        var more = Page(2);
        Assert.Null(parts.Find(Signature(more with
        {
            Items = more.Items! with { Nodes = [.. more.Items.Nodes, Button(40, "More") with { Bounds = new(0, 1700, 1080, 1790) }] }
        })));

        var whole = new AndroidNavigationGraph(Signature(Page(1)), "Dynamic fixture");
        whole.Moving(whole.Home, [new(0, 1202, 1080, 1502)]);
        Assert.Same(whole.Home, whole.Find(Signature(Page(2))));
        Assert.Same(whole.Home, whole.Find(Signature(Page(3))));
    }

    [Fact]
    public void AnIncompleteTreeIsMarkedPartial()
    {
        var window = Window(1, "Fixture app", Display, Root());
        Assert.True(Signature(window with { Items = window.Items! with { Truncated = true } }).Partial);
        Assert.True(Signature(window with { Items = null }).Partial);
    }

    [Fact]
    public void ArrivingAtAKnownScreenFindsItsNodeAndActionsThatStayAreLoops()
    {
        var (graph, home, next, _) = Explored();
        var (again, found) = graph.Arrive(Sig("next"), "Next screen again");
        Assert.False(found);
        Assert.Same(next, again);
        var loop = graph.Record(home, "Count taps", AndroidNavigationMethod.Touch, home);
        Assert.True(loop.StaysOnScreen);
        Assert.Same(loop, graph.Record(home, "Count taps", AndroidNavigationMethod.Touch, home));
        Assert.Equal(2, loop.Times);
        Assert.Null(home.FoundBy);
    }

    [Fact]
    public void ExplorationIsBreadthFirstAndRoutesBackDownBeforeGoingForward()
    {
        var (graph, home, next, dialog) = Explored();
        graph.Finish(home);
        // On home, the nearest unfinished screen is the first found.
        var route = graph.NextRoute([home])!;
        Assert.Same(next, route.Target);
        Assert.Equal([(AndroidNavigationMethod.Touch, "Open next screen")], route.Steps.Select(step => (step.Method, step.Action)));

        graph.Finish(next);
        var (deeper, _) = graph.Arrive(Sig("deeper"), "Third screen");
        graph.Record(next, "Open third screen", AndroidNavigationMethod.Touch, deeper);
        // From the next screen, Back to home is one step, then the dialog's action; the third screen is one step ahead.
        route = graph.NextRoute([home, next])!;
        Assert.Same(deeper, route.Target);
        graph.Finish(deeper);
        route = graph.NextRoute([home, next, deeper])!;
        Assert.Same(dialog, route.Target);
        Assert.Equal([AndroidNavigationMethod.Back, AndroidNavigationMethod.Back, AndroidNavigationMethod.Touch],
            route.Steps.Select(step => step.Method));
        Assert.Equal([next, home, dialog], route.Steps.Select(step => step.Expected));

        graph.Finish(dialog);
        Assert.Null(graph.NextRoute([home, dialog]));
    }

    [Fact]
    public void RoutesNeverSendBackFromHomeAndMustStartThere()
    {
        var (graph, home, next, _) = Explored();
        graph.Finish(home);
        Assert.DoesNotContain(graph.NextRoute([home])!.Steps, step => step.Method == AndroidNavigationMethod.Back);
        Assert.Throws<ArgumentException>(() => graph.NextRoute([next]));
    }

    [Fact]
    public void ABackThatArrivesElsewhereIsItsOwnEdgeAndIsDescribed()
    {
        var (graph, home, next, dialog) = Explored();
        var edge = graph.Record(next, "Back", AndroidNavigationMethod.Back, dialog, expected: home);
        Assert.True(edge.Unexpected);
        Assert.Null(dialog.FoundBy!.Expected);
        Assert.Contains("Back on Screen 2 went to Dialog 3, not Screen 1 as expected.", graph.Describe());
        Assert.False(graph.Record(next, "Back", AndroidNavigationMethod.Back, home, expected: home).Unexpected);
    }

    [Fact]
    public void ABackThatLeavesThePhoneWhereItWasSentSaysSoAndNotThatItWentThere()
    {
        var (graph, home, next, _) = Explored();
        Assert.True(graph.Record(next, "Back", AndroidNavigationMethod.Back, next, expected: home).Unexpected);
        Assert.Contains("Back on Screen 2 left the phone on it, not on Screen 1 as expected: the placement found Screen 2 still shown " +
            "after Back (inference from the placement).", graph.Describe());
        Assert.DoesNotContain(graph.Describe(), line => line.Contains("went to Screen 2", StringComparison.Ordinal));
    }

    [Fact]
    public void ABackThatOpensANewDialogIsHowItWasFoundAndRoutesTakeItAgain()
    {
        var (graph, home, next, _) = Explored();
        var (ask, found) = graph.Arrive(Sig("ask", AndroidScreenKind.Dialog), "Leave this screen?");
        Assert.True(found);
        graph.Record(next, "Back", AndroidNavigationMethod.Back, ask, expected: home);
        Assert.Same(next, ask.FoundBy!.From);
        Assert.Equal(AndroidNavigationMethod.Back, ask.FoundBy.Method);
        graph.Finish(home);
        graph.Finish(next);
        graph.Finish(graph.Screens.Single(screen => screen.Label == "Leave?"));
        // From home the route goes forward to the screen, then takes the same Back there.
        var route = graph.NextRoute([home])!;
        Assert.Same(ask, route.Target);
        Assert.Equal([(AndroidNavigationMethod.Touch, "Open next screen"), (AndroidNavigationMethod.Back, "Back")],
            route.Steps.Select(step => (step.Method, step.Action)));
        Assert.Equal([next, ask], route.Steps.Select(step => step.Expected));
        Assert.Contains(graph.Describe(), line => line.StartsWith("Dialog 4, Leave this screen?: first reached with Back on Screen 2, " +
            "which opened it, not Screen 1 as expected;", StringComparison.Ordinal));
        Assert.Contains("Screen 1 > Screen 2 > Dialog 4: a dialog opened from Screen 2 by Back.", graph.Hierarchy());
    }

    [Fact]
    public void ABackOnHomeOrIntoAnotherAppOrToAKnownScreenIsNotHowAScreenWasFound()
    {
        var (graph, home, next, _) = Explored();
        var (outside, _) = graph.Arrive(Sig("outside") with { PackageName = "org.example.other", Kind = AndroidScreenKind.OutsideApp }, "Other");
        graph.Record(next, "Back", AndroidNavigationMethod.Back, outside, expected: home);
        Assert.Null(outside.FoundBy);
        var (third, _) = graph.Arrive(Sig("third"), "Third screen");
        graph.Record(home, "Back", AndroidNavigationMethod.Back, third, expected: home);
        Assert.Null(third.FoundBy);
        var (fourth, _) = graph.Arrive(Sig("fourth"), "Fourth screen");
        graph.Record(next, "Back", AndroidNavigationMethod.Back, fourth, expected: fourth);
        Assert.Null(fourth.FoundBy);
    }

    [Fact]
    public void AReturnWhereBackWentElsewhereUsesAControlKnownToReachTheScreenBelow()
    {
        var (graph, home, next, dialog) = Explored();
        var (ask, _) = graph.Arrive(Sig("ask", AndroidScreenKind.Dialog), "Leave this screen?");
        graph.Record(next, "Back", AndroidNavigationMethod.Back, ask, expected: home);
        graph.Finish(home);
        graph.Finish(next);
        graph.Finish(ask);
        // Without a known control, Back is known not to return, so no route is planned off the screen: it has no
        // known way off, and the tester is asked instead.
        Assert.Null(graph.NextRoute([home, next], out var noWayOff));
        Assert.Same(next, noWayOff);
        Assert.True(graph.BackLeadsElsewhere(next, home));
        Assert.False(graph.BackLeadsElsewhere(next, ask));
        var up = new AndroidNavigationControl("Up", new(0, 0, 100, 100));
        graph.Record(next, "Up", AndroidNavigationMethod.Touch, home, control: up);
        var route = graph.NextRoute([home, next])!;
        Assert.Same(dialog, route.Target);
        Assert.Equal([(AndroidNavigationMethod.Touch, "Up"), (AndroidNavigationMethod.Touch, "Show dialog")],
            route.Steps.Select(step => (step.Method, step.Action)));
        Assert.Same(up, route.Steps[0].Control);
        Assert.Same(home, route.Steps[0].Expected);
    }

    [Fact]
    public void AScreenWhoseBackWentElsewhereIsLeftByAKnownTapToAScreenFurtherDownAndTheRouteGoesOnFromThere()
    {
        var (graph, home, menu, prompt, other) = Prompted();
        // Without a known tap off the prompt, Back is known not to leave it, so no route is planned off it.
        Assert.Null(graph.NextRoute([home, menu, prompt], out var noWayOff));
        Assert.Same(prompt, noWayOff);
        var close = new AndroidNavigationControl("Close", new(0, 0, 100, 100));
        graph.Record(prompt, "Close", AndroidNavigationMethod.Touch, home, control: close);
        var route = graph.NextRoute([home, menu, prompt])!;
        Assert.Same(other, route.Target);
        Assert.Equal([(AndroidNavigationMethod.Touch, "Close"), (AndroidNavigationMethod.Touch, "Open menu"),
            (AndroidNavigationMethod.Touch, "Open other")], route.Steps.Select(step => (step.Method, step.Action)));
        Assert.Equal([home, menu, other], route.Steps.Select(step => step.Expected));
        Assert.Same(close, route.Steps[0].Control);
    }

    [Fact]
    public void AKnownTapOffAScreenNotFoundThereAgainTwiceIsNoLongerTakenAndNothingIsPlannedOffTheScreen()
    {
        var (graph, home, menu, prompt, other) = Prompted();
        var close = new AndroidNavigationControl("Close", new(0, 0, 100, 100));
        graph.Record(prompt, "Close", AndroidNavigationMethod.Touch, home, control: close);
        // Not found once, on any route, the tap is still taken: the screen may not have settled.
        Assert.Equal(1, graph.NotFound(prompt, close));
        Assert.False(graph.Lost(prompt, close));
        Assert.Same(close, graph.NextRoute([home, menu, prompt])!.Steps[0].Control);
        // A tap on another screen with the same control is counted apart.
        Assert.Equal(1, graph.NotFound(menu, close));
        Assert.Equal(2, graph.NotFound(prompt, close));
        Assert.True(graph.Lost(prompt, close));
        Assert.False(graph.Lost(menu, close));
        // With the tap lost and Back known not to leave the prompt, nothing is planned off it: it has no known way off.
        Assert.Null(graph.NextRoute([home, menu, prompt], out var noWayOff));
        Assert.Same(prompt, noWayOff);
    }

    [Fact]
    public void AScreenWithNoKnownWayOffStillHasTheScreensItOpensRoutedTo()
    {
        var (graph, home, menu, prompt, _) = Prompted();
        var more = new AndroidNavigationControl("More", new(0, 0, 100, 100));
        var (detail, _) = graph.Arrive(Sig("detail"), "Detail");
        graph.Record(prompt, "More", AndroidNavigationMethod.Touch, detail, control: more);
        // The prompt opens a screen not yet investigated: the route goes on from it, with nothing planned off it.
        var route = graph.NextRoute([home, menu, prompt], out var noWayOff)!;
        Assert.Same(detail, route.Target);
        Assert.Equal([(AndroidNavigationMethod.Touch, "More")], route.Steps.Select(step => (step.Method, step.Action)));
        Assert.Same(more, route.Steps[0].Control);
        Assert.Null(noWayOff);
        // Once it is investigated, the screen left past the prompt has no known way to it.
        graph.Finish(detail);
        Assert.Null(graph.NextRoute([home, menu, prompt], out noWayOff));
        Assert.Same(prompt, noWayOff);
    }

    [Fact]
    public void ABackThatFoundAScreenButHasSinceGoneElsewhereIsNotPlannedToReachIt()
    {
        var (graph, home, next, dialog) = Explored();
        var (ask, _) = graph.Arrive(Sig("ask", AndroidScreenKind.Dialog), "Leave this screen?");
        graph.Record(next, "Back", AndroidNavigationMethod.Back, ask, expected: home);
        Assert.Same(next, ask.FoundBy!.From);
        // Back on the screen later returned to home: it is not known to open the dialog again, so no route plans it.
        graph.Record(next, "Back", AndroidNavigationMethod.Back, home, expected: home);
        graph.Finish(home);
        graph.Finish(next);
        graph.Finish(dialog);
        Assert.Null(graph.NextRoute([home], out var noWayOff));
        // Home has a way off, so no screen of the stack is left with none; the dialog is simply not reachable.
        Assert.Null(noWayOff);
    }

    [Fact]
    public void ARouteTakesOnlyBackNotKnownToGoElsewhereAndTapsOnControlsTappedOnTheScreenItIsOn()
    {
        // The rule for every route planned: no Back on a screen whose Back went somewhere other than the step expects,
        // and every tap is on a control the recorder tapped on that same screen, so never one hidden or on another screen.
        var (graph, home, menu, prompt, other) = Prompted();
        var hidden = new AndroidNavigationControl("Behind the prompt", new(0, 500, 100, 600));
        graph.Record(menu, "Behind the prompt", AndroidNavigationMethod.Touch, other, control: hidden);
        var stacks = new AndroidScreenNode[][] { [home], [home, menu], [home, menu, prompt] };
        // Before a way off the prompt is known, and after its close control was tapped there.
        Every();
        var close = new AndroidNavigationControl("Close", new(900, 100, 1000, 200));
        graph.Record(prompt, "Close", AndroidNavigationMethod.Touch, menu, control: close);
        Every();
        // From the prompt the route leaves by Close, the tap known there, not by Back.
        Assert.Same(close, graph.NextRoute([home, menu, prompt])!.Steps[0].Control);

        void Every()
        {
            foreach (var stack in stacks)
            {
                if (graph.NextRoute(stack) is not { } route)
                {
                    continue;
                }
                var on = stack[^1];
                foreach (var step in route.Steps)
                {
                    if (step.Method == AndroidNavigationMethod.Back)
                    {
                        Assert.False(graph.BackLeadsElsewhere(on, step.Expected));
                    }
                    else if (step.Control is { } control)
                    {
                        Assert.Contains(graph.Edges, edge => ReferenceEquals(edge.From, on) && ReferenceEquals(edge.Control, control) &&
                            ReferenceEquals(edge.To, step.Expected));
                        Assert.False(graph.Lost(on, control));
                    }
                    on = step.Expected;
                }
            }
        }
    }

    [Fact]
    public void AControlOnTheWayToScreensNotFoundAgainGivesUpEveryScreenReachedThroughItAndNoOther()
    {
        var graph = new AndroidNavigationGraph(Sig("home"), "Start");
        var home = graph.Home;
        var open = new AndroidNavigationControl("Open menu", new(0, 0, 100, 100));
        var other = new AndroidNavigationControl("Open other", new(0, 100, 100, 200));
        var (menu, _) = graph.Arrive(Sig("menu"), "Menu");
        graph.Record(home, "Open menu", AndroidNavigationMethod.Touch, menu, control: open);
        var (first, _) = graph.Arrive(Sig("first"), "First page");
        graph.Record(menu, "Open first", AndroidNavigationMethod.Touch, first, control: open);
        var (second, _) = graph.Arrive(Sig("second"), "Second page");
        graph.Record(first, "Open second", AndroidNavigationMethod.Touch, second, control: other);
        var (apart, _) = graph.Arrive(Sig("apart"), "Apart");
        graph.Record(home, "Open other", AndroidNavigationMethod.Touch, apart, control: other);
        // The same control on another screen, reached another way, is not the one that was not found.
        var (beyond, _) = graph.Arrive(Sig("beyond"), "Beyond");
        graph.Record(apart, "Open beyond", AndroidNavigationMethod.Touch, beyond, control: open);
        graph.Finish(home);
        graph.GiveUpThrough(home, open, "the control was not found again");
        Assert.All(new[] { menu, first, second }, screen =>
        {
            Assert.Equal(AndroidScreenProgress.NotExplored, screen.Progress);
            Assert.Equal("the control was not found again", screen.Note);
        });
        // A screen reached by another control from the same screen is still to be explored, as is one reached by the same
        // control on another screen.
        Assert.Equal(AndroidScreenProgress.NotInvestigated, apart.Progress);
        Assert.Equal(AndroidScreenProgress.NotInvestigated, beyond.Progress);
        Assert.Same(apart, graph.NextRoute([home])!.Target);
    }

    [Fact]
    public void ATapOffAScreenWhoseBackWentElsewhereGoesToTheNearestScreenDownTheStackItIsKnownToReach()
    {
        var graph = new AndroidNavigationGraph(Sig("home"), "Start");
        var home = graph.Home;
        var (middle, _) = graph.Arrive(Sig("middle"), "Middle screen");
        graph.Record(home, "Open middle", AndroidNavigationMethod.Touch, middle);
        var (menu, _) = graph.Arrive(Sig("menu"), "Menu");
        graph.Record(middle, "Open menu", AndroidNavigationMethod.Touch, menu);
        var (prompt, _) = graph.Arrive(Sig("prompt", AndroidScreenKind.Dialog), "Prompt");
        graph.Record(menu, "Open prompt", AndroidNavigationMethod.Touch, prompt);
        var (other, _) = graph.Arrive(Sig("other"), "Other screen");
        graph.Record(middle, "Open other", AndroidNavigationMethod.Touch, other);
        graph.Record(prompt, "Back", AndroidNavigationMethod.Back, prompt, expected: menu);
        graph.Record(prompt, "Close", AndroidNavigationMethod.Touch, home, control: new("Close", new(0, 0, 100, 100)));
        graph.Record(prompt, "Done", AndroidNavigationMethod.Touch, middle, control: new("Done", new(0, 100, 100, 200)));
        foreach (var screen in new[] { home, middle, menu, prompt })
        {
            graph.Finish(screen);
        }
        // The prompt has taps known to reach home and the middle screen, from which the screen not yet investigated was
        // found: the route takes the tap to the middle screen, nearer down the stack than home, and goes on from there.
        var route = graph.NextRoute([home, middle, menu, prompt])!;
        Assert.Same(other, route.Target);
        Assert.Equal(["Done", "Open other"], route.Steps.Select(step => step.Action));
        Assert.Equal([middle, other], route.Steps.Select(step => step.Expected));
    }

    /// <summary>
    /// A menu opened over home, a page opened from the menu, and another screen from the menu not yet investigated. Back
    /// on the page goes to home, not to the menu, as on pages an app opens from its menu.
    /// </summary>
    private static (AndroidNavigationGraph, AndroidScreenNode Home, AndroidScreenNode Middle, AndroidScreenNode Menu,
        AndroidScreenNode Page, AndroidScreenNode Other) Paged()
    {
        var graph = new AndroidNavigationGraph(Sig("home"), "Start");
        var home = graph.Home;
        var (middle, _) = graph.Arrive(Sig("middle"), "Middle screen");
        graph.Record(home, "Open middle", AndroidNavigationMethod.Touch, middle);
        var (menu, _) = graph.Arrive(Sig("menu"), "Menu");
        graph.Record(middle, "Open menu", AndroidNavigationMethod.Touch, menu);
        var (page, _) = graph.Arrive(Sig("page"), "Page");
        graph.Record(menu, "Open page", AndroidNavigationMethod.Touch, page);
        var (other, _) = graph.Arrive(Sig("other"), "Other screen");
        graph.Record(menu, "Open other", AndroidNavigationMethod.Touch, other);
        foreach (var screen in new[] { home, middle, menu, page })
        {
            graph.Finish(screen);
        }
        return (graph, home, middle, menu, page, other);
    }

    [Fact]
    public void AScreenWhoseBackWentToAScreenFurtherDownIsLeftByBackAndTheRouteGoesOnFromThere()
    {
        var (graph, home, middle, menu, page, other) = Paged();
        graph.Record(page, "Back", AndroidNavigationMethod.Back, home, expected: menu);
        var route = graph.NextRoute([home, middle, menu, page])!;
        Assert.Same(other, route.Target);
        Assert.Equal([(AndroidNavigationMethod.Back, "Back"), (AndroidNavigationMethod.Touch, "Open middle"),
            (AndroidNavigationMethod.Touch, "Open menu"), (AndroidNavigationMethod.Touch, "Open other")],
            route.Steps.Select(step => (step.Method, step.Action)));
        Assert.Equal([home, middle, menu, other], route.Steps.Select(step => step.Expected));
        // Back to the screen it expects is one the route follows: every Back there went to it.
        Assert.False(graph.BackLeadsElsewhere(page, route.Steps[0].Expected));

        // The nearest screen down is taken: Back to the middle screen, though a tap reaches home.
        (graph, home, middle, menu, page, other) = Paged();
        graph.Record(page, "Back", AndroidNavigationMethod.Back, middle, expected: menu);
        graph.Record(page, "Close", AndroidNavigationMethod.Touch, home, control: new("Close", new(0, 0, 100, 100)));
        route = graph.NextRoute([home, middle, menu, page])!;
        Assert.Equal([(AndroidNavigationMethod.Back, "Back"), (AndroidNavigationMethod.Touch, "Open menu"),
            (AndroidNavigationMethod.Touch, "Open other")], route.Steps.Select(step => (step.Method, step.Action)));
        Assert.Equal([middle, menu, other], route.Steps.Select(step => step.Expected));

        // At the same screen, a tap known to reach it is taken before Back.
        (graph, home, middle, menu, page, other) = Paged();
        graph.Record(page, "Back", AndroidNavigationMethod.Back, home, expected: menu);
        var close = new AndroidNavigationControl("Close", new(0, 0, 100, 100));
        graph.Record(page, "Close", AndroidNavigationMethod.Touch, home, control: close);
        route = graph.NextRoute([home, middle, menu, page])!;
        Assert.Equal((AndroidNavigationMethod.Touch, "Close"), (route.Steps[0].Method, route.Steps[0].Action));
        Assert.Same(close, route.Steps[0].Control);
        Assert.Same(home, route.Steps[0].Expected);
    }

    [Fact]
    public void BackThatWentToMoreThanOneScreenOrStayedIsNotTakenToAScreenFurtherDown()
    {
        // Back went to home once and to the middle screen once: neither is where it goes, and it is known not to return
        // to the menu, so no step is planned off the page: it has no known way off.
        var (graph, home, middle, menu, page, _) = Paged();
        graph.Record(page, "Back", AndroidNavigationMethod.Back, home, expected: menu);
        graph.Record(page, "Back", AndroidNavigationMethod.Back, middle, expected: menu);
        Assert.Null(graph.NextRoute([home, middle, menu, page], out var noWayOff));
        Assert.Same(page, noWayOff);
        Assert.True(graph.BackLeadsElsewhere(page, menu));

        // Back that left the page in front goes to no screen down the stack, and is not planned either.
        (graph, home, middle, menu, page, _) = Paged();
        graph.Record(page, "Back", AndroidNavigationMethod.Back, page, expected: menu);
        Assert.Null(graph.NextRoute([home, middle, menu, page], out noWayOff));
        Assert.Same(page, noWayOff);

        // Back that went where the stack expects is the usual return.
        (graph, home, middle, menu, page, _) = Paged();
        graph.Record(page, "Back", AndroidNavigationMethod.Back, menu, expected: menu);
        var step = graph.NextRoute([home, middle, menu, page])!.Steps[0];
        Assert.Equal((AndroidNavigationMethod.Back, menu), (step.Method, step.Expected));
        Assert.False(graph.BackLeadsElsewhere(page, menu));
    }

    [Fact]
    public void ATapToAScreenFurtherDownThanTheRouteNeedsIsFollowedByTheUsualReturnsFromThere()
    {
        var graph = new AndroidNavigationGraph(Sig("home"), "Start");
        var home = graph.Home;
        var (middle, _) = graph.Arrive(Sig("middle"), "Middle screen");
        graph.Record(home, "Open middle", AndroidNavigationMethod.Touch, middle);
        var (deeper, _) = graph.Arrive(Sig("deeper"), "Deeper screen");
        graph.Record(middle, "Open deeper", AndroidNavigationMethod.Touch, deeper);
        var (prompt, _) = graph.Arrive(Sig("prompt", AndroidScreenKind.Dialog), "Prompt");
        graph.Record(deeper, "Open prompt", AndroidNavigationMethod.Touch, prompt);
        var (other, _) = graph.Arrive(Sig("other"), "Other screen");
        graph.Record(home, "Open other", AndroidNavigationMethod.Touch, other);
        graph.Record(prompt, "Back", AndroidNavigationMethod.Back, prompt, expected: deeper);
        graph.Record(prompt, "Done", AndroidNavigationMethod.Touch, middle, control: new("Done", new(0, 0, 100, 100)));
        foreach (var screen in new[] { home, middle, deeper, prompt })
        {
            graph.Finish(screen);
        }
        // The target is reached from home: the tap reaches the middle screen, and Back on it returns to home.
        var route = graph.NextRoute([home, middle, deeper, prompt])!;
        Assert.Same(other, route.Target);
        Assert.Equal([(AndroidNavigationMethod.Touch, "Done"), (AndroidNavigationMethod.Back, "Back"),
            (AndroidNavigationMethod.Touch, "Open other")], route.Steps.Select(step => (step.Method, step.Action)));
        Assert.Equal([middle, home, other], route.Steps.Select(step => step.Expected));
    }

    [Fact]
    public void AKnownTapToTheScreenDirectlyBelowIsTakenBeforeOneFurtherDown()
    {
        var (graph, home, menu, prompt, other) = Prompted();
        graph.Record(prompt, "Close", AndroidNavigationMethod.Touch, home, control: new("Close", new(0, 0, 100, 100)));
        graph.Record(prompt, "Cancel", AndroidNavigationMethod.Touch, menu, control: new("Cancel", new(0, 100, 100, 200)));
        var route = graph.NextRoute([home, menu, prompt])!;
        Assert.Same(other, route.Target);
        Assert.Equal(["Cancel", "Open other"], route.Steps.Select(step => step.Action));
        Assert.Equal([menu, other], route.Steps.Select(step => step.Expected));
    }

    [Fact]
    public void AScreenWhoseBackReturnedIsLeftByBackEvenWithAKnownTapFurtherDown()
    {
        var (graph, home, menu, prompt, other) = Prompted(backStays: false);
        graph.Record(prompt, "Close", AndroidNavigationMethod.Touch, home, control: new("Close", new(0, 0, 100, 100)));
        var route = graph.NextRoute([home, menu, prompt])!;
        Assert.Same(other, route.Target);
        Assert.Equal([(AndroidNavigationMethod.Back, "Back"), (AndroidNavigationMethod.Touch, "Open other")],
            route.Steps.Select(step => (step.Method, step.Action)));
        Assert.Equal([menu, other], route.Steps.Select(step => step.Expected));
    }

    [Fact]
    public void AScreenAndItsTabStatesAreOneScreenForPuttingBackContentMovedWhileTested()
    {
        // Content that moved while a tab state was tested is in the window and content its screen shares with each of its
        // states, so it is away on any of them; another screen, even one reached from it, is not the same screen.
        var graph = new AndroidNavigationGraph(Sig("home"), "Start");
        var home = graph.Home;
        var first = graph.State(home, Sig("first"), "First", "First");
        var second = graph.State(home, Sig("second"), "Second", "Second");
        var (other, _) = graph.Arrive(Sig("other"), "Other screen");
        var third = graph.State(other, Sig("third"), "Third", "Third");

        Assert.True(AndroidInteractionExploration.SameScreen(home, home));
        Assert.True(AndroidInteractionExploration.SameScreen(first, home));
        Assert.True(AndroidInteractionExploration.SameScreen(home, first));
        Assert.True(AndroidInteractionExploration.SameScreen(first, second));
        Assert.False(AndroidInteractionExploration.SameScreen(home, other));
        Assert.False(AndroidInteractionExploration.SameScreen(first, third));
        Assert.False(AndroidInteractionExploration.SameScreen(first, other));
    }

    [Fact]
    public void ATabStateHasItsScreensNumberIsNotCountedAndIsRoutedToByItsTabAndLeftByTheTabSelectedBefore()
    {
        var graph = new AndroidNavigationGraph(Sig("home"), "Start");
        var home = graph.Home;
        var (tabs, _) = graph.Arrive(Sig("tabs"), "Summary");
        graph.Record(home, "Open tabs", AndroidNavigationMethod.Touch, tabs);
        var state = graph.State(tabs, Sig("details"), "Details", "Details");
        var details = new AndroidNavigationControl("Details", new(100, 0, 200, 100));
        graph.Record(tabs, "Details", AndroidNavigationMethod.Touch, state, control: details);
        var summary = new AndroidNavigationControl("Summary", new(0, 0, 100, 100));
        graph.InWindow(state, tabs, new(AndroidScreenRelation.Tab, ["a tab became selected (observation from the trees)"])
        {
            ReturnControl = summary
        });
        var (other, _) = graph.Arrive(Sig("other"), "Other screen");
        graph.Record(tabs, "Open other", AndroidNavigationMethod.Touch, other);

        // The state takes its screen's number, and the next screen found the next number after the screens alone.
        Assert.Equal("Screen 2, tab \"Details\"", state.Name);
        Assert.Equal(2, state.Number);
        Assert.Equal("Screen 3", other.Name);
        Assert.Equal([state], graph.States);
        Assert.Same(tabs, AndroidNavigationGraph.Under(state));
        Assert.Null(AndroidNavigationGraph.Under(tabs));
        // The model names places, and the state is its screen's place.
        Assert.False(AndroidInteractionExploration.ToUnderstand(state));
        Assert.True(AndroidInteractionExploration.ToUnderstand(other));
        var described = graph.Describe();
        Assert.StartsWith("Found 3 screens and 0 dialogs in the app", described[0], StringComparison.Ordinal);
        Assert.Contains("One tab state was found", described[0], StringComparison.Ordinal);
        Assert.Contains("Of the tab states, 0 investigated, 0 partly investigated, 1 not yet investigated.", described[1], StringComparison.Ordinal);
        Assert.Contains(graph.Hierarchy(), line => line.StartsWith("Screen 1 > Screen 2 > Screen 2, tab \"Details\": a state of Screen 2",
            StringComparison.Ordinal));

        // Its route is its screen's route, then its tab; leaving it is a tap on the tab selected before, not Back.
        graph.Finish(home);
        graph.Finish(tabs);
        var to = graph.NextRoute([home, tabs])!;
        Assert.Same(state, to.Target);
        Assert.Equal(["Details"], to.Steps.Select(step => step.Action));
        Assert.Same(details, to.Steps[0].Control);
        graph.Finish(state);
        var away = graph.NextRoute([home, tabs, state])!;
        Assert.Same(other, away.Target);
        Assert.Equal(["Summary", "Open other"], away.Steps.Select(step => step.Action));
        Assert.Same(summary, away.Steps[0].Control);
    }

    [Fact]
    public void ATabWhoseBackWentElsewhereIsLeftByTheTabSelectedBeforeNotByATapFurtherDown()
    {
        var graph = new AndroidNavigationGraph(Sig("home"), "Start");
        var home = graph.Home;
        var (tabs, _) = graph.Arrive(Sig("tabs"), "Summary");
        graph.Record(home, "Open tabs", AndroidNavigationMethod.Touch, tabs);
        var (details, _) = graph.Arrive(Sig("details"), "Details");
        graph.Record(tabs, "Details", AndroidNavigationMethod.Touch, details);
        var summary = new AndroidNavigationControl("Summary", new(0, 0, 100, 100));
        graph.InWindow(details, tabs, new(AndroidScreenRelation.Tab, ["a tab became selected (observation from the trees)"])
        {
            ReturnControl = summary
        });
        var (other, _) = graph.Arrive(Sig("other"), "Other screen");
        graph.Record(tabs, "Open other", AndroidNavigationMethod.Touch, other);
        graph.Record(details, "Back", AndroidNavigationMethod.Back, home, expected: tabs);
        graph.Record(details, "Close", AndroidNavigationMethod.Touch, home, control: new("Close", new(0, 100, 100, 200)));
        foreach (var screen in new[] { home, tabs, details })
        {
            graph.Finish(screen);
        }
        var route = graph.NextRoute([home, tabs, details])!;
        Assert.Same(other, route.Target);
        Assert.Equal(["Summary", "Open other"], route.Steps.Select(step => step.Action));
        Assert.Same(summary, route.Steps[0].Control);
    }

    /// <summary>
    /// Home opens a menu, which opens a prompt and another screen; Back on the prompt left it in front, or, when it
    /// does not stay, returned to the menu. Home, the menu
    /// and the prompt are investigated, the other screen is not.
    /// </summary>
    private static (AndroidNavigationGraph, AndroidScreenNode Home, AndroidScreenNode Menu, AndroidScreenNode Prompt,
        AndroidScreenNode Other) Prompted(bool backStays = true)
    {
        var graph = new AndroidNavigationGraph(Sig("home"), "Start");
        var home = graph.Home;
        var (menu, _) = graph.Arrive(Sig("menu"), "Menu");
        graph.Record(home, "Open menu", AndroidNavigationMethod.Touch, menu);
        var (prompt, _) = graph.Arrive(Sig("prompt", AndroidScreenKind.Dialog), "Prompt");
        graph.Record(menu, "Open prompt", AndroidNavigationMethod.Touch, prompt);
        var (other, _) = graph.Arrive(Sig("other"), "Other screen");
        graph.Record(menu, "Open other", AndroidNavigationMethod.Touch, other);
        graph.Record(prompt, "Back", AndroidNavigationMethod.Back, backStays ? prompt : menu, expected: menu);
        graph.Finish(home);
        graph.Finish(menu);
        graph.Finish(prompt);
        return (graph, home, menu, prompt, other);
    }

    [Fact]
    public void ReachIsPerInputMethodAndUntriedIsNotTested()
    {
        var (graph, home, next, dialog) = Explored();
        graph.Record(home, "Open next screen", AndroidNavigationMethod.Keyboard, next);
        graph.Record(home, "Show dialog", AndroidNavigationMethod.TalkBack, home);
        Assert.Equal(AndroidMethodReach.Reached, graph.Reach(next, AndroidNavigationMethod.Keyboard));
        Assert.Equal(AndroidMethodReach.NotTested, graph.Reach(next, AndroidNavigationMethod.TalkBack));
        Assert.Equal(AndroidMethodReach.NotReached, graph.Reach(dialog, AndroidNavigationMethod.TalkBack));
        Assert.Equal(AndroidMethodReach.NotTested, graph.Reach(dialog, AndroidNavigationMethod.Keyboard));
        Assert.Throws<ArgumentException>(() => graph.Reach(dialog, AndroidNavigationMethod.Back));
        Assert.Contains("Dialog 3, Leave?: first reached from Screen 1 by Show dialog (direct touch); not yet investigated. " +
            "direct touch: reached; TalkBack: not reached; keyboard: not tested.", graph.Describe());
    }

    [Fact]
    public void AnotherAppIsANodeThatIsNeverExploredAndIsNamedOnlyInTheDescription()
    {
        var (graph, home, _, _) = Explored();
        var (outside, _) = graph.Arrive(AndroidScreenSignature.Outside("org.example.elsewhere"), "Other app");
        graph.Record(home, "Open settings", AndroidNavigationMethod.Touch, outside);
        graph.Record(outside, "Launcher entry", AndroidNavigationMethod.Launcher, home);
        Assert.Equal(AndroidScreenProgress.NotExplored, outside.Progress);
        graph.Finish(home);
        Assert.NotSame(outside, graph.NextRoute([home])!.Target);
        var lines = graph.Describe();
        Assert.StartsWith("Found 2 screens and 1 dialog in the app, starting from Screen 1, Start, taken as home, and 1 other app", lines[0]);
        Assert.Contains("Other app 4: org.example.elsewhere, first reached from Screen 1 by Open settings (direct touch); not explored.", lines);
        Assert.Equal("Screen 1, Start: home; investigated. Leads to Screen 2, Dialog 3, Other app 4.", lines[2]);
    }

    [Fact]
    public void PendingTapsMakeAPartlyInvestigatedScreenARouteTargetUntilSentAndGivingUpEndsIt()
    {
        var (graph, home, next, dialog) = Explored();
        var control = new AndroidNavigationControl("Open next screen", new(0, 0, 10, 10)) { Text = "Open next screen" };
        graph.Record(home, "Open next screen", AndroidNavigationMethod.Touch, next, control: control);
        Assert.Null(graph.Record(next, "Back", AndroidNavigationMethod.Back, home, expected: home).Control);
        graph.Finish(home);
        graph.Finish(next, pending: [1, 2]);
        Assert.Equal(AndroidScreenProgress.PartlyInvestigated, next.Progress);
        graph.GiveUp(dialog, "the route to it went elsewhere 2 times");
        Assert.Equal(AndroidScreenProgress.NotExplored, dialog.Progress);
        var route = graph.NextRoute([home])!;
        Assert.Same(next, route.Target);
        Assert.Equal([1, 2], next.Pending.Order());
        graph.Finish(next);
        Assert.Equal((AndroidScreenProgress.Investigated, 2), (next.Progress, next.Visits));
        Assert.Null(graph.NextRoute([home]));
        var lines = graph.Describe();
        Assert.Contains("2 investigated, 0 partly investigated, 0 not yet investigated, 1 not explored.", lines);
        Assert.Contains(lines, line => line.StartsWith("Dialog 3, Leave?: first reached from Screen 1 by Show dialog (direct touch); " +
            "not explored (the route to it went elsewhere 2 times).", StringComparison.Ordinal));
    }

    [Fact]
    public void EverySlideIsAChildOfItsScreenNeverARouteTargetAndAScreenItOpensIsReachedByShowingTheSlide()
    {
        var (graph, home, next, dialog) = Explored();
        var area = new AndroidNodeBounds(0, 300, 1080, 700);
        var first = graph.Slide(home, 1, area, 1, null);
        var second = graph.Slide(home, 1, area, 2, null);
        Assert.Same(second, graph.Slide(home, 1, area, 2, null));
        Assert.Equal(AndroidScreenRelation.Slide, second.Relation);
        Assert.Same(home, second.Parent);
        Assert.Same(home, AndroidNavigationGraph.Shown(second));
        Assert.Equal("Screen 1, slide show 1, slide 2", second.Name);
        // Slides share their screen's signature but are not screens: a read of the screen finds the screen.
        Assert.Same(home, graph.Find(home.Signature));
        Assert.DoesNotContain(second, graph.Screens);
        Assert.Equal([first, second], graph.Slides);

        // A tap on slide 2 opened a screen; the route there shows slide 2 first, and back leaves it with no input.
        graph.Finish(home);
        graph.Finish(next);
        graph.Finish(dialog);
        graph.Finish(first);
        graph.Finish(second);
        var (offer, _) = graph.Arrive(Sig("offer"), "Offer");
        graph.Record(second, "See events", AndroidNavigationMethod.Touch, offer,
            control: new("See events", new(400, 600, 680, 690)));
        Assert.Equal([home, second, offer], graph.PathTo(offer));
        var route = graph.NextRoute([home, next])!;
        Assert.Same(offer, route.Target);
        Assert.Equal([(AndroidNavigationMethod.Back, (AndroidScreenNode?)null), (AndroidNavigationMethod.Touch, second),
            (AndroidNavigationMethod.Touch, null)], route.Steps.Select(step => (step.Method, step.Slide)));
        Assert.Equal([home, second, offer], route.Steps.Select(step => step.Expected));
        graph.Finish(offer);
        Assert.Null(graph.NextRoute([home, second, offer]));
        Assert.Null(graph.NextRoute([home, second]));

        Assert.Equal(AndroidMethodReach.Reached, graph.Reach(offer, AndroidNavigationMethod.Touch));
        var lines = graph.Describe();
        Assert.Contains(lines, line => line.StartsWith("Screen 1, slide show 1, slide 2: a slide of Screen 1's slide show 1, shown in its " +
            "area and investigated as a child of Screen 1; investigated.", StringComparison.Ordinal) && line.EndsWith(" Leads to Screen 4.", StringComparison.Ordinal));
        Assert.StartsWith("Found 3 screens and 1 dialog in the app", lines[0], StringComparison.Ordinal);
        var hierarchy = graph.Hierarchy();
        Assert.Contains("Screen 1 > slide show 1, slide 2: a slide of Screen 1's slide show, in its area; every slide is a child of the " +
            "screen it is shown on (inference from the picture).", hierarchy);
        Assert.Contains(hierarchy, line => line.StartsWith("Screen 1 > Screen 1, slide show 1, slide 2 > Screen 4: a child of " +
            "Screen 1, slide show 1, slide 2", StringComparison.Ordinal));
    }

    [Fact]
    public void AStepOffASlideGoesBackDownTheStackWithNoInput()
    {
        var (graph, home, next, _) = Explored();
        var slide = graph.Slide(home, 1, new(0, 300, 1080, 700), 1, null);
        graph.Finish(home);
        graph.Finish(slide);
        // On the slide, the next screen is reached by leaving the slide, with no input, then the action from home.
        var route = graph.NextRoute([home, slide])!;
        Assert.Same(next, route.Target);
        Assert.Equal([(slide, (AndroidScreenNode)home), (null, next)], route.Steps.Select(step => (step.Slide, step.Expected)));
    }

    private static (AndroidNavigationGraph, AndroidScreenNode, AndroidScreenNode, AndroidScreenNode) Explored()
    {
        var graph = new AndroidNavigationGraph(Sig("home"), "Start");
        var home = graph.Home;
        var (next, foundNext) = graph.Arrive(Sig("next"), "Next screen");
        Assert.True(foundNext);
        graph.Record(home, "Open next screen", AndroidNavigationMethod.Touch, next);
        var (dialog, _) = graph.Arrive(Sig("dialog", AndroidScreenKind.Dialog), "Leave?");
        graph.Record(home, "Show dialog", AndroidNavigationMethod.Touch, dialog);
        return (graph, home, next, dialog);
    }

    [Fact]
    public void AScreenWithItsMappedListScrolledIsTheSameScreenWhenTheListShowsAnItemMappingSaw()
    {
        // A feed of stories, photo posts and tips: scrolled, its run of item shapes differs, so its signature does too.
        var box = new AndroidNodeBounds(0, 200, 1080, 1800);
        AndroidTreeNode Item(int index, int place, string kind, string words) => kind == "photo" ?
            Node(index, 2, "android.widget.LinearLayout") with { Bounds = new(0, 300 + place * 400, 1080, 600 + place * 400), Text = words } :
            Node(index, 2, "android.widget.TextView") with { Bounds = new(0, 300 + place * 400, 1080, 600 + place * 400), Text = words, ViewId = kind };
        AndroidLiveWindowSnapshot Feed(params (string Kind, string Words)[] items) => Window(1, "Fixture app", Display,
            [Root(), Heading(1, "Feed"), List(2) with { Bounds = box },
             .. items.Select((item, place) => Item(3 + place, place, item.Kind, item.Words)),
             Button(3 + items.Length, "Newest") with { Bounds = new(0, 1850, 1080, 1950) }]);
        var first = Feed(("story", "Story 1"), ("photo", "Photo 2"), ("story", "Story 3"));
        var scrolled = Feed(("photo", "Photo 2"), ("story", "Story 3"), ("tip", "Tip 4"));
        var other = Feed(("photo", "Photo 9"), ("story", "Story 10"), ("tip", "Tip 11"));
        var graph = new AndroidNavigationGraph(Signature(first), "Feed");
        Assert.NotEqual(Signature(first).Key, Signature(scrolled).Key);
        Assert.Null(graph.Find(Signature(scrolled)));

        var target = AndroidScrollContainers.TargetOf(first.Items!.Nodes, 2);
        var step = new AndroidMapStep("forward", "scroll action forward", "accepted", AndroidScrollOutcome.Scrolled, 0, -400, 2, 1, 2, 2, true);
        var seen = AndroidListWatch.Items(first.Items.Nodes, target).Where(item => !item.Cut).Select(item => item.Key).ToHashSet();
        Assert.Equal(3, seen.Count);
        graph.Mapped(graph.Home, new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "the main scrolling container (ListView)", [], [step])
            { Target = target, MappedItems = seen });

        Assert.Same(graph.Home, graph.Find(Signature(scrolled)));
        Assert.True(graph.Home.MatchedScrolled);
        Assert.Contains(graph.Describe(), line => line.Contains("matched with the nodes inside the list left out", StringComparison.Ordinal));
        // The same shape with none of the items mapping saw is not taken for it: another screen can have a list of its own.
        Assert.Null(graph.Find(Signature(other)));
        // Nor is a change outside the list.
        var outside = Window(1, "Fixture app", Display, [.. scrolled.Items!.Nodes, Button(20, "More") with { Bounds = new(0, 100, 500, 190) }]);
        Assert.Null(graph.Find(Signature(outside)));
    }

    [Fact]
    public void ListItemsTestingSawMatchTheScreenAndTheSameShapeWithItemsNotSeenIsOnlyLikeIt()
    {
        var box = new AndroidNodeBounds(0, 200, 1080, 1800);
        AndroidTreeNode Item(int index, int place, string kind, string words) =>
            Node(index, 2, "android.widget.TextView") with { Bounds = new(0, 300 + place * 400, 1080, 600 + place * 400), Text = words, ViewId = kind };
        AndroidLiveWindowSnapshot Feed(params (string Kind, string Words)[] items) => Window(1, "Fixture app", Display,
            [Root(), Heading(1, "Feed"), List(2) with { Bounds = box },
             .. items.Select((item, place) => Item(3 + place, place, item.Kind, item.Words)),
             Button(3 + items.Length, "Newest") with { Bounds = new(0, 1850, 1080, 1950) }]);
        var first = Feed(("story", "Story 1"), ("tip", "Tip 2"), ("story", "Story 3"));
        var tested = Feed(("tip", "Tip 17"), ("story", "Story 18"), ("story", "Story 19"));
        var beyond = Feed(("story", "Story 21"), ("tip", "Tip 22"), ("tip", "Tip 23"));
        var graph = new AndroidNavigationGraph(Signature(first), "Feed");
        var target = AndroidScrollContainers.TargetOf(first.Items!.Nodes, 2);
        var step = new AndroidMapStep("forward", "scroll action forward", "accepted", AndroidScrollOutcome.Scrolled, 0, -400, 2, 1, 2, 2, true);
        var mapped = AndroidListWatch.Items(first.Items.Nodes, target).Select(item => item.Key).ToHashSet();
        graph.Mapped(graph.Home, new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "the main scrolling container (ListView)", [], [step])
            { Target = target, MappedItems = mapped });
        Assert.Null(graph.Find(Signature(tested)));
        Assert.Same(graph.Home, graph.ScrolledLike(Signature(tested)));

        // Items testing saw whole on the screen count as its own, as mapping's do.
        graph.SeenInList(graph.Home, AndroidListWatch.Items(tested.Items!.Nodes, target).Select(item => item.Key));
        Assert.Same(graph.Home, graph.Find(Signature(tested)));
        Assert.Contains(mapped.First(), graph.Home.ListItems);
        // Items neither saw: only like the screen, so not taken for it.
        Assert.Null(graph.Find(Signature(beyond)));
        Assert.Same(graph.Home, graph.ScrolledLike(Signature(beyond)));
        // A change outside the list is not like it.
        var outside = Window(1, "Fixture app", Display, [.. beyond.Items!.Nodes, Button(20, "More") with { Bounds = new(0, 100, 500, 190) }]);
        Assert.Null(graph.ScrolledLike(Signature(outside)));
    }

    [Fact]
    public void ABranchDrawnNewOverAMappedListRulesOutTheScreenUnlessTheScreenOrMappingShowedIt()
    {
        // A list over the whole window, so its area left out takes in anything drawn over it too, as a drawer opened in
        // the same window with the list still in the tree behind it.
        AndroidTreeNode Item(int index, int place, string words) =>
            Node(index, 2, "android.widget.TextView") with { Bounds = new(0, 300 + place * 400, 1080, 600 + place * 400), Text = words, ViewId = "story" };
        AndroidTreeNode[] Menu(int order) =>
        [
            Node(20, 0, "android.widget.LinearLayout") with { Bounds = new(0, 0, 930, 2400), ViewId = "menu", DrawingOrder = order },
            Button(21, "First choice", 20) with { Bounds = new(40, 300, 890, 400) }
        ];
        AndroidLiveWindowSnapshot Feed(string[] words, params AndroidTreeNode[] extra) => Window(1, "Fixture app", Display,
            [Root(), Heading(1, "Feed") with { Bounds = new(0, 100, 1080, 190) }, List(2) with { Bounds = Display, DrawingOrder = 1 },
             .. words.Select((text, place) => Item(3 + place, place, text)), .. extra]);
        var first = Feed(["Story 1", "Story 2", "Story 3"]);
        var target = AndroidScrollContainers.TargetOf(first.Items!.Nodes, 2);
        var step = new AndroidMapStep("forward", "scroll action forward", "accepted", AndroidScrollOutcome.Scrolled, 0, -400, 2, 1, 2, 2, true);
        var mapped = AndroidListWatch.Items(first.Items.Nodes, target).Select(item => item.Key).ToHashSet();
        AndroidNavigationGraph Graph(AndroidLiveWindowSnapshot seen, IReadOnlySet<string> over)
        {
            var graph = new AndroidNavigationGraph(Signature(seen), "Feed");
            graph.Mapped(graph.Home, new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "the main scrolling container (ListView)", [], [step])
                { Target = target, MappedItems = mapped, Over = over });
            return graph;
        }

        var plain = Graph(first, new HashSet<string>());
        Assert.Same(plain.Home, plain.Find(Signature(Feed(["Story 2", "Story 3", "Story 4"]))));
        Assert.Null(plain.Find(Signature(Feed(["Story 2", "Story 3", "Story 4"], Menu(2)))));
        Assert.Same(plain.Home, plain.ScrolledLike(Signature(Feed(["Story 8", "Story 9"]))));
        Assert.Null(plain.ScrolledLike(Signature(Feed(["Story 8", "Story 9"], Menu(2)))));
        // Drawn before the list, so under it, the branch is not over it.
        Assert.Same(plain.Home, plain.Find(Signature(Feed(["Story 2", "Story 3", "Story 4"], Menu(0)))));

        // A branch mapping saw drawn over the list, as a button that appears once the list is scrolled, is the screen's own.
        var sawIt = Graph(first, new HashSet<string> { "android.widget.LinearLayout\nmenu" });
        Assert.Same(sawIt.Home, sawIt.Find(Signature(Feed(["Story 2", "Story 3", "Story 4"], Menu(2)))));
        // So is one the screen showed when first seen.
        var shown = Graph(Feed(["Story 1", "Story 2", "Story 3"], Menu(2)), new HashSet<string>());
        Assert.Same(shown.Home, shown.Find(Signature(Feed(["Story 2", "Story 3", "Story 4"], Menu(2)))));
    }

    [Fact]
    public void ABranchDrawnNewOverContentMovedByItsLayoutRulesOutTheMovedScreen()
    {
        // Content moved by its layout inside a container over the whole window, as a panel over a map.
        AndroidLiveWindowSnapshot Panel(int shift, params AndroidTreeNode[] extra) => Window(1, "Fixture app", Display,
            [Root(), Node(1, 0, "android.widget.FrameLayout") with { Bounds = Display, DrawingOrder = 1 },
             Node(2, 1, "android.widget.FrameLayout") with { Bounds = Display },
             Node(3, 2, "android.widget.TextView") with { Bounds = new(0, 1300 + shift, 1080, 1400 + shift), Text = "Nearby stops" },
             Node(4, 2, "android.widget.TextView") with { Bounds = new(0, 1500 + shift, 1080, 1600 + shift), Text = "Saved places" },
             .. extra]);
        var first = Panel(0);
        var graph = new AndroidNavigationGraph(Signature(first), "Places");
        graph.Mapped(graph.Home, new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "x", [], [])
            { LayoutTarget = AndroidScrollContainers.TargetOf(first.Items!.Nodes, 2), Axis = AndroidScrollAxis.Vertical });
        var moved = Panel(400);
        Assert.Same(graph.Home, graph.MovedLike(Signature(moved), moved.Items!.Nodes));
        var drawer = Panel(400, Node(20, 1, "android.widget.LinearLayout") with { Bounds = new(0, 0, 930, 2400), ViewId = "menu", DrawingOrder = 2 });
        Assert.Null(graph.MovedLike(Signature(drawer), drawer.Items!.Nodes));
    }

    [Fact]
    public void AListNearlyTheSizeOfTheScreenOnlyMatchesAScreenWithTheSameFrameRoundIt()
    {
        // A list nearly as big as the window, so every view the size of the window falls inside its area with the margin:
        // without the frame round the list kept, only the root is left, and any screen in the same window parts matches.
        var box = new AndroidNodeBounds(0, 160, 1080, 2290);
        AndroidTreeNode Item(int index, int parent, int place, string words) =>
            Node(index, parent, "android.widget.TextView") with { Bounds = new(0, 300 + place * 400, 1080, 600 + place * 400), Text = words, ViewId = "row" };
        AndroidTreeNode Frame(int index, int parent, string id) =>
            Node(index, parent, "android.widget.FrameLayout") with { Bounds = Display, ViewId = id };
        AndroidTreeNode Rows(int index, int parent) =>
            Node(index, parent, "android.widget.ListView") with { Bounds = box, Scrollable = true, ViewId = "rows" };
        AndroidLiveWindowSnapshot Page(string[] words) => Window(1, "Fixture app", Display,
            [Root() with { Bounds = Display }, Frame(1, 0, "page"), Rows(2, 1),
             .. words.Select((text, place) => Item(3 + place, 2, place, text))]);
        var first = Page(["Row 1", "Row 2", "Row 3"]);
        var graph = new AndroidNavigationGraph(Signature(first), "Rows");
        var target = AndroidScrollContainers.TargetOf(first.Items!.Nodes, 2);
        var step = new AndroidMapStep("forward", "scroll action forward", "accepted", AndroidScrollOutcome.Scrolled, 0, -400, 2, 1, 2, 2, true);
        var mapped = AndroidListWatch.Items(first.Items.Nodes, target).Where(item => !item.Cut).Select(item => item.Key).ToHashSet();
        graph.Mapped(graph.Home, new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "the main scrolling container (ListView)", [], [step])
            { Target = target, MappedItems = mapped });

        // The same screen, its list scrolled, still matches, and so does the same frame with items not seen before.
        Assert.Same(graph.Home, graph.Find(Signature(Page(["Row 2", "Row 3", "Row 4"]))));
        Assert.Same(graph.Home, graph.ScrolledLike(Signature(Page(["Row 8", "Row 9"]))));

        // Another screen in the same window parts with no such list, as a sheet over a map: not like it.
        var sheet = Window(1, "Fixture app", Display,
            [Root() with { Bounds = Display }, Frame(1, 0, "page"), Frame(2, 1, "sheet"),
             Node(3, 2, "android.widget.TextView") with { Bounds = new(0, 1300, 1080, 1400), Text = "Row 8" },
             Node(4, 2, "android.widget.TextView") with { Bounds = new(0, 1500, 1080, 1600), Text = "Row 9" }]);
        Assert.Null(graph.ScrolledLike(Signature(sheet)));
        Assert.Null(graph.Find(Signature(sheet)));
        // Nor is a screen with the same list held in another frame.
        var held = Window(1, "Fixture app", Display,
            [Root() with { Bounds = Display }, Frame(1, 0, "page"), Frame(5, 1, "other"), Rows(2, 5),
             Item(3, 2, 0, "Row 8"), Item(4, 2, 1, "Row 9")]);
        Assert.Null(graph.ScrolledLike(Signature(held)));

        // Moving areas noted later, as a slide show's, keep the frame in the shape too.
        graph.Moving(graph.Home, [new AndroidNodeBounds(0, 300, 1080, 600)]);
        Assert.Same(graph.Home, graph.ScrolledLike(Signature(Page(["Row 8", "Row 9"]))));
        Assert.Null(graph.ScrolledLike(Signature(sheet)));
    }

    [Fact]
    public void AFrameHoldingAListAndViewsNotShownStaysInTheShapeRoundTheList()
    {
        // A frame that holds the list and a view Android reports as not visible, as a pager keeps its other pages, would be
        // left out whole with the list's nodes, and with it the frame that tells the screen apart.
        var box = new AndroidNodeBounds(0, 200, 1080, 1800);
        AndroidTreeNode[] Tree(string frame) =>
        [
            Root(), Node(1, 0, "android.widget.FrameLayout") with { Bounds = box, ViewId = frame },
            Node(2, 1, "android.widget.ListView") with { Bounds = box, Scrollable = true, ViewId = "rows" },
            Node(3, 2, "android.widget.TextView") with { Bounds = new(0, 300, 1080, 400), Text = "Row 1" },
            Node(4, 1, "android.widget.TextView") with { Bounds = new(1080, 300, 2160, 400), Text = "Next page", VisibleToUser = false }
        ];
        var first = Window(1, "Fixture app", Display, Tree("pages"));
        var target = AndroidScrollContainers.TargetOf(first.Items!.Nodes, 2);
        Assert.NotEqual(Signature(first).ShapeAround([], target),
            Signature(Window(1, "Fixture app", Display, Tree("other"))).ShapeAround([], target));
    }

    [Fact]
    public void ContentMovedInAContainerNearlyTheSizeOfTheScreenIsOnlyLikeAScreenWithTheSameFrameRoundIt()
    {
        var box = new AndroidNodeBounds(0, 160, 1080, 2290);
        AndroidLiveWindowSnapshot Panel(int shift, string frame) => Window(1, "Fixture app", Display,
            [Root() with { Bounds = Display }, Node(1, 0, "android.widget.FrameLayout") with { Bounds = Display, ViewId = frame },
             Node(2, 1, "android.widget.FrameLayout") with { Bounds = box, ViewId = "panel" },
             Node(3, 2, "android.widget.TextView") with { Bounds = new(0, 1300 + shift, 1080, 1400 + shift), Text = "First row" },
             Node(4, 2, "android.widget.TextView") with { Bounds = new(0, 1500 + shift, 1080, 1600 + shift), Text = "Second row" }]);
        var first = Panel(0, "page");
        var graph = new AndroidNavigationGraph(Signature(first), "Places");
        graph.Mapped(graph.Home, new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "x", [], [])
            { LayoutTarget = AndroidScrollContainers.TargetOf(first.Items!.Nodes, 2), Axis = AndroidScrollAxis.Vertical });
        var moved = Panel(400, "page");
        Assert.Same(graph.Home, graph.MovedLike(Signature(moved), moved.Items!.Nodes));
        var elsewhere = Panel(400, "other");
        Assert.Null(graph.MovedLike(Signature(elsewhere), elsewhere.Items!.Nodes));
    }

    [Fact]
    public void TheShapeAroundAContainerIsNullWhenTheContainerIsNotInTheTree()
    {
        var first = Window(1, "Fixture app", Display, Root(), Heading(1, "Feed"), List(2) with { Bounds = new(0, 200, 1080, 1800) });
        var target = AndroidScrollContainers.TargetOf(first.Items!.Nodes, 2);
        Assert.NotNull(Signature(first).ShapeAround([], target));
        var none = Window(1, "Fixture app", Display, Root(), Heading(1, "Feed"));
        Assert.Null(Signature(none).ShapeAround([], target));
    }

    [Fact]
    public void ItemsSeenInTestingAreNotKeptForAScreenWithNoMappedList()
    {
        var first = Window(1, "Fixture app", Display, Root(), Heading(1, "Feed"), Button(2, "Newest"));
        var graph = new AndroidNavigationGraph(Signature(first), "Feed");
        graph.SeenInList(graph.Home, ["shape\nwords"]);
        Assert.Empty(graph.Home.ListItems);
        Assert.Null(graph.ScrolledLike(Signature(first)));
    }

    [Fact]
    public void AMapWhoseListDidNotScrollOrHadNoWordsIsNotUsedToMatch()
    {
        var box = new AndroidNodeBounds(0, 200, 1080, 1800);
        var first = Window(1, "Fixture app", Display, Root(), Heading(1, "Feed"), List(2) with { Bounds = box },
            Node(3, 2, "android.widget.ImageView") with { Bounds = new(0, 300, 1080, 600) });
        var graph = new AndroidNavigationGraph(Signature(first), "Feed");
        var target = AndroidScrollContainers.TargetOf(first.Items!.Nodes, 2);
        var still = new AndroidMapStep("forward", "scroll action forward", "refused", AndroidScrollOutcome.Refused, 0, 0, 1, 0, 2, 2, true);
        graph.Mapped(graph.Home, new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "x", [], [still]) { Target = target, MappedItems = new HashSet<string> { "a" } });
        Assert.Null(graph.Home.ListTarget);
        var moved = still with { Outcome = AndroidScrollOutcome.Scrolled };
        graph.Mapped(graph.Home, new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "x", [], [moved]) { Target = target });
        Assert.Null(graph.Home.ListTarget);
    }

    /// <summary>
    /// A screen with a pager of tab pages: the page shown, and, when <paramref name="other"/> is set, another page kept
    /// beside it, with bounds of no width at the pager's edge, whose own visibility and that of the item in it are given.
    /// </summary>
    private static AndroidLiveWindowSnapshot Paged(bool other, bool pageSeen = false, bool itemSeen = false, string? title = "Fixture app")
    {
        var pager = new AndroidNodeBounds(0, 1200, 1080, 2400);
        var edge = new AndroidNodeBounds(1080, 1200, 1080, 2400);
        return Window(1, title, Display,
            [Root(), Heading(1, "Lines"),
             Node(2, 0, "androidx.recyclerview.widget.RecyclerView") with { Bounds = pager, Scrollable = true },
             Node(3, 2, "android.widget.FrameLayout") with { Bounds = pager },
             Button(4, "Line 1", parent: 3) with { Bounds = new(0, 1250, 1080, 1400) },
             .. other ? [Node(5, 2, "android.widget.FrameLayout") with { Bounds = edge, VisibleToUser = pageSeen },
                 Node(6, 5, "android.widget.ImageView") with { Bounds = edge, VisibleToUser = itemSeen }] :
                 Array.Empty<AndroidTreeNode>()]);
    }

    [Fact]
    public void AScreenWhoseTreeKeepsAPageNobodyCanSeeIsTheSameScreen()
    {
        // The screen was first seen with only the page shown; after another tab was opened, the app keeps that tab's
        // page in the tree beside it, not visible to the user.
        var graph = new AndroidNavigationGraph(Signature(Paged(other: false)), "Lines");
        Assert.NotEqual(graph.Home.Signature.Key, Signature(Paged(other: true)).Key);
        Assert.Same(graph.Home, graph.Find(Signature(Paged(other: false))));
        Assert.False(graph.Home.MatchedUnseen);
        Assert.Same(graph.Home, graph.Find(Signature(Paged(other: true))));
        Assert.True(graph.Home.MatchedUnseen);
        Assert.Contains(graph.Describe(), line => line.Contains("reported as not visible to the user") &&
            line.Contains("matched with those nodes left out (inference)"));

        // The other way round: first seen with the hidden page, back without it.
        var kept = new AndroidNavigationGraph(Signature(Paged(other: true)), "Lines");
        Assert.Same(kept.Home, kept.Find(Signature(Paged(other: false))));
        Assert.True(kept.Home.MatchedUnseen);
    }

    [Fact]
    public void NodesTheUserCanSeeStillMakeAnotherScreen()
    {
        var graph = new AndroidNavigationGraph(Signature(Paged(other: false)), "Lines");
        // The other page shown, or a node in it shown, is a change the user can see.
        Assert.Null(graph.Find(Signature(Paged(other: true, pageSeen: true, itemSeen: true))));
        Assert.Null(graph.Find(Signature(Paged(other: true, pageSeen: false, itemSeen: true))));
        // So is another window title, with the hidden page left out.
        Assert.Null(graph.Find(Signature(Paged(other: true, title: "Fixture other"))));
        Assert.False(graph.Home.MatchedUnseen);

        // A container Android reports as not visible, with a visible node below it, is kept, so another container
        // round the same visible node is another screen.
        AndroidLiveWindowSnapshot Wrapped(string container) => Window(1, "Fixture app", Display,
            [Root(), Node(1, 0, container) with { VisibleToUser = false }, Button(2, "Open", parent: 1)]);
        var wrapped = new AndroidNavigationGraph(Signature(Wrapped("android.widget.FrameLayout")), "Wrapped");
        Assert.Null(wrapped.Find(Signature(Wrapped("android.widget.LinearLayout"))));
    }

    [Fact]
    public void ATreeWithNothingTheUserCanSeeMatchesNoScreenByWhatIsSeen()
    {
        AndroidLiveWindowSnapshot Hidden(int buttons) => Window(1, "Fixture app", Display,
            [Root() with { VisibleToUser = false },
             .. Enumerable.Range(1, buttons).Select(at => Button(at, $"B{at}") with { VisibleToUser = false })]);
        var graph = new AndroidNavigationGraph(Signature(Hidden(1)), "Hidden");
        Assert.Null(graph.Home.Signature.SeenShape([]));
        Assert.Null(graph.Find(Signature(Hidden(2))));
    }

    private static AndroidScreenSignature Sig(string shape, AndroidScreenKind kind = AndroidScreenKind.Screen) =>
        new(PackageName, kind, "TYPE_APPLICATION", "Fixture app", shape, Partial: false);

    private static AndroidScreenSignature Signature(AndroidLiveWindowSnapshot window) =>
        AndroidScreenSignature.Of(window, PackageName, [window]);

    private static AndroidLiveWindowSnapshot Window(int id, string? title, AndroidNodeBounds bounds, params AndroidTreeNode[] nodes) =>
        new(new AndroidAccessibilityWindow { Id = id, TypeName = "TYPE_APPLICATION", Title = title, Bounds = bounds },
            new AndroidLiveTreeItems(1, 0, nodes, Truncated: false, MissingChildren: 0));

    private static AndroidTreeNode Root(int window = 1) => Node(0, null, "android.widget.FrameLayout", window);

    private static AndroidTreeNode Heading(int index, string text) =>
        Node(index, 0, "android.widget.TextView") with { Text = text, Heading = true };

    private static AndroidTreeNode Button(int index, string text, int parent = 0, int window = 1) =>
        Node(index, parent, "android.widget.Button", window) with { Text = text, Clickable = true, Enabled = true };

    private static AndroidTreeNode List(int index) =>
        Node(index, 0, "android.widget.ListView") with { Scrollable = true };

    private static AndroidTreeNode Node(int index, int? parent, string className, int window = 1) => new()
    {
        Index = index,
        Parent = parent,
        Depth = parent is null ? 0 : 1,
        WindowId = window,
        PackageName = PackageName,
        ClassName = className,
        Bounds = new(0, index * 100, 1080, index * 100 + 90),
        Checked = "unchecked",
        VisibleToUser = true
    };
}
