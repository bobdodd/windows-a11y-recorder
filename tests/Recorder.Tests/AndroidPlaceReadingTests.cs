using System.Text.Json.Nodes;
using Recorder.Analysis;
using Recorder.Collectors.Android;

namespace Recorder.Tests;

/// <summary>
/// Phase 1, step 1 of docs/architecture/android-exploration-pre-retest-plan.md: the model's reading of a place, carried
/// by the placement answer asked at every decision. The question in the caching order also asks for the layers the
/// model sees drawn over other content, the place's own parts as well as what was opened, top first, and for each
/// drawing area, marked map or not; the reader holds both to their form; and the reading says what is on top at a point
/// of the phone, as the model read the picture. The question in the order before caching, kept for replaying past
/// recordings, is unchanged. Everything here is synthetic.
/// </summary>
public sealed class AndroidPlaceReadingTests
{
    private static readonly IReadOnlySet<int> Given = new HashSet<int> { 1, 2, 3 };

    // A placement answer with every field, and the reading's two lists when given.
    private static string Answer(string? layers = null, string? areas = null)
    {
        var answer = JsonNode.Parse("""
            {"answer":"known","place":2,"over":0,"new_kind":"none","overlays_open":[],"state":[],"differs":"","runner_up":0,
             "confidence":"high","evidence":"The sheet header and the tab row match.","waiting":"none","indicator":"","indicator_box":[]}
            """)!.AsObject();
        if (layers is not null)
        {
            answer["layers"] = JsonNode.Parse(layers);
        }
        if (areas is not null)
        {
            answer["drawing_areas"] = JsonNode.Parse(areas);
        }
        return answer.ToJsonString();
    }

    private const string Sheet = """{"kind":"sheet","name":"Nearby stops","box":[0,600,1000,1000],"modal":"not_modal"}""";
    private const string Drawer = """{"kind":"drawer","name":"Main menu","box":[0,0,700,1000],"modal":"modal"}""";
    private const string Backdrop = """{"kind":"backdrop","name":"Dimmed screen beside the menu","box":[700,0,1000,1000],"modal":"modal"}""";
    private const string Map = """{"name":"Street map","box":[0,0,1000,1000],"layer":0,"map":"map"}""";
    private const string Chart = """{"name":"Departures chart","box":[100,700,900,900],"layer":1,"map":"not_map"}""";

    [Fact]
    public void TheQuestionInTheCachingOrderAsksForTheLayersTopFirstAndTheDrawingAreasMarkedMapOrNot()
    {
        var request = AndroidPlacementTests.Placement(cached: true, homePicture: [1, 2, 3]);

        Assert.Equal(4, request.PromptTemplateVersion);
        Assert.Contains("\"layers\":[]", request.Instructions, StringComparison.Ordinal);
        Assert.Contains("\"drawing_areas\":[]", request.Instructions, StringComparison.Ordinal);
        Assert.Contains("layers lists, from the top down,", request.Instructions, StringComparison.Ordinal);
        Assert.Contains("a backdrop, the dimmed or shaded area", request.Instructions, StringComparison.Ordinal);
        Assert.Contains("a layer may have no node", request.Instructions, StringComparison.Ordinal);
        Assert.Contains("map when it shows a map", request.Instructions, StringComparison.Ordinal);
        foreach (var kind in AndroidPlacementModelAnswer.LayerKinds)
        {
            Assert.Contains(kind, request.Instructions, StringComparison.Ordinal);
        }
        // The new words are fixed instructions, so the cached start is still the same from one ask to the next.
        Assert.Equal(request.Instructions, AndroidPlacementTests.Placement(cached: true, homePicture: [4, 5, 6], homeState: "tab: first").Instructions);
    }

