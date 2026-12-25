using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// A tap that changes the screen inside the same Android window, as an in-window panel or a tab does, reaches another
/// screen there. The walk records it under the screen it came from, tests it, comes back without asking the tester,
/// and never sends Back on home.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    [Fact]
    public async Task APanelThatOpensInTheSameWindowIsAnOverlayOfTheScreenBelowAndATapOutsideIsTried()
    {
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var stay = app.Button(1, "stay", "Fixture stay", new(10, 20, 290, 70));
        var open = app.Button(2, "open", "Fixture open panel", new(10, 80, 290, 130));
        var card = Node(3, new(30, 200, 270, 400)) with
        {
            WindowId = 11, ClassName = "android.widget.FrameLayout", PaneTitle = "Fixture panel"
        };
        var close = app.Button(4, "close", "Fixture close", new(50, 300, 250, 350)) with { Parent = 3 };
        app.Add("home", null, stay, open);
        app.Add("panel", "home", stay, open, card, close);
        app.Opens("home", "open", "panel");
        app.Opens("panel", "close", "home");
        app.OutsideCloses("panel", new(30, 200, 270, 400));
        app.Show("home");
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var asked = 0;
        var report = await app.ExploreAsync(modes, () => asked++);

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe());
        Assert.True(asked == 0, status);
        Assert.True(app.BackOnHome == 0, status);
        Assert.Equal(["Screen 1", "Overlay 2"], graph.Screens.Select(screen => screen.Name));
        var overlay = graph.Screens[1];
        Assert.Equal(AndroidScreenRelation.Overlay, overlay.Relation);
        Assert.Same(graph.Home, overlay.Parent);
        Assert.True(overlay.Progress == AndroidScreenProgress.Investigated, status);
        Assert.True(graph.Home.Progress == AndroidScreenProgress.Investigated, status);
        Assert.True(overlay.OutsideTap?.Contains("closed it onto Screen 1", StringComparison.Ordinal) == true,
            status + " | " + string.Join(" | ", rig.Markers));
        Assert.Contains(graph.Hierarchy(), line => line.StartsWith("Screen 1 > Overlay 2", StringComparison.Ordinal));

        // The tap on the panel's own close control removed that control, so Android sent no click for it: the panel
        // closing, read from the tree, is its result, and it is not listed for review.
        var visit = report.Screens.First(entry => ReferenceEquals(entry.Screen, overlay));
        var findings = visit.Input!.Findings;
        var closing = findings.Single(finding => finding.Item.Label.Contains("Fixture close", StringComparison.Ordinal));
        Assert.True(closing.TouchOutcome == AndroidTouchOutcome.ClosedPanel, string.Join(" | ", closing.DirectTouch));
        Assert.Contains(closing.DirectTouch, line => line.Contains("closed the panel it was on", StringComparison.Ordinal) &&
            line.Contains("(inference)", StringComparison.Ordinal));
        var summary = AndroidInvestigationSummary.Build(visit.Discovery.Proposals!, visit.Rematch ?? visit.Discovery.Tree, visit.Input, null);
        Assert.DoesNotContain(summary.NeedsReview, group => group.Method == AndroidInvestigationSummary.TouchMethod &&
            group.Targets.Any(target => target.Contains("Fixture close", StringComparison.Ordinal)));

        // The two targets on Screen 1 behind the panel are listed as behind it, and not counted as needing review.
        var behind = summary.NeedsReview.Single(group => group.Method == AndroidInvestigationSummary.BehindGroup);
        Assert.Equal(2, behind.Targets.Count(target => target.Contains("on Screen 1, behind the panel", StringComparison.Ordinal)));
        Assert.All(summary.NeedsReview.Where(group => group.Method != AndroidInvestigationSummary.BehindGroup),
            group => Assert.DoesNotContain(group.Targets, target => target.Contains("Fixture stay", StringComparison.Ordinal) ||
                target.Contains("Fixture open panel", StringComparison.Ordinal)));
        Assert.Contains("2 vision targets lie on the screen behind the panel", summary.Headline, StringComparison.Ordinal);
        // A line behind the panel names an item's class once.
        Assert.DoesNotContain(behind.Targets, line => line.Contains("(Button) (Button)", StringComparison.Ordinal));
        Assert.Contains("1 closed the panel it was on", summary.Counts.Single(line =>
            line.StartsWith(AndroidInvestigationSummary.TouchMethod, StringComparison.Ordinal)), StringComparison.Ordinal);
    }

    /// <summary>
    /// A drawer item opens a page in the same window, and the app closes the drawer as it does, as navigation drawers do
    /// once an item is chosen. The tap opened the page, not only closed its panel; Back on the page returns to the screen
    /// the drawer is over, which is where it should go, so the drawer is opened again by its route for the taps left, and
    /// no Back is reported as going astray.
    /// </summary>
    [Fact]
    public async Task ADrawerItemThatOpensAPageIsCountedAsOpeningItAndBackToTheScreenBelowTheDrawerIsNotAstray()
    {
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var menu = app.Button(1, "menu", "Fixture menu", new(10, 20, 290, 70));
        var drawer = Node(2, new(0, 0, 250, 500)) with
        {
            WindowId = 11, Parent = 0, ClassName = "android.widget.FrameLayout", ViewId = "fixture:id/drawer",
            Actions = [new(0x00100000, null)]
        };
        var go = app.Button(3, "go", "Fixture go to page", new(10, 100, 240, 150)) with { Parent = 2 };
        var stay = app.Button(4, "stay", "Fixture stay in menu", new(10, 200, 240, 250)) with { Parent = 2 };
        var title = Node(5, new(10, 20, 290, 70)) with { WindowId = 11, Text = "Fixture page title", Heading = true };
        var item = app.Button(6, "item", "Fixture page item", new(10, 100, 290, 150));
        app.Add("home", null, menu);
        app.Add("drawer", "home", menu, drawer, go, stay);
        app.Add("page", "home", title, item);
        app.Opens("home", "menu", "drawer");
        app.Opens("drawer", "go", "page");
        app.Show("home");
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var asked = 0;
        var report = await app.ExploreAsync(modes, () => asked++);

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers);
        Assert.True(asked == 0, status);
        var overlay = Assert.Single(graph.Screens, screen => screen.Relation == AndroidScreenRelation.Overlay);
        var page = graph.Screens.Single(screen => screen.Signature.Nodes.Any(node => node.Text == "Fixture page title"));
        Assert.DoesNotContain(graph.Describe(), line => line.Contains("as expected.", StringComparison.Ordinal));
        Assert.DoesNotContain(graph.Edges, edge => edge.Unexpected);
        Assert.Contains(graph.Edges, edge => edge.Method == AndroidNavigationMethod.Back && ReferenceEquals(edge.From, page) &&
            ReferenceEquals(edge.To, graph.Home) && ReferenceEquals(edge.Expected, graph.Home));
        // The drawer's taps left at the return are sent on a later visit, which opens the drawer again by its route.
        Assert.True(overlay.Progress == AndroidScreenProgress.Investigated, status);
        Assert.True(overlay.Visits >= 2, status);
        var visit = report.Screens.First(entry => ReferenceEquals(entry.Screen, overlay));
        var going = visit.Input!.Findings.Single(finding => finding.Item.Label.Contains("Fixture go to page", StringComparison.Ordinal));
        Assert.True(going.TouchOutcome == AndroidTouchOutcome.LeftScreen, string.Join(" | ", going.DirectTouch));
        Assert.Contains(going.DirectTouch, line => line.Contains($"the tap opened {page.Name}", StringComparison.Ordinal) &&
            line.Contains("not as only closing the panel it was on", StringComparison.Ordinal));
        Assert.Contains(going.DirectTouch, line => line.Contains($"returned to {graph.Home.Name}, which {overlay.Name} is over",
            StringComparison.Ordinal) || line.Contains("continue on a later visit", StringComparison.Ordinal));
        Assert.Contains(rig.Markers, marker => marker.Contains($"returned to {graph.Home.Name}, which {overlay.Name} is over",
            StringComparison.Ordinal));
    }

    /// <summary>
    /// A drawer item opens a page in another window of the app, and the app closes the drawer as it does. Back on the page
    /// comes back to the window the drawer was in, but with the drawer closed, so the check of the return fails on what
    /// the window shows rather than on its window. That is still Back to the screen the drawer is over, where it should
    /// go: the drawer is opened again by its route for the taps left, and no Back is reported as going astray.
    /// </summary>
    [Fact]
    public async Task ADrawerItemThatOpensAPageInAnotherWindowIsFollowedByBackToTheScreenBelowTheDrawerWhichIsNotAstray()
    {
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var menu = app.Button(1, "menu", "Fixture menu", new(10, 20, 290, 70));
        var drawer = Node(2, new(0, 0, 250, 500)) with
        {
            WindowId = 11, Parent = 0, ClassName = "android.widget.FrameLayout", ViewId = "fixture:id/drawer",
            Actions = [new(0x00100000, null)]
        };
        var go = app.Button(3, "go", "Fixture go to page", new(10, 100, 240, 150)) with { Parent = 2 };
        var stay = app.Button(4, "stay", "Fixture stay in menu", new(10, 200, 240, 250)) with { Parent = 2 };
        var title = Node(5, new(10, 20, 290, 70)) with { WindowId = 11, Text = "Fixture page title", Heading = true };
        var item = app.Button(6, "item", "Fixture page item", new(10, 100, 290, 150));
        app.Add("home", null, menu);
        app.Add("drawer", "home", menu, drawer, go, stay);
        app.Add("page", "home", title, item);
        app.InWindow("page", 12);
        app.Opens("home", "menu", "drawer");
        app.Opens("drawer", "go", "page");
        app.Show("home");
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var asked = 0;
        var report = await app.ExploreAsync(modes, () => asked++);

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers);
        Assert.True(asked == 0, status);
        var overlay = Assert.Single(graph.Screens, screen => screen.Relation == AndroidScreenRelation.Overlay);
        var page = graph.Screens.Single(screen => screen.Signature.Nodes.Any(node => node.Text == "Fixture page title"));
        Assert.DoesNotContain(graph.Describe(), line => line.Contains("as expected.", StringComparison.Ordinal));
        Assert.DoesNotContain(graph.Edges, edge => edge.Unexpected);
        Assert.True(graph.Edges.Any(edge => edge.Method == AndroidNavigationMethod.Back && ReferenceEquals(edge.From, page) &&
            ReferenceEquals(edge.To, graph.Home) && ReferenceEquals(edge.Expected, graph.Home)), status + " | " +
            string.Join(" | ", report.Screens.Select(entry => entry.Input?.Status)));
        Assert.True(overlay.Progress == AndroidScreenProgress.Investigated, status);
        Assert.True(overlay.Visits >= 2, status);
        var visit = report.Screens.First(entry => ReferenceEquals(entry.Screen, overlay));
        Assert.DoesNotContain("Remaining input was not sent", visit.Input!.Status, StringComparison.Ordinal);
        Assert.Contains(rig.Markers, marker => marker.Contains($"returned to {graph.Home.Name}, which {overlay.Name} is over",
            StringComparison.Ordinal));
    }

    /// <summary>
    /// A drawer item opens a page in another window of the app that ignores Back and closes only by its own close control,
    /// as a full-screen prompt can. Back on the page leaves its window the active one, so the drawer's run status names the
    /// page Back left shown, and the graph says the window stayed, from the trees, before the placement's inference.
    /// </summary>
    [Fact]
    public async Task BackThatLeavesThePageATapOpenedInItsOwnWindowNamesThePageAndSaysTheWindowStayed()
    {
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var menu = app.Button(1, "menu", "Fixture menu", new(10, 20, 290, 70));
        var drawer = Node(2, new(0, 0, 250, 500)) with
        {
            WindowId = 11, Parent = 0, ClassName = "android.widget.FrameLayout", ViewId = "fixture:id/drawer",
            Actions = [new(0x00100000, null)]
        };
        var go = app.Button(3, "go", "Fixture go to prompt", new(10, 100, 240, 150)) with { Parent = 2 };
        var stay = app.Button(4, "stay", "Fixture stay in menu", new(10, 200, 240, 250)) with { Parent = 2 };
        var title = Node(5, new(10, 100, 290, 150)) with { WindowId = 11, Text = "Fixture prompt title", Heading = true };
        var close = app.Button(6, "close", "Fixture close prompt", new(230, 20, 290, 70));
        app.Add("home", null, menu);
        app.Add("drawer", "home", menu, drawer, go, stay);
        app.Add("prompt", "home", title, close);
        app.InWindow("prompt", 12);
        app.Opens("home", "menu", "drawer");
        app.Opens("drawer", "go", "prompt");
        app.Opens("prompt", "close", "home");
        app.Show("home");
        var backs = 0;
        var modes = new ModeRig
        {
            OnBack = () =>
            {
                // The prompt takes Back and does nothing with it.
                if (app.Current == "prompt")
                {
                    backs++;
                    app.Show("prompt");
                    return;
                }
                app.Back();
            },
            OnReopen = app.Reshow
        };
        var report = await app.ExploreAsync(modes, () => { });

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers);
        var prompt = graph.Screens.Single(screen => screen.Signature.Nodes.Any(node => node.Text == "Fixture prompt title"));
        Assert.True(backs > 0, status);
        var overlay = graph.Screens.First(screen => screen.Relation == AndroidScreenRelation.Overlay && !ReferenceEquals(screen, prompt));
        var visit = report.Screens.First(entry => ReferenceEquals(entry.Screen, overlay));
        Assert.Contains($"Back left {prompt.Name} shown: the window the tap opened, which Back was sent in, was still the app's " +
            "active window after Back (observation from the trees), so Back did not return to the starting screen", visit.Input!.Status,
            StringComparison.Ordinal);
        Assert.DoesNotContain("such as another screen or a dialog of the app", visit.Input.Status, StringComparison.Ordinal);
        Assert.Contains(graph.Describe(), line => line.Contains($"Back on {prompt.Name} left the phone on it, not on {overlay.Name} " +
            "as expected: the window Back was sent in was still the app's active window after Back (observation from the trees), and " +
            $"the placement found {prompt.Name} still shown after Back (inference from the placement).", StringComparison.Ordinal));
    }

    /// <summary>
    /// A drawer item that only closes the drawer, back onto the screen it is over, is counted as closing its panel, as
    /// before, whether or not the placement names that screen.
    /// </summary>
    [Fact]
    public async Task ADrawerItemThatOnlyClosesTheDrawerIsCountedAsClosingItsPanel()
    {
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var menu = app.Button(1, "menu", "Fixture menu", new(10, 20, 290, 70));
        var drawer = Node(2, new(0, 0, 250, 500)) with
        {
            WindowId = 11, Parent = 0, ClassName = "android.widget.FrameLayout", ViewId = "fixture:id/drawer",
            Actions = [new(0x00100000, null)]
        };
        var shut = app.Button(3, "shut", "Fixture shut menu", new(10, 100, 240, 150)) with { Parent = 2 };
        app.Add("home", null, menu);
        app.Add("drawer", "home", menu, drawer, shut);
        app.Opens("home", "menu", "drawer");
        app.Opens("drawer", "shut", "home");
        app.Show("home");
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var report = await app.ExploreAsync(modes, () => { });

        var graph = report.Graph!;
        var overlay = Assert.Single(graph.Screens, screen => screen.Relation == AndroidScreenRelation.Overlay);
        var visit = report.Screens.First(entry => ReferenceEquals(entry.Screen, overlay));
        var shutting = visit.Input!.Findings.Single(finding => finding.Item.Label.Contains("Fixture shut menu", StringComparison.Ordinal));
        Assert.True(shutting.TouchOutcome == AndroidTouchOutcome.ClosedPanel, string.Join(" | ", shutting.DirectTouch));
        Assert.DoesNotContain(shutting.DirectTouch, line => line.Contains("counted as opening", StringComparison.Ordinal));
    }

    /// <summary>
    /// A drawer opened over a screen whose whole window scrolls is an overlay, and mapping it sends no scrolling input: the
    /// screen's scroll view lies mostly under the drawer, but it is outside the drawer's part of the tree, drawn behind it.
    /// </summary>
    [Fact]
    public async Task MappingADrawerOverAScreenThatScrollsLeavesTheScreensScrollViewBehindItAlone()
    {
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var page = Node(1, Viewport) with
        {
            WindowId = 11, Parent = 0, ClassName = "android.widget.ScrollView", ViewId = "fixture:id/page", Scrollable = true,
            Actions = [new(AndroidScrollContainers.ScrollForwardId, null)]
        };
        var menu = app.Button(2, "menu", "Fixture menu", new(10, 20, 290, 70)) with { Parent = 1 };
        var item = app.Button(3, "item", "Fixture item", new(10, 80, 290, 130)) with { Parent = 1 };
        // The drawer offers Android's dismiss action and covers 250 of the window's 300 pixels, so the scroll view is
        // mostly inside the drawer's area.
        var drawer = Node(4, new(0, 0, 250, 500)) with
        {
            WindowId = 11, Parent = 0, ClassName = "android.widget.FrameLayout", ViewId = "fixture:id/drawer",
            Actions = [new(0x00100000, null)]
        };
        var close = app.Button(5, "close", "Fixture close menu", new(10, 300, 240, 350)) with { Parent = 4 };
        app.Add("home", null, page, menu, item);
        app.Add("drawer", "home", page, menu, item, drawer, close);
        app.Opens("home", "menu", "drawer");
        app.Opens("drawer", "close", "home");
        app.Show("home");
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var scrolledOn = new List<string>();
        var report = await app.ExploreAsync(modes, () => { }, scrolled: scrolledOn.Add);

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers);
        var overlay = Assert.Single(graph.Screens, screen => screen.Relation == AndroidScreenRelation.Overlay);
        Assert.True(scrolledOn.Count > 0, status);
        Assert.DoesNotContain("drawer", scrolledOn);
        var map = report.Screens.First(entry => ReferenceEquals(entry.Screen, overlay)).Map!;
        Assert.Equal(AndroidMapEnd.NoContainer, map.End);
        Assert.Equal(1, map.Behind);
        Assert.StartsWith("Not mapped: nothing in the panel scrolls or offers scroll actions in the Android tree", map.Summary,
            StringComparison.Ordinal);
        Assert.Contains("1 scrolling container outside the panel, drawn behind it, was left out", map.Summary, StringComparison.Ordinal);
    }

    /// <summary>
    /// A card over a screen, in the same window, with a list of its own that scrolls, as a sheet of choices. When
    /// mapping's first scroll of the list closes the card, as a sheet that a drag dismisses, mapping left the card: the
    /// model is not asked to read the screen behind under the card's name, the card's visit tests nothing, and the card
    /// is reached again by its route and tested there as it was reached, without mapping. When the scroll leaves the card
    /// open, the card is mapped and read once.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APlaceThatMappingLeftIsReadAndTestedOnlyWhereItIsShown(bool scrollCloses)
    {
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var open = app.Button(1, "open", "Fixture layers", new(10, 20, 290, 70));
        var stay = app.Button(2, "stay", "Fixture stay", new(10, 80, 290, 130));
        var card = Node(3, new(0, 250, 300, 500)) with
        {
            WindowId = 11, ClassName = "android.widget.FrameLayout", PaneTitle = "Fixture card"
        };
        var list = Node(4, new(0, 300, 300, 500)) with
        {
            WindowId = 11, Parent = 3, ClassName = "android.widget.ScrollView", ViewId = "fixture:id/choices", Scrollable = true,
            Actions = [new(AndroidScrollContainers.ScrollForwardId, null)]
        };
        var choice = app.Button(5, "choice", "Fixture choice", new(10, 320, 290, 370)) with { Parent = 4 };
        app.Add("home", null, open, stay);
        app.Add("card", "home", open, stay, card, list, choice);
        app.Opens("home", "open", "card");
        app.Show("home");
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var scrolledOn = new List<string>();
        var discovered = new List<string>();
        var closed = false;
        var report = await app.ExploreAsync(modes, () => { }, scrolled: state =>
        {
            scrolledOn.Add(state);
            if (scrollCloses && state == "card" && !closed)
            {
                closed = true;
                app.Show("home");
            }
        }, discovered: discovered.Add);

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers) + " | read: " +
            string.Join(", ", discovered) + " | scrolled: " + string.Join(", ", scrolledOn);
        Assert.True(graph.Screens.Count == 2, status);
        var overlay = graph.Screens[1];
        Assert.True(scrolledOn.Contains("card"), status);
        // The model read each place once, on that place: never the page under the card's name.
        Assert.True(discovered.Count(state => state == "home") == 1, status);
        Assert.True(discovered.Count(state => state == "card") == 1, status);
        Assert.True(overlay.Progress == AndroidScreenProgress.Investigated, status);
        var visit = Assert.Single(report.Screens, entry => ReferenceEquals(entry.Screen, overlay));
        Assert.True(visit.Input is not null, status);
        Assert.False(visit.LeftByMapping);
        if (scrollCloses)
        {
            Assert.True(closed, status);
            // Mapped once, on the first visit; the later visit tested it unmapped.
            Assert.True(scrolledOn.Count(state => state == "card") == 1, status);
            Assert.Null(visit.Map);
            Assert.True(overlay.MappingLeft?.StartsWith($"Mapping it by scrolling on its first visit left the phone on {graph.Home.Name} " +
                "after mapping's 1 setup input", StringComparison.Ordinal) == true, status);
            Assert.Contains("(observation from the tree; the placement decided)", overlay.MappingLeft, StringComparison.Ordinal);
            Assert.Contains(rig.Markers, line => line.Contains($"not mapping {overlay.Name}", StringComparison.Ordinal));
            Assert.Contains(graph.Describe(), line => line.Contains(overlay.MappingLeft!, StringComparison.Ordinal));
        }
        else
        {
            Assert.Null(overlay.MappingLeft);
            Assert.NotNull(visit.Map);
            Assert.DoesNotContain(rig.Markers, line => line.Contains("not mapping", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task AClosedPanelIsSeenWhenTextOfTheScreenBehindLiesUnderItsMiddle()
    {
        // The screen behind has a line of text whose middle lies under the panel. It stays after the panel closes,
        // but it is not one of the panel's items: those are the nodes below the panel's own container.
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var stay = app.Button(1, "stay", "Fixture stay", new(10, 20, 290, 70));
        var open = app.Button(2, "open", "Fixture open panel", new(10, 80, 290, 130));
        var status = Node(5, new(10, 230, 290, 260)) with
        {
            WindowId = 11, ClassName = "android.widget.TextView", Text = "Fixture status", ImportantForAccessibility = true
        };
        var card = Node(3, new(30, 200, 270, 400)) with
        {
            WindowId = 11, ClassName = "android.widget.FrameLayout", PaneTitle = "Fixture panel"
        };
        var close = app.Button(4, "close", "Fixture close", new(50, 300, 250, 350)) with { Parent = 3 };
        app.Add("home", null, stay, open, status);
        app.Add("panel", "home", stay, open, status, card, close);
        app.Opens("home", "open", "panel");
        app.Opens("panel", "close", "home");
        app.OutsideCloses("panel", new(30, 200, 270, 400));
        app.Show("home");
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var report = await app.ExploreAsync(modes, () => { });

        var overlay = report.Graph!.Screens.Single(screen => screen.Relation == AndroidScreenRelation.Overlay);
        var visit = report.Screens.First(entry => ReferenceEquals(entry.Screen, overlay));
        var closing = visit.Input!.Findings.Single(finding => finding.Item.Label.Contains("Fixture close", StringComparison.Ordinal));
        Assert.True(closing.TouchOutcome == AndroidTouchOutcome.ClosedPanel, string.Join(" | ", closing.DirectTouch));
        Assert.Contains(closing.DirectTouch, line => line.Contains("none of the panel's 1 items", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExplorationHasNoLimitOnTheNumberOfScreensItInvestigates()
    {
        // A chain of screens in one window, each opening the next: every screen is investigated, however many there are.
        var rig = new Rig();
        var app = new InWindowApp(rig);
        const int count = 14;
        for (var step = 1; step <= count; step++)
        {
            app.Add($"s{step}", step == 1 ? null : $"s{step - 1}", Chain(app, step, count));
            if (step < count)
            {
                app.Opens($"s{step}", $"next{step}", $"s{step + 1}");
            }
        }
        app.Show("s1");
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var asked = 0;
        var report = await app.ExploreAsync(modes, () => asked++);

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe());
        Assert.True(graph.Screens.Count == count, status);
        Assert.True(graph.Screens.All(screen => screen.Progress == AndroidScreenProgress.Investigated), status);
        Assert.True(asked == 0, status);
        Assert.DoesNotContain(AndroidInteractionExploration.ManuallyStopped, report.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StoppingManuallyStillReportsWhatWasTestedAndSaysItWasStoppedManually()
    {
        var rig = new Rig();
        var app = new InWindowApp(rig);
        const int count = 5;
        for (var step = 1; step <= count; step++)
        {
            app.Add($"s{step}", step == 1 ? null : $"s{step - 1}", Chain(app, step, count));
            if (step < count)
            {
                app.Opens($"s{step}", $"next{step}", $"s{step + 1}");
            }
        }
        app.Show("s1");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        // The tester stops the run once the third screen has been reached.
        app.Shown = name =>
        {
            if (name == "s3")
            {
                stop.Cancel();
            }
        };
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var report = await app.ExploreAsync(modes, () => { }, stop.Token);

        Assert.StartsWith(AndroidInteractionExploration.ManuallyStopped, report.Status, StringComparison.Ordinal);
        var graph = report.Graph!;
        Assert.Equal(AndroidScreenProgress.Investigated, graph.Screens[0].Progress);
        Assert.True(graph.Screens.Count < count, string.Join(" | ", graph.Describe()));
        Assert.Contains(rig.Markers, marker => marker.Contains("stopped manually", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StoppingWhileTheTesterIsAskedForHelpStillSaysTheRunWasStoppedManually()
    {
        // Back on the second screen does nothing. That screen is investigated where it is, and then, to send the
        // first screen's other tap, the recorder asks the tester; the tester stops the run instead.
        var rig = new Rig();
        var app = new InWindowApp(rig);
        app.Add("s1", null, [.. Chain(app, 1, 2), app.Button(2, "other", "Fixture other", new(10, 80, 290, 130))]);
        app.Add("s2", null, Chain(app, 2, 2));
        app.Opens("s1", "next1", "s2");
        app.Show("s1");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var report = await app.ExploreAsync(modes, () => stop.Cancel(), stop.Token, answer: false);

        Assert.StartsWith(AndroidInteractionExploration.ManuallyStopped, report.Status, StringComparison.Ordinal);
        Assert.NotNull(report.Graph);
    }

    /// <summary>
    /// One screen of a chain: a button to the next screen, except on the last, and a line of text with a resource name
    /// of its own, so each screen replaces the one before it with content of its own shape.
    /// </summary>
    private static AndroidTreeNode[] Chain(InWindowApp app, int step, int count)
    {
        AndroidTreeNode[] lines = [Node(20, new(10, 160, 290, 178)) with
        {
            WindowId = 11, Text = $"{Own(step)} lines", ViewId = $"fixture:id/line{step}", ClassName = "android.widget.TextView",
            ImportantForAccessibility = true
        }];
        // Each screen of the chain has controls and words of its own, as different screens do: one layout with other words
        // is one screen, and a few shared words with the same frame do not make two screens one.
        static string Own(int step) => "part" + (char)('a' + step);
        // Words are letters only, so a screen's own words differ in letters, not digits.
        return step < count ? [app.Button(1, $"next{step}", $"{Own(step)} onward", new(10, 20, 290, 70)), .. lines] : [.. lines];
    }

    [Fact]
    public async Task ATabThatChangesTheSameWindowIsAStateOfTheScreenAndIsTestedWithoutAskingTheTester()
    {
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var bar = Node(1, new(0, 0, 300, 60)) with { WindowId = 11, ClassName = "android.widget.LinearLayout" };
        AndroidTreeNode Tab(int index, string id, string label, int left, bool selected) =>
            app.Button(index, id, label, new(left, 0, left + 150, 60)) with
            {
                Parent = 1, Selected = selected, ClassName = "android.app.ActionBar$Tab"
            };
        app.Add("summary", null, bar, Tab(2, "summary", "Summary", 0, true), Tab(3, "details", "Details", 150, false),
            app.Button(4, "count", "Fixture count visits", new(10, 100, 290, 150)));
        app.Add("details", null, bar, Tab(2, "summary", "Summary", 0, false), Tab(3, "details", "Details", 150, true),
            app.Button(4, "tip", "Fixture show tip", new(10, 100, 290, 150)),
            app.Button(5, "second", "Fixture show second tip", new(10, 160, 290, 210)));
        app.Opens("summary", "details", "details");
        app.Opens("details", "summary", "summary");
        app.Show("summary");
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var asked = 0;
        var report = await app.ExploreAsync(modes, () => asked++);

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe());
        Assert.True(asked == 0, status);
        Assert.True(app.BackOnHome == 0, status);
        // The other tab is a state of the screen, not a screen of its own: it has the screen's number, is not counted, and is
        // still investigated, as a state visit of the screen.
        Assert.Equal(["Screen 1", "Screen 1, tab \"Details\""], graph.Screens.Select(screen => screen.Name));
        var details = graph.Screens[1];
        Assert.Same(graph.Home, details.StateOf);
        Assert.Equal([details], graph.States);
        Assert.Equal(1, details.Number);
        Assert.Equal(AndroidScreenRelation.Tab, details.Relation);
        Assert.Same(graph.Home, details.Parent);
        Assert.True(details.Progress == AndroidScreenProgress.Investigated, status);
        Assert.True(graph.Home.Progress == AndroidScreenProgress.Investigated, status);
        Assert.StartsWith("Found 1 screen and 0 dialogs in the app", status, StringComparison.Ordinal);
        Assert.Contains("One tab state was found", status, StringComparison.Ordinal);
        Assert.Contains("It is a state of Screen 1", status, StringComparison.Ordinal);
        Assert.Contains("Tapping \"Summary\", the tab selected before, showed Screen 1 again (observation from the trees)", status,
            StringComparison.Ordinal);
        Assert.Contains(graph.Hierarchy(), line => line.StartsWith("Screen 1 > Screen 1, tab \"Details\": a state of Screen 1, with " +
            "\"Details\" selected", StringComparison.Ordinal));
        Assert.Contains(rig.Markers, marker => marker.Contains("ended. 1 app screens and dialogs found, 1 tab state, 2 investigated.",
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task ATabStateWhoseTabRowIsCoveredIsStillPlacedOnThatStateNotOnItsScreen()
    {
        // On the second tab, a control slides content over the tab row, as a sheet that expands over a map and its tabs
        // does: Android then reports the row's tabs not visible to the user, and the same tab is still chosen. The phone is
        // still in that tab's state, not on the screen in the state of the tab first seen.
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var bar = Node(1, new(0, 0, 300, 60)) with { WindowId = 11, ClassName = "android.widget.LinearLayout" };
        AndroidTreeNode Tab(int index, string id, string label, int left, bool selected, bool shown = true) =>
            app.Button(index, id, label, new(left, 0, left + 150, 60)) with
            {
                Parent = 1, Selected = selected, ClassName = "android.app.ActionBar$Tab", VisibleToUser = shown
            };
        app.Add("summary", null, bar, Tab(2, "summary", "Summary", 0, true), Tab(3, "details", "Details", 150, false),
            app.Button(4, "count", "Fixture count visits", new(10, 100, 290, 150)));
        app.Add("details", null, bar, Tab(2, "summary", "Summary", 0, false), Tab(3, "details", "Details", 150, true),
            app.Button(4, "tip", "Fixture show tip", new(10, 100, 290, 150)),
            app.Button(5, "second", "Fixture show second tip", new(10, 160, 290, 210)));
        app.Add("covered", null, bar, Tab(2, "summary", "Summary", 0, false, shown: false),
            Tab(3, "details", "Details", 150, true, shown: false),
            app.Button(4, "tip", "Fixture show tip", new(10, 100, 290, 150)),
            app.Button(5, "second", "Fixture show second tip", new(10, 160, 290, 210)));
        app.Opens("summary", "details", "details");
        app.Opens("details", "summary", "summary");
        app.Opens("details", "tip", "covered");
        app.Opens("covered", "tip", "details");
        app.Show("summary");
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var asked = 0;
        var report = await app.ExploreAsync(modes, () => asked++);

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe());
        var placements = rig.Markers.Where(marker => marker.StartsWith("Recorder placement:", StringComparison.Ordinal) &&
            marker.Contains("state tab Details (row not visible)", StringComparison.Ordinal)).ToArray();
        Assert.True(placements.Length > 0, string.Join("\n", rig.Markers));
        // Each placement with the row covered names the state, never the screen as first seen.
        Assert.All(placements, marker => Assert.Contains("node Screen 1, tab \"Details\"", marker, StringComparison.Ordinal));
        Assert.Equal(["Screen 1", "Screen 1, tab \"Details\""], graph.Screens.Select(screen => screen.Name));
        Assert.True(asked == 0, status);
    }

    [Fact]
    public async Task ATapFromOneKnownTabToAnotherReturnsByTappingTheTabSelectedBeforeNotByBack()
    {
        // Three tabs, none below another: from the second tab, the third is a tab found before, from the first, and the
        // first is the screen the walk started on. Back on either would leave the tabs, so the way back is the tab the
        // tap's own trees say was selected before it.
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var bar = Node(1, new(0, 0, 300, 60)) with { WindowId = 11, ClassName = "android.widget.LinearLayout" };
        AndroidTreeNode Tab(int index, string id, string label, int left, bool selected) =>
            app.Button(index, id, label, new(left, 0, left + 100, 60)) with
            {
                Parent = 1, Selected = selected, ClassName = "android.app.ActionBar$Tab"
            };
        AndroidTreeNode[] Row(int chosen) =>
            [bar, Tab(2, "first", "First", 0, chosen == 2), Tab(3, "second", "Second", 100, chosen == 3), Tab(4, "third", "Third", 200, chosen == 4)];
        app.Add("first", null, [.. Row(2), app.Button(5, "count", "Fixture count visits", new(10, 100, 290, 150))]);
        app.Add("second", null, [.. Row(3), app.Button(5, "tip", "Fixture show tip", new(10, 100, 290, 150)),
            app.Button(6, "more", "Fixture show more", new(10, 160, 290, 210))]);
        app.Add("third", null, [.. Row(4), app.Button(5, "note", "Fixture add note", new(10, 100, 290, 150)),
            app.Button(6, "clear", "Fixture clear notes", new(10, 160, 290, 210)),
            app.Button(7, "share", "Fixture share notes", new(10, 220, 290, 270))]);
        foreach (var from in new[] { "first", "second", "third" })
        {
            foreach (var to in new[] { "first", "second", "third" })
            {
                app.Opens(from, to, to);
            }
        }
        var shown = new List<string>();
        app.Shown = name => shown.Add(name);
        app.Show("first");
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var asked = 0;
        var report = await app.ExploreAsync(modes, () => asked++);

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe());
        Assert.True(asked == 0, status);
        Assert.True(app.BackOnHome == 0, status);
        // The other two tabs are states of the screen the walk started on, each investigated.
        Assert.Equal(["Screen 1", "Screen 1, tab \"Second\"", "Screen 1, tab \"Third\""], graph.Screens.Select(screen => screen.Name));
        Assert.All(graph.Screens, screen => Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
        Assert.All(graph.Screens.Skip(1), screen => Assert.Equal(AndroidScreenRelation.Tab, screen.Relation));
        Assert.All(graph.Screens.Skip(1), screen => Assert.Same(graph.Home, screen.StateOf));
        // From the second tab: to the third, a tab found before, and to the first, the start, each followed by a tap on
        // the second again, not by Back, which shows nothing here.
        var walk = string.Join(" ", shown);
        Assert.True(walk.Contains("second third second", StringComparison.Ordinal), walk);
        Assert.True(walk.Contains("second first second", StringComparison.Ordinal), walk);
        Assert.DoesNotContain("Back on", status, StringComparison.Ordinal);
    }

    /// <summary>
    /// A small app whose screens are all in one Android window, as a single-activity app is: each state is the full
    /// list of nodes in that window, a tap on a button can show another state, a tap outside a panel can close it, and
    /// Back shows the state named as below, or does nothing on home.
    /// </summary>
    /// <summary>
    /// A tap opens a page in another window, and Back returns to the screen with the content of its scroll view a few
    /// pixels lower than when testing began, with no scroll event, as a page can settle a little off when shown again. The
    /// return is confirmed, so the screen as it came back is the layout from then on: the taps left are sent at the points
    /// moved with the content, not stopped as a change of layout, and the move is said.
    /// </summary>
    [Fact]
    public async Task AReturnThatShowsAContainersContentAFewPixelsOffIsTheLayoutFromThenOnAndTheTapsLeftMoveWithIt()
    {
        var rig = new Rig();
        var app = new InWindowApp(rig);
        AndroidTreeNode[] Home(int shift)
        {
            var scroll = Node(1, new(0, 60, 300, 500)) with
            {
                WindowId = 11, ClassName = "android.widget.ScrollView", ViewId = "fixture:id/root_view", Scrollable = true,
                Actions = [new(AndroidScrollContainers.ScrollForwardId, null)]
            };
            return [scroll,
                app.Button(2, "open", "Fixture open page", new(10, 80 + shift, 290, 130 + shift)) with { Parent = 1 },
                app.Button(3, "second", "Fixture second", new(10, 200 + shift, 290, 250 + shift)) with { Parent = 1 },
                app.Button(4, "third", "Fixture third", new(10, 320 + shift, 290, 370 + shift)) with { Parent = 1 }];
        }
        var title = Node(5, new(10, 100, 290, 150)) with { WindowId = 12, Text = "Fixture page title", Heading = true };
        app.Add("home", null, Home(0));
        app.Add("home moved", null, Home(9));
        app.Add("page", "home moved", title);
        app.InWindow("page", 12);
        app.Opens("home", "open", "page");
        app.Opens("home moved", "open", "page");
        app.Show("home");
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var report = await app.ExploreAsync(modes, () => { });

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers);
        var visit = report.Screens.First(entry => ReferenceEquals(entry.Screen, graph.Home));
        var input = visit.Input!;
        Assert.DoesNotContain("layout changed with no scroll event", input.Status, StringComparison.Ordinal);
        Assert.DoesNotContain("Remaining input was not sent", input.Status, StringComparison.Ordinal);
        // The taps after the return land 9 pixels lower, at the controls as they came back.
        Assert.True(app.Taps.Any(point => point.Y == 225 + 9) && app.Taps.Any(point => point.Y == 345 + 9),
            string.Join(", ", app.Taps.Select(point => $"({point.X}, {point.Y})")) + " | " + status);
        Assert.DoesNotContain(app.Taps, point => point.Y is 225 or 345);
        foreach (var words in new[] { "Fixture second", "Fixture third" })
        {
            var finding = input.Findings.Single(entry => entry.Item.Label.Contains(words, StringComparison.Ordinal));
            Assert.True(finding.TouchOutcome is not (AndroidTouchOutcome.Skipped or AndroidTouchOutcome.NotRun),
                string.Join(" | ", finding.DirectTouch));
        }
        var opening = input.Findings.Single(entry => entry.Item.Label.Contains("Fixture open page", StringComparison.Ordinal));
        const string note = "is 9 pixels further down: \"Fixture open page\" had its top at y 80 and now has it at y 89 " +
            "(observation from the trees). The return was confirmed all the same, so later checks and inputs use the screen as it " +
            "came back, with each planned point in that container moved with it.";
        Assert.Contains(opening.DirectTouch, line => line.StartsWith("After the return from the direct tap at (150, 105), between " +
            "tree", StringComparison.Ordinal) && line.Contains("read when the investigation began, and tree", StringComparison.Ordinal) &&
            line.Contains("the content of the ScrollView (view id root_view) holding \"Fixture open page\", \"Fixture second\" and " +
            "\"Fixture third\" " + note, StringComparison.Ordinal));
        Assert.Contains(input.ListScrolling, line => line.Contains(note, StringComparison.Ordinal));
        Assert.Contains(rig.Markers, marker => marker.Contains("the screen as it came back is the layout from now on",
            StringComparison.Ordinal));
    }

    private sealed class InWindowApp(Rig rig)
    {
        private readonly Dictionary<string, (string? Below, AndroidTreeNode[] Nodes)> _states = [];
        private readonly Dictionary<(string State, string Button), string> _opens = [];
        private readonly Dictionary<string, AndroidNodeBounds> _outside = [];
        private readonly Dictionary<(string State, string Button), (string To, Action Tapped, int Settles)> _late = [];
        private string? _pending;
        private int _waits;
        private long _index = 1;
        public string Current { get; private set; } = "";
        public Action<string>? Shown { get; set; }
        public int BackOnHome { get; private set; }

        public AndroidTreeNode Button(int index, string id, string label, AndroidNodeBounds bounds) => Node(index, bounds) with
        {
            WindowId = 11, Text = label, Clickable = true, ViewId = "fixture:id/" + id, ClassName = "android.widget.Button",
            ImportantForAccessibility = true
        };

        public void Add(string name, string? below, params AndroidTreeNode[] nodes) => _states[name] = (below, nodes);

        /// <summary>The nodes a state shows.</summary>
        public AndroidTreeNode[] States(string name) => _states[name].Nodes;

        private readonly Dictionary<string, int> _windows = [];

        /// <summary>Shows the state in an Android window of its own, as a page an app opens as another activity.</summary>
        public void InWindow(string state, int window) => _windows[state] = window;

        public void Opens(string state, string button, string to) => _opens[(state, button)] = to;

        public void OutsideCloses(string state, AndroidNodeBounds panel) => _outside[state] = panel;

        /// <summary>
        /// The first tap on the button shows the state only once the phone has had time to settle, as an app that answers
        /// a tap after the first read does; <paramref name="tapped"/> runs as the tap lands, as for an event the app sends then.
        /// </summary>
        /// <param name="settles">How many waits for motion to settle pass before the state shows.</param>
        public void OpensLate(string state, string button, string to, Action tapped, int settles = 1) =>
            _late[(state, button)] = (to, tapped, settles);

        /// <summary>Shows the state a late tap opened, if one is waiting and its waits have passed.</summary>
        public void ShowLate()
        {
            if (_pending is { } to && --_waits <= 0)
            {
                _pending = null;
                Show(to);
            }
        }

        public void Show(string name)
        {
            Current = name;
            var window = _windows.GetValueOrDefault(name, 11);
            rig.PublishWindows(++_index, [App with
            {
                Id = window, Bounds = Viewport, Layer = 0, Active = true, Focused = true, AccessibilityFocused = true,
                TransitionTimeMilliseconds = 1,
                Items = [Node(0, Viewport) with { WindowId = window }, .. _states[name].Nodes.Select(node => node with { WindowId = window })]
            }]);
            Shown?.Invoke(name);
        }

        public void Reshow() => Show(Current);

        /// <summary>Each tap the recorder sent, in turn.</summary>
        public List<AndroidInteractionPoint> Taps { get; } = [];

        public void Tap(AndroidInteractionPoint point)
        {
            Taps.Add(point);
            static bool Inside(AndroidNodeBounds box, AndroidInteractionPoint at) =>
                at.X >= box.Left && at.X < box.Right && at.Y >= box.Top && at.Y < box.Bottom;
            var hit = _states[Current].Nodes.LastOrDefault(node => node.Clickable && Inside(node.Bounds, point));
            if (hit is not null && _late.Remove((Current, hit.ViewId!.Split('/')[^1]), out var late))
            {
                // Late once: later taps on the button show the state at once, as an app whose next screen is loaded.
                _opens[(Current, hit.ViewId!.Split('/')[^1])] = late.To;
                (_pending, _waits) = (late.To, late.Settles);
                late.Tapped();
            }
            else if (hit is not null && _opens.TryGetValue((Current, hit.ViewId!.Split('/')[^1]), out var to))
            {
                Show(to);
            }
            else if (hit is null && _outside.TryGetValue(Current, out var panel) && !Inside(panel, point) &&
                _states[Current].Below is { } below)
            {
                Show(below);
            }
        }

        public void Back()
        {
            if (_states[Current].Below is { } below)
            {
                Show(below);
                return;
            }
            BackOnHome++;
        }

        /// <param name="scrolled">
        /// When set, the recorder can scroll, and each scroll action or drag it sends is given the state shown then; nothing
        /// moves.
        /// </param>
        /// <param name="configure">When set, configures the service before the run, as wiring a scripted model.</param>
        /// <param name="discovered">When set, given the state shown each time the model is asked to read the screen.</param>
        public Task<AndroidAppExplorationReport> ExploreAsync(ModeRig modes, Action asked, CancellationToken? token = null,
            bool answer = true, Action<string>? scrolled = null, Action<AndroidInteractionExploration>? configure = null,
            Action<string>? discovered = null)
        {
            var service = rig.Service(() => throw new InvalidOperationException());
            configure?.Invoke(service);
            if (scrolled is not null)
            {
                service.ConfigureScrolling((_, _, _, _) =>
                    {
                        scrolled(Current);
                        return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000));
                    }, (_, _, _, _, _) =>
                    {
                        scrolled(Current);
                        return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000));
                    });
            }
            service.ConfigureInvestigation((_, point, kind, _) =>
            {
                if (kind == AndroidInvestigationInput.Tap)
                {
                    Tap(point);
                }
                return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                    Started + 200_000_000));
            }, () => modes, _ => Task.CompletedTask, (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched",
                Started + 50_000_000)), _ =>
                {
                    ShowLate();
                    return Task.CompletedTask;
                });
            service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(150), token => Task.Delay(20, token));
            return NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) =>
                {
                    discovered?.Invoke(Current);
                    return Task.FromResult(ArrivalApp.Discover(snapshot));
                },
                (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(Rematch(snapshot, proposals)),
                (_, _) =>
                {
                    asked();
                    if (answer)
                    {
                        Show(_states.Keys.First());
                    }
                    return Task.FromResult(answer);
                }, rig.Marker, null, token ?? TestContext.Current.CancellationToken));
        }
    }
}
