using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

public sealed partial class AndroidPlacementTests
{
    private const string PackageName = "org.example.synthetic";
    private static readonly AndroidNodeBounds Display = new(0, 0, 1080, 2400);

    [Fact]
    public void ATabIsChosenByTheMarkThatSinglesOneOut()
    {
        // Every tab is marked selected, one alone is checked: the checked one is the tab shown.
        var tree = Evidence(Screen("alpha", "Alpha", tabs: ["One", "Two", "Three"], chosen: 1, everySelected: true));
        Assert.Equal("Two", tree.Fact("tab"));
        Assert.Single(tree.Tabs);
    }

    [Fact]
    public void ATabRowScrolledOffTheScreenStillNamesItsChosenTabAndSaysTheRowIsNotVisible()
    {
        // Content that slides over the row, or scrolls it off the top, leaves the same tab chosen: the label alone names
        // the tab, and the fact says the row is not visible.
        var shown = Evidence(Screen("alpha", "Alpha", tabs: ["One", "Two"], chosen: 1));
        var hidden = Evidence(Screen("alpha", "Alpha", tabs: ["One", "Two"], chosen: 1, rowShown: false));
        Assert.Equal("Two", shown.Fact("tab"));
        Assert.Equal("Two (row not visible)", hidden.Fact("tab"));
        Assert.Equal(("One | Two", "Two", true), Assert.Single(shown.Tabs));
        Assert.Equal(("One | Two", "Two", false), Assert.Single(hidden.Tabs));
    }

    [Fact]
    public void ARowWithNoneOrSeveralChosenIsNotATabRow()
    {
        var tree = Evidence(Screen("alpha", "Alpha", tabs: ["One", "Two"], chosen: -1));
        Assert.Null(tree.Fact("tab"));
        Assert.Empty(tree.Tabs);
    }

    [Fact]
    public void AnotherTabPanelIsAStateOfTheSameScreen()
    {
        var resolver = Resolver();
        var first = Learn(resolver, Evidence(Screen("alpha", "Alpha", tabs: ["One", "Two"], chosen: 0, panel: "first_panel", panelWords: "Saved places")));
        var placement = resolver.Place(Evidence(Screen("alpha", "Alpha", tabs: ["One", "Two"], chosen: 1, panel: "second_panel", panelWords: "Transit lines")));
        Assert.Equal(AndroidPlacementVerdict.Known, placement.Verdict);
        Assert.Same(first, placement.Place);
        Assert.Contains("tab", placement.Ranked[0].States);
    }

    [Fact]
    public void ScreensSharingAFrameWithAnotherSheetHeaderAreAnotherPlace()
    {
        // Every screen shows the same map frame round its sheet; only the sheet's own header tells them apart.
        var resolver = Resolver();
        var alpha = Learn(resolver, Evidence(Screen("alpha", "Alpha points")));
        Learn(resolver, Evidence(Screen("gamma", "Gamma lines")));
        var placement = resolver.Place(Evidence(Screen("beta", "Beta stations")));
        Assert.NotEqual(AndroidPlacementVerdict.Known, placement.Verdict);
        Assert.Same(alpha, resolver.Place(Evidence(Screen("alpha", "Alpha points"))).Place);
    }

    [Fact]
    public void APartVisibleInOneTreeAndHiddenInTheOtherIsAStateNotAnotherPlace()
    {
        // The sheet pulled up over the map: the map frame stays in the tree, reported as not visible.
        var resolver = Resolver();
        var alpha = Learn(resolver, Evidence(Screen("alpha", "Alpha points")));
        Learn(resolver, Evidence(Screen("beta", "Beta stations")));
        var placement = resolver.Place(Evidence(Screen("alpha", "Alpha points", frameShown: false)));
        Assert.Equal(AndroidPlacementVerdict.Known, placement.Verdict);
        Assert.Same(alpha, placement.Place);
        Assert.Contains("shown parts", placement.Ranked[0].States);
    }

