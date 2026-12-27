using System.Text.Json;
using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Phase 2b of docs/architecture/android-exploration-pre-retest-plan.md: the positive drag rule (L77, L78) and the two
// record faults found beside it in F6 (L79, L80), at the level of a whole exploration. The tests are written first and
// fail on the code before the rule. Everything here is synthetic.
public sealed partial class AndroidInteractionExplorationTests
{
    /// <summary>
    /// The stub placement model for the sliding panel's screen, as <see cref="PanelReading"/>, with two ways the model's
    /// reading may differ from the picture: the map read only where it shows, above the panel's top edge as it is when
    /// asked, as a model reads a picture; or the sheet left out of the reading.
    /// </summary>
    private static Action<AndroidInteractionExploration> PanelReadingOf(SlidingPanel panel, bool mapWhereShown, bool withSheet,
        AndroidNodeBounds? card = null) => service =>
    {
        int? number = null;
        service.PlaceScreensWith((question, _) =>
        {
            if (number is null && question.Numbers.Count == 1)
            {
                number = question.Numbers.Single();
            }
            var layers = new List<string>();
            if (card is { } over)
            {
                // The card is on top, so it is read first; the phone is 300 by 500, read in thousandths.
                layers.Add($$"""{"kind":"card","name":"Map layers","box":[{{over.Left * 1000 / 300}},{{over.Top * 2}},{{over.Right * 1000 / 300}},{{over.Bottom * 2}}],"modal":"not_modal"}""");
            }
            if (withSheet)
            {
                layers.Add($$"""{"kind":"sheet","name":"Nearby stops","box":[0,{{panel.Top * 2}},1000,880],"modal":"not_modal"}""");
            }
            layers.Add("""{"kind":"other","name":"Title bar","box":[0,0,1000,120],"modal":"not_modal"}""");
            var mapBottom = mapWhereShown ? panel.Top * 2 : 880;
            var areas = $$"""[{"name":"Map","box":[0,120,1000,{{mapBottom}}],"layer":0,"map":"map"}]""";
            var known = number is { } place && question.Numbers.Contains(place);
            var content = PlacementAnswerWithReading(known ? "known" : "new", "[" + string.Join(",", layers) + "]", areas,
                place: known ? number!.Value : 0, newKind: known ? "none" : "screen");
            var (answer, problem) = AndroidPlacementModelAnswer.Parse(content, question.Numbers, layers: true);
            return Task.FromResult(new AndroidPlacementModelReply(problem, "stub model") { Answer = answer, Content = content });
        });
    };

    /// <summary>
    /// Tests 7 and 9 (L77): the model read the map only above the panel, as the picture showed it when asked. Once the
    /// panel has moved down, the part between the read map and the panel's top was never read as anything. A drag starts
    /// only on the panel, the layer that holds what it moves, and 12 px or more inside its top edge, never in that unread
    /// part. Before the rule, a start there was allowed because nothing refused it.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task ADragStartsOnlyOnThePanelWhenTheModelReadTheMapOnlyWhereItShowed()
    {
        var panel = new SlidingPanel { Skips = true, SeeThrough = true };
        var run = await ExploreStoppedAsync(panel, swipe: _ => { }, configure: PanelReadingOf(panel, mapWhereShown: true, withSheet: true));

        var status = string.Join("\n", panel.Inputs) + "\n\n" + string.Join("\n", run.Markers);
        Assert.True(panel.Drags.Count > 0, "no drag was sent\n\n" + status);
        var off = panel.Starts.Where(start => start.Y < start.Top + AndroidDragStarts.LayerEdge).ToArray();
        Assert.True(off.Length == 0, $"{off.Length} of {panel.Starts.Count} drags started above the panel or within " +
            $"{AndroidDragStarts.LayerEdge} px of its top: " +
            string.Join(", ", off.Select(start => $"y {start.Y} with the panel's top at {start.Top}")) + "\n\n" + status);
    }

