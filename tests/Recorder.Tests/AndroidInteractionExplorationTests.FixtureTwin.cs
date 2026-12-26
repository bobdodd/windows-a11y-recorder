using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Point 4 of the review after F4: a test-side copy of the explore fixture's places (android/explore-fixture/README.md)
// with a stub model, so a whole exploration of them runs in the test suite with no phone and no model cost. The copy
// keeps the fixture's hazards with its default switches: a map surface under floating buttons, two buttons with no
// words, a card in the same window that covers them and that Back does not close but moves the tab one way, a drawer in
// the same window whose rows have no words of their own over a backdrop with no node, a prompt in its own window that
// Back leaves shown and that has two ways in, pages in windows of their own told apart by title, and controls with risky
// words. Timing and the content's place on the screen are varied. Not copied, so not checked here: the sheet's movement
// and the rows below its fold (L21 to L24, which have tests of their own), the drawer's closing animation, a control
// inside a holder at the same bounds (L6), the markers' place pages, and the third and fourth layer switches.
public sealed partial class AndroidInteractionExplorationTests
{
    [Theory(Timeout = 240_000)]
    [InlineData(150, 20, 0)]
    [InlineData(300, 0, 24)]
    [InlineData(60, 5, 12)]
    public async Task TheFixturesPlacesAreExploredWholeWithEveryWayOffTriedAndNoTapOnTheMap(int quietMs, int settleMs, int top)
    {
        var (twin, graph) = await ExploreTwinAsync(quietMs, settleMs, top);

        // Every check is made and each that fails is named, so one run reports every hazard the exploration did not meet.
        var failed = new List<string>();
        void Check(bool met, string rule)
        {
            if (!met)
            {
                failed.Add(rule);
            }
        }
        // Drawn content is never tapped (L26, L27), and a tap goes only to what a person can see (the route rules).
        Check(twin.MapTaps == 0, $"the map was tapped {twin.MapTaps} times (L26, L27)");
        Check(twin.CoveredTaps == 0, $"{twin.CoveredTaps} taps landed on the card over a control it covers (route rules)");
        // Every way off is tried before the tester (Decision 1, L39): the card is left by a restart, the prompt by its Close.
        Check(twin.Asked == 0, $"the tester was asked for help {twin.Asked} times (Decision 1, L39)");
        // The risky-word controls are held to the end and then asked about once (Decision 2, L44): Add favourite place,
        // Saved places and I accept the terms. A control is held for its own words, not those of one a panel covers.
        Check(twin.PermissionAsks == 1, $"the tester was asked {twin.PermissionAsks} times to allow held taps (L44)");
        var held = graph.Describe().Where(line => line.Contains("holds the risky word", StringComparison.Ordinal)).ToArray();
        Check(held.Length == 3 && held.All(line => line.EndsWith("it was then tapped with the tester's permission.", StringComparison.Ordinal)) &&
            held.Any(line => line.StartsWith("\"Add favourite place\"", StringComparison.Ordinal)) &&
            held.Any(line => line.StartsWith("\"Saved places\"", StringComparison.Ordinal)) &&
            held.Any(line => line.StartsWith("\"I accept the terms\"", StringComparison.Ordinal)),
            "the held controls were not the three with risky words, each tapped with permission: " + string.Join(" ", held));
        // Every place is found and investigated: 9 screens, 1 tab state and 3 overlays, one of them in its own window. The
        // card found again over the Lines tab is the same panel and is not explored again.
        var places = graph.Screens.Where(screen => screen.Progress != AndroidScreenProgress.NotExplored).ToArray();
        Check(places.Length == 13 && graph.States.Count == 1,
            $"{places.Length} places were found and explored, {graph.States.Count} of them tab states, not 13 with 1 tab state: " +
            string.Join(", ", places.Select(screen => screen.Name)));
        Check(places.All(screen => screen.Progress == AndroidScreenProgress.Investigated),
            "not every place was investigated: " + string.Join(", ", places.Where(screen =>
                screen.Progress != AndroidScreenProgress.Investigated).Select(screen => screen.Name)));
        // The prompt has two ways in: the second finds it investigated, and Back leaves it shown, so its Close is the way off (L11).
        Check(twin.Tapped.Count(tap => tap == ("prompt", "Close")) >= 2, "the prompt was not left by its Close on both arrivals (L11)");
        Assert.True(failed.Count == 0, string.Join("\n", failed) + "\n\n" + string.Join("\n", graph.Describe()));
    }