    [Fact]
    public void AListsItemWordsAndAnEditableFieldsWordsDoNotDecideThePlace()
    {
        var a = Evidence(Screen("alpha", "Alpha points", items: ["North stop", "South stop"], field: "Typed words"));
        var b = Evidence(Screen("alpha", "Alpha points", items: ["East depot", "West depot", "Harbour"], field: "Other entry"));
        Assert.Equal(1, AndroidTreeChannel.Score(a, b, AndroidTreeChannel.Weights.Even), 3);
    }

    [Fact]
    public void AnotherWindowTitleFailsTheGate()
    {
        var a = Evidence(Screen("alpha", "Alpha points"));
        var b = Evidence(Screen("alpha", "Alpha points"), title: "Another title");
        Assert.False(AndroidTreeChannel.Gate(a, b));
        Assert.Equal(0, AndroidTreeChannel.Score(a, b, AndroidTreeChannel.Weights.Even));
    }

    [Fact]
    public void PartsEveryPlaceHoldsWeighLessThanPartsOfOnePlace()
    {
        var resolver = Resolver();
        Learn(resolver, Evidence(Screen("alpha", "Alpha points")));
        resolver.Learn(Evidence(Screen("beta", "Beta stations")), null, decided: true, 0, "test");
        var weights = new AndroidTreeChannel.Weights(resolver.Places);
        var shared = resolver.Places[0].References[0].Evidence.Visible.Intersect(resolver.Places[1].References[0].Evidence.Visible).First();
        var own = resolver.Places[0].References[0].Evidence.Visible.Except(resolver.Places[1].References[0].Evidence.Visible).First();
        Assert.True(weights.Shape(shared) < weights.Shape(own));
    }

    [Fact]
    public void TheKeyboardsAreaIsLeftOutAndATreeWithTheKeyboardUpIsAState()
    {
        var screen = Screen("alpha", "Alpha points", field: "");
        var keyboard = new AndroidLiveWindowSnapshot(new AndroidAccessibilityWindow
        {
            Id = 9, Type = AndroidKeyboard.WindowType, TypeName = "TYPE_INPUT_METHOD", Bounds = new(0, 1500, 1080, 2400), Layer = 3
        }, null);
        var up = AndroidPlaceEvidence.Of(1, screen, PackageName, [screen, keyboard], settled: false);
        Assert.Equal("shown", up.Fact("keyboard"));
        var down = Evidence(screen);
        // The list's items under the keyboard are hidden, which explains the difference.
        Assert.Equal(1, AndroidTreeChannel.Score(up, down, AndroidTreeChannel.Weights.Even), 3);
        Assert.Contains("keyboard", AndroidTreeChannel.Explain(up, down));
    }

    [Fact]
    public void ATreeSettlesOnlyWhenItStaysTheSameForTheWait()
    {
        var wait = TimeSpan.FromSeconds(1);
        var second = TimeSpan.TicksPerSecond;
        AndroidSettle.Reading At(double seconds, string content, bool keyboard = false, bool partial = false) =>
            new((long)(seconds * second), content, keyboard, partial);
        Assert.True(AndroidSettle.Settled([At(0, "a"), At(0.5, "a"), At(1.2, "b")], 0, wait));
        Assert.False(AndroidSettle.Settled([At(0, "a"), At(0.5, "b"), At(2, "b")], 0, wait));
        Assert.False(AndroidSettle.Settled([At(0, "a", keyboard: true), At(2, "a")], 0, wait));
        Assert.False(AndroidSettle.Settled([At(0, "a", partial: true), At(2, "a")], 0, wait));
        // With no later tree, only the present moment past the wait settles it.
        Assert.False(AndroidSettle.Settled([At(0, "a")], 0, wait));
        Assert.True(AndroidSettle.Settled([At(0, "a")], 0, wait, now: 2 * second));
        Assert.False(AndroidSettle.Settled([At(0, "a")], 0, wait, now: second / 2));
    }

