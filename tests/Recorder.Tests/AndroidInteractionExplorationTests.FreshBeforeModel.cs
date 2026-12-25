using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// The model's reading of a screen's picture is matched to a tree read for that picture. Trees are read when Android
/// sends an event, so when the app changes what it shows without one, the latest read can have started long before the
/// picture first appeared; the recorder then asks for a fresh read before the model's reading is matched.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    [Theory(Timeout = 120_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ATreeReadLongBeforeThePictureIsReadAgainBeforeTheModelsReadingIsMatched(bool old)
    {
        var token = TestContext.Current.CancellationToken;
        var rig = new Rig();
        AndroidTreeNode[] Nodes() => [Node(0, Viewport), Node(1, new(20, 100, 280, 140)) with { Text = "Fixture screen" }];
        rig.Publish(2, nodes: Nodes());
        ulong frame = 1;
        long at = Started;
        if (old)
        {
            // The picture changed 5 seconds after the last tree read, and Android sent no event, so no read came since.
            at += 5_000_000_000;
            rig.Preview.Publish(1, ++frame, 300, 500, Paint(), at);
        }
        var service = rig.Service(() => throw new InvalidOperationException());
        service.ConfigureInvestigation((_, _, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", at)),
            () => new ModeRig(), _ => Task.CompletedTask, settleMotion: _ => Task.CompletedTask);
        var requests = 0;
        service.ConfigureTreeRequests(_ =>
        {
            // The phone app reads every window again when asked, and a picture is shown after the read.
            requests++;
            at += 100_000_000;
            rig.Publish(7, nodes: Nodes(), at: at);
            rig.Preview.Publish(1, ++frame, 300, 500, Paint(), at + 20_000_000);
            return Task.CompletedTask;
        });
        var read = new List<long>();

        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) =>
            {
                read.Add(snapshot.App.Items!.SnapshotIndex);
                return Task.FromResult(new AndroidScreenDiscovery([], new("Fixture tree", []), null));
            },
            (_, _, _) => Task.FromResult<AndroidProposalTreeReport?>(new("Fixture tree", [])),
            (_, _) => Task.FromResult(false), rig.Marker, null, token));

        Assert.Single(report.Screens);
        var markers = string.Join(" | ", rig.Markers);
        Assert.True(read.Count >= 1, markers);
        if (old)
        {
            Assert.True(requests == 1, $"{requests} requests | {markers}");
            Assert.Equal(7, read[0]);
            Assert.Contains(rig.Markers, marker => marker.Contains("started 5030 ms before its picture", StringComparison.Ordinal) &&
                marker.Contains("asked for a fresh read, and read 7 came", StringComparison.Ordinal));
        }
        else
        {
            Assert.True(requests == 0, $"{requests} requests | {markers}");
            Assert.Equal(2, read[0]);
            Assert.DoesNotContain(rig.Markers, marker => marker.Contains("before its picture", StringComparison.Ordinal));
        }
    }
}
