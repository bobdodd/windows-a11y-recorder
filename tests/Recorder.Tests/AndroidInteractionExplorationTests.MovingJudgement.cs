using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// Moving content named a slide show only on the model's judgement: the model is asked what an area that changed by
/// itself is before its slides are investigated as child screens, and an answer that it is not a slide show leaves it
/// moving content, with no slide child screens.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    [Theory]
    [InlineData("map_content")]
    [InlineData("slide_show")]
    public async Task AnAreaTheModelJudgesNotASlideShowHasNoSlideChildScreens(string kind)
    {
        var app = new SlideApp();
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Publish };
        modes.Switched = _ => app.Publish();
        var service = app.Rig.Service(() => throw new InvalidOperationException());
        var testing = false;
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            testing = true;
            if (kind == AndroidInvestigationInput.Tap)
            {
                app.Tap(point);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                app.Phone + 10_000_000));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", app.Phone + 5_000_000)));
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), async token =>
        {
            app.Advance(testing ? 250_000_000 : 500_000_000);
            await Task.Delay(15, token);
        });
        var questions = new List<AndroidMovingQuestion>();
        service.JudgeMovingWith((question, _) =>
        {
            questions.Add(question);
            var content = $"{{\"kind\":\"{kind}\",\"confidence\":\"high\",\"evidence\":\"The fixture's cue.\"}}";
            return Task.FromResult(new AndroidMovingReply(null, "fixture") { Answer = AndroidMovingAnswer.Parse(content).Answer, Content = content });
        });
        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) => Task.FromResult(SlideApp.Discover(snapshot)),
            (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(Rematch(snapshot, proposals)),
            (_, _) =>
            {
                app.Go("home");
                return Task.FromResult(true);
            }, app.Rig.Marker, null, TestContext.Current.CancellationToken));

        var graph = report.Graph!;
        var status = $"{report.Status} | {string.Join(" | ", graph.Describe())} | {string.Join(" | ", app.Rig.Markers.Where(marker =>
            marker.Contains("asked the model what", StringComparison.Ordinal)))}";
        var shown = report.Screens[0].Input?.QuietWatch?.Items.Where(item => item.SlideShow is not null)
            .Select(item => $"{item.Name} pictures {item.SlideShow!.Slides.Count(slide => slide.Picture is not null)} judged {item.SlideShow.Judgement?.Kind}");
        Assert.True(questions.Count == 1, status + " ## " + string.Join(" | ", shown ?? []) + " ## " + string.Join(" | ", app.Rig.Markers.TakeLast(40)));
        var question = questions[0];
        Assert.True(question.Kept.Count >= 2, status);
        Assert.Contains("times during the quiet watch, with no input", question.Facts, StringComparison.Ordinal);
        var show = Assert.Single(report.Screens[0].Input!.QuietWatch!.Items, item => item.SlideShow is not null).SlideShow!;
        Assert.Equal(kind, show.Judgement?.Kind);
        if (kind == "slide_show")
        {
            Assert.True(show.Named);
            Assert.True(graph.Slides.Count == 3, status);
            Assert.Contains(app.Rig.Markers, marker => marker.Contains("before naming it a slide show: a slide show or carousel (high confidence), " +
                "The fixture's cue. (inference from the model). It is named a slide show.", StringComparison.Ordinal));
        }
        else
        {
            Assert.False(show.Named);
            Assert.True(graph.Slides.Count == 0, status);
            Assert.Contains(app.Rig.Markers, marker => marker.Contains("before naming it a slide show: content drawn on a map (high confidence), " +
                "The fixture's cue. (inference from the model). It is moving content, not a slide show.", StringComparison.Ordinal));
        }
    }
}