    /// <summary>
    /// Test 8: the model's reading left out the sheet, so by the reading what the drag moves lies on the map. No drag is
    /// sent, and the run says why: the reading has no layer for what the drag moves. Before the rule each start was refused
    /// as on the map, with a reason that did not say the reading had left the content's layer out.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task NoDragIsSentWhenTheReadingHasNoLayerForWhatItMovesAndTheRunSaysSo()
    {
        var panel = new SlidingPanel { Skips = true, SeeThrough = true };
        var run = await ExploreStoppedAsync(panel, swipe: _ => { }, configure: PanelReadingOf(panel, mapWhereShown: false, withSheet: false));

        var status = string.Join("\n", panel.Inputs) + "\n\n" + string.Join("\n", run.Markers);
        Assert.True(panel.Drags.Count == 0, $"{panel.Drags.Count} drags were sent though the reading had no layer for the panel\n\n" + status);
        // A drag's notes are in the screen's mapping summary in the report, not in the progress markers, so both are read.
        var said = run.Markers.Concat(run.Report.Screens.Select(visit => visit.Map?.Summary ?? ""));
        Assert.True(said.Any(line => line.Contains("no layer for what the drag moves", StringComparison.Ordinal)),
            "the run does not say the reading had no layer for what the drag moves\n\n" + status);
    }

    /// <summary>
    /// L79: a drag's step record states the reading its start was placed with, and what that reading, followed to where
    /// its layers are now, has on top at the start. A drag that started on the panel is not recorded as on the map because
    /// the record read the placement's reading as it was, before the panel moved.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task ADragsRecordStatesTheFollowedReadingItsStartWasPlacedWith()
    {
        var panel = new SlidingPanel { Skips = true, SeeThrough = true };
        var log = new ExplorerLog();
        var reading = PanelReading(panel);
        await ExploreStoppedAsync(panel, swipe: _ => { }, configure: service => { reading(service); log.Attach(service); });

        var drags = log.Steps.Where(step => Text(step, "input") == AndroidExplorerRecords.Drag && Text(step, "reply") == AndroidExplorerRecords.Sent).ToArray();
        Assert.True(drags.Length > 0, "no drag was sent\n\n" + string.Join("\n", panel.Inputs));
        Assert.True(drags.Length == panel.Starts.Count, $"{drags.Length} drag steps for {panel.Starts.Count} drags the panel took\n\n" + Words(drags));
        var failed = new List<string>();
        for (var index = 0; index < drags.Length; index++)
        {
            var (step, start) = (drags[index], panel.Starts[index]);
            if (Text(step, "reading") is not { Length: > 0 })
            {
                failed.Add("no reading stated: " + step);
            }
            if (start.Y >= start.Top + AndroidDragStarts.LayerEdge &&
                !(Text(step, "onTopByReading") ?? "").Contains("sheet \"Nearby stops\"", StringComparison.Ordinal))
            {
                failed.Add($"started on the panel at y {start.Y} (top {start.Top}) but recorded as: {Text(step, "onTopByReading")}");
            }
        }
        Assert.True(failed.Count == 0, string.Join("\n", failed));
    }