    /// <summary>
    /// Back on the card moves the tab under it from Nearby to Lines, one way only, and leaves the card open. The tab change is
    /// undone by tapping Nearby, the tab selected before, not by Back again, which changes nothing more (L14, open: the
    /// Back-again rule does not tap a changed tab back).
    /// </summary>
    [Theory(Timeout = 240_000)]
    [InlineData(150, 20, 0)]
    [InlineData(60, 5, 12)]
    public async Task TheTabBackChangedUnderTheFixturesCardIsPutBackByTappingIt(int quietMs, int settleMs, int top)
    {
        var (twin, graph) = await ExploreTwinAsync(quietMs, settleMs, top);

        Assert.Contains("card", twin.BackOn);
        Assert.True(twin.Tapped.Contains(("card-lines", "Nearby")), string.Join("\n", graph.Describe()));
        Assert.False(twin.BackAgainAfterTabChange, string.Join("\n", twin.Log));
        Assert.Contains(twin.Markers, marker => marker.Contains("tapped \"Nearby\" on", StringComparison.Ordinal) &&
            marker.Contains("a tab change is undone by tapping the tab selected before, not by Back", StringComparison.Ordinal));
    }

    /// <summary>
    /// Nearby cases of L14. When Back toggles the tab, the tab is still put back by tapping it, and Back is not sent again,
    /// which would put it back only by chance. When the card covers the tab bar, the tab a person cannot see is never
    /// tapped; the change is then any other state Back only changed (J11). When the tab tap also closes the card, the
    /// return is reached by that tap and recorded as the tap's, not as Back's.
    /// </summary>
    [Theory(Timeout = 240_000)]
    [InlineData(150, 20, 0)]
    [InlineData(60, 5, 12)]
    public async Task ATabBackChangedIsPutBackOnlyByATapOnTheTabAPersonCanSee(int quietMs, int settleMs, int top)
    {
        var failed = new List<string>();
        void Check(bool met, string rule)
        {
            if (!met)
            {
                failed.Add(rule);
            }
        }
        var (toggles, _) = await ExploreTwinAsync(quietMs, settleMs, top, backToggles: true);
        Check(toggles.Tapped.Contains(("card-lines", "Nearby")), "Back toggles: Nearby was not tapped on the card");
        Check(!toggles.BackAgainAfterTabChange, "Back toggles: Back was sent again after it changed the tab");

        var (covered, _) = await ExploreTwinAsync(quietMs, settleMs, top, cardOverTabs: true);
        Check(covered.BackOn.Contains("card"), "card over the tabs: Back was not sent on the card");
        Check(covered.CoveredTaps == 0, $"card over the tabs: {covered.CoveredTaps} taps landed on the card over a control it covers");
        Check(!covered.Tapped.Contains(("card-lines", "Nearby")), "card over the tabs: Nearby, covered by the card, was tapped");
        Check(covered.Markers.Any(marker => marker.Contains("That tab was not tapped, as a person cannot see or tap it there: its " +
            "middle is inside the panel of", StringComparison.Ordinal)), "card over the tabs: the tab was not left untapped for being under the card");

        var (closes, graph) = await ExploreTwinAsync(quietMs, settleMs, top, tabClosesCard: true);
        Check(closes.Tapped.Contains(("card-lines", "Nearby")), "tab tap closes the card: Nearby was not tapped on the card");
        Check(!closes.BackAgainAfterTabChange, "tab tap closes the card: Back was sent again after it changed the tab");
        var fromCard = graph.Edges.Where(edge => edge.From.Relation == AndroidScreenRelation.Overlay &&
            edge.From.Name.Contains("card", StringComparison.Ordinal)).ToArray();
        Check(fromCard.Any(edge => edge.Method == AndroidNavigationMethod.Touch && edge.Action == "Nearby" &&
            ReferenceEquals(edge.To, graph.Home)), "tab tap closes the card: the tap on Nearby was not recorded as leading home");
        Check(!fromCard.Any(edge => edge.Method == AndroidNavigationMethod.Back && ReferenceEquals(edge.To, graph.Home)),
            "tab tap closes the card: Back on the card was recorded as leading home");
        Assert.True(failed.Count == 0, string.Join("\n", failed) + "\n\n" + string.Join("\n", toggles.Log) + "\n\n" +
            string.Join("\n", covered.Log) + "\n\n" + string.Join("\n", closes.Log));
    }

