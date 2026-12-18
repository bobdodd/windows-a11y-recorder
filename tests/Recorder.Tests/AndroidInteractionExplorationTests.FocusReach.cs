using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// Focus behind an open overlay and content the swipes never reached (plan: focus behind an open overlay, and content the
/// swipes never reached): what the tree says is drawn over a stop, what a stop reads, the texts a complete swipe pass
/// missed, the model's answer held to its form, and findings that keep every measured failure whatever the model says.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    private static AndroidTreeNode Reach(int index, int? parent, AndroidNodeBounds bounds, string? text = null, string? description = null,
        bool important = true, bool clickable = false, int children = 0, int drawing = 0) => new()
    {
        Index = index, Parent = parent, WindowId = App.Id, Bounds = bounds, PackageName = PackageName, VisibleToUser = true,
        Checked = "unchecked", Enabled = true, Text = text, ContentDescription = description, ImportantForAccessibility = important,
        Clickable = clickable, ChildCount = children, DrawingOrder = drawing
    };

    [Fact]
    public void FocusCriteriaAreNamedInOnePlace()
    {
        Assert.Equal("WCAG 2.4.3 Focus Order", AndroidFocusCriteria.FocusOrder);
        Assert.Equal("WCAG 2.4.11 Focus Not Obscured (Minimum)", AndroidFocusCriteria.FocusNotObscured);
        Assert.Equal("WCAG 1.3.2 Meaningful Sequence", AndroidFocusCriteria.MeaningfulSequence);
        Assert.Equal("WCAG 1.3.1 Info and Relationships", AndroidFocusCriteria.InfoAndRelationships);
    }

    [Fact]
    public void CoverCountsOnlyLaterDrawnContentThatShowsSomething()
    {
        var root = Reach(0, null, new(0, 0, 300, 500), children: 2);
        var stop = Reach(1, 0, new(0, 0, 100, 100), text: "Fixture field", clickable: true);
        var menu = Reach(2, 0, new(0, 0, 100, 80), text: "Fixture menu");

        // Drawn after the stop, over 80 percent of its box.
        var cover = AndroidFocusReach.Cover(stop, [root, stop, menu]);
        Assert.Equal(80, cover?.Percent);
        Assert.Equal(new AndroidNodeBounds(0, 0, 100, 80), cover?.Box);
        // Less than half covered is not asked about.
        Assert.Null(AndroidFocusReach.Cover(stop, [root, stop, menu with { Bounds = new(0, 0, 100, 40) }]));
        // Drawn before the stop by tree order, or by Android's drawing order when the two differ.
        Assert.Null(AndroidFocusReach.Cover(stop with { Index = 2 }, [root, menu with { Index = 1 }, stop with { Index = 2 }]));
        Assert.Null(AndroidFocusReach.Cover(stop with { DrawingOrder = 2 }, [root, stop with { DrawingOrder = 2 }, menu with { DrawingOrder = 1 }]));
        // A see-through container, the stop's own child, and the stop's ancestor do not cover it.
        Assert.Null(AndroidFocusReach.Cover(stop, [root, stop, menu with { Text = null, ImportantForAccessibility = false, ChildCount = 1 }]));
        Assert.Null(AndroidFocusReach.Cover(stop, [root, stop, menu with { Parent = 1 }]));
        // An empty host with no children, spanning the whole window, is not taken to cover anything; one that responds to a
        // tap, as a scrim that closes a menu, is.
        var host = Reach(3, 0, new(0, 0, 300, 500));
        Assert.Null(AndroidFocusReach.Cover(stop, [root, stop, host]));
        Assert.Equal(100, AndroidFocusReach.Cover(stop, [root, stop, host with { Clickable = true }])?.Percent);
        Assert.Null(AndroidFocusReach.Cover(stop, [root with { Text = "Fixture screen" }, stop]));
        // Two later pieces count together, without counting their overlap twice.
        var banner = Reach(3, 0, new(0, 40, 100, 100), description: "Fixture banner");
        Assert.Equal(100, AndroidFocusReach.Cover(stop, [root, stop, menu with { Bounds = new(0, 0, 100, 60) }, banner])?.Percent);
    }

    [Fact]
    public void OutsidePanelUsesTheStopsCentreAndLeavesOutTheWindowsOwnContainers()
    {
        AndroidNodeBounds panel = new(0, 300, 300, 500);
        Assert.True(AndroidFocusReach.OutsidePanel(new(0, 100, 100, 150), panel));
        Assert.False(AndroidFocusReach.OutsidePanel(new(0, 350, 100, 400), panel));
        Assert.False(AndroidFocusReach.OutsidePanel(new(0, 0, 300, 500), panel));
        Assert.False(AndroidFocusReach.OutsidePanel(new(0, 100, 100, 150), null));
    }

    [Fact]
    public void AStopReadsItsWordedChildrenDownToTheNextControlUnlessItHasItsOwnDescription()
    {
        var card = Reach(0, null, new(0, 0, 300, 200), clickable: true, children: 3);
        var title = Reach(1, 0, new(0, 0, 300, 50), text: "Fixture title");
        var hidden = Reach(2, 0, new(0, 50, 300, 100), text: "Fixture detail", important: false);
        var button = Reach(3, 0, new(0, 100, 300, 200), clickable: true, children: 1);
        var inner = Reach(4, 3, new(0, 100, 300, 200), text: "Fixture action");
        IReadOnlyList<AndroidTreeNode> tree = [card, title, hidden, button, inner];

        Assert.Equal([0, 1], AndroidFocusReach.Reads(card, tree).Select(node => node.Index));
        Assert.Equal([0], AndroidFocusReach.Reads(card with { ContentDescription = "Fixture card" }, tree).Select(node => node.Index));
    }

    [Fact]
    public void ACompleteSwipePassListsTheVisibleTextItNeverReachedOrSpoke()
    {
        AndroidNodeBounds window = new(0, 0, 300, 500);
        var root = Reach(0, null, window, children: 4);
        var reached = Reach(1, 0, new(0, 0, 300, 50), text: "Fixture reached", clickable: true);
        var said = Reach(2, 0, new(0, 50, 300, 100), text: "Fixture spoken");
        var missed = Reach(3, 0, new(0, 100, 300, 150), text: "Fixture missed");
        var notImportant = Reach(4, 0, new(0, 150, 300, 200), text: "Fixture unexposed", important: false);
        var offScreen = Reach(5, 0, new(0, 600, 300, 650), text: "Fixture below");
        IReadOnlyList<AndroidTreeNode> tree = [root, reached, said, missed, notImportant, offScreen];

        var result = AndroidFocusReach.Check(null, tree, window, null, _ => false, node => node.Index == 1, ["FIXTURE   spoken now"], false);

        Assert.Null(result.NotChecked);
        Assert.Equal(4, result.Checked);
        Assert.Equal(["Fixture missed", "Fixture unexposed"], result.Unreached.Select(text => text.Words));
        Assert.Equal([1, 2], result.Unreached.Select(text => text.Item));
        Assert.Equal(["Fixture missed"], result.Skipped.Select(text => text.Words));
        Assert.Equal(["Fixture unexposed"], result.HiddenFromServices.Select(text => text.Words));
        Assert.Contains("or when TalkBack spoke its words during the pass (observation from TalkBack's log)", result.How, StringComparison.Ordinal);
        // With a panel open, only the text inside it should be reached; content that changes by itself is left out.
        Assert.Equal(["Fixture unexposed"], AndroidFocusReach.Check(null, tree, window, new(0, 140, 300, 300), _ => false, _ => false, [], false)
            .Unreached.Select(text => text.Words));
        Assert.Empty(AndroidFocusReach.Check(null, tree, window, null, _ => true, _ => false, [], false).Unreached);
    }

    [Fact]
    public void ASwipePassThatDidNotRunToItsEndOrLostSpeechIsNotChecked()
    {
        AndroidNodeBounds window = new(0, 0, 300, 500);
        IReadOnlyList<AndroidTreeNode> tree = [Reach(0, null, window, text: "Fixture text")];

        var stopped = AndroidFocusReach.Check("the swipes stopped before the pass ran to its end", tree, window, null, _ => false, _ => false, [], false);
        var cut = AndroidFocusReach.Check(null, tree, window, null, _ => false, _ => false, [], true);
        var unspoken = AndroidFocusReach.Check(null, tree, window, null, _ => false, _ => false, null, false);

        Assert.Equal("the pass did not run to its end: the swipes stopped before the pass ran to its end", stopped.NotChecked);
        Assert.Empty(stopped.Unreached);
        Assert.Equal("some of what TalkBack spoke during the pass was not kept, so the texts it reached are not all known", cut.NotChecked);
        Assert.Null(unspoken.NotChecked);
        Assert.Contains("TalkBack's speech was not collected, so it was not used", unspoken.How, StringComparison.Ordinal);
        var order = AndroidFocusOrder.Measure("Swipe", [Shown(1, 0, 0, 100, 50)], rightToLeft: false) with { Reach = stopped };
        Assert.Equal(["Not checked: the pass did not run to its end: the swipes stopped before the pass ran to its end."],
            AndroidFocusOrderReport.UnreachedFindings(order).Select(finding => finding.Text));
        Assert.Equal("Content the swipes never reached: not checked, the pass did not run to its end: the swipes stopped before the pass " +
            "ran to its end.", AndroidFocusOrderReport.ReachLine(order));
    }

    [Fact]
    public void FocusAnswerIsHeldToOneJudgementForEachHiddenStopAndUnreachedText()
    {
        const string hidden = """{"pass":"Tab","stop":1,"visibility":"entirely_hidden","hidden_by":"a menu","overlay":"modal","confidence":"high","evidence":"x"}""";
        const string text = """{"item":1,"overlay":"no_overlay","information":"unique","confidence":"medium","evidence":"y"}""";
        IReadOnlyList<(string, int)> stops = [("Tab", 1)];
        IReadOnlyList<int> texts = [1];
        var (answer, problem) = AndroidFocusAnswer.Parse($$"""{"departures":[],"hidden":[{{hidden}}],"unreached":[{{text}}]}""", [], stops, texts);
        Assert.Null(problem);
        Assert.Equal("modal", answer!.Hidden.Single().Overlay);
        Assert.Equal("a menu", answer.Hidden.Single().HiddenBy);
        Assert.Equal("unique", answer.Unreached.Single().Information);
        string[] wrong =
        [
            $$"""{"departures":[],"hidden":[],"unreached":[{{text}}]}""",
            $$"""{"departures":[],"hidden":[{{hidden}},{{hidden}}],"unreached":[{{text}}]}""",
            $$"""{"departures":[],"hidden":[{{hidden}}],"unreached":[]}""",
            $$"""{"departures":[],"hidden":[{{hidden.Replace("modal", "blocking", StringComparison.Ordinal)}}],"unreached":[{{text}}]}""",
            $$"""{"departures":[],"hidden":[{{hidden.Replace("entirely_hidden", "gone", StringComparison.Ordinal)}}],"unreached":[{{text}}]}""",
            $$"""{"departures":[],"hidden":[{{hidden.Replace("\"stop\":1", "\"stop\":2", StringComparison.Ordinal)}}],"unreached":[{{text}}]}""",
            $$"""{"departures":[],"hidden":[{{hidden.Replace("a menu", new string('m', AndroidFocusAnswer.HiddenByLimit + 1), StringComparison.Ordinal)}}],"unreached":[{{text}}]}""",
            $$"""{"departures":[],"hidden":[{{hidden}}],"unreached":[{{text.Replace("unique", "rare", StringComparison.Ordinal)}}]}""",
            $$"""{"departures":[],"hidden":[{{hidden}}],"unreached":[{{text.Replace("no_overlay", "drawer", StringComparison.Ordinal)}}]}""",
            $$"""{"departures":[],"hidden":[{{hidden}}],"unreached":[{{text.Replace("\"overlay\":\"no_overlay\",", "", StringComparison.Ordinal)}}]}""",
            $$"""{"departures":[],"hidden":[{{hidden}}],"unreached":[{{text.Replace("\"item\":1", "\"item\":2", StringComparison.Ordinal)}}]}""",
            $$"""{"departures":[],"hidden":[{{hidden}}],"unreached":[{{text.Replace("}", ",\"more\":1}", StringComparison.Ordinal)}}]}""",
        ];
        Assert.All(wrong, content => Assert.NotNull(AndroidFocusAnswer.Parse(content, [], stops, texts).Problem));
    }

    private static AndroidFocusOrderResult HiddenPass(string method, string visibility, string overlay)
    {
        var stop = Shown(1, 0, 0, 100, 50) with { Cover = new AndroidFocusCover("\"Fixture menu\"", new(0, 0, 100, 50), 100) };
        var order = AndroidFocusOrder.Measure(method, [stop, Shown(2, 0, 100, 100, 150)], rightToLeft: false);
        order.Judging = new(null, "fixture", [])
            { Hidden = [new(method, 1, visibility, "the fixture menu", overlay, "high", "The fixture's menu is open.")] };
        return order;
    }

    [Fact]
    public void FocusBehindAModalOverlayAndOnHiddenContentAreAtomicFindings()
    {
        var tab = HiddenPass("Tab", "entirely_hidden", "modal");
        Assert.Single(tab.Hidden);
        var findings = AndroidFocusOrderReport.HiddenFindings(tab);

        Assert.Equal([AndroidFocusFinding.Outside, AndroidFocusFinding.Hidden], findings.Select(finding => finding.List));
        Assert.Equal("Failure of WCAG 2.4.3 Focus Order: Tab focus reached stop 1, \"Fixture stop 1\", outside the open overlay, where content " +
            "drawn after it covers 100 percent of its box, most of it \"Fixture menu\" at [0,0,100,50] (measurement from the tree's drawing " +
            "order and bounds). The model judged the overlay modal, so focus should stay inside it until it closes (high confidence): The " +
            "fixture's menu is open (inferred by the model).", findings[0].Text);
        Assert.StartsWith("Failure of WCAG 2.4.11 Focus Not Obscured (Minimum): Tab focus reached stop 1, \"Fixture stop 1\", which the model " +
            "judged entirely hidden by the fixture menu (high confidence)", findings[1].Text, StringComparison.Ordinal);

        // The screen reader's focus is not keyboard focus, so a swipe stop entirely hidden is listed without 2.4.11.
        var swipe = AndroidFocusOrderReport.HiddenFindings(HiddenPass("Swipe", "entirely_hidden", "no_overlay")).Single();
        Assert.StartsWith("Listed without a success criterion: TalkBack focus reached stop 1", swipe.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Failure", swipe.Text, StringComparison.Ordinal);
        var partly = AndroidFocusOrderReport.HiddenFindings(HiddenPass("Tab", "partly_hidden", "not_modal"));
        Assert.StartsWith("Not a failure: Tab focus reached stop 1", partly[0].Text, StringComparison.Ordinal);
        Assert.StartsWith("For review, not a failure: Tab focus reached stop 1", partly[1].Text, StringComparison.Ordinal);

        // With no judgement, the measured stop is listed for review, not as a failure.
        var unjudged = HiddenPass("Tab", "entirely_hidden", "modal");
        unjudged.Judging = null;
        var review = AndroidFocusOrderReport.HiddenFindings(unjudged).Single();
        Assert.StartsWith("For review: Tab focus reached stop 1", review.Text, StringComparison.Ordinal);
        Assert.EndsWith("The model was not asked whether it is hidden, so it is not reported as a failure.", review.Text, StringComparison.Ordinal);

        Assert.StartsWith("Focus behind open overlays and on hidden content: 2 stops were under content drawn after them or outside an open " +
            "panel (measurement from the trees). Of these, the model judged 1 stop outside an overlay it judged modal, each a failure of " +
            "WCAG 2.4.3 Focus Order; 1 Tab stop entirely hidden, each a failure of WCAG 2.4.11 Focus Not Obscured (Minimum); 1 swipe stop " +
            "entirely hidden, listed without a success criterion; and 0 stops partly hidden, listed for review (inferred by the model).",
            AndroidFocusOrderReport.ReachSummary([[tab, HiddenPass("Swipe", "entirely_hidden", "no_overlay")]]), StringComparison.Ordinal);
    }

    [Fact]
    public void TextTheSwipesNeverReachedStaysAFailureWhateverTheModelSays()
    {
        AndroidFocusReachResult reach = new(null, 3,
            [new(1, "Fixture missed", new(0, 100, 300, 150), false), new(2, "Fixture unexposed", new(0, 150, 300, 200), true)], "fixture rule");
        var order = AndroidFocusOrder.Measure("Swipe", [Shown(1, 0, 0, 100, 50)], rightToLeft: false) with { Reach = reach };
        order.Judging = new(null, "fixture", [])
        {
            Unreached = [new(1, "no_overlay", "available_elsewhere", "medium", "A reached button says it."), new(2, "not_modal", "unique", "high", "Only here.")]
        };

        var findings = AndroidFocusOrderReport.UnreachedFindings(order).Select(finding => finding.Text).ToArray();

        Assert.Equal([AndroidUnreachedFinding.Skipped, AndroidUnreachedFinding.HiddenFromServices],
            AndroidFocusOrderReport.UnreachedFindings(order).Select(finding => finding.Kind));
        Assert.Equal(2, findings.Length);
        Assert.Equal("Failure of WCAG 1.3.2 Meaningful Sequence: \"Fixture missed\" at [0,100,300,150] is shown on the screen and in the " +
            "accessibility tree, but the swipe pass, which ran to its end, never reached it (measurement from the tree; observation from the " +
            "swipes; fixture rule). The model judged that its information is available elsewhere on the screen (medium confidence): A reached " +
            "button says it (inferred by the model). It stays a failure: someone using a screen reader still does not meet it where it is shown.",
            findings[0]);
        Assert.StartsWith("Failure of WCAG 1.3.1 Info and Relationships: \"Fixture unexposed\" at [0,150,300,200] is shown on the screen, but " +
            "Android reports it as not important for accessibility", findings[1], StringComparison.Ordinal);
        Assert.EndsWith("The model judged that it carries information found nowhere else on the screen (high confidence): Only here (inferred " +
            "by the model).", findings[1], StringComparison.Ordinal);
        Assert.Equal("Content the swipes never reached: 2 texts of 3 visible on the screen as testing began (fixture rule).",
            AndroidFocusOrderReport.ReachLine(order));
        Assert.Contains("1 swipe pass of 1 ran to its end and was checked, finding 1 failure of WCAG 1.3.2 Meaningful Sequence and 1 failure " +
            "of WCAG 1.3.1 Info and Relationships", AndroidFocusOrderReport.ReachSummary([[order]]), StringComparison.Ordinal);
    }

    [Fact]
    public void TextTheModelJudgesBehindAModalOverlayIsNotAFailure()
    {
        AndroidFocusReachResult reach = new(null, 2, [new(1, "Fixture behind", new(900, 100, 1000, 150), true)], "fixture rule");
        var order = AndroidFocusOrder.Measure("Swipe", [Shown(1, 0, 0, 100, 50)], rightToLeft: false) with { Reach = reach };
        order.Judging = new(null, "fixture", []) { Unreached = [new(1, "modal", "unique", "high", "The fixture's drawer is open.")] };

        var finding = AndroidFocusOrderReport.UnreachedFindings(order).Single();

        Assert.Equal(AndroidUnreachedFinding.BehindOverlay, finding.Kind);
        Assert.StartsWith("Not a failure: \"Fixture behind\" at [900,100,1000,150] is shown on the screen", finding.Text, StringComparison.Ordinal);
        Assert.EndsWith("but the model judged that it lies behind an open overlay that is modal, so the swipes should not reach it while the " +
            "overlay is open (high confidence): The fixture's drawer is open (inferred by the model).", finding.Text, StringComparison.Ordinal);
        Assert.Contains("finding 0 failures of WCAG 1.3.2 Meaningful Sequence and 0 failures of WCAG 1.3.1 Info and Relationships (measurement " +
            "from the trees and observation from the swipes), and 1 text the model judged to lie behind an open modal overlay, not failures",
            AndroidFocusOrderReport.ReachSummary([[order]]), StringComparison.Ordinal);
    }

    [Fact]
    public void TextTheSwipesNeverReachedWithNoJudgementIsListedForReview()
    {
        AndroidFocusReachResult reach = new(null, 2, [new(1, "Fixture unexposed", new(0, 100, 300, 150), true)], "fixture rule");
        var order = AndroidFocusOrder.Measure("Swipe", [Shown(1, 0, 0, 100, 50)], rightToLeft: false) with { Reach = reach };

        var finding = AndroidFocusOrderReport.UnreachedFindings(order).Single();

        Assert.Equal(AndroidUnreachedFinding.ForReview, finding.Kind);
        Assert.StartsWith("For review: \"Fixture unexposed\" at [0,100,300,150] is shown on the screen, Android reports it as not important " +
            "for accessibility, and the swipe pass, which ran to its end, never reached it", finding.Text, StringComparison.Ordinal);
        Assert.EndsWith("The model was not asked whether it lies behind an open modal overlay, and the tree alone cannot tell, so it is not " +
            "reported as a failure.", finding.Text, StringComparison.Ordinal);
        order.Judging = new("its answer was not JSON", "fixture", []);
        Assert.Contains("The model gave no usable answer on whether it lies behind an open modal overlay (its answer was not JSON)",
            AndroidFocusOrderReport.UnreachedFindings(order).Single().Text, StringComparison.Ordinal);
        Assert.Contains("and 1 text with no judgement from the model on whether an open modal overlay hides it, listed for review",
            AndroidFocusOrderReport.ReachSummary([[order]]), StringComparison.Ordinal);
    }
}
