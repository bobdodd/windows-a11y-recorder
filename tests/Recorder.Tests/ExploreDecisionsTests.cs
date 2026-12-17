using System.Text.Json;
using Recorder.ExploreReplay;

namespace Recorder.Tests;

/// <summary>
/// The replay's reading of the explorer's own markers into decisions about where the phone was. Every marker here is
/// made up from the recorder's wording with numbered places only.
/// </summary>
public sealed class ExploreDecisionsTests
{
    private static string Explorer(string body) => $"Recorder app exploration 0a1b2c3d: {body}";

    private static string Investigation(string body) => $"Recorder screen investigation 0a1b2c3d: {body}";

    [Theory]
    [InlineData("started on Screen 1, \"Start\"; window 12, 40 items.", "started", "Screen 1", null, null)]
    [InlineData("investigating Screen 4.", "investigating", "Screen 4", null, null)]
    [InlineData("going to Overlay 3 in 2 steps.", "going", "Overlay 3", null, null)]
    [InlineData("a tap on Screen 4 led to Screen 9, found now.", "found", "Screen 9", "Screen 4", null)]
    [InlineData("a tap on Screen 4 led to Screen 2.", "arrived", "Screen 2", "Screen 4", null)]
    [InlineData("a tap outside the panel on Overlay 3 led to Screen 1.", "arrived", "Screen 1", "Overlay 3", null)]
    [InlineData("Touch on Screen 11 went to Screen 22, not Screen 20.", "routefail", "Screen 22", "Screen 11", "Screen 20")]
    [InlineData("Back on Screen 5 went to a screen that could not be read, not Screen 1.", "routelost", null, "Screen 5", "Screen 1")]
    [InlineData("Touch on Screen 5 was not found again (1 of 3).", "stepmissing", "Screen 5", null, null)]
    [InlineData("Dialog 1, open when exploration started, has closed; Screen 2 is home now.", "rehomed", "Screen 2", "Dialog 1", null)]
    [InlineData("after the tester's Continue, Screen 1 was not confirmed. The app is on Screen 7.", "testerfail", "Screen 7", null, "Screen 1")]
    [InlineData("after the tester's Continue, Screen 1 was not confirmed. The app is on a screen not found before.", "testerfail", null, null, "Screen 1")]
    [InlineData("the move back ended after 2 inputs. The app is on Screen 14.", "backplaced", "Screen 14", null, null)]
    [InlineData("the scroll back ended. The app is on a screen with the shape of Screen 6 and its list scrolled to items not seen before.", "backshape", "Screen 6", null, null)]
    [InlineData("the move back ended after 1 input. The app is on a screen not found before.", "backunplaced", null, null, null)]
    [InlineData("the app is in the window of Screen 14 with a shape not seen before, and moving back.", "windowof", "Screen 14", null, null)]
    [InlineData("the app is on a screen with the shape of Screen 8 and its list scrolled.", "shapeof", "Screen 8", null, null)]
    [InlineData("the app is on Screen 22, not yet investigated, reached from Screen 11; investigating it here.", "placed", "Screen 22", null, null)]
    [InlineData("the launcher entry opened Screen 1.", "launcher", "Screen 1", null, null)]
    [InlineData("Overlay 6 appeared over Screen 4 without input.", "appeared", "Overlay 6", "Screen 4", null)]
    [InlineData("Dialog 7, which appeared without input, closed onto Screen 4; Back was not sent.", "closed", "Dialog 7", "Screen 4", null)]
    [InlineData("asked the tester to return the app to Screen 1, \"Start\".", "ask", "Screen 1", null, null)]
    [InlineData("Screen 1 was confirmed after the tester's return.", "tester", "Screen 1", null, null)]
    [InlineData("Touch on Screen 1, Start went to Screen 7, Times at a stop, not Screen 16, Timetable.", "routefail", "Screen 7", "Screen 1", "Screen 16")]
    [InlineData("Back on Screen 5, Results went to a screen that could not be read, not Screen 1, Start.", "routelost", null, "Screen 5", "Screen 1")]
    [InlineData("Touch on Screen 5, Results was not found again (2 of 3).", "stepmissing", "Screen 5", null, null)]
    [InlineData("Dialog 1, Welcome, open when exploration started, has closed; Screen 2, Start is home now.", "rehomed", "Screen 2", "Dialog 1", null)]
    [InlineData("after the tester's Continue, Screen 1, Start was not confirmed. The app is on Screen 7, \"Times\".", "testerfail", "Screen 7", null, "Screen 1")]
    [InlineData("a tap on Screen 7, Times at a stop led to Screen 17, found now.", "found", "Screen 17", "Screen 7", null)]
    [InlineData("going to Screen 16, Timetable in 2 steps.", "going", "Screen 16", null, null)]
    [InlineData("the app is on Screen 16, not yet investigated, reached from Screen 1, Start; investigating it here.", "placed", "Screen 16", null, null)]
    [InlineData("4:15 p.m. on Screen 7, Times at a stop was not found again (1 of 2).", "stepmissing", "Screen 7", null, null)]
    public void ReadsExplorerDecisions(string body, string type, string? claim, string? from, string? expected)
    {
        var decision = ExploreDecisions.Read(Explorer(body));

        Assert.Equal(new ExploreDecision(type, claim, from, expected), decision);
    }