    [Fact]
    public void ThePlacesOwnPartsDrawnOverOtherContentAreLayersWhetherAlwaysThereOrOpened()
    {
        // A replay of a fixture recording found the model listing a permanent bottom sheet over a map in some readings and
        // not others, even for the same picture, and never a floating search bar over the map: the words said "over the
        // place's own content", which a permanent part is. A point on an unlisted part over a map reads as on the map.
        var request = AndroidPlacementTests.Placement(cached: true, homePicture: [1, 2, 3]);

        Assert.Equal(4, request.PromptTemplateVersion);
        Assert.Contains("each layer you see drawn over other content or over a drawing area", request.Instructions, StringComparison.Ordinal);
        Assert.Contains("whether it is always there or was opened", request.Instructions, StringComparison.Ordinal);
        Assert.Contains("a bottom sheet, a floating search bar or a floating button over a map", request.Instructions, StringComparison.Ordinal);
        Assert.Contains("A part beside the rest with nothing drawn under it, such as a tab bar or toolbar, is not a layer.",
            request.Instructions, StringComparison.Ordinal);
        Assert.Contains("It is empty when nothing is drawn over anything else.", request.Instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("over the place's own content", request.Instructions, StringComparison.Ordinal);
        // Areas not on any layer are still on the bottom content, numbered 0.
        Assert.Contains("or 0 for the content under every layer", request.Instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void APointOnAFloatingBarListedOverAMapIsNotOnTheMap()
    {
        // The reading's side of the same finding: once the bar is a layer, the map under it is not what a tap there hits.
        const string bar = """{"kind":"panel","name":"Search bar","box":[20,10,980,60],"modal":"not_modal"}""";
        var reading = Reading($"[{bar},{Sheet}]", $"[{Map}]");

        var onBar = reading.At(500, 150);
        Assert.Equal("Search bar", onBar.Layer!.Name);
        Assert.False(onBar.OnMap);
        Assert.True(reading.At(500, 500).OnMap);
    }

    [Fact]
    public void TheSchemaInTheCachingOrderRequiresTheLayersAndDrawingAreasAndTheOldOrdersSchemaIsUnchanged()
    {
        var profile = AnthropicTests.Claude();
        var cached = JsonNode.Parse(AndroidPlacementVision.Build(profile, AndroidPlacementTests.Placement(cached: true),
            AndroidPlacementModelAnswer.Answers, AndroidPlacementModelAnswer.NewKinds, AndroidPlacementModelAnswer.Confidences,
            AndroidPlacementModelAnswer.Waits))!["output_config"]!["format"]!["schema"]!;
        var required = cached["required"]!.AsArray().Select(node => node!.GetValue<string>()).ToArray();
        Assert.Contains("layers", required);
        Assert.Contains("drawing_areas", required);
        var layer = cached["properties"]!["layers"]!["items"]!;
        Assert.Equal(["kind", "name", "box", "modal"], layer["required"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Equal(AndroidPlacementModelAnswer.LayerKinds, layer["properties"]!["kind"]!["enum"]!.AsArray().Select(node => node!.GetValue<string>()));
        var area = cached["properties"]!["drawing_areas"]!["items"]!;
        Assert.Equal(["name", "box", "layer", "map"], area["required"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Equal(AndroidPlacementModelAnswer.Maps, area["properties"]!["map"]!["enum"]!.AsArray().Select(node => node!.GetValue<string>()));

        var old = JsonNode.Parse(AndroidPlacementVision.Build(profile, AndroidPlacementTests.Placement(cached: false),
            AndroidPlacementModelAnswer.Answers, AndroidPlacementModelAnswer.NewKinds, AndroidPlacementModelAnswer.Confidences,
            AndroidPlacementModelAnswer.Waits))!["output_config"]!["format"]!["schema"]!;
        Assert.Null(old["properties"]!["layers"]);
        Assert.Null(old["properties"]!["drawing_areas"]);
        Assert.DoesNotContain("layers", AndroidPlacementTests.Placement(cached: false).Instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAnswerWithLayersAndDrawingAreasIsReadTopFirst()
    {
        var (answer, problem) = AndroidPlacementModelAnswer.Parse(Answer($"[{Drawer},{Backdrop},{Sheet}]", $"[{Map},{Chart}]"), Given, layers: true);

        Assert.Null(problem);
        Assert.Equal(["drawer", "backdrop", "sheet"], answer!.Layers!.Select(layer => layer.Kind));
        Assert.Equal(new AndroidPlacementModelAnswer.Layer("drawer", "Main menu", [0, 0, 700, 1000], "modal"), answer.Layers![0],
            new LayerComparer());
        Assert.Equal(["Street map", "Departures chart"], answer.DrawingAreas!.Select(area => area.Name));
        Assert.Equal((0, "map"), (answer.DrawingAreas![0].On, answer.DrawingAreas[0].Map));
        Assert.Equal((1, "not_map"), (answer.DrawingAreas[1].On, answer.DrawingAreas[1].Map));

        // Nothing over the place's content and nothing drawn: two empty lists, not no reading.
        var (plain, none) = AndroidPlacementModelAnswer.Parse(Answer("[]", "[]"), Given, layers: true);
        Assert.Null(none);
        Assert.Empty(plain!.Layers!);
        Assert.Empty(plain.DrawingAreas!);
    }

    [Fact]
    public void AnAnswerToTheOldQuestionHasNoReadingAndIsReadAsBefore()
    {
        var (answer, problem) = AndroidPlacementModelAnswer.Parse(Answer(), Given);

        Assert.Null(problem);
        Assert.Null(answer!.Layers);
        Assert.Null(answer.DrawingAreas);
        // The fields are exactly those asked for: an old answer to the new question, or a new answer to the old, is not used.
        Assert.Contains("exactly the fields", AndroidPlacementModelAnswer.Parse(Answer(), Given, layers: true).Problem, StringComparison.Ordinal);
        Assert.Contains("exactly the fields", AndroidPlacementModelAnswer.Parse(Answer("[]", "[]"), Given).Problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""[{"kind":"popup","name":"Menu","box":[0,0,10,10],"modal":"modal"}]""", "[]", "layers")]
    [InlineData("""[{"kind":"menu","name":"","box":[0,0,10,10],"modal":"modal"}]""", "[]", "layers")]
    [InlineData("""[{"kind":"menu","name":"Menu","box":[],"modal":"modal"}]""", "[]", "layers")]
    [InlineData("""[{"kind":"menu","name":"Menu","box":[10,0,5,10],"modal":"modal"}]""", "[]", "layers")]
    [InlineData("""[{"kind":"menu","name":"Menu","box":[0,0,10,1001],"modal":"modal"}]""", "[]", "layers")]
    [InlineData("""[{"kind":"menu","name":"Menu","box":[0,0,10,10],"modal":"yes"}]""", "[]", "layers")]
    [InlineData("""[{"kind":"menu","name":"Menu","box":[0,0,10,10]}]""", "[]", "layers")]
    [InlineData("""{"kind":"menu"}""", "[]", "layers")]
    [InlineData("[]", """[{"name":"Map","box":[0,0,10,10],"layer":0,"map":"yes"}]""", "drawing areas")]
    [InlineData("[]", """[{"name":"Map","box":[0,0,10,10],"layer":1,"map":"map"}]""", "drawing areas")]
    [InlineData("[]", """[{"name":"Map","box":[0,0,10,10],"layer":-1,"map":"map"}]""", "drawing areas")]
    [InlineData("[]", """[{"name":"Map","box":[0,0,10],"layer":0,"map":"map"}]""", "drawing areas")]
    [InlineData("[]", """[{"name":"Map","box":[0,0,10,10],"map":"map"}]""", "drawing areas")]
    public void AReadingOutOfFormIsNotUsedAndTheProblemNamesTheList(string layers, string areas, string named)
    {
        var (answer, problem) = AndroidPlacementModelAnswer.Parse(Answer(layers, areas), Given, layers: true);

        Assert.Null(answer);
        Assert.StartsWith("its " + named + " were not", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadingsPastTheirLimitsAreNotUsed()
    {
        var eleven = "[" + string.Join(",", Enumerable.Repeat(Sheet, AndroidPlacementModelAnswer.LayerLimit + 1)) + "]";
        Assert.EndsWith($": it had {AndroidPlacementModelAnswer.LayerLimit + 1} entries",
            AndroidPlacementModelAnswer.Parse(Answer(eleven, "[]"), Given, layers: true).Problem, StringComparison.Ordinal);
        var name = new string('a', AndroidPlacementModelAnswer.LayerWordsLimit + 1);
        Assert.Null(AndroidPlacementModelAnswer.Parse(Answer($$"""[{"kind":"menu","name":"{{name}}","box":[0,0,10,10],"modal":"modal"}]""", "[]"),
            Given, layers: true).Answer);
        var areas = "[" + string.Join(",", Enumerable.Repeat(Map, AndroidPlacementModelAnswer.DrawingAreaLimit + 1)) + "]";
        Assert.Null(AndroidPlacementModelAnswer.Parse(Answer("[]", areas), Given, layers: true).Answer);
    }

    // The app's rows of a phone 1,000 pixels wide, under a 100-pixel status bar and over a 100-pixel navigation bar.
    private static readonly (int Top, int Bottom, int Width) Rows = (100, 2100, 1000);

    private static AndroidPlaceReading Reading(string layers, string areas) =>
        AndroidPlaceReading.Of(AndroidPlacementModelAnswer.Parse(Answer(layers, areas), Given, layers: true).Answer!, Rows)!;

    [Fact]
    public void TheReadingGivesItsBoxesInPhonePixels()
    {
        var reading = Reading($"[{Sheet}]", $"[{Map}]");

        Assert.Equal((0, 1300, 1000, 2100), reading.PhoneBox(reading.Layers[0].Box));
        Assert.Equal((0, 100, 1000, 2100), reading.PhoneBox(reading.DrawingAreas[0].Box));
    }

    [Fact]
    public void WhatIsOnTopAtAPointIsTheTopLayerThereThenWhatIsDrawnOnItThenThePlacesOwnContent()
    {
        var reading = Reading($"[{Sheet}]", $"[{Map},{Chart}]");

        // On the sheet, outside its chart: the sheet.
        var onSheet = reading.At(500, 1350);
        Assert.Equal("Nearby stops", onSheet.Layer!.Name);
        Assert.Null(onSheet.Area);
        // On the chart drawn on the sheet: the chart, on the sheet. The map under the sheet is not on top there.
        var onChart = reading.At(500, 1700);
        Assert.Equal(("Nearby stops", "Departures chart"), (onChart.Layer!.Name, onChart.Area!.Name));
        // Above the sheet: the map, drawn on the content under every layer.
        var onMap = reading.At(500, 500);
        Assert.Null(onMap.Layer);
        Assert.Equal("map", onMap.Area!.Map);
        Assert.True(onMap.OnMap);
        Assert.False(onChart.OnMap);
        Assert.False(onSheet.OnMap);
    }

    [Fact]
    public void ABackdropIsOnTopBesideItsPanelAndAPointWithNothingReadIsThePlacesOwnContent()
    {
        var reading = Reading($"[{Drawer},{Backdrop}]", "[]");

        Assert.Equal("drawer", reading.At(300, 1000).Layer!.Kind);
        Assert.Equal("backdrop", reading.At(800, 1000).Layer!.Kind);
        Assert.True(reading.At(800, 1000).Layer!.Modal == "modal");

        var plain = Reading("[]", "[]").At(500, 1000);
        Assert.Null(plain.Layer);
        Assert.Null(plain.Area);
        Assert.True(plain.Plain);
        // The status bar and the navigation bar are not the app's: nothing the model read is there.
        Assert.True(reading.At(300, 50).Outside);
        Assert.True(reading.At(300, 2150).Outside);
    }

    [Fact]
    public void TheLayersOverABoxAreThoseItOverlapsTopFirst()
    {
        var reading = Reading($"[{Drawer},{Backdrop},{Sheet}]", "[]");

        // A control on the place's content at the bottom right lies under the backdrop and the sheet, not the drawer.
        Assert.Equal(["backdrop", "sheet"], reading.Over((750, 1500, 950, 1600)).Select(layer => layer.Kind));
        Assert.Empty(Reading($"[{Sheet}]", "[]").Over((0, 200, 100, 300)));
    }

    [Fact]
    public void AnAnswerWithNoReadingOrWithoutTheAppsRowsGivesNoReading()
    {
        Assert.Null(AndroidPlaceReading.Of(AndroidPlacementModelAnswer.Parse(Answer(), Given).Answer!, Rows));
        Assert.Null(AndroidPlaceReading.Of(AndroidPlacementModelAnswer.Parse(Answer("[]", "[]"), Given, layers: true).Answer!,
            (IReadOnlyList<Recorder.Contracts.AndroidAccessibilityWindow>)[]));
    }

    [Fact]
    public void TheReadingInWordsNamesEachLayerAndDrawingArea()
    {
        var reading = Reading($"[{Sheet}]", $"[{Map},{Chart}]");

        Assert.Equal("the model read 1 layer, top first: sheet \"Nearby stops\" [0,1300,1000,2100], not modal; " +
            "2 drawing areas: \"Street map\" [0,100,1000,2100] on the content under every layer, a map; " +
            "\"Departures chart\" [100,1500,900,1900] on layer 1, not a map", reading.Line);
        Assert.Equal("the model read no layer and no drawing area", Reading("[]", "[]").Line);
    }

    private sealed class LayerComparer : IEqualityComparer<AndroidPlacementModelAnswer.Layer>
    {
        public bool Equals(AndroidPlacementModelAnswer.Layer? x, AndroidPlacementModelAnswer.Layer? y) =>
            x is not null && y is not null && x.Kind == y.Kind && x.Name == y.Name && x.Box.SequenceEqual(y.Box) && x.Modal == y.Modal;

        public int GetHashCode(AndroidPlacementModelAnswer.Layer obj) => obj.Kind.GetHashCode(StringComparison.Ordinal);
    }
}