    [Fact]
    public void AnUnsettledTreeMakesAPlaceButASettledOneReplacesItsReference()
    {
        var resolver = Resolver();
        var place = resolver.Learn(Evidence(Screen("alpha", "Alpha points")) with { Settled = false }, null, decided: true, 0, "first");
        Assert.False(place.References.Single().Settled);
        var again = Evidence(Screen("alpha", "Alpha points"));
        var placement = resolver.Place(again);
        resolver.Learn(again, placement.Place, decided: true, 1, "second");
        Assert.True(place.References.Single().Settled);
    }

    [Fact]
    public void ANewStateFactAddsAReferenceAndTheSameFactsDoNot()
    {
        var resolver = Resolver();
        var place = Learn(resolver, Evidence(Screen("alpha", "Alpha", tabs: ["One", "Two"], chosen: 0)));
        Learn(resolver, Evidence(Screen("alpha", "Alpha", tabs: ["One", "Two"], chosen: 0)));
        Assert.Single(place.References);
        Learn(resolver, Evidence(Screen("alpha", "Alpha", tabs: ["One", "Two"], chosen: 1)));
        Assert.Equal(2, place.References.Count);
    }

    [Fact]
    public void APanelThatMarksTheScreenBehindNotImportantIsAnOverlayOverIt()
    {
        var resolver = Resolver();
        var screen = Learn(resolver, Evidence(Screen("alpha", "Alpha points")));
        var menu = Learn(resolver, Evidence(Screen("alpha", "Alpha points", behindPanel: true)));
        Assert.NotSame(screen, menu);
        Assert.Equal(AndroidPlaceKind.Overlay, menu.Kind);
        Assert.Equal(screen.Number, menu.Over);
    }

    [Fact]
    public void ADismissablePanelOverAWordlessBackdropIsAnOverlay()
    {
        var resolver = Resolver();
        var screen = Learn(resolver, Evidence(Screen("alpha", "Alpha points")));
        AndroidTreeNode[] nodes =
        [
            Node(0, null, "android.widget.FrameLayout", Display),
            Node(1, 0, "android.view.View", Display) with { Clickable = true, ImportantForAccessibility = false },
            Node(2, 0, "android.widget.FrameLayout", new(0, 1800, 1080, 2400)) with { Dismissable = true },
            Node(3, 2, "android.widget.TextView", new(40, 1850, 1040, 1950)) with { Text = "Notice for this stop" }
        ];
        var sheet = Learn(resolver, Evidence(Window(5, "Fixture app", nodes)));
        Assert.Equal(AndroidPlaceKind.Overlay, sheet.Kind);
        Assert.Equal(screen.Number, sheet.Over);
    }

    [Fact]
    public void AWindowOverAnotherWindowOfTheAppIsAnOverlay()
    {
        var resolver = Resolver();
        var app = Screen("alpha", "Alpha points");
        var screen = Learn(resolver, Evidence(app));
        var dialog = Window(2, "Fixture dialog", [Node(0, null, "android.widget.FrameLayout", new(100, 800, 980, 1600), window: 2),
            Node(1, 0, "android.widget.Button", new(140, 1400, 940, 1500), window: 2) with { Text = "OK", Clickable = true }]) with
        {
            Window = new AndroidAccessibilityWindow { Id = 2, Type = 1, TypeName = "TYPE_APPLICATION", Title = "Fixture dialog", Bounds = new(100, 800, 980, 1600), Layer = 5 }
        };
        var place = Learn(resolver, AndroidPlaceEvidence.Of(2, dialog, PackageName, [app, dialog], settled: true));
        Assert.Equal(AndroidPlaceKind.Overlay, place.Kind);
        Assert.Equal(screen.Number, place.Over);
    }

