using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Decision 2 (L44): a control whose label holds a risky word is held back until nothing else is left to explore. The
// tester is then asked once, with each such control listed, and only the ones the tester allows are tapped.
public sealed partial class AndroidInteractionExplorationTests
{
    private const string Terms = "I accept the terms";

    /// <summary>A first screen with a control whose label holds a risky word, which opens a screen, and a menu.</summary>
    private static void TermsAndMenu(FakeApp app)
    {
        app.Add("home", 11, Viewport, null, null, ("terms", Terms, "terms"), ("menu", "Fixture open menu", "menu"));
        app.Add("terms", 21, Viewport, null, "home", ("stay_terms", "Fixture stay terms", null));
        app.Add("menu", 31, Viewport, null, "home", ("stay_menu", "Fixture stay menu", null));
    }

    private static AndroidInvestigationFinding TermsFinding(AndroidAppExplorationReport report) =>
        report.Screens.Single(visit => ReferenceEquals(visit.Screen, report.Graph!.Home)).Input!.Findings
            .Single(finding => finding.Item.Label == Terms);

    /// <summary>
    /// The control with the risky word is not tapped while the menu is left to explore. Once nothing else is left, the
    /// tester is asked once, with the control listed by its label, its risky word and its screen. A control the tester
    /// does not allow is never tapped, and its result says so.
    /// </summary>
    [Fact]
    public async Task AControlWithARiskyWordWaitsUntilNothingElseIsLeftAndTheTesterIsAskedOnce()
    {
        var (rig, app, service, _) = ExplorationRig();
        TermsAndMenu(app);
        var tapped = new List<string>();
        app.Tapped = tapped.Add;
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        var status = string.Join("\n", rig.Markers);
        var (_, items) = Assert.Single(app.Permissions);
        var item = Assert.Single(items);
        Assert.Contains(Terms, item, StringComparison.Ordinal);
        Assert.Contains("\"accept\"", item, StringComparison.Ordinal);
        Assert.Contains(graph.Home.Name, item, StringComparison.Ordinal);
        Assert.DoesNotContain(Terms, tapped);
        Assert.Contains("Fixture stay menu", tapped);
        Assert.True(app.Asked == 0, status);
        Assert.DoesNotContain(graph.Screens, screen => screen.Signature.Nodes.Any(node => node.Text == "Fixture stay terms"));
        var finding = TermsFinding(report);
        Assert.Equal(AndroidTouchOutcome.Skipped, finding.TouchOutcome);
        Assert.Contains("the tester did not allow the tap", finding.TouchReason, StringComparison.Ordinal);
        Assert.Contains(graph.Describe(), line => line.Contains(Terms, StringComparison.Ordinal) &&
            line.Contains("the tester did not allow", StringComparison.Ordinal));
        var menuDone = rig.Markers.FindLastIndex(marker => marker.Contains("investigating", StringComparison.Ordinal));
        var asked = rig.Markers.FindIndex(marker => marker.Contains("asked the tester whether to tap", StringComparison.Ordinal));
        Assert.True(asked > menuDone && menuDone >= 0, status);
    }

