using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Decision 1 (L39): every way off a place is tried before the tester is asked. After Back, the place's own close
// control, a tap outside its panel, the app's launcher entry and a restart of the app, then the tester.
public sealed partial class AndroidInteractionExplorationTests
{
    private static string UnderstoodWith(string name, params (string Name, string Role, int[] Box, bool InTree)[] parts) =>
        $$"""{"name":"{{name}}","kind":"screen","over":"","purpose":"Shows the {{name}}.","parts":[{{string.Join(",", parts.Select(part =>
            $$"""{"name":"{{part.Name}}","role":"{{part.Role}}","picture":0,"box":[{{string.Join(",", part.Box)}}],"in_tree":{{(part.InTree ? "true" : "false")}}}"""))}}],"states":[],"opens_overlays":[],"not_in_tree":[]}""";

    /// <summary>Answers each screen understanding question with the parts given for the screen in front when it is asked.</summary>
    private static void UnderstandWith(AndroidInteractionExploration service, FakeApp app,
        Dictionary<string, (string Name, string Role, int[] Box, bool InTree)[]> parts) =>
        service.UnderstandScreensWith((question, _) =>
        {
            var content = UnderstoodWith(app.Current, parts.TryGetValue(app.Current, out var some) ? some : []);
            var (understanding, problem) = AndroidScreenUnderstanding.Parse(content, question.Pictures.Count);
            return Task.FromResult(new AndroidUnderstandingAnswer(problem, "test model")
                { Understanding = understanding, Content = content, Request = "hash" });
        });

    // The model's box for the second button of a full-screen fixture place, (10, 80, 290, 130) in pixels. The fixture's matching
    // finds a proposal by the node's text, so the parts are named as the buttons are.
    private static readonly int[] SecondButton = [33, 160, 967, 260];

    /// <summary>
    /// A prompt whose Back leaves it in front has a close button the model named as one of its parts but did not propose
    /// for testing, so no tap on it is known. With a screen left to investigate past the prompt, the recorder takes the
    /// close button as the way off before asking the tester: it lands on the first screen, and the route goes on from there.
    /// </summary>
    [Fact]
    public async Task APlacesOwnCloseControlTheModelNamedIsTriedBeforeTheTesterIsAsked()
    {
        var (rig, app, service, modes) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("menu", "Fixture open menu", "menu"));
        app.Add("menu", 31, Viewport, null, "home", ("prompt", "Fixture open prompt", "prompt"), ("other", "Fixture open other", "other"));
        app.Add("prompt", 32, Viewport, null, "prompt", ("stay", "Fixture stay on prompt", null), ("close", "Close", "home"));
        app.Add("other", 33, Viewport, null, "menu", ("stay_other", "Fixture stay other", null));
        app.Unproposed.Add("Close");
        UnderstandWith(service, app, new() { ["prompt"] = [("Close", "button", SecondButton, true)] });
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        var status = string.Join("\n", rig.Markers);
        Assert.True(app.Asked == 0, status);
        Assert.All(graph.Screens, screen => Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
        var prompt = graph.Screens.Single(screen => screen.Signature.Nodes.Any(node => node.Text == "Fixture stay on prompt"));
        var close = Assert.Single(graph.Edges, edge => ReferenceEquals(edge.From, prompt) && edge.Action == "Close");
        Assert.Equal(AndroidNavigationMethod.Touch, close.Method);
        Assert.Same(graph.Home, close.To);
        // The close control was enough: neither the launcher entry nor a restart was used.
        Assert.Empty(modes.Reopened);
        Assert.Empty(modes.Restarted);
        Assert.Contains(rig.Markers, marker => marker.Contains($"tapped Close, the close control of {prompt.Name}", StringComparison.Ordinal));
        Assert.Contains(graph.Describe(), line => line.Contains($"no known way off {prompt.Name}", StringComparison.Ordinal) &&
            line.Contains("its close control \"Close\"", StringComparison.Ordinal));
    }

