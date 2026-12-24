using Recorder.Collectors.Android;

namespace Recorder.Tests;

public sealed partial class AndroidInteractionExplorationTests
{
    /// <summary>
    /// A prompt whose Back leaves it in front, reached from a menu and again from another screen, has one way off it
    /// that the recorder knows: its close button, which goes to the app's first screen, further down the way it came than
    /// the menu. With the prompt found again, the route to a screen not yet investigated leaves it by that button, not by
    /// Back or the tester, and goes on from the first screen.
    /// </summary>
    [Fact]
    public async Task ARouteLeavesAScreenWhoseBackWentElsewhereByAKnownTapToAScreenFurtherDown()
    {
        var (rig, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("second", "Fixture open second", "second"), ("menu", "Fixture open menu", "menu"));
        app.Add("second", 30, Viewport, null, "home", ("again", "Fixture open prompt again", "prompt"));
        app.Add("menu", 31, Viewport, null, "home", ("prompt", "Fixture open prompt", "prompt"), ("other", "Fixture open other", "other"));
        app.Add("prompt", 32, Viewport, null, "prompt", ("close", "Fixture close", "home"));
        app.Add("other", 33, Viewport, null, "menu", ("stay", "Fixture stay", null));
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        var status = string.Join("\n", rig.Markers);
        Assert.True(app.Asked == 0, status);
        Assert.Equal(0, app.BackOnHome);
        Assert.All(graph.Screens, screen => Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
        Assert.Equal("Exploration finished: every screen found in the app was investigated.", report.Status);
        var prompt = graph.Screens.Single(screen => screen.Signature.Nodes.Any(node => node.Text == "Fixture close"));
        Assert.True(graph.BackLeadsElsewhere(prompt, graph.Screens.Single(screen => screen.Signature.Nodes.Any(node =>
            node.Text == "Fixture open other"))), status);
        // The close button was taken as a route step to the first screen, and the route went on from there.
        var close = graph.Edges.Where(edge => edge.From == prompt && edge.Action == "Fixture close").ToArray();
        // Once by the touch pass on the prompt's first visit, once as the route's first step off it when found again.
        Assert.True(close.Sum(edge => edge.Times) == 2, status);
        Assert.All(close, edge => Assert.Same(graph.Home, edge.To));
        var again = rig.Markers.FindIndex(marker => marker.Contains("already known", StringComparison.Ordinal));
        Assert.True(again >= 0, status);
        Assert.Contains(rig.Markers.Skip(again + 1).Take(1), marker => marker.Contains("in 2 steps", StringComparison.Ordinal));
    }

    /// <summary>
    /// A prompt whose Back leaves it in front and that has no control the recorder knows to leave it, opened from a menu
    /// with another screen not yet investigated: no route step is planned off the prompt, so Back is not planned there
    /// again. The tester is asked to return to the first screen straight away, and the route goes on from there.
    /// </summary>
    [Fact]
    public async Task AScreenWithNoKnownWayOffHasNoRoutePlannedOffItAndTheTesterIsAsked()
    {
        var (rig, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("menu", "Fixture open menu", "menu"));
        app.Add("menu", 31, Viewport, null, "home", ("prompt", "Fixture open prompt", "prompt"), ("other", "Fixture open other", "other"));
        app.Add("prompt", 32, Viewport, null, "prompt", ("stay", "Fixture stay on prompt", null));
        app.Add("other", 33, Viewport, null, "menu", ("stay_other", "Fixture stay other", null));
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        var status = string.Join("\n", rig.Markers) + "\nBack on: " + string.Join(", ", app.BackOn);
        Assert.True(app.Asked == 1, status);
        Assert.All(graph.Screens, screen => Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
        var prompt = graph.Screens.Single(screen => screen.Signature.Nodes.Any(node => node.Text == "Fixture stay on prompt"));
        // The tester was asked because the prompt has no known way off, with no route planned before it.
        var stuck = rig.Markers.FindIndex(marker => marker.Contains($"{prompt.Name} has no known way off", StringComparison.Ordinal));
        Assert.True(stuck >= 0, status);
        var investigated = rig.Markers.FindLastIndex(stuck, marker => marker.Contains($"investigating {prompt.Name}.", StringComparison.Ordinal));
        Assert.True(investigated >= 0, status);
        Assert.DoesNotContain(rig.Markers.Skip(investigated).Take(stuck - investigated), marker =>
            marker.Contains("going to", StringComparison.Ordinal));
        // The ways off it were tried first (Decision 1): the launcher entry, which left it in front, and a restart, which
        // this phone cannot do. Only then was the tester asked.
        var ways = rig.Markers.Skip(stuck + 1).Where(marker => !marker.StartsWith("Recorder placement", StringComparison.Ordinal)).ToList();
        Assert.True(ways.Count > 4, status);
        Assert.Contains("opening the app from its launcher entry", ways[0], StringComparison.Ordinal);
        Assert.Contains("still the place it was to leave", ways[1], StringComparison.Ordinal);
        Assert.Contains("restarting the app", ways[2], StringComparison.Ordinal);
        Assert.Contains("could not restart the app", ways[3], StringComparison.Ordinal);
        Assert.Contains("asked the tester", ways[4], StringComparison.Ordinal);
        // Back was sent on the prompt only by its own investigation, which found it stays; never as a route step.
        Assert.DoesNotContain(graph.Edges, edge => ReferenceEquals(edge.From, prompt) && edge.Method == AndroidNavigationMethod.Back &&
            !ReferenceEquals(edge.To, prompt));
        Assert.True(app.BackOn.Count(on => on == "prompt") == graph.Edges.Where(edge => ReferenceEquals(edge.From, prompt) &&
            edge.Method == AndroidNavigationMethod.Back).Sum(edge => edge.Times), status);
    }

    /// <summary>
    /// Pages opened from a menu whose Back goes to the app's first screen, not to the menu, and which have no control
    /// back of their own: the route from one of them to a page not yet investigated leaves it by Back, expecting the
    /// first screen, and goes on from there, without the tester.
    /// </summary>
    [Fact]
    public async Task ARouteLeavesAScreenWhoseBackWentToAScreenFurtherDownByBack()
    {
        var (rig, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("menu", "Fixture open menu", "menu"));
        app.Add("menu", 31, Viewport, null, "home", ("first", "Fixture open first page", "first"),
            ("second", "Fixture open second page", "second"), ("third", "Fixture open third page", "third"));
        app.Add("first", 32, Viewport, null, "home", ("stay_first", "Fixture stay first", null));
        app.Add("second", 33, Viewport, null, "home", ("stay_second", "Fixture stay second", null));
        app.Add("third", 34, Viewport, null, "home", ("stay_third", "Fixture stay third", null));
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        var status = string.Join("\n", rig.Markers);
        Assert.True(app.Asked == 0, status);
        Assert.Equal(0, app.BackOnHome);
        Assert.All(graph.Screens, screen => Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
        Assert.Equal("Exploration finished: every screen found in the app was investigated.", report.Status);
        // Back on a page was a route step to the first screen, expected there, at least once.
        var pages = graph.Screens.Where(screen => screen.Signature.Nodes.Any(node =>
            node.Text?.StartsWith("Fixture stay", StringComparison.Ordinal) == true)).ToArray();
        Assert.Equal(3, pages.Length);
        Assert.Contains(graph.Edges, edge => pages.Contains(edge.From) && edge.Method == AndroidNavigationMethod.Back &&
            ReferenceEquals(edge.To, graph.Home) && ReferenceEquals(edge.Expected, graph.Home));
    }

    /// <summary>
    /// The same prompt, whose close button has other words when the prompt is found again, so the route's way off it is
    /// not found: the route tries it once more, then asks the tester to return to the first screen, and goes on from
    /// there to the screen not yet investigated, which is not given up.
    /// </summary>
    [Fact]
    public async Task AWayOffAScreenNotFoundAgainAsksTheTesterForHomeAndTheRouteGoesOnFromThere()
    {
        var (rig, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("second", "Fixture open second", "second"), ("menu", "Fixture open menu", "menu"));
        app.Add("second", 30, Viewport, null, "home", ("again", "Fixture open prompt again", "prompt"));
        app.Add("menu", 31, Viewport, null, "home", ("prompt", "Fixture open prompt", "prompt"), ("other", "Fixture open other", "other"));
        app.Add("prompt", 32, Viewport, null, "prompt", ("close", "Fixture close", "home"));
        app.Add("other", 33, Viewport, null, "menu", ("stay", "Fixture stay", null));
        app.Tapped = label =>
        {
            if (label == "Fixture close")
            {
                app.Relabel("prompt", 0, "Fixture shut");
            }
        };
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        var status = string.Join("\n", rig.Markers);
        Assert.True(app.Asked == 1, status);
        Assert.All(graph.Screens, screen => Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
        Assert.Equal("Exploration finished: every screen found in the app was investigated.", report.Status);
        var missing = rig.Markers.FindIndex(marker => marker.Contains("Fixture close on", StringComparison.Ordinal) &&
            marker.EndsWith("was not found again (1 of 2).", StringComparison.Ordinal));
        Assert.True(missing >= 0, status);
        var lost = rig.Markers.FindIndex(missing + 1, marker => marker.EndsWith("was not found again (2 of 2).", StringComparison.Ordinal));
        Assert.True(lost > missing, status);
        // After the placement's own lines, the ways off are tried (Decision 1): the launcher entry, which left the prompt in
        // front, and a restart, which this phone cannot do. Then the tester is asked.
        var ways = rig.Markers.Skip(lost + 1).Where(marker => !marker.StartsWith("Recorder placement", StringComparison.Ordinal)).ToList();
        Assert.True(ways.Count > 4, status);
        Assert.Contains("opening the app from its launcher entry", ways[0], StringComparison.Ordinal);
        Assert.Contains("still the place it was to leave", ways[1], StringComparison.Ordinal);
        Assert.Contains("could not restart the app", ways[3], StringComparison.Ordinal);
        Assert.Contains("asked the tester", ways[4], StringComparison.Ordinal);
        // The close button was tapped once, by the touch pass on the prompt's first visit.
        Assert.Equal(1, graph.Edges.Where(edge => edge.Action == "Fixture close").Sum(edge => edge.Times));
    }

    /// <summary>
    /// A menu whose button to one page has other words once the page is found, so the route forward to it is not found:
    /// after the second time the page is given up, with the reason, and the other page and the rest of the app are still
    /// explored, with no help from the tester.
    /// </summary>
    [Fact(Timeout = 120_000)]
    public async Task AControlForwardNotFoundAgainTwiceGivesUpTheScreensReachedThroughIt()
    {
        var (rig, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("menu", "Fixture open menu", "menu"));
        app.Add("menu", 31, Viewport, null, "home", ("first", "Fixture open first page", "first"),
            ("second", "Fixture open second page", "second"));
        app.Add("first", 32, Viewport, null, "menu", ("stay_first", "Fixture stay first", null));
        app.Add("second", 33, Viewport, null, "menu", ("stay_second", "Fixture stay second", null));
        // The first page is found by the menu's touch pass, which goes straight back, and is investigated later.
        app.Tapped = label =>
        {
            if (label == "Fixture open first page")
            {
                app.Relabel("menu", 0, "Fixture open the first page");
            }
        };
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        var status = string.Join("\n", rig.Markers);
        Assert.True(app.Asked == 0, status);
        var first = graph.Screens.Single(screen => screen.Signature.Nodes.Any(node => node.Text == "Fixture stay first"));
        var menu = graph.Screens.Single(screen => screen.Signature.Nodes.Any(node => node.Text == "Fixture open second page"));
        Assert.True(first.Progress == AndroidScreenProgress.NotExplored, status);
        Assert.Equal($"the control on {menu.Name} that leads to it was not found again 2 times", first.Note);
        Assert.All(graph.Screens.Where(screen => screen != first), screen =>
            Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
        Assert.Equal(2, rig.Markers.Count(marker => marker.Contains("Fixture open first page on", StringComparison.Ordinal) &&
            marker.Contains("was not found again", StringComparison.Ordinal)));
    }
}