    /// <summary>
    /// A control the tester allows is tapped after everything else, and the screen it opens is explored as any other.
    /// </summary>
    [Fact]
    public async Task AControlTheTesterAllowsIsTappedLastAndWhatItOpensIsExplored()
    {
        var (rig, app, service, _) = ExplorationRig();
        TermsAndMenu(app);
        app.Permit = items => items.Select(_ => true).ToArray();
        var tapped = new List<string>();
        app.Tapped = tapped.Add;
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        var status = string.Join("\n", rig.Markers);
        Assert.Single(app.Permissions);
        Assert.True(tapped.IndexOf(Terms) > tapped.IndexOf("Fixture stay menu") && tapped.Contains("Fixture stay menu"), status);
        var terms = graph.Screens.Single(screen => screen.Signature.Nodes.Any(node => node.Text == "Fixture stay terms"));
        Assert.Contains(graph.Edges, edge => ReferenceEquals(edge.From, graph.Home) && edge.Action == Terms &&
            ReferenceEquals(edge.To, terms));
        Assert.All(graph.Screens, screen => Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
        Assert.Contains("Fixture stay terms", tapped);
        Assert.NotEqual(AndroidTouchOutcome.Skipped, TermsFinding(report).TouchOutcome);
        Assert.Contains(graph.Describe(), line => line.Contains(Terms, StringComparison.Ordinal) &&
            line.Contains("with the tester's permission", StringComparison.Ordinal));
    }

    /// <summary>
    /// A screen opened by an allowed control has its own control with a risky word. Each control is asked about once:
    /// a second request comes at the end again, and it lists only the control that was not asked about before.
    /// </summary>
    [Fact]
    public async Task EachControlWithARiskyWordIsAskedAboutOnceAndALaterRequestListsOnlyNewOnes()
    {
        var (rig, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("send", "Send the form", "form"), ("menu", "Fixture open menu", "menu"));
        app.Add("form", 21, Viewport, null, "home", ("delete", "Delete the draft", "draft"));
        app.Add("draft", 22, Viewport, null, "form", ("stay_draft", "Fixture stay draft", null));
        app.Add("menu", 31, Viewport, null, "home", ("stay_menu", "Fixture stay menu", null));
        app.Permit = items => items.Select(_ => true).ToArray();
        var tapped = new List<string>();
        app.Tapped = tapped.Add;
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var status = string.Join("\n", rig.Markers);
        Assert.True(app.Permissions.Count == 2, status);
        Assert.Contains("Send the form", Assert.Single(app.Permissions[0].Items), StringComparison.Ordinal);
        Assert.Contains("Delete the draft", Assert.Single(app.Permissions[1].Items), StringComparison.Ordinal);
        Assert.Contains("Fixture stay draft", tapped);
        Assert.All(report.Graph!.Screens, screen => Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
    }

    /// <summary>Stop exploration on the request ends the exploration, and the control is not tapped.</summary>
    [Fact]
    public async Task StopExplorationOnTheRequestForPermissionEndsTheExploration()
    {
        var (_, app, service, _) = ExplorationRig();
        TermsAndMenu(app);
        app.Permit = _ => null;
        var tapped = new List<string>();
        app.Tapped = tapped.Add;
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Single(app.Permissions);
        Assert.Contains("The tester stopped the exploration.", report.Status, StringComparison.Ordinal);
        Assert.DoesNotContain(Terms, tapped);
    }

    /// <summary>
    /// A recording stopped before the end keeps the held control in its saved state, unasked. The next recording of the
    /// exploration asks about it at its end, and taps it once allowed. A control refused there is not asked about again
    /// by a third recording.
    /// </summary>
    [Fact]
    public async Task AHeldControlIsKeptAcrossRecordingsAndAskedAboutOnlyOnce()
    {
        var token = TestContext.Current.CancellationToken;
        var (_, app, service, _) = ExplorationRig();
        TermsAndMenu(app);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        app.Tapped = label =>
        {
            if (label == "Fixture stay menu")
            {
                stop.Cancel();
            }
        };
        app.Show("home");
        var first = RecordingFolder();
        await app.ExploreAsync(service, stop.Token, saveIn: first);
        Assert.Empty(app.Permissions);

        var (_, app2, service2, _) = ExplorationRig();
        TermsAndMenu(app2);
        app2.Show("home");
        var second = RecordingFolder();
        var continued = await app2.ExploreAsync(service2, token, AndroidSavedExploration.Load(first), second);
        Assert.Contains(Terms, Assert.Single(Assert.Single(app2.Permissions).Items), StringComparison.Ordinal);
        Assert.Contains("the tester did not allow the tap", TermsFinding(continued).TouchReason, StringComparison.Ordinal);

        var (_, app3, service3, _) = ExplorationRig();
        TermsAndMenu(app3);
        app3.Show("home");
        var third = await app3.ExploreAsync(service3, token, AndroidSavedExploration.Load(second), RecordingFolder());
        Assert.Empty(app3.Permissions);
        Assert.Contains("the tester did not allow the tap", TermsFinding(third).TouchReason, StringComparison.Ordinal);
    }

    /// <summary>
    /// A held control is named for the tester by the model's name for it, as the tree may give the control no words of
    /// its own and only its view id; its risky word is the word as the control shows it, so the tester finds it there.
    /// </summary>
    [Fact]
    public async Task AHeldControlTheTreeGivesNoWordsIsNamedByTheModelsNameAndItsWordAsShown()
    {
        var (rig, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("saved", "Saved places", "saved"), ("menu", "Fixture open menu", "menu"));
        app.Add("saved", 21, Viewport, null, "home", ("stay_saved", "Fixture stay saved", null));
        app.Add("menu", 31, Viewport, null, "home", ("stay_menu", "Fixture stay menu", null));
        app.Unword("home", "Saved places");
        app.Show("home");

        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var status = string.Join("\n", rig.Markers);
        var (_, items) = Assert.Single(app.Permissions);
        var item = Assert.Single(items);
        Assert.True(item.StartsWith("\"Saved places\" on ", StringComparison.Ordinal), item + "\n" + status);
        Assert.DoesNotContain(":id/", item, StringComparison.Ordinal);
        Assert.Contains("the risky word \"Saved\"", item, StringComparison.Ordinal);
        Assert.Equal(AndroidTouchOutcome.Skipped, report.Screens.Single(visit => ReferenceEquals(visit.Screen, report.Graph!.Home))
            .Input!.Findings.Single(finding => finding.VisionLabel == "Saved places").TouchOutcome);
    }

    /// <summary>
    /// A finding is named by the model's name, with the tree's label after it only when the tree gives other words of its
    /// own; a view id or the stand-in for an unnamed item is not a name. With no model name, the tree's label is used.
    /// </summary>
    [Theory]
    [InlineData("Saved places", "fixture:id/drawer_row", "Saved places")]
    [InlineData("Saved places", "Unnamed item", "Saved places")]
    [InlineData("Saved places", "Saved places", "Saved places")]
    [InlineData("Saved places", "saved  places", "Saved places")]
    [InlineData("Saved places", "Favourites", "Saved places (Android label \"Favourites\")")]
    [InlineData(null, "fixture:id/drawer_row", "fixture:id/drawer_row")]
    [InlineData("  ", "Favourites", "Favourites")]
    public void AFindingIsNamedByTheModelsNameWithTheTreesWordsWhenTheyDiffer(string? vision, string label, string expected) =>
        Assert.Equal(expected, new AndroidInvestigationFinding(new(label, "Activate", [new(0, 0, 10, 10)], true, 1), [], [], [])
            { VisionLabel = vision }.Named);

    /// <summary>
    /// A risky word is caught in any of its regular forms and in British spelling, and in the irregular past forms of
    /// pay, send and buy, and is reported as the label spells it, so a person finds it in the label. A word that only
    /// holds a risky word inside it is not caught.
    /// </summary>
    [Theory]
    [InlineData("Add favourite place", "favourite")]
    [InlineData("Favorites", "Favorites")]
    [InlineData("Saved places", "Saved")]
    [InlineData("Saving", "Saving")]
    [InlineData("Accepted", "Accepted")]
    [InlineData("Submitting the form", "Submitting")]
    [InlineData("Deleted items", "Deleted")]
    [InlineData("Messages", "Messages")]
    [InlineData("Paid", "Paid")]
    [InlineData("Sent", "Sent")]
    [InlineData("I accept the terms", "accept")]
    [InlineData("Likely arrival", null)]
    [InlineData("Postcode", null)]
    [InlineData("Callback", null)]
    [InlineData("Reporter", null)]
    [InlineData("Address", null)]
    public void ARiskyWordIsCaughtInItsWordFormsButNotInsideAnotherWord(string label, string? word) =>
        Assert.Equal(word, AndroidRiskyWords.Word(label));
}