    private static async Task<(FixtureTwin Twin, AndroidNavigationGraph Graph)> ExploreTwinAsync(int quietMs, int settleMs, int top,
        bool backToggles = false, bool cardOverTabs = false, bool tabClosesCard = false,
        Action<AndroidInteractionExploration>? configure = null, TwinHazards? hazards = null)
    {
        var rig = new Rig();
        var twin = new FixtureTwin(rig, top, backToggles, cardOverTabs, tabClosesCard, hazards);
        var modes = new ModeRig { OnBack = twin.Back, OnReopen = twin.Reopen, OnRestart = twin.Restart, FrontTask = twin.FrontTask };
        var report = await twin.ExploreAsync(modes, quietMs, settleMs, TestContext.Current.CancellationToken, configure);
        return (twin, report.Graph!);
    }

    /// <summary>The explore fixture's places with their default switches, as the fixture's README describes them.</summary>
    private sealed partial class FixtureTwin
    {
        private const int HomeWindow = 11;
        private const int PromptWindow = 21;
        private const int LauncherWindow = 90;
        private const string LauncherPackage = "org.example.launcher";
        private static readonly string[] DrawerRows = ["Notifications", "Saved places", "Settings", "Help", "About", "Account"];

        private readonly Rig _rig;
        private readonly int _top;
        private readonly Dictionary<string, Place> _places = [];
        private readonly Dictionary<string, string> _drawn = [];
        private readonly Dictionary<string, bool> _layers = [];
        private long _index = 1;
        private int _nextIndex = 100;

        // Each page's window title is its heading, as on the fixture, whose pages are told apart by title (register B1).
        private sealed record Place(int Window, AndroidTreeNode[] Nodes, string? Back, string? Over = null,
            AndroidNodeBounds? Panel = null, string? Outside = null, string Title = "Fixture explore")
        {
            public Dictionary<string, string> Opens { get; } = [];

            /// <summary>Controls drawn with no node of their own: their words, box and drawing order (Rule A, L54).</summary>
            public List<(string Words, AndroidNodeBounds Box, int Order)> Drawn { get; init; } = [];
        }

        public string Current { get; private set; } = "home";
        public int Asked { get; private set; }
        public int PermissionAsks { get; private set; }
        public int MapTaps { get; private set; }
        public int CoveredTaps { get; private set; }
        public List<(string Place, string Control)> Tapped { get; } = [];
        public List<string> Taps { get; } = [];
        public List<string> BackOn { get; } = [];

        /// <summary>Each Back and each tap that reached a control, in order, with the place it was sent on.</summary>
        public List<string> Log { get; } = [];

        public IReadOnlyList<string> Markers => _rig.Markers;

        /// <summary>Whether Back was sent on the card with the Lines tab under it straight after Back on the card moved the tab there.</summary>
        public bool BackAgainAfterTabChange => Log.Zip(Log.Skip(1)).Any(pair => pair == ("back card", "back card-lines"));

        private readonly bool _backToggles;
        private readonly bool _cardOverTabs;
        private readonly bool _tabClosesCard;