    /// <summary>
    /// L80: a direct tap on the screen under test opened another screen, which was placed, and the way back returned to
    /// the screen under test, confirmed from the tree with no new placement. The tests after the return are on the screen
    /// under test, so their records name its place, and what is on top by reading is read on that place's reading, not
    /// the other screen's.
    /// </summary>
    [Theory(Timeout = 240_000)]
    [InlineData(150, 20, 0)]
    [InlineData(60, 5, 12)]
    public async Task StepsAfterAConfirmedReturnNameTheScreenUnderTestNotTheScreenLeft(int quietMs, int settleMs, int top)
    {
        var log = new ExplorerLog();
        await ExploreTwinAsync(quietMs, settleMs, top, configure: log.Attach, hazards: Read);

        var records = log.Records;
        var failed = new List<string>();
        var checkedReturns = 0;
        for (var index = 0; index < records.Count; index++)
        {
            var (type, back) = records[index];
            if (type != AndroidExplorerRecords.StepEventType || Text(back, "input") != AndroidExplorerRecords.BackKey ||
                Text(back, "activity") != AndroidExplorerRecords.Returning)
            {
                continue;
            }
            // The test step that left the screen under test, and whether another place was decided on after it.
            var (before, placedAway) = (default(JsonElement?), false);
            for (var earlier = index - 1; earlier >= 0; earlier--)
            {
                var (earlierType, payload) = records[earlier];
                if (earlierType == AndroidExplorerRecords.PlaceEventType)
                {
                    placedAway = true;
                }
                else if (earlierType == AndroidExplorerRecords.StepEventType &&
                    (Text(payload, "activity") ?? "").StartsWith("testing-", StringComparison.Ordinal))
                {
                    before = payload;
                    break;
                }
            }
            // The next test step, when no placement comes before it.
            JsonElement? after = null;
            for (var later = index + 1; later < records.Count; later++)
            {
                var (laterType, payload) = records[later];
                if (laterType == AndroidExplorerRecords.PlaceEventType)
                {
                    break;
                }
                if (laterType == AndroidExplorerRecords.StepEventType && (Text(payload, "activity") ?? "").StartsWith("testing-", StringComparison.Ordinal))
                {
                    after = payload;
                    break;
                }
            }
            if (before is not { } left || after is not { } next || !placedAway)
            {
                continue;
            }
            checkedReturns++;
            var place = Text(left, "place");
            var wrong = new List<string>();
            if (Text(next, "place") != place)
            {
                wrong.Add($"a test on {place} was recorded on {Text(next, "place")}");
            }
            if (Text(next, "onTopByReading") is { } onTop && place is not null && !onTop.EndsWith($", on {place}", StringComparison.Ordinal))
            {
                wrong.Add($"what is on top was read on another place's reading: {onTop}");
            }
            if (wrong.Count > 0)
            {
                failed.Add($"after the return from {Text(back, "place")}, " + string.Join("; ", wrong) + ": " + next);
            }
        }
        Assert.True(checkedReturns > 0, "no confirmed return from a placed screen came before a test step\n\n" + Words(log.Steps));
        Assert.True(failed.Count == 0, $"{failed.Count} of {checkedReturns} returns:\n" + string.Join("\n", failed));
    }
    /// <summary>
    /// L82: the panel's bottom edge rests on a blank band of the screen itself, below the map, which no layer covers. Mapping
    /// starts with the panel closed, drags it up and puts it back. Wherever the panel's top is when a drag's start is
    /// checked, its bottom stays at the band's edge, so the reading the drag was placed from, followed to where its layers
    /// were, has the panel's bottom there too: the panel grew, it did not move whole.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task APanelRaisedOverABandOfTheScreenKeepsItsBottomEdgeInTheReadingEachDragIsPlacedFrom()
    {
        var panel = new SlidingPanel { Skips = true, SeeThrough = true };
        panel.Slide(SlidingPanel.Closed);
        var log = new ExplorerLog();
        var reading = PanelReadingOf(panel, mapWhereShown: false, withSheet: true);
        await ExploreStoppedAsync(panel, swipe: _ => { }, configure: service => { reading(service); log.Attach(service); });

        var drags = log.Steps.Where(step => Text(step, "input") == AndroidExplorerRecords.Drag && Text(step, "reply") == AndroidExplorerRecords.Sent).ToArray();
        Assert.True(panel.Starts.Any(start => start.Top < SlidingPanel.Closed - 100),
            "no drag started with the panel raised\n\n" + string.Join("\n", panel.Inputs));
        var failed = new List<string>();
        foreach (var step in drags)
        {
            var said = Text(step, "reading") ?? "";
            var at = said.IndexOf("sheet \"Nearby stops\" [", StringComparison.Ordinal);
            if (at < 0)
            {
                failed.Add("no sheet in the reading: " + said);
                continue;
            }
            var box = said[(said.IndexOf('[', at) + 1)..said.IndexOf(']', at)].Split(',').Select(int.Parse).ToArray();
            if (box[3] != 440)
            {
                failed.Add($"step {step.GetProperty("step")} from y {step.GetProperty("y")}: the sheet's bottom is {box[3]}, not 440, in: {said}");
            }
        }
        Assert.True(drags.Length > 0, "no drag was sent\n\n" + string.Join("\n", panel.Inputs));
        Assert.True(failed.Count == 0, string.Join("\n", failed));
    }
}
