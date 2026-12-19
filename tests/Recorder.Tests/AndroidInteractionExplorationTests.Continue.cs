using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// The state an exploration saves at its end, however it ends, reads back with every field it held; a state that cannot be
/// read whole is refused with the reason; and a run that continues from it tests no finished screen again and goes on with
/// the unfinished ones.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    private static string RecordingFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "recorder-continue-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static FakeApp ThreeScreens(FakeApp app)
    {
        app.Add("home", 11, Viewport, null, null, ("open", "Fixture open detail", "detail"), ("other", "Fixture open other", "other"));
        app.Add("detail", 30, Viewport, null, "home", ("stay", "Fixture detail stays", null), ("up", "Fixture return home", "home"));
        app.Add("other", 32, Viewport, null, "home", ("still", "Fixture other stays", null));
        app.Show("home");
        return app;
    }

    [Fact]
    public async Task AFinishedRunSavesItsStateAndTheStateReadsBackWithEveryField()
    {
        var (_, app, service, _) = ExplorationRig();
        ThreeScreens(app);
        var recording = RecordingFolder();
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken, saveIn: recording);

        Assert.StartsWith("Exploration finished", report.Status, StringComparison.Ordinal);
        Assert.Contains("saved", report.Status, StringComparison.Ordinal);
        Assert.True(AndroidSavedExploration.IsSavedIn(recording));
        var held = service.Saved!;
        Assert.Same(report.Graph, held.Graph);
        Assert.Null(held.Interrupted);
        var loaded = AndroidSavedExploration.Load(recording);
        Assert.Equal(Path.GetFileName(recording), loaded.Recording);
        Same(held, loaded, "state", new Dictionary<object, object>(ReferenceEqualityComparer.Instance));
        Assert.Empty(loaded.TestedAgain());
    }

    [Fact]
    public void PicturesTuplesDictionariesAndSetsReadBackAsTheyWere()
    {
        var graph = new AndroidNavigationGraph(Signature("home"), "Fixture home");
        var detail = graph.Make(Signature("detail"), "Fixture detail");
        detail.Progress = AndroidScreenProgress.PartlyInvestigated;
        var rgb = new byte[7 * 5 * 3];
        new Random(4).NextBytes(rgb);
        var picture = new AndroidLivePreviewFrame(3, 7, 5, rgb) { PhoneNanoseconds = Started };
        var place = new AndroidPlace { Number = 1, Kind = AndroidPlaceKind.Screen, KindReason = "Fixture reason", Picture = picture };
        var second = new AndroidPlace { Number = 2, Kind = AndroidPlaceKind.Screen, KindReason = "Fixture reason", Picture = picture };
        var held = new AndroidSavedExploration
        {
            Package = "fixture.app", Recording = "fixture-recording", Ended = "stopped", Graph = graph, Interrupted = detail,
            Failures = new() { [detail] = 2 }, Places = [place, second], LastScreen = second,
            PlaceNodes = new() { [place] = (graph.Home, null), [second] = (detail, "Fixture tab") },
            PlaceTabs = new() { [(second, "Fixture tab")] = detail },
            NodePlaces = new() { [graph.Home] = place, [detail] = second },
            PutBack = [(detail, "Fixture content", AndroidScreenProgress.Investigated, AndroidInvestigationPasses.None)],
            PutBackFailed = [(graph.Home, "Fixture content")],
            ValueControls = new(StringComparer.OrdinalIgnoreCase) { "Fixture control" }
        };
        var recording = RecordingFolder();
        AndroidSavedExploration.Save(recording, held);

        // One picture shared by two places is written once and read back as one picture.
        Assert.Single(Directory.GetFiles(Path.Combine(AndroidSavedExploration.FolderOf(recording), "pictures")));
        var loaded = AndroidSavedExploration.Load(recording);
        Same(held, loaded, "state", new Dictionary<object, object>(ReferenceEqualityComparer.Instance));
        Assert.Same(loaded.Places[0].Picture, loaded.Places[1].Picture);
        Assert.Same(loaded.ValueControls.Comparer, StringComparer.OrdinalIgnoreCase);
        Assert.Equal([detail.Number], loaded.TestedAgain().Select(node => node.Number));
    }

    [Fact]
    public void APictureReadsBackFromItsPngAsItWasWritten()
    {
        var rgb = new byte[33 * 17 * 3];
        new Random(9).NextBytes(rgb);
        var png = PngWriter.Encode(33, 17, rgb);
        var (width, height, back) = PngReader.Decode(png);

        Assert.Equal((33, 17), (width, height));
        Assert.Equal(rgb, back);
    }

    [Fact]
    public void EveryFieldOfThePlacesIsSavedOrNamedAsLeftOut()
    {
        // A field added to these types must be saved with the state or named here as left out of it, on purpose.
        AssertFields(typeof(AndroidExplorerPlaces),
        [
            "nodes", "tabs", "places", // saved, as PlaceNodes, PlaceTabs and NodePlaces
            "<Host>k__BackingField", // its resolver's places are saved, below
            "graph", "package", "marker", "tag", "observe", "name", "placed", "capture", // given again by the continued run
            "unnamed", "latest", "<Last>k__BackingField" // left out: this run's waiting names and last placement
        ]);
        AssertFields(typeof(AndroidPlacementResolver),
        [
            "places", "lastScreen", // saved, as Places and LastScreen
            "<appPackage>P", "<settings>P" // given again by the continued run
        ]);
        AssertFields(typeof(AndroidPlacementHost),
        [
            "resolver", // saved, above
            "<appPackage>P", "<settings>P", "<senses>P", "<Report>k__BackingField", // given again by the continued run
            "last", "<Asked>k__BackingField", "<Reused>k__BackingField" // left out: this run's last answer and counts
        ]);
    }

    private static void AssertFields(Type type, string[] known)
    {
        var names = AndroidSavedFields.Fields(type).Select(field => field.Name).Order(StringComparer.Ordinal);
        Assert.Equal(string.Join(", ", known.Order(StringComparer.Ordinal)), string.Join(", ", names));
    }

    [Fact]
    public void ADelegateIsNotSavedAndItsPlaceIsNamed()
    {
        var writer = new AndroidSavedFields.Writer(_ => "picture");
        var error = Assert.Throws<NotSupportedException>(() => writer.Write(new HoldsADelegate()));
        Assert.Contains(nameof(HoldsADelegate.Called), error.Message, StringComparison.Ordinal);
    }

    private sealed class HoldsADelegate
    {
        public Action Called { get; } = () => { };
    }

    [Fact]
    public void AStateThatCannotBeReadWholeIsRefusedWithTheReason()
    {
        var empty = RecordingFolder();
        Assert.Contains("no saved exploration state", Refused(empty), StringComparison.Ordinal);

        var recording = SavedTwoScreens();
        var folder = AndroidSavedExploration.FolderOf(recording);
        var state = Path.Combine(folder, "state.json");
        var text = File.ReadAllText(state);

        File.WriteAllText(state, text[..(text.Length / 2)]);
        Assert.Contains("not whole JSON", Refused(recording), StringComparison.Ordinal);

        var other = JsonNode.Parse(text)!.AsObject();
        other["format"] = AndroidSavedExploration.Format + 1;
        File.WriteAllText(state, other.ToJsonString());
        Assert.Contains("form 2", Refused(recording), StringComparison.Ordinal);

        File.WriteAllText(state, text.Replace("\"Investigated\"", "\"Fixture progress\"", StringComparison.Ordinal));
        Assert.Contains("Fixture progress", Refused(recording), StringComparison.Ordinal);

        File.WriteAllText(state, text);
        Assert.NotNull(AndroidSavedExploration.Load(recording));
        File.Delete(Directory.GetFiles(Path.Combine(folder, "pictures"))[0]);
        Assert.Contains("picture", Refused(recording), StringComparison.Ordinal);
    }

    private static string SavedTwoScreens()
    {
        var graph = new AndroidNavigationGraph(Signature("home"), "Fixture home");
        graph.Make(Signature("detail"), "Fixture detail");
        graph.Home.Progress = AndroidScreenProgress.Investigated;
        var picture = new AndroidLivePreviewFrame(1, 4, 4, new byte[4 * 4 * 3]);
        var recording = RecordingFolder();
        AndroidSavedExploration.Save(recording, new()
        {
            Package = "fixture.app", Recording = Path.GetFileName(recording), Ended = "finished", Graph = graph,
            Places = [new AndroidPlace { Number = 1, Kind = AndroidPlaceKind.Screen, KindReason = "Fixture reason", Picture = picture }]
        });
        return recording;
    }

    private static string Refused(string recording) =>
        Assert.Throws<AndroidSavedStateException>(() => AndroidSavedExploration.Load(recording)).Message;

    [Fact]
    public async Task AStoppedRunSavesItsStateWithTheScreenUnderTestAndTheContinuedRunTestsOnlyWhatWasLeft()
    {
        var token = TestContext.Current.CancellationToken;
        var (rig, app, service, _) = ExplorationRig();
        ThreeScreens(app);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        // Stop is pressed while the second screen is under test, before the third is reached.
        app.Tapped = label =>
        {
            if (label == "Fixture detail stays")
            {
                stop.Cancel();
            }
        };
        var first = RecordingFolder();
        var stopped = await app.ExploreAsync(service, stop.Token, saveIn: first);

        Assert.Contains("saved", stopped.Status, StringComparison.Ordinal);
        var state = AndroidSavedExploration.Load(first);
        Assert.Equal("Screen 2", state.Interrupted?.Name);
        Assert.Equal(AndroidScreenProgress.Investigated, state.Graph.Home.Progress);
        Assert.Equal(["Screen 2"], state.TestedAgain().Select(node => node.Name));

        // A new recording, with the phone on the app's home, continues from the state.
        var (rig2, app2, service2, _) = ExplorationRig();
        ThreeScreens(app2);
        var second = RecordingFolder();
        var continued = await app2.ExploreAsync(service2, token, state, second);

        Assert.StartsWith("Exploration finished", continued.Status, StringComparison.Ordinal);
        Assert.Equal(Path.GetFileName(first), continued.ContinuedFrom);
        Assert.Equal(["Screen 2", "Screen 3"], continued.Screens.Select(visit => visit.Screen.Name));
        Assert.Equal(["Screen 1", "Screen 2", "Screen 3"], continued.Graph!.Screens.Select(screen => screen.Name));
        Assert.All(continued.Graph.Screens, screen => Assert.Equal(AndroidScreenProgress.Investigated, screen.Progress));
        Assert.Contains(rig2.Markers, marker => marker.Contains(Path.GetFileName(first), StringComparison.Ordinal));
        Assert.All(rig2.Markers, marker => Assert.DoesNotContain("Fixture", marker));
        Assert.Equal(Path.GetFileName(first), AndroidSavedExploration.Load(second).ContinuedFrom);
        _ = rig;
    }

    [Fact]
    public async Task ARunThatEndsInAnErrorSavesItsStateWithTheScreenUnderTest()
    {
        var (_, app, service, _) = ExplorationRig();
        ThreeScreens(app);
        app.Fails = screen => screen == "detail" ? new InvalidOperationException("Fixture fault.") : null;
        var recording = RecordingFolder();
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken, saveIn: recording);

        Assert.Contains("saved", report.Status, StringComparison.Ordinal);
        Assert.Equal("Screen 2", AndroidSavedExploration.Load(recording).Interrupted?.Name);
    }

    [Fact]
    public async Task AStateOfAnotherAppIsRefused()
    {
        var recording = SavedTwoScreens();
        var state = AndroidSavedExploration.Load(recording);
        var (_, app, service, _) = ExplorationRig();
        ThreeScreens(app);
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken, state, RecordingFolder());

        Assert.Contains("another app", report.Status, StringComparison.Ordinal);
        Assert.Empty(report.Screens);
    }

    private static AndroidScreenSignature Signature(string shape) =>
        new("fixture.app", AndroidScreenKind.Screen, "application", null, shape, false);

    /// <summary>Compares two objects field by field, as the saver walks them; shared objects must pair one to one.</summary>
    private static void Same(object? a, object? b, string path, Dictionary<object, object> pairs)
    {
        if (a is null || b is null)
        {
            Assert.True(a is null && b is null, $"{path}: one is null");
            return;
        }
        var type = a.GetType();
        Assert.True(type == b.GetType(), $"{path}: {type} against {b.GetType()}");
        if (!type.IsValueType && a is not string)
        {
            if (pairs.TryGetValue(a, out var paired))
            {
                if (AndroidSavedFields.Shared.Contains(type))
                {
                    Assert.True(ReferenceEquals(paired, b), $"{path}: a shared object read back as another");
                }
                return;
            }
            pairs[a] = b;
        }
        switch (a)
        {
            case string or decimal or TimeSpan or DateTime or DateTimeOffset or Guid:
            case var _ when type.IsPrimitive || type.IsEnum:
                Assert.True(Equals(a, b), $"{path}: {a} against {b}");
                return;
            case JsonElement element:
                Assert.Equal(element.GetRawText(), ((JsonElement)b).GetRawText());
                return;
            case ReadOnlyMemory<byte> bytes:
                Assert.True(bytes.Span.SequenceEqual(((ReadOnlyMemory<byte>)b).Span), $"{path}: bytes differ");
                return;
            case IDictionary map:
                var other = (IDictionary)b;
                Assert.True(map.Count == other.Count, $"{path}: {map.Count} entries against {other.Count}");
                SameComparer(a, b, path);
                var keys = map.Keys.Cast<object>().Zip(other.Keys.Cast<object>()).ToArray();
                foreach (var (key, otherKey) in keys)
                {
                    Same(key, otherKey, path + "[key]", pairs);
                    Same(map[key], other[otherKey], path + "[value]", pairs);
                }
                return;
            case IEnumerable items:
                var left = items.Cast<object?>().ToArray();
                var right = ((IEnumerable)b).Cast<object?>().ToArray();
                Assert.True(left.Length == right.Length, $"{path}: {left.Length} items against {right.Length}");
                SameComparer(a, b, path);
                for (var at = 0; at < left.Length; at++)
                {
                    Same(left[at], right[at], $"{path}[{at}]", pairs);
                }
                return;
        }
        foreach (var (name, field) in AndroidSavedFields.Fields(type))
        {
            Same(field.GetValue(a), field.GetValue(b), path + "." + name, pairs);
        }
    }

    private static void SameComparer(object a, object b, string path)
    {
        var property = a.GetType().GetProperty("Comparer");
        if (property is not null)
        {
            Assert.True(property.GetValue(a)?.GetType() == property.GetValue(b)?.GetType(), $"{path}: another comparer");
        }
    }
}