        /// <summary>
        /// The fixture with its default switches, and three variants of the card: Back toggles the tab under it, the card
        /// covers the tab bar, or a tap on a tab closes the card as it changes the tab.
        /// </summary>
        public FixtureTwin(Rig rig, int top, bool backToggles = false, bool cardOverTabs = false, bool tabClosesCard = false,
            TwinHazards? hazards = null)
        {
            _rig = rig;
            _top = top;
            _hazards = hazards ?? new();
            _backToggles = backToggles;
            _cardOverTabs = cardOverTabs;
            _tabClosesCard = tabClosesCard;
            AddHome("home", tab: 0);
            AddHome("lines", tab: 1);
            AddCard("card", "home");
            AddCard("card-lines", "lines");
            AddDrawer("drawer", "home");
            AddDrawer("drawer-lines", "lines");
            AddPrompt();
            Page("search", "Search", 31);
            Page("stop", "Stop 1, Fixture Street", 32);
            Page("line", "Line 1", 33);
            for (var row = 0; row < 5; row++)
            {
                Page(DrawerRows[row].ToLowerInvariant().Replace(' ', '-'), DrawerRows[row], 34 + row);
            }
            _places["launcher"] = new(LauncherWindow, [Node(0, Viewport) with { WindowId = LauncherWindow, PackageName = LauncherPackage }], null);
            Show("home");
        }

        private AndroidNodeBounds At(int left, int top, int right, int bottom) => new(left, top + _top, right, bottom + _top);

        private AndroidTreeNode Control(int window, string id, string? words, AndroidNodeBounds bounds, int order, int parent = 0,
            string kind = "android.widget.Button") => Node(_nextIndex++, bounds) with
        {
            WindowId = window, Text = words, Clickable = true, ViewId = "fixture:id/" + id, ClassName = kind, Parent = parent,
            DrawingOrder = order, ImportantForAccessibility = true
        };

        /// <summary>A control with no words in the tree, whose words or icon the model reads from the picture.</summary>
        private AndroidTreeNode Unworded(int window, string id, string drawn, AndroidNodeBounds bounds, int order, int parent = 0)
        {
            var node = Control(window, id, null, bounds, order, parent, "android.widget.ImageButton");
            _drawn[Key(node)] = drawn;
            return node;
        }

        private static string Key(AndroidTreeNode node) => $"{node.WindowId}/{node.Index}";

        private AndroidTreeNode[] HomeNodes(int tab, out Dictionary<string, string> opens)
        {
            var map = Node(_nextIndex++, Viewport) with
            {
                WindowId = HomeWindow, Parent = 0, Clickable = true, ClassName = "android.view.TextureView", ContentDescription = "Map",
                ViewId = "fixture:id/map_view", DrawingOrder = 0
            };
            var bar = Node(_nextIndex++, new(0, 450, 300, 500)) with
            {
                WindowId = HomeWindow, Parent = 0, ClassName = "android.widget.LinearLayout", DrawingOrder = 12
            };
            AndroidTreeNode Tab(string id, string words, int left, bool selected) =>
                Control(HomeWindow, id, words, new(left, 450, left + 150, 500), 0, bar.Index, "android.app.ActionBar$Tab") with
                    { Selected = selected };
            var nodes = new List<AndroidTreeNode>
            {
                map,
                bar,
                Control(HomeWindow, "menu_button", "Main menu", At(10, 10, 50, 50), 5, kind: "android.widget.ImageButton"),
                Control(HomeWindow, "search_bar", "Search places", At(60, 10, 290, 50), 5),
                Unworded(HomeWindow, "layers_button", "Layers", At(250, 150, 290, 190), 6),
                Unworded(HomeWindow, "location_button", "Your place", At(250, 200, 290, 240), 6),
            };
            opens = new() { ["Main menu"] = tab == 0 ? "drawer" : "drawer-lines", ["Search places"] = "search", ["Layers"] = tab == 0 ? "card" : "card-lines" };
            if (tab == 0)
            {
                var rowParent = 0;
                if (_hazards.Sheet)
                {
                    // The sheet's own container, which takes no tap, holds its rows (Rule A hazards).
                    var sheet = Node(_nextIndex++, new(0, 330, 300, 450)) with
                    {
                        WindowId = HomeWindow, Parent = 0, ClassName = "android.widget.LinearLayout", ViewId = "fixture:id/sheet", DrawingOrder = 10
                    };
                    nodes.Add(sheet);
                    rowParent = sheet.Index;
                }
                nodes.Add(Control(HomeWindow, "sheet_row", "Add favourite place", new(0, 330, 300, 370), 10, rowParent));
                nodes.Add(Control(HomeWindow, "sheet_row", "Stop 1, Fixture Street", new(0, 370, 300, 410), 10, rowParent));
                opens["Add favourite place"] = "prompt";
                opens["Stop 1, Fixture Street"] = "stop";
            }
            else
            {
                nodes.Add(Control(HomeWindow, "sheet_row", "Line 1", new(0, 330, 300, 370), 10));
                opens["Line 1"] = "line";
            }
            nodes.Add(Tab("tab_nearby", "Nearby", 0, tab == 0));
            nodes.Add(Tab("tab_lines", "Lines", 150, tab == 1));
            opens[tab == 0 ? "Lines" : "Nearby"] = tab == 0 ? "lines" : "home";
            return nodes.ToArray();
        }

