using System.Text.Json;
using Recorder.Contracts;
using Recorder.Session;

namespace Recorder.Tests;

/// <summary>The explorer's records as the recording checks them and the player shows them.</summary>
public sealed class ExplorerTimelineTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static JsonElement Step(string reply = AndroidExplorerRecords.Sent, string? place = "Place 1, Fixture home") =>
        JsonSerializer.SerializeToElement(new AndroidExplorerStep(4, AndroidExplorerRecords.Tap, AndroidExplorerRecords.TestingByDirectTouch,
            true, "Tap \"Fixture open\" (Button), to test it by direct touch.", place, "\"Fixture open\" (Button)", 20, 120, null, null,
            null, reply, reply == AndroidExplorerRecords.Sent ? null : "Fixture refusal", 5_000, 2_000), Web);

    private static List<EventValidationIssue> Validate(string type, JsonElement payload)
    {
        var issues = new List<EventValidationIssue>();
        EventPayloadValidator.Validate(AndroidExplorerRecords.Channel, type, payload, 0, issues);
        return issues;
    }

    [Fact]
    public void TheRecordingAcceptsEachKindOfRecordAndRefusesOneMissingAProperty()
    {
        Assert.True(EventPayloadValidator.IsBuiltInChannel(AndroidExplorerRecords.Channel));
        Assert.Empty(Validate(AndroidExplorerRecords.StepEventType, Step()));
        Assert.Empty(Validate(AndroidExplorerRecords.PlaceEventType, JsonSerializer.SerializeToElement(
            new AndroidExplorerPlace(null, "new", "trees", true, "Fixture reason", "Recorder placement: fixture"), Web)));
        Assert.Empty(Validate(AndroidExplorerRecords.NoteEventType, JsonSerializer.SerializeToElement(new AndroidExplorerNote("Recorder note"), Web)));

        var missing = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(Step())!;
        missing.Remove("intent");
        Assert.NotEmpty(Validate(AndroidExplorerRecords.StepEventType, JsonSerializer.SerializeToElement(missing)));
        var unknown = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(Step())!;
        unknown["activity"] = JsonSerializer.SerializeToElement("fixture-activity");
        Assert.NotEmpty(Validate(AndroidExplorerRecords.StepEventType, JsonSerializer.SerializeToElement(unknown)));
    }

    [Fact]
    public void TheTimelineShowsAStepsIntentWithItsReplyWhenNotSent()
    {
        Assert.Equal("Tap \"Fixture open\" (Button), to test it by direct touch.",
            ExplorerTimeline.Summary(AndroidExplorerRecords.StepEventType, Step()));
        Assert.Equal("Tap \"Fixture open\" (Button), to test it by direct touch. (refused)",
            ExplorerTimeline.Summary(AndroidExplorerRecords.StepEventType, Step(AndroidExplorerRecords.Refused)));
        Assert.Equal("Placement: Place 2, Fixture detail, known by the model channel",
            ExplorerTimeline.Summary(AndroidExplorerRecords.PlaceEventType, JsonSerializer.SerializeToElement(
                new AndroidExplorerPlace("Place 2, Fixture detail", "known", "model", true, "Fixture reason", "Recorder placement"), Web)));
    }

    [Fact]
    public void ThePropertiesPanelSaysTheStepInWordsAndWhetherItIsTestEvidence()
    {
        var lines = ExplorerTimeline.Describe(AndroidExplorerRecords.Channel, AndroidExplorerRecords.StepEventType, Step(place: null));
        Assert.Equal("Explorer step 4: Tap \"Fixture open\" (Button), to test it by direct touch.", lines[0]);
        Assert.Equal("Place: none decided yet", lines[1]);
        Assert.Contains("test evidence", lines[2], StringComparison.Ordinal);
        Assert.Contains("at 20, 120, on \"Fixture open\" (Button)", lines[3], StringComparison.Ordinal);
        Assert.Empty(ExplorerTimeline.Describe("session.annotations", AndroidExplorerRecords.StepEventType, Step()));
    }

    [Fact]
    public void PlaybackKeepsEveryPropertyTheSummaryReads()
    {
        Assert.All(ExplorerTimeline.SummaryProperties, property => Assert.Contains(property, SessionPlaybackArchiveBuilder.PayloadProperties));
    }

    [Fact]
    public void OnlyNotesTheRecorderWroteAreTheExplorers()
    {
        Assert.True(AndroidExplorerRecords.IsExplorerNote("Recorder app exploration: fixture"));
        Assert.False(AndroidExplorerRecords.IsExplorerNote("Fixture note of the tester"));
    }
}
