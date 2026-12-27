using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// L85: a screen whose page holds a map above a panel, and whose panel testing raised over the whole screen and left there,
// with Android sending no scroll event. A later visit runs the methods left from where the phone is, with the targets the
// model saw on the first visit's picture, so it must first put the content back as it was when that testing began.
public sealed partial class AndroidInteractionExplorationTests
{
    [Fact]
    public async Task ALaterVisitPutsBackContentTheFirstVisitsTestingLeftMovedBeforeItTapsWhatTheModelSawThere()
    {
        // The phone path: mapping takes the page's step as a change of layout. The first visit's first swipe takes
        // TalkBack's focus to a row below the screen and the page scrolls to show it, carrying the banner off the top, and
        // another view of the app reports scrolling, so testing stops there with Tab and direct touch not begun. The later
        // visit that runs them puts the page back once, does not tap where the banner was first seen while the panel is
        // drawn there, and taps the banner where it is.
        var panel = new SlidingPanel { Page = true, Banner = "Fixture menu" };
        var first = panel.BannerBox;
        var run = await ExploreLongPageAsync(panel, swipe: number =>
        {
            if (number == 1)
            {
                panel.Slide(SlidingPanel.Full);
                panel.FocusRow("Stop 4");
                panel.Rig.Event("TYPE_VIEW_SCROLLED", null);
            }
        });

        Assert.Equal(AndroidMapEnd.LayoutChanged, run.Map?.End);
        Assert.Contains(run.Markers, marker => marker.Contains("investigating Screen 1, remaining methods only.", StringComparison.Ordinal));
        Assert.Single(run.Markers, marker => marker.Contains("is away from where it was when its testing began", StringComparison.Ordinal));
        Assert.DoesNotContain(run.Taps, tap => tap.On != "Fixture menu" && tap.Point.X >= first.Left && tap.Point.X < first.Right &&
            tap.Point.Y >= first.Top && tap.Point.Y < first.Bottom);
        Assert.Contains(run.Taps, tap => tap.On == "Fixture menu");
    }

    [Fact]
    public async Task ALaterVisitDoesNotMoveContentThatIsWhereItWasWhenTheFirstVisitsTestingBegan()
    {
        // Guard: the first visit's swipe moves nothing, and testing stops there as another view of the app reports
        // scrolling. The later visit finds the content where it was, so nothing is put back before it is tested.
        var panel = new SlidingPanel { Page = true, Banner = "Fixture menu" };
        var run = await ExploreLongPageAsync(panel, swipe: number =>
        {
            if (number == 1)
            {
                panel.Rig.Event("TYPE_VIEW_SCROLLED", null);
            }
        });

        Assert.Contains(run.Markers, marker => marker.Contains("investigating Screen 1, remaining methods only.", StringComparison.Ordinal));
        Assert.DoesNotContain(run.Markers, marker => marker.Contains("when its testing began", StringComparison.Ordinal));
        Assert.Contains(run.Taps, tap => tap.On == "Fixture menu");
    }

    /// <summary>
    /// Explores the page's screen, with the model seeing the banner and the panel's heading, and <paramref name="swipe"/>
    /// run at each TalkBack swipe, given its number; the tester's requests are answered with Stop. Returns the first visit's
    /// map, the markers, and each tap with what it landed on.
    /// </summary>
    private static async Task<(AndroidScreenMap? Map, IReadOnlyList<string> Markers, List<(AndroidInteractionPoint Point, string On)> Taps)>
        ExploreLongPageAsync(SlidingPanel panel, Action<int> swipe)
    {
        var service = panel.Build();
        var swipes = 0;
        var at = Started;
        var taps = new List<(AndroidInteractionPoint Point, string On)>();
        var modes = new ModeRig { OnTab = () => panel.Now = at };
        service.ConfigureInvestigation((_, point, kind, _) =>
            {
                at += 2_000_000_000;
                if (kind == AndroidInvestigationInput.Tap)
                {
                    panel.Now = at;
                    taps.Add((point, panel.At(point)));
                }
                if (kind == AndroidInvestigationInput.Explore)
                {
                    panel.FocusHeading(at);
                }
                return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", at));
            }, () => modes, _ => Task.CompletedTask,
            (_, _, _) =>
            {
                at += 2_000_000_000;
                panel.Now = at;
                swipe(++swipes);
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", at));
            }, settleMotion: _ => Task.CompletedTask);
        static IReadOnlyList<AndroidTreeNode> Seen(AndroidInteractionSnapshot snapshot) =>
            [.. snapshot.App.Items!.Nodes.Where(node => node.Text == "Fixture menu" || node.Heading && node.Parent == 3)];
        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) =>
            {
                var seen = Seen(snapshot);
                return Task.FromResult(new AndroidScreenDiscovery([.. seen.Select(node => Proposal(node.Text!, node.Bounds))],
                    new("Fixture tree", [.. seen.Select(node => Match(node))]), null));
            },
            (snapshot, _, _) => Task.FromResult<AndroidProposalTreeReport?>(new("Fixture tree", [.. Seen(snapshot).Select(node => Match(node))])),
            (_, _) => Task.FromResult(false), panel.Rig.Marker, null, TestContext.Current.CancellationToken));
        return (report.Screens[0].Map, panel.Rig.Markers, taps);
    }
}