    [Fact]
    public void TwoPlacesTooCloseToTellApartLeaveThePlacementUndecided()
    {
        var resolver = Resolver(new() { Accept = 0.8, Margin = 0.5, Low = 0.1 });
        Learn(resolver, Evidence(Screen("alpha", "Alpha points")));
        // A second place, made apart from the first by hand, that differs from it by one small part.
        resolver.Learn(Evidence(Screen("alpha", "Alpha points", extra: "Filter")), null, decided: true, 0, "test");
        var placement = resolver.Place(Evidence(Screen("alpha", "Alpha points")));
        Assert.Equal(AndroidPlacementVerdict.Undecided, placement.Verdict);
        Assert.Null(placement.Place);
        Assert.Contains("cannot decide alone", placement.Reason);
        Assert.NotNull(resolver.TreeOnlyChoice(placement));
    }

    [Fact]
    public void AnotherAppInFrontIsItsOwnPlace()
    {
        var resolver = Resolver();
        Learn(resolver, Evidence(Screen("alpha", "Alpha points")));
        var other = AndroidPlaceEvidence.Outside(3, "org.example.other", 4);
        var placement = resolver.Place(other);
        Assert.Equal(AndroidPlacementVerdict.OtherApp, placement.Verdict);
        var place = resolver.Learn(other, placement.Place, decided: true, 3, "other");
        Assert.Equal(AndroidPlaceKind.OtherApp, place.Kind);
        Assert.Same(place, resolver.Place(other).Place);
    }

    private static AndroidPlacementResolver Resolver(AndroidPlacementSettings? settings = null) => new(PackageName, settings ?? new());

    private static AndroidPlace Learn(AndroidPlacementResolver resolver, AndroidPlaceEvidence tree, AndroidPlace? place = default)
    {
        var placement = resolver.Place(tree);
        var decided = placement.Verdict != AndroidPlacementVerdict.Undecided;
        return resolver.Learn(tree, place ?? (decided ? placement.Place : resolver.TreeOnlyChoice(placement)), decided, 0, "test");
    }

    private static AndroidPlaceEvidence Evidence(AndroidLiveWindowSnapshot window, string? title = null)
    {
        if (title is not null)
        {
            window = window with { Window = window.Window with { Title = title } };
        }
        return AndroidPlaceEvidence.Of(1, window, PackageName, [window], settled: true);
    }