    /// <summary>
    /// A card whose Back leaves it in front has no close control and no tap known to leave it, and the launcher entry
    /// brings the app's task back as it was, still on the card. A restart of the app opens it on its first screen, so the
    /// tester is not asked, and the restart is reported.
    /// </summary>
    [Fact]
    public async Task ARestartOfTheAppIsTriedBeforeTheTesterWhenThePlaceHasNoCloseControl()
    {
        var (rig, app, service, modes) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("menu", "Fixture open menu", "menu"));
        app.Add("menu", 31, Viewport, null, "home", ("card", "Fixture open card", "card"), ("other", "Fixture open other", "other"));
        app.Add("card", 32, Viewport, null, "card", ("switch", "Fixture layer 1", null));
        app.Add("other", 33, Viewport, null, "menu", ("stay_other", "Fixture stay other", null));
        modes.OnRestart = () => app.Show("home");
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        var status = string.Join("\n", rig.Markers);
        Assert.True(app.Asked == 0, status);
        Assert.All(graph.Screens, screen => Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
        var card = graph.Screens.Single(screen => screen.Signature.Nodes.Any(node => node.Text == "Fixture layer 1"));
        // The launcher entry was tried first and left the card in front; the restart then opened the first screen.
        Assert.Equal([PackageName], modes.Reopened);
        Assert.Equal([PackageName], modes.Restarted);
        Assert.Contains(graph.Edges, edge => ReferenceEquals(edge.From, card) && edge.Method == AndroidNavigationMethod.Launcher &&
            edge.Action == "Restart of the app" && ReferenceEquals(edge.To, graph.Home));
        Assert.Contains(graph.Describe(), line => line.Contains($"no known way off {card.Name}", StringComparison.Ordinal) &&
            line.Contains("restarted the app", StringComparison.Ordinal) && line.Contains("home", StringComparison.Ordinal));
    }

    /// <summary>
    /// The same card on a phone where the app cannot be restarted: the launcher entry and the restart are each tried once,
    /// and only then is the tester asked.
    /// </summary>
    [Fact]
    public async Task TheTesterIsAskedOnlyAfterTheLauncherEntryAndARestartHaveBeenTried()
    {
        var (rig, app, service, modes) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("menu", "Fixture open menu", "menu"));
        app.Add("menu", 31, Viewport, null, "home", ("card", "Fixture open card", "card"), ("other", "Fixture open other", "other"));
        app.Add("card", 32, Viewport, null, "card", ("switch", "Fixture layer 1", null));
        app.Add("other", 33, Viewport, null, "menu", ("stay_other", "Fixture stay other", null));
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        var status = string.Join("\n", rig.Markers);
        Assert.True(app.Asked == 1, status);
        Assert.All(graph.Screens, screen => Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
        Assert.Equal([PackageName], modes.Reopened);
        Assert.Equal([PackageName], modes.Restarted);
        var restart = rig.Markers.FindIndex(marker => marker.Contains("could not restart the app", StringComparison.Ordinal));
        var asked = rig.Markers.FindIndex(marker => marker.Contains("asked the tester", StringComparison.Ordinal));
        Assert.True(restart >= 0 && asked > restart, status);
    }

    /// <summary>
    /// A prompt whose Back leaves it in front, where the model named a close button that is behind other content, not
    /// visible to the user, and a settings button: neither is ever tapped as a way off, as a hidden item cannot be tapped
    /// and a part that does not say close is not a close control.
    /// </summary>
    [Fact]
    public async Task AHiddenCloseControlOrAPartThatDoesNotSayCloseIsNeverChosenAsAWayOff()
    {
        var (rig, app, service, modes) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("menu", "Fixture open menu", "menu"));
        app.Add("menu", 31, Viewport, null, "home", ("prompt", "Fixture open prompt", "prompt"), ("other", "Fixture open other", "other"));
        app.Add("prompt", 32, Viewport, null, "prompt", ("stay", "Fixture stay on prompt", null), ("close", "Close", "home"),
            ("settings", "Fixture settings", "home"));
        app.Add("other", 33, Viewport, null, "menu", ("stay_other", "Fixture stay other", null));
        app.Unproposed.Add("Close");
        app.Unproposed.Add("Fixture settings");
        app.Hide("prompt", "Close");
        UnderstandWith(service, app, new()
        {
            ["prompt"] = [("Close", "button", SecondButton, true), ("Fixture settings", "button", [33, 280, 967, 380], true)]
        });
        var tapped = new List<string>();
        app.Tapped = tapped.Add;
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var status = string.Join("\n", rig.Markers);
        Assert.DoesNotContain("Close", tapped);
        Assert.DoesNotContain("Fixture settings", tapped);
        Assert.True(app.Asked == 1, status);
        Assert.Equal([PackageName], modes.Restarted);
        Assert.All(report.Graph!.Screens, screen => Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
    }
}