    [Fact]
    public void ReadsTheInvestigationsReturnChecks()
    {
        Assert.Equal("confirmed", ExploreDecisions.Read(Investigation("the starting screen was confirmed after the return; testing continues."))?.Type);
        Assert.Equal("notconfirmed", ExploreDecisions.Read(Investigation("the starting screen was not confirmed after the return."))?.Type);
        Assert.Equal(new ExploreDecision("same", "Screen 4"), ExploreDecisions.Read(Investigation(
            "sent no return input. Its content changed in the same window, but the tree matched Screen 4, Start – Times tab again " +
            "by its signature, so no return input was needed.")));
        Assert.Equal(new ExploreDecision("leftto", "Screen 1"), ExploreDecisions.Read(Investigation(
            "the screen under test was not returned to. It went to Screen 1, a screen on the way to Screen 6, and Back cannot return from there.")));
    }

    [Fact]
    public void IgnoresMarkersThatRecordNoDecisionAndNotesThatAreNotTheRecorders()
    {
        Assert.Null(ExploreDecisions.Read(Explorer("mapping Screen 4 by scrolling; this input is setup, not test evidence.")));
        Assert.Null(ExploreDecisions.Read("a tester's note: the app is on Screen 4."));
        Assert.Null(ExploreDecisions.Body("Recorder app exploration: no tag"));
        Assert.Equal("investigating Screen 4.", ExploreDecisions.Body(Explorer("investigating Screen 4.")));
    }

    [Fact]
    public void ReadsTheNameTheModelGaveAPlace()
    {
        Assert.Equal(("Overlay 3", "Route options"),
            ExploreDecisions.Name(Explorer("Overlay 3 is named \"Route options\" by the model; this is inference.")));
        Assert.Null(ExploreDecisions.Name(Explorer("investigating Overlay 3.")));
    }

    [Fact]
    public void ListsEveryPlaceAMarkerNamesInOrder()
    {
        Assert.Equal(["Screen 11", "Other app 15", "Screen 20"],
            ExploreDecisions.Places(Explorer("Touch on Screen 11 went to Other app 15, not Screen 20.")));
    }

    [Fact]
    public void ReadsTheNoteOfAMarkerPayload()
    {
        using var marker = JsonDocument.Parse("{\"note\":\"x\"}");
        using var other = JsonDocument.Parse("{\"text\":\"x\"}");

        Assert.Equal("x", ExploreDecisions.NoteOf(marker.RootElement));
        Assert.Null(ExploreDecisions.NoteOf(other.RootElement));
    }