    /// <summary>
    /// A synthetic screen of the kind many apps use: a map drawn on a surface with a button over it, and a sheet below with
    /// its own header, an optional tab row and panel, an optional field and a list.
    /// </summary>
    private static AndroidLiveWindowSnapshot Screen(string header, string title, string[]? tabs = null, int chosen = 0,
        bool everySelected = false, string panel = "panel", string panelWords = "Panel words", string[]? items = null,
        string? field = null, bool frameShown = true, bool behindPanel = false, string? extra = null, bool rowShown = true)
    {
        var nodes = new List<AndroidTreeNode>
        {
            Node(0, null, "android.widget.FrameLayout", Display),
            Node(1, 0, "android.view.TextureView", new(0, 0, 1080, 1000)) with { VisibleToUser = frameShown, ContentDescription = "Map" },
            Node(2, 1, "android.view.View", new(500, 400, 560, 460)) with { ContentDescription = "Marker", VisibleToUser = frameShown },
            Node(3, 0, "android.widget.ImageButton", new(40, 200, 170, 330)) with { ContentDescription = "Locate me", Clickable = true, VisibleToUser = frameShown, ViewId = PackageName + ":id/locate" },
            Node(4, 0, "android.view.ViewGroup", new(0, 1000, 1080, 2400)) with { ViewId = PackageName + ":id/sheet" },
            Node(5, 4, "android.view.ViewGroup", new(0, 1000, 1080, 1100)) with { ViewId = PackageName + $":id/{header}_header" },
            Node(6, 5, "android.widget.TextView", new(40, 1010, 1040, 1090)) with { Text = title, ViewId = PackageName + $":id/{header}_title" }
        };
        var next = 7;
        if (tabs is not null)
        {
            var row = next++;
            nodes.Add(Node(row, 4, "android.view.ViewGroup", new(0, 1100, 1080, 1200)) with { ViewId = PackageName + ":id/tabs" });
            for (var at = 0; at < tabs.Length; at++)
            {
                nodes.Add(Node(next++, row, "android.widget.RadioButton", new(at * 300, 1100, at * 300 + 290, 1200)) with
                {
                    Text = tabs[at], Clickable = true, Checkable = true, Checked = at == chosen ? "checked" : "unchecked",
                    Selected = everySelected, VisibleToUser = rowShown
                });
            }
            var page = next++;
            nodes.Add(Node(page, 4, "android.view.ViewGroup", new(0, 1200, 1080, 2400)) with { ViewId = PackageName + $":id/{panel}" });
            nodes.Add(Node(next++, page, "android.widget.TextView", new(40, 1220, 1040, 1300)) with { Text = panelWords, ViewId = PackageName + $":id/{panel}_text" });
        }
        if (field is not null)
        {
            nodes.Add(Node(next++, 4, "android.widget.EditText", new(40, 1300, 1040, 1400)) with { Text = field, Editable = true, Clickable = true, ViewId = PackageName + ":id/entry" });
        }
        if (extra is not null)
        {
            nodes.Add(Node(next++, 5, "android.widget.Button", new(800, 1010, 1040, 1090)) with { Text = extra, Clickable = true, ViewId = PackageName + ":id/extra" });
        }
        var list = next++;
        nodes.Add(Node(list, 4, "androidx.recyclerview.widget.RecyclerView", new(0, 1400, 1080, 2400)) with { Scrollable = true, ViewId = PackageName + ":id/list" });
        foreach (var (item, at) in (items ?? ["First item", "Second item"]).Select((item, at) => (item, at)))
        {
            nodes.Add(Node(next++, list, "android.widget.TextView", new(40, 1500 + at * 300, 1040, 1700 + at * 300)) with { Text = item, Clickable = true, ViewId = PackageName + ":id/row" });
        }
        if (behindPanel)
        {
            // An in-window panel over the screen: the screen stays in the tree, marked not important.
            nodes = nodes.Select(node => node.Parent is null ? node : node with { ImportantForAccessibility = false }).ToList();
            var drawer = next++;
            nodes.Add(Node(drawer, 0, "android.widget.LinearLayout", new(0, 0, 800, 2400)) with { ViewId = PackageName + ":id/drawer" });
            nodes.Add(Node(next++, drawer, "android.widget.TextView", new(40, 200, 760, 300)) with { Text = "Settings", Clickable = true, ViewId = PackageName + ":id/drawer_item" });
            nodes.Add(Node(next++, drawer, "android.widget.TextView", new(40, 300, 760, 400)) with { Text = "Help", Clickable = true, ViewId = PackageName + ":id/drawer_item" });
        }
        return Window(1, "Fixture app", [.. nodes]);
    }

    private static AndroidLiveWindowSnapshot Window(int id, string? title, AndroidTreeNode[] nodes) =>
        new(new AndroidAccessibilityWindow { Id = id, Type = 1, TypeName = "TYPE_APPLICATION", Title = title, Bounds = Display },
            new AndroidLiveTreeItems(1, 0, nodes, Truncated: false, MissingChildren: 0));

    private static AndroidTreeNode Node(int index, int? parent, string className, AndroidNodeBounds bounds, int window = 1) => new()
    {
        Index = index,
        Parent = parent,
        Depth = parent is null ? 0 : 1,
        WindowId = window,
        PackageName = PackageName,
        ClassName = className,
        Bounds = bounds,
        Checked = "unchecked",
        VisibleToUser = true,
        ImportantForAccessibility = true,
        Enabled = true
    };
}