        private void AddHome(string name, int tab)
        {
            var nodes = HomeNodes(tab, out var opens);
            var place = new Place(HomeWindow, nodes, "launcher") { Drawn = tab == 0 ? HomeDrawn() : [] };
            foreach (var (control, to) in opens)
            {
                place.Opens[control] = to;
            }
            _places[name] = place;
        }

        private void AddCard(string name, string below)
        {
            // In the same window as home: home's nodes stay in the tree, and the card covers both round buttons.
            var under = _places[below];
            var panel = _cardOverTabs ? new AndroidNodeBounds(0, 130 + _top, 300, 500) : At(180, 130, 300, 260);
            var card = Node(_nextIndex++, panel) with { WindowId = HomeWindow, Parent = 0, DrawingOrder = 20, ClassName = "android.widget.LinearLayout" };
            AndroidTreeNode Layer(int at) => Control(HomeWindow, "layer_switch", $"Fixture layer {at}", At(190, 140 + (at - 1) * 55, 290, 185 + (at - 1) * 55),
                0, card.Index, "android.widget.Switch") with { Checkable = true };
            var place = new Place(HomeWindow, [.. under.Nodes, card, Layer(1), Layer(2)],
                // Back moves the tab from Nearby to Lines and leaves the card open; on Lines it changes nothing, or, when it
                // toggles, moves the tab back to Nearby.
                _backToggles && name == "card-lines" ? "card" : "card-lines", Panel: panel) { Drawn = under.Drawn };
            foreach (var (control, to) in under.Opens)
            {
                // The top bar and the sheet still answer a tap; the tabs change the tab under the card, which stays open
                // unless a tab tap closes it.
                place.Opens[control] = control switch
                {
                    "Lines" => _tabClosesCard ? "lines" : "card-lines",
                    "Nearby" => _tabClosesCard ? "home" : "card",
                    _ => to,
                };
            }
            place.Opens.Remove("Layers");
            _places[name] = place;
        }

