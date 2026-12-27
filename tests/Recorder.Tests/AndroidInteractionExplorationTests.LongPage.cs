using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// L85: a screen whose page holds a map above a panel and grows past the screen when the page scrolls, with Android sending
// no scroll event. It is still one screen; its long part is mapped and tested as a long screen is.
public sealed partial class AndroidInteractionExplorationTests
{
    [Fact]
    public async Task APageThatCarriesItsMapOffTheTopWithNoScrollEventIsMappedAsOneLongScreen()
    {
        var panel = new SlidingPanel { Page = true, Banner = "Fixture menu" };

        var (map, _) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.NotEqual(AndroidMapEnd.LayoutChanged, map.End);
        // Past the place first seen, the page's own scroll action carried the map and the banner on it off the top of the
        // screen with the panel, in the tree and in the picture: the content scrolled, though Android sent no scroll event.
        Assert.Contains(map.Steps, step => step.Method == "scroll action forward" && step.Moved && !step.Layout);
        Assert.Equal(SlidingPanel.Half, panel.Top);
        Assert.DoesNotContain("taken as a change of layout", map.Summary);
    }

    [Fact]
    public async Task APanelOverAMapThatGrowsAndShrinksWithItIsStillTakenAsAChangeOfLayout()
    {
        // Guard for L85: the map is one of the container's items and ends where the panel begins, but its top and the banner
        // on it never move. Nothing is carried off the screen, so the panel slid; it did not scroll.
        var panel = new SlidingPanel { WholeWindow = true, MapShrinks = true, Banner = "Fixture menu" };

        var (map, _) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LayoutChanged, map.End);
        Assert.Equal(1, map.LayoutStep);
        Assert.Equal(SlidingPanel.Half, panel.Top);
    }

    [Fact]
    public async Task AButtonATestingPassCarriedOffTheTopOfAPageIsTappedWhereItIsNotWhereItWasFirstSeen()
    {
        var token = TestContext.Current.CancellationToken;
        var panel = new SlidingPanel { Page = true, Banner = "Fixture menu" };
        var service = panel.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.NotNull(map);
        Assert.Equal(SlidingPanel.Half, panel.Top);
        var first = panel.BannerBox;
        var tabs = 0;
        // The first key scrolls the page past the place first seen, as moving focus into the panel's rows below does: the
        // banner is carried off the top, and the panel is where the banner was.
        var modes = new ModeRig { OnTab = () => { if (++tabs == 1) panel.Slide(SlidingPanel.Full); } };
        var taps = new List<(AndroidInteractionPoint Point, string On)>();
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap)
            {
                taps.Add((point, panel.At(point)));
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                Started + 200_000_000));
        }, () => modes, _ => Task.CompletedTask, settleMotion: _ => Task.CompletedTask);
        var banner = current.App.Items!.Nodes.Single(node => node.Text == "Fixture menu");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Fixture menu", banner.Bounds)],
            new("Fixture tree", [Match(banner)]));

        var report = await service.InvestigateMappedAsync(current, plan, map, panel.Rig.Marker, token);

        Assert.True(tabs >= 1, report.Status);
        // No tap is sent where the banner was first seen while something else is drawn there now.
        Assert.DoesNotContain(taps, tap => tap.On != "Fixture menu" && tap.Point.X >= first.Left && tap.Point.X < first.Right &&
            tap.Point.Y >= first.Top && tap.Point.Y < first.Bottom);
        // The banner is brought back into view and tapped where it is then.
        Assert.True(taps.Any(tap => tap.On == "Fixture menu"),
            $"{report.Status} | Tab: {report.Tab} | Direct touch: {report.DirectTouch} | Taps: {string.Join(", ", taps)}");
    }
}
