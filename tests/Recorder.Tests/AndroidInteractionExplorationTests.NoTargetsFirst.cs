using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// A long screen whose first segment has nothing the model sees to operate, as a page that begins with words alone, still
/// has each segment further down read by the model and tested where it has targets; and when no segment has any, the
/// report says how many segments were read.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    [Theory(Timeout = 120_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenTheModelSeesNoTargetsOnTheFirstSegmentTheSegmentsFurtherDownAreStillReadAndTested(bool further)
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30);
        var service = list.Build();
        var modes = new ModeRig { Switched = on => list.TouchExploration = on };
        var inputs = new List<(AndroidInvestigationInput Kind, int Offset)>();
        service.ConfigureInvestigation((_, _, kind, _) =>
            {
                inputs.Add((kind, list.Offset));
                return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started));
            }, () => modes, _ => Task.CompletedTask, settleMotion: _ =>
            {
                list.Settle();
                return Task.CompletedTask;
            });
        var read = new List<int>();
        // The first segment, read first, where testing begins, shows the model nothing to operate; the later segments, read
        // on mapping's pictures, show it the items.
        IReadOnlyList<AndroidTreeNode> Targets(AndroidInteractionSnapshot snapshot, bool first) => first || !further ? [] :
            snapshot.App.Items!.Nodes.Where(node => node.Text?.StartsWith("Item ", StringComparison.Ordinal) == true).ToArray();

        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) =>
            {
                read.Add(list.Offset);
                var targets = Targets(snapshot, read.Count == 1);
                return Task.FromResult(new AndroidScreenDiscovery(targets.Select(node => Proposal(node.Text, node.Bounds)).ToArray(),
                    new("Fixture tree", targets.Select(Match).ToArray()), null));
            },
            (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(new("Fixture tree", proposals.Select(proposal =>
                snapshot.App.Items!.Nodes.FirstOrDefault(node => node.Text == proposal.Label) is { } node ? Match(node) : NoMatch).ToArray())),
            (_, _) => Task.FromResult(false), list.Rig.Marker, null, token));

        var visit = Assert.Single(report.Screens);
        var map = Assert.IsType<AndroidScreenMap>(visit.Map);
        Assert.True(map.Pieces.Count > 2, $"{map.Pieces.Count} pieces");
        // Every segment was read, the first where testing began and each later one on mapping's picture.
        Assert.Equal(map.Pieces.Count, read.Count);
        Assert.Equal(map.Pieces.Count - 1, visit.Segments.Count);
        Assert.Null(visit.Input);
        Assert.Empty(visit.Discovery.Proposals!);
        Assert.All(visit.Segments, segment => Assert.True(segment.Done));
        Assert.Equal(AndroidScreenProgress.Investigated, visit.Screen.Progress);
        Assert.False(visit.Screen.SegmentsPending);
        // Nothing was sent on the first segment, so no swipe or Tab ran from the start.
        Assert.DoesNotContain(inputs, input => input.Offset == 0 && input.Kind is AndroidInvestigationInput.Tap);
        var headline = AndroidInvestigationSummary.Build(visit.Discovery.Proposals!, visit.Discovery.Tree, visit.Input,
            visit.InputUnavailable, visit.Elsewhere).Headline;
        Assert.Equal(visit.InputUnavailable, headline);
        if (further)
        {
            Assert.All(visit.Segments, segment => Assert.NotNull(segment.Input));
            Assert.Contains(inputs, input => input.Kind == AndroidInvestigationInput.Tap && input.Offset > 0);
            var tested = visit.Segments.Count;
            Assert.Equal(AndroidInvestigationSummary.NoTargets + " on the first segment, so no phone input was sent on it; the model's " +
                $"targets on {(tested == 1 ? "1 segment" : $"{tested} segments")} further down are tested there, each in its own section.",
                visit.InputUnavailable);
        }
        else
        {
            Assert.Empty(inputs);
            Assert.All(visit.Segments, segment => Assert.Null(segment.Input));
            Assert.Equal(AndroidInvestigationSummary.NoTargets + $" on any of the {map.Pieces.Count} segments the model read, so no " +
                "phone input was sent.", visit.InputUnavailable);
        }
        Assert.Equal(0, list.Offset);
    }

    [Fact]
    public void WithNoTargetsAndNoReasonThatCountsTheSegmentsTheHeadlineSaysNothingWasTested()
    {
        var summary = AndroidInvestigationSummary.Build([], null, null, "No model proposals were available. No phone input was sent.", null);
        Assert.Equal(AndroidInvestigationSummary.NoTargets + ", so nothing was tested.", summary.Headline);
        Assert.Equal(AndroidInvestigationSummary.NoTargets + ", so nothing was tested.",
            AndroidInvestigationSummary.Build([], null, null, null, null).Headline);
    }

    [Fact(Timeout = 120_000)]
    public async Task AScreenThatIsNotMappedAndHasNoTargetsSaysNoProposalsWereAvailable()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30) { Container = false };
        var service = list.Build();
        var inputs = 0;
        service.ConfigureInvestigation((_, _, _, _) =>
            {
                inputs++;
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
            }, () => new ModeRig(), _ => Task.CompletedTask, settleMotion: _ => Task.CompletedTask);
        var read = 0;

        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (_, _) =>
            {
                read++;
                return Task.FromResult(new AndroidScreenDiscovery([], new("Fixture tree", []), null));
            },
            (_, _, _) => Task.FromResult<AndroidProposalTreeReport?>(new("Fixture tree", [])),
            (_, _) => Task.FromResult(false), list.Rig.Marker, null, token));

        var visit = Assert.Single(report.Screens);
        Assert.Equal(1, read);
        Assert.Empty(visit.Segments);
        Assert.Equal(0, inputs);
        Assert.Equal("No model proposals were available. No phone input was sent.", visit.InputUnavailable);
    }

    [Fact(Timeout = 120_000)]
    public async Task SegmentsThatCouldNotBePlacedAreNotCountedAsRead()
    {
        var token = TestContext.Current.CancellationToken;
        // With touch exploration on, the list steps a page at a time and Android gives no distance, so the segments after
        // the first are not placed and the model is not shown them.
        var list = new ScrollingList(items: 30) { ScrollEvents = true, ScrollDeltas = _ => -1, TouchExploration = true };
        var service = list.Build();
        var inputs = 0;
        service.ConfigureInvestigation((_, _, _, _) =>
            {
                inputs++;
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
            }, () => new ModeRig(), _ => Task.CompletedTask, settleMotion: _ =>
            {
                list.Settle();
                return Task.CompletedTask;
            });
        var read = 0;

        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (_, _) =>
            {
                read++;
                return Task.FromResult(new AndroidScreenDiscovery([], new("Fixture tree", []), null));
            },
            (_, _, _) => Task.FromResult<AndroidProposalTreeReport?>(new("Fixture tree", [])),
            (_, _) => Task.FromResult(false), list.Rig.Marker, null, token));

        var visit = Assert.Single(report.Screens);
        var map = Assert.IsType<AndroidScreenMap>(visit.Map);
        var stitch = Assert.IsType<AndroidScreenStitch>(map.Stitch);
        Assert.True(map.Pieces.Count > 1, $"{map.Pieces.Count} pieces");
        Assert.All(stitch.Segments.Skip(1), segment => Assert.False(segment.Placed));
        Assert.Equal(1, read);
        // Each segment not read says why, and the run went on to its end.
        Assert.All(visit.Segments, segment => Assert.Null(segment.Discovery.Proposals));
        Assert.All(visit.Segments, segment => Assert.StartsWith("The model did not read this segment, because it could not be placed",
            segment.InputUnavailable));
        Assert.DoesNotContain(list.Rig.Markers, marker => marker.Contains("stopped by an error", StringComparison.Ordinal));
        Assert.Equal(0, inputs);
        Assert.Equal(AndroidInvestigationSummary.NoTargets + " on any of the 1 segments the model read, so no phone input was sent.",
            visit.InputUnavailable);
    }
}