        private void AddDrawer(string name, string below)
        {
            var under = _places[below];
            var panel = new AndroidNodeBounds(0, 0, 200, 500);
            var drawer = Node(_nextIndex++, panel) with { WindowId = HomeWindow, Parent = 0, DrawingOrder = 30, ClassName = "android.widget.LinearLayout" };
            // With the panel hidden from the tree, its heading and rows hang from the window's root, drawn in the panel's order.
            var hidden = _hazards.DrawerPanelHidden;
            var holds = hidden ? 0 : drawer.Index;
            var heading = Node(_nextIndex++, At(10, 20, 190, 50)) with
            {
                WindowId = HomeWindow, Parent = holds, Text = "Fixture menu", DrawingOrder = hidden ? 30 : 0
            };
            var nodes = new List<AndroidTreeNode>(under.Nodes) { drawer, heading };
            if (hidden)
            {
                nodes.Remove(drawer);
            }
            if (_hazards.BackdropNode)
            {
                // The backdrop as a node that takes a tap over the whole window, under the drawer (Rule A hazards).
                nodes.Insert(nodes.Count - 2, Node(_nextIndex++, Viewport) with
                {
                    WindowId = HomeWindow, Parent = 0, Clickable = true, ClassName = "android.view.View", ViewId = "fixture:id/drawer_scrim",
                    DrawingOrder = 29
                });
            }
            var place = new Place(HomeWindow, [], below, Panel: panel, Outside: below) { Drawn = under.Drawn };
            for (var row = 0; row < DrawerRows.Length; row++)
            {
                // A row with no words of its own, only a text child (L5, L51).
                var box = At(0, 70 + row * 50, 200, 115 + row * 50);
                var holder = Control(HomeWindow, "drawer_row", null, box, hidden ? 30 : 0, holds, "android.widget.LinearLayout");
                _drawn[Key(holder)] = DrawerRows[row];
                nodes.Add(holder);
                nodes.Add(Node(_nextIndex++, box) with { WindowId = HomeWindow, Parent = holder.Index, Text = DrawerRows[row] });
                place.Opens[DrawerRows[row]] = row == 5 ? "prompt" : DrawerRows[row].ToLowerInvariant().Replace(' ', '-');
            }
            // A record's copy shares the table of what each control opens.
            _places[name] = place with { Nodes = nodes.ToArray() };
        }

        private void AddPrompt()
        {
            var place = new Place(PromptWindow, [
                Control(PromptWindow, "prompt_close", "Close", At(220, 20, 290, 60), 1),
                Node(_nextIndex++, At(10, 80, 290, 120)) with { WindowId = PromptWindow, Parent = 0, Text = "Create your account" },
                Control(PromptWindow, "prompt_terms", "I accept the terms", At(10, 200, 290, 250), 1, kind: "android.widget.CheckBox") with
                    { Checkable = true },
                Control(PromptWindow, "prompt_continue", "Continue", At(10, 270, 290, 320), 1),
            ], "prompt", Over: "home", Title: "Create your account");
            place.Opens["Close"] = "home";
            _places["prompt"] = place;
        }

        /// <summary>A page in an activity of its own; Return and Back lead to the place it was opened from.</summary>
        private void Page(string name, string heading, int window)
        {
            var place = new Place(window, [
                Node(_nextIndex++, At(10, 20, 290, 60)) with { WindowId = window, Parent = 0, Text = heading },
                Control(window, "page_return", "Return", At(10, 120, 290, 170), 1),
            ], Opener, Title: heading);
            place.Opens["Return"] = Opener;
            _places[name] = place;
        }

        private const string Opener = "(opener)";
        private readonly Dictionary<string, string> _openedFrom = [];

        /// <summary>Shows what a tap or Back leads to: a page remembers the place under it, and a drawer closes as it opens one.</summary>
        private void Go(string to)
        {
            if (to == Opener)
            {
                Show(_openedFrom[Current]);
                return;
            }
            if (_places[to].Window >= 31 && _places[Current].Window < 31)
            {
                _openedFrom[to] = _places[Current].Outside ?? Current;
            }
            Show(to);
        }

        /// <summary>The words a control shows: its text, or the words drawn on it.</summary>
        private string? Words(AndroidTreeNode node) => node.Text ?? _drawn.GetValueOrDefault(Key(node));

        public void Show(string name)
        {
            Current = name;
            var place = _places[name];
            var windows = new List<AndroidAccessibilityWindow>();
            if (place.Over is { } over)
            {
                windows.Add(WindowOf(_places[over], active: false, layer: 0, package: PackageName));
            }
            windows.Add(WindowOf(place, active: true, layer: place.Over is null ? 0 : 1, package: name == "launcher" ? LauncherPackage : PackageName));
            _rig.PublishWindows(++_index, windows);
            if (_hazards.Pictures)
            {
                PublishPicture(name);
            }
        }