    [Fact]
    public void TakesTheFirstScreenshotSoonAfterADecisionElseTheLastBefore()
    {
        var second = TimeSpan.FromSeconds(1).Ticks * 100;
        (long, string)[] shots = [(10 * second, "a.png"), (20 * second, "b.png"), (30 * second, "c.png")];

        Assert.Equal("b.png", DecisionsReplay.ShotFor(shots, 18 * second));
        Assert.Equal("b.png", DecisionsReplay.ShotFor(shots, 20 * second));
        Assert.Equal("b.png", DecisionsReplay.ShotFor(shots, 25 * second));
        Assert.Equal("c.png", DecisionsReplay.ShotFor(shots, 40 * second));
        Assert.Equal("a.png", DecisionsReplay.ShotFor(shots, 5 * second));
        Assert.Null(DecisionsReplay.ShotFor([], 5 * second));
    }

    [Fact]
    public void TakesTheScreenshotNearestAMomentBeforeOrAfterItAndTheEarlierWhenAsNear()
    {
        var second = TimeSpan.FromSeconds(1).Ticks * 100;
        (long, string)[] shots = [(10 * second, "a.png"), (20 * second, "b.png"), (30 * second, "c.png")];

        Assert.Equal("b.png", DecisionsReplay.NearestShot(shots, 18 * second));
        Assert.Equal("a.png", DecisionsReplay.NearestShot(shots, 14 * second));
        Assert.Equal("a.png", DecisionsReplay.NearestShot(shots, 15 * second));
        Assert.Equal("c.png", DecisionsReplay.NearestShot(shots, 90 * second));
        Assert.Equal("a.png", DecisionsReplay.NearestShot(shots, 1 * second));
        Assert.Null(DecisionsReplay.NearestShot([], 5 * second));
    }

    [Fact]
    public void TakesTheNearestScreenshotOnlyFromThoseTakenBeforeTheNextTreeRead()
    {
        var second = TimeSpan.FromSeconds(1).Ticks * 100;
        (long, string)[] shots = [(10 * second, "a.png"), (20 * second, "b.png"), (30 * second, "c.png")];

        // b is nearest to 19 but taken after the next tree read at 19.5, so a is taken.
        Assert.Equal("a.png", DecisionsReplay.NearestShot(shots, 19 * second, 19 * second + second / 2));
        Assert.Equal("b.png", DecisionsReplay.NearestShot(shots, 19 * second, 21 * second));
        Assert.Equal("a.png", DecisionsReplay.NearestShot(shots, 19 * second, 20 * second));
        Assert.Null(DecisionsReplay.NearestShot(shots, 5 * second, 8 * second));
    }

    [Fact]
    public void TakesTheLastScreenshotWhileTheTreesScreenWasInFront()
    {
        var second = TimeSpan.FromSeconds(1).Ticks * 100;
        (long, string)[] shots = [(11 * second, "a.png"), (13 * second, "b.png"), (16 * second, "c.png")];
        (long, string?)[] trees = [(10 * second, "k1"), (12 * second, "k2"), (14 * second, "k2"), (15 * second, "k1")];

        Assert.Equal("b.png", DecisionsReplay.ShotWhileShown(shots, trees, 2));
        Assert.Equal("a.png", DecisionsReplay.ShotWhileShown(shots, trees, 0));
        Assert.Equal("c.png", DecisionsReplay.ShotWhileShown(shots, trees, 3));
    }

    [Fact]
    public void FallsBackToTheScreenshotNearTheTreeWhenNoneWasTakenWhileItWasShown()
    {
        var second = TimeSpan.FromSeconds(1).Ticks * 100;
        (long, string)[] shots = [(17 * second, "a.png")];
        (long, string?)[] trees = [(10 * second, "k1"), (15 * second, "k2"), (16 * second, "k3")];

        Assert.Equal("a.png", DecisionsReplay.ShotWhileShown(shots, trees, 2));
        Assert.Equal("a.png", DecisionsReplay.ShotWhileShown(shots, trees, 0));
    }
}
