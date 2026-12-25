using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// Moving content named a slide show only on the model's judgement, supported by the tree (see
/// docs/architecture/android-screen-understanding-plan.md, "moving content that is not a slide show"). Before a screen's
/// slide shows have their slides investigated as child screens, the model is asked what each area that changed by itself
/// is; only an answer of slide show names it one. With no model wired, or no usable answer, the tree's rules decide alone.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    private Func<AndroidMovingQuestion, CancellationToken, Task<AndroidMovingReply>>? _judgeMovingWith;

    /// <summary>
    /// How the recorder asks the model what an area that changed by itself is, before it is named a slide show. Without
    /// it, the tree's rules decide alone.
    /// </summary>
    public void JudgeMovingWith(Func<AndroidMovingQuestion, CancellationToken, Task<AndroidMovingReply>>? ask) => _judgeMovingWith = ask;

    /// <summary>
    /// Asks the model about each area of <paramref name="report"/>'s quiet watch that was followed as a slide show and kept
    /// two or more different pictures, and records its usable answer on the area's slide show report. The reply is a marker.
    /// </summary>
    private async Task JudgeMovingAsync(AndroidScreenNode parent, AndroidInvestigationReport? report, AndroidQuietWatch? watch,
        Func<string, bool> marker, IProgress<string>? progress, string tag, CancellationToken token)
    {
        if (_judgeMovingWith is not { } ask || watch is null || report?.QuietWatch is not { } quiet)
        {
            return;
        }
        foreach (var item in quiet.Items)
        {
            if (!item.Moving || item.SlideShow is not { Region: { } region, Judgement: null } show ||
                show.Slides.Count(slide => slide.Picture is not null) < 2 || MovingQuestion(parent, item, show, region, watch) is not { } question)
            {
                continue;
            }
            progress?.Report($"Asking the model what {item.Name} on {parent.Name} is.");
            var reply = await AskInFormAsync(ask, question, $"about what {item.Name} on {parent.Name} is", marker, tag, token).ConfigureAwait(false);
            show.Judgement = reply.Answer;
            marker($"Recorder app exploration {tag}: asked the model what {item.Name} on {parent.Name} is, before naming it a slide show: " +
                (reply.Answer is { } said ? $"{AndroidMovingAnswer.Words(said.Kind)} ({said.Confidence} confidence), {said.Evidence}" :
                    "no usable answer, " + reply.Problem) +
                $" (inference from the model). It is {(show.Named ? "named a slide show" : "moving content, not a slide show")}. Reply: {reply.ToJson()}");
        }
    }

    private AndroidMovingQuestion? MovingQuestion(AndroidScreenNode parent, AndroidSelfChange item, AndroidSlideShowReport show,
        AndroidNodeBounds region, AndroidQuietWatch watch)
    {
        var start = watch.Start;
        if (start.Frame is not { } frame)
        {
            return null;
        }
        var windows = start.Tree.Windows.Select(entry => entry.Window).ToArray();
        var rows = AndroidPictureArea.AppRows(windows) ?? (0, frame.Height, frame.Width, frame.Height);
        var picture = AndroidPictureMark.Outlined(AndroidPictureArea.AppPart(frame, windows), region, rows.Top, rows.Width);
        var place = _places?.PlaceOf(parent);
        var kept = show.Slides.Select(slide => slide.Picture).OfType<AndroidLivePreviewFrame>().ToArray();
        var facts = $"It changed by itself {item.WatchChanges} times during the quiet watch, with no input, and {item.LaterChanges} times " +
            $"while testing went on (observation). Most of its area changed in the picture at once (observation). {kept.Length} different " +
            "pictures of its area were kept, each once the area had stayed still (observation from the picture)." +
            (show.Drawing is { } drawing ? " " + drawing : "");
        return new(picture, kept, AndroidScreenBrief.Tree(start.App), rows, place is null ? parent.Name : $"{parent.Name} ({place.Named})",
            place?.Understanding?.DescriptionJson(), region, facts);
    }
}