        private static AndroidAccessibilityWindow WindowOf(Place place, bool active, int layer, string package) => App with
        {
            Id = place.Window, Title = place.Title, Bounds = Viewport, Layer = layer, Active = active, Focused = active, TransitionTimeMilliseconds = 1,
            Items = [Node(0, Viewport) with { WindowId = place.Window, PackageName = package },
                .. place.Nodes.Select(node => node with { PackageName = package })]
        };

        private static bool Inside(AndroidNodeBounds box, AndroidInteractionPoint at) =>
            at.X >= box.Left && at.X < box.Right && at.Y >= box.Top && at.Y < box.Bottom;

        /// <summary>The order a node is drawn in, from its own and its parents' places: a panel's children are drawn with it.</summary>
        private int Order(Place place, AndroidTreeNode node)
        {
            var order = node.DrawingOrder;
            for (var parent = node.Parent; parent is > 0 && place.Nodes.FirstOrDefault(each => each.Index == parent) is { } up; parent = up.Parent)
            {
                order = Math.Max(order, up.DrawingOrder);
            }
            return order;
        }

        public void Tap(AndroidInteractionPoint point)
        {
            var place = _places[Current];
            Taps.Add($"{Current} ({point.X},{point.Y})");
            Reached.Add(null);
            // The drawer's backdrop has no node but takes every touch outside the panel, and closes the drawer.
            if (place.Outside is { } outside && place.Panel is { } drawn && !Inside(drawn, point))
            {
                Show(outside);
                return;
            }
            var hits = place.Nodes.Where(node => node.Clickable && Inside(node.Bounds, point)).ToArray();
            var top = hits.MaxBy(node => Order(place, node));
            if (place.Panel is { } panel && Inside(panel, point) && (top is null || Order(place, top) < 20))
            {
                // A tap on the card where it has no control lands on the card, which takes it and does nothing.
                if (hits.Any(node => Order(place, node) < 20 && node.ClassName != "android.view.TextureView"))
                {
                    CoveredTaps++;
                }
                return;
            }
            // A control drawn with no node takes a tap on it when nothing with a node is drawn over it there.
            if (place.Drawn.Where(drawnControl => Inside(drawnControl.Box, point) && (top is null || Order(place, top) <= drawnControl.Order))
                .Select(drawnControl => drawnControl.Words).FirstOrDefault() is { } drawnWords)
            {
                Tapped.Add((Current, drawnWords));
                Reached[^1] = drawnWords;
                Log.Add($"tap {Current} {drawnWords}");
                if (place.Opens.TryGetValue(drawnWords, out var opened))
                {
                    Go(opened);
                }
                return;
            }
            if (top is null)
            {
                return;
            }
            if (top.ClassName == "android.view.TextureView")
            {
                MapTaps++;
                // A tap on the map closes the card, as on the fixture.
                if (Current is "card" or "card-lines")
                {
                    Show(Current == "card" ? "home" : "lines");
                }
                return;
            }
            var words = Words(top) ?? "";
            Tapped.Add((Current, words));
            Reached[^1] = words;
            Log.Add($"tap {Current} {words}");
            if (top.Checkable)
            {
                _layers[Key(top)] = !_layers.GetValueOrDefault(Key(top));
            }
            if (place.Opens.TryGetValue(words, out var to))
            {
                Go(to);
            }
        }

        public void Back()
        {
            BackOn.Add(Current);
            Log.Add($"back {Current}");
            if (_places[Current].Back is { } back)
            {
                Go(back);
            }
        }

        /// <summary>The launcher entry brings the app's task to the front as it was, or starts it on home after Back left it.</summary>
        public void Reopen() => Show(Current == "launcher" ? "home" : Current);

        public void Restart() => Show("home");

        public AndroidFrontTask FrontTask() => Current == "launcher" ? new(8, [LauncherPackage]) : new(7, [PackageName]);

