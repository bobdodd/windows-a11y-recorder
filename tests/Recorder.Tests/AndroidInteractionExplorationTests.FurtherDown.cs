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
}