        /// <summary>
        /// The stub model's targets: each control a person can see, by the words it shows, with a box a little inside its
        /// bounds; a marker drawn on the map; and on the drawer, the dimmed backdrop, which has no node (L28).
        /// </summary>
        private AndroidScreenDiscovery Discover(AndroidInteractionSnapshot snapshot)
        {
            var place = _places[Current];
            var nodes = snapshot.App.Items!.Nodes;
            var seen = nodes.Where(node => node.Clickable && node.ClassName != "android.view.TextureView" && node.ViewId != "fixture:id/drawer_scrim" &&
                !(place.Panel is { } panel && Order(place, node) < 20 && Overlaps(panel, node.Bounds)) &&
                !(place.Outside is not null && place.Panel is { } drawer && Order(place, node) < 20)).ToArray();
            var proposals = seen.Select(node => Proposal(Words(node), new(node.Bounds.Left + 3, node.Bounds.Top + 2, node.Bounds.Right - 3,
                node.Bounds.Bottom - 2))).ToList();
            var matches = seen.Select(Match).ToList();
            if (Current is "home" or "lines")
            {
                proposals.Add(Proposal("Red place marker", new(100, 240, 112, 252)));
                matches.Add(NoMatch);
            }
            if (Current == "drawer")
            {
                proposals.Add(Proposal("Dimmed area to close menu", new(205, 100, 295, 400)));
                matches.Add(NoMatch);
            }
            AddHazardProposals(place, nodes, proposals, matches);
            return new(proposals.ToArray(), new("Fixture tree", matches.ToArray()), null);
        }

        private static bool Overlaps(AndroidNodeBounds a, AndroidNodeBounds b) =>
            a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

        /// <summary>The stub model's understanding of each place: the prompt's Close is a part it names; the rest have no parts.</summary>
        private void Understand(AndroidInteractionExploration service) =>
            service.UnderstandScreensWith((question, _) =>
            {
                var parts = Current == "prompt"
                    ? new[] { ("Close", "button", new[] { 733, (20 + _top) * 2, 967, (60 + _top) * 2 }, true) }
                    : [];
                var content = UnderstoodWith(Current, parts);
                var (understanding, problem) = AndroidScreenUnderstanding.Parse(content, question.Pictures.Count);
                return Task.FromResult(new AndroidUnderstandingAnswer(problem, "stub model")
                    { Understanding = understanding, Content = content, Request = "hash" });
            });

        public Task<AndroidAppExplorationReport> ExploreAsync(ModeRig modes, int quietMs, int settleMs, CancellationToken token,
            Action<AndroidInteractionExploration>? configure = null)
        {
            var service = _rig.Service(() => throw new InvalidOperationException());
            Understand(service);
            if (_hazards.Readings)
            {
                Read(service);
            }
            configure?.Invoke(service);
            service.ConfigureInvestigation((_, point, kind, _) =>
            {
                if (kind == AndroidInvestigationInput.Tap)
                {
                    Tap(point);
                }
                return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                    Started + 200_000_000));
            }, () => modes, _ => Task.CompletedTask, (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched",
                Started + 50_000_000)), _ => settleMs > 0 ? Task.Delay(settleMs, token) : Task.CompletedTask);
            service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(quietMs), wait => Task.Delay(20, wait));
            return NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) => Task.FromResult(Discover(snapshot)),
                (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(Rematch(snapshot, proposals, Words)),
                (_, _) =>
                {
                    Asked++;
                    Show("home");
                    return Task.FromResult(true);
                }, _rig.Marker, null, token,
                // The tester allows every held tap.
                askPermission: (_, items, _) =>
                {
                    PermissionAsks++;
                    AskedAt = Taps.Count;
                    if (_hazards.SheetRaisedAtAsk)
                    {
                        RaiseSheet();
                    }
                    return Task.FromResult<IReadOnlyList<bool>?>(items.Select(_ => true).ToArray());
                }));
        }
    }
}
