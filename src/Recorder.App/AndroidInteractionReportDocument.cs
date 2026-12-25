using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Recorder.Analysis;
using Recorder.Analysis.Android;
using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.App;

/// <summary>A rendered picture for the report. Size is in device-independent pixels, 96 to the inch.</summary>
internal sealed record ReportPicture(byte[] Png, double Width, double Height, string Caption, string Alternative);

/// <summary>
/// One report, built once, so the window and the saved Word document show the same
/// text and pictures. Each picture's caption is a paragraph before it and its text
/// alternative is the picture block's text.
/// </summary>
internal sealed class InvestigationReport
{
    private int _lists;

    public List<ReportBlock> Blocks { get; } = [];
    public Dictionary<string, ReportPicture> Pictures { get; } = [];

    public void Heading(int level, string text) => Blocks.Add(new(ReportBlockKind.Heading, level, text, [], []));

    public void Paragraph(string text) => Blocks.Add(new(ReportBlockKind.Paragraph, 0, text, [], []));

    // Each call is its own list, even when two lists follow each other.
    public void List(IReadOnlyList<string> items)
    {
        var list = ++_lists;
        Blocks.AddRange(items.Select(item => new ReportBlock(ReportBlockKind.ListItem, list, item, [], [])));
    }

    public void Table(string caption, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows) =>
        Blocks.Add(new(ReportBlockKind.Table, 0, caption, [], [headers, .. rows]));

    public void Add(ReportPicture picture)
    {
        Paragraph(picture.Caption);
        var key = $"picture-{Pictures.Count + 1}.png";
        Pictures[key] = picture;
        Blocks.Add(new(ReportBlockKind.Image, 0, picture.Alternative, [], [], key));
    }
}

internal static class AndroidInteractionReportDocument
{
    private const double MaximumImageWidth = 560;
    private static readonly Pen Outer = Stroke(Brushes.White, 5);
    private static readonly Pen Edge = Stroke(Brushes.Black, 3.5);
    private static readonly Pen Center = Stroke(Brushes.Yellow, 1.5);
    private static readonly Pen TreeEdge = Stroke(Brushes.Black, 4, dashed: true);
    private static readonly Pen TreeCenter = Stroke(Brushes.Cyan, 2, dashed: true);
    private static readonly Pen SeamUnder = Stroke(Brushes.White, 3);
    private static readonly Pen SeamOver = Stroke(Brushes.Black, 1.5, dashed: true);

    public const string Title = "Screen investigation report";
    public const string ExplorationTitle = "App exploration report";

    /// <summary>Builds the report once, so the window and a saved file show the same content and pictures.</summary>
    public static InvestigationReport Compose(AndroidModelDiscoveryReport report, DateTimeOffset created)
    {
        var blocks = new InvestigationReport();
        blocks.Heading(1, Title);
        var context = $"Created {created:yyyy-MM-dd HH:mm} (UTC{created:zzz})." +
            (report.Frame is { } frame ? $" Recording frame {frame}." : "") +
            (report.Model is { } model ? $" Complex vision model: {model}." : "");
        blocks.Paragraph(context);
        ComposeScreen(blocks, report, 2);
        return blocks;
    }

    /// <summary>
    /// The exploration report: a summary of each screen's targets that need manual review, the navigation the
    /// exploration found, then one section per screen with the same content as a screen investigation report.
    /// </summary>
    /// <param name="lookup">
    /// How the run started, in words: what Explore app found when it looked for the project's saved exploration, or that
    /// the tester chose New exploration; null when not known.
    /// </param>
    public static InvestigationReport ComposeExploration(AndroidAppExplorationReport exploration, DateTimeOffset created,
        ProjectDescription? description = null, string? lookup = null, string? modelUse = null)
    {
        var blocks = new InvestigationReport();
        blocks.Heading(1, ExplorationTitle);
        var model = exploration.Screens.Select(visit => (visit.Discovery.Detail as AndroidModelDiscoveryReport)?.Model)
            .FirstOrDefault(name => name is not null);
        blocks.Paragraph($"Created {created:yyyy-MM-dd HH:mm} (UTC{created:zzz})." +
            (model is null ? "" : $" Complex vision model: {model}.") +
            " The screen the app was on when the exploration started is taken as home.");
        if (lookup is not null)
        {
            blocks.Paragraph($"How this run started: {lookup}");
        }
        if (exploration.Screens.Any(visit => visit.Screen.UnderstandingAsked))
        {
            blocks.Paragraph(AndroidScreenUnderstandingReport.NamesNote);
            blocks.Paragraph(DescriptionWords(description));
        }
        blocks.Heading(2, "Summary");
        blocks.Paragraph($"Run status: {exploration.Status}");
        if (modelUse is not null)
        {
            // As the service counted each answer, never estimated; this run's questions only, not an earlier recording's.
            blocks.Paragraph($"Model use in this run: {modelUse}");
        }
        if (exploration.Restoration is { } restoration)
        {
            blocks.Paragraph(restoration);
        }
        if (exploration.InputsWithoutActivityWords is { } unrecorded)
        {
            blocks.Paragraph(unrecorded);
        }
        var lines = new List<string>();
        foreach (var visit in exploration.Screens)
        {
            var name = AndroidScreenUnderstandingReport.SummaryName(visit.Screen);
            if (visit.Discovery.Detail is not AndroidModelDiscoveryReport || visit.Input is null)
            {
                // The segments further down are listed too: they can be tested when the first segment was not.
                var untested = visit.Segments.Any(segment => segment.Input is not null) ? "first segment not tested" : "input not tested";
                lines.Add($"{name}: {untested}. {visit.InputUnavailable ?? visit.Discovery.Problem ?? ""}".TrimEnd() + SegmentsNote(visit));
                continue;
            }
            // The visit's own proposals and matches: on a slide, only those inside the slide show's area.
            var summary = AndroidInvestigationSummary.Build(visit.Discovery.Proposals ?? [], visit.Rematch ?? visit.Discovery.Tree, visit.Input, null,
                visit.Elsewhere);
            var headline = summary.Headline.EndsWith(AndroidInvestigationSummary.ListedBelow, StringComparison.Ordinal) ?
                summary.Headline[..^AndroidInvestigationSummary.ListedBelow.Length] + "See its section for which methods did not verify them." :
                summary.Headline;
            lines.Add($"{name}: {headline}" + MapNote(visit) + SegmentsNote(visit) + (visit.Interrupted is null ? "" :
                " A window that appeared without input interrupted the first investigation, so the screen was investigated again from the start."));
        }
        if (lines.Count > 0)
        {
            blocks.List(lines);
        }
        // Focus order failures across the run, and how many the model judged to harm meaning (WCAG 2.4.3).
        if (AndroidFocusOrderReport.RunSummary(exploration.Screens.Select(visit => visit.Input?.FocusOrders ?? [])) is { } focus)
        {
            blocks.Paragraph(focus);
        }
        // Focus behind open overlays, on hidden content, and content the swipes never reached (WCAG 2.4.3, 2.4.11, 1.3.2, 1.3.1).
        if (AndroidFocusOrderReport.ReachSummary(exploration.Screens.Select(visit => visit.Input?.FocusOrders ?? [])) is { } reachSummary)
        {
            blocks.Paragraph(reachSummary);
        }
        if (exploration.Graph is { } graph)
        {
            blocks.Heading(2, "App navigation");
            if (exploration.Recordings.Count > 1)
            {
                blocks.Paragraph($"This exploration has run over {exploration.Recordings.Count} recordings, in this order: " +
                    $"{string.Join(", ", exploration.Recordings)}. Each carried on from the state the one before saved when it ended, " +
                    "so the navigation below and the screen sections cover every screen found and tested in any of them. Each " +
                    "section names the recording its screen's first visit was made in, and each later visit made in another " +
                    "recording names that one: the recording frames, trees and events a line names are from the recording it " +
                    "was made in. A screen being tested when a recording was stopped kept what it had tested, and the rest was " +
                    "tested on a later visit; one whose testing an error ended was tested again from the start.");
            }
            blocks.Paragraph("Screens are told apart by their window and the shape of their Android tree, not by their words, so " +
                "two screens with the same shape are taken to be one: this is inference. On a screen whose quiet watch found a " +
                "slide show or other moving content, the nodes inside its area are left out when matching, because each slide " +
                "can hold different nodes, so the screen is the same whichever slide it shows. Back was sent only on app screens " +
                "other than home, and every arrival was checked. Returns by the launcher entry or the tester are the " +
                "recorder's, not the app's. A screen reached with Back counts as reached by each method that reached the " +
                "screen Back was sent from, because Back is open to every user. A tap that keeps the app in the same Android " +
                "window but changes its tree's shape reaches another screen there, as in single-activity apps: a new panel " +
                "over the screen is an overlay, and a newly selected tab is a tab beside the one selected before, which is " +
                "tapped to return, since Back would leave the screen the tabs are on. Where the placement takes a newly selected " +
                "tab to be the same place, its panel is a tab state of that screen: it is investigated as a state visit of the " +
                "screen, has the screen's number, and its section sits under the screen's. Tabs whose content has the same shape " +
                "stay one screen. This is inference, and each screen's line gives its reasons.");
            blocks.List(graph.Describe());
            blocks.Heading(3, "Screen hierarchy");
            blocks.Paragraph("Each screen with the path to it from home, and how it relates to the screen above it, inferred " +
                "from the actions that reached it.");
            blocks.List(graph.Hierarchy());
        }
        // Each slide's section, and each tab state's, sits under the section of the screen it is shown on.
        static AndroidScreenNode? Under(AndroidScreenNode screen) => AndroidNavigationGraph.Under(screen);
        var childVisits = exploration.Screens.Where(visit => Under(visit.Screen) is not null).ToArray();
        var spans = exploration.Recordings.Count > 1;
        foreach (var visit in exploration.Screens.Where(visit => Under(visit.Screen) is null))
        {
            ComposeVisit(blocks, visit, 2, spans);
            foreach (var child in childVisits.Where(entry => ReferenceEquals(Under(entry.Screen), visit.Screen)))
            {
                ComposeVisit(blocks, child, 3, spans);
            }
        }
        foreach (var child in childVisits.Where(entry => exploration.Screens.All(visit => !ReferenceEquals(visit.Screen, Under(entry.Screen)))))
        {
            ComposeVisit(blocks, child, 2, spans);
        }
        return blocks;
    }

    /// <summary>The sentence under a screen's heading, in an exploration over several recordings, naming its first visit's.</summary>
    internal static string RecordingNote(string recording) =>
        $"Its first visit was made in recording {recording}; lines from a later visit in another recording name that one.";

    /// <summary>The project's description as the model was given it, for the report; never the test account's password.</summary>
    private static string DescriptionWords(ProjectDescription? description)
    {
        var parts = new[]
        {
            description?.Purpose is { } purpose ? $"Purpose: {purpose}" : null,
            description?.ExampleContent is { } example ? $"Example content: {example}" : null,
            description?.Instructions is { } instructions ? $"Instructions for the recorder: {instructions}" : null
        }.Where(part => part is not null).ToArray();
        return parts.Length == 0
            ? "The project has no description, so the model named each place from its pictures, its tree and how it was reached alone."
            : "The project's description, as the model was given it. " + string.Join(" ", parts.Select(part => part!.TrimEnd('.') + "."));
    }

    /// <summary>
    /// What the model judged the place to be, under its heading: its name, kind and purpose, how that compares with the
    /// recorder's judgement, its parts and changeable facts, and the controls it saw that the tree does not have, each
    /// outlined on the picture it was seen on.
    /// </summary>
    private static void ComposeUnderstanding(InvestigationReport blocks, AndroidScreenNode screen, int level)
    {
        if (AndroidScreenUnderstandingReport.Opening(screen) is not { } opening)
        {
            return;
        }
        blocks.Heading(level, "What the model judged this place to be");
        blocks.Paragraph(opening);
        foreach (var note in AndroidScreenUnderstandingReport.Notes(screen))
        {
            blocks.Paragraph(note);
        }
        if (screen.Understanding is not { } understanding)
        {
            return;
        }
        if (AndroidScreenUnderstandingReport.Lines(understanding) is { Count: > 0 } lines)
        {
            blocks.List(lines);
        }
        if (understanding.NotInTree.Count == 0)
        {
            return;
        }
        blocks.Heading(level + 1, "Controls the model saw that the tree does not have");
        blocks.Paragraph("Each is a model observation from the pictures, not checked against the phone: the model judged that no " +
            "node of the Android tree stands for it, so TalkBack and the keyboard may not reach it. Inference.");
        var pictures = screen.UnderstandingPictures;
        foreach (var unexposed in understanding.NotInTree)
        {
            var on = AndroidScreenUnderstandingReport.PictureWords(unexposed.Picture, pictures.Count);
            blocks.List([$"{unexposed.Description.TrimEnd('.')}, seen on {on}."]);
            if (unexposed.Picture < 0 || unexposed.Picture >= pictures.Count || pictures[unexposed.Picture] is not { Width: > 0, Height: > 0 } frame ||
                AndroidScreenUnderstandingReport.Pixels(unexposed.Box, frame.Width, frame.Height) is not { } box)
            {
                continue;
            }
            var bitmap = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Rgb24, null, frame.Rgb.ToArray(), frame.Width * 3);
            var pad = Math.Clamp(Math.Min(frame.Width, frame.Height) / 22, 8, 48);
            var crop = new AndroidNodeBounds(Math.Max(0, box.Left - pad), Math.Max(0, box.Top - pad),
                Math.Min(frame.Width, box.Right + pad), Math.Min(frame.Height, box.Bottom + pad));
            blocks.Add(Picture($"{unexposed.Description.TrimEnd('.')}: where the model saw it on {on}, outlined from the model's box.",
                "A control the model saw that the Android tree does not have, outlined.", bitmap, crop, box, null, maxHeight: 320));
        }
    }

    /// <summary>For the summary: how far the screen was mapped by scrolling, when it scrolled.</summary>
    private static string MapNote(AndroidScreenVisit visit) => visit.Map is { LayoutStep: not null } ?
        " Mapping stopped where a step changed the layout rather than scrolling." : visit.Map is { Scrolls: true } map ?
        $" Mapped by scrolling in {map.SegmentCount}." + (visit.Segments.Count > 0 ? " Explore by Touch and direct touch tested each segment the " +
            "model read, once the list was scrolled back there; " + (visit.Input is null ? "TalkBack swipes and Tab keys did not run, as nothing was " +
                "tested on the first segment, where they start." : "TalkBack swipes and Tab keys ran once from the start, as far as they scrolled the list.") :
            " Explore by Touch and direct touch tested only the first screen; TalkBack swipes and Tab keys tested as far as they scrolled the list.") +
        map.End switch
        {
            AndroidMapEnd.LoadsMore => " It was judged a list that keeps loading more.",
            AndroidMapEnd.CameRound when map.List is { CameRoundByPositions: true } =>
                " Its list comes round to items mapped already, by Android's row numbers.",
            AndroidMapEnd.CameRound => " Its list comes round to its start.",
            _ => "",
        } : "";

    /// <summary>
    /// What a later segment's summary says of TalkBack swipe and Tab: they run with the first segment's testing, so they did
    /// not run when nothing was tested there.
    /// </summary>
    private static string SwipeAndTab(AndroidScreenVisit visit) =>
        visit.Input is null ? AndroidSegmentRuns.SwipeAndTabNotRun : AndroidSegmentRuns.SwipeAndTab;

    /// <summary>For the summary: how each segment further down was tested, when the screen was tested segment by segment.</summary>
    private static string SegmentsNote(AndroidScreenVisit visit) => string.Concat(visit.Segments.Select(segment =>
        segment.Input is { } input && segment.Discovery.Proposals is { } proposals ?
            $" Segment {segment.Number}: " + AndroidInvestigationSummary.Build(proposals, segment.Rematch ?? segment.Discovery.Tree, input,
                segment.InputUnavailable, segment.Elsewhere, SwipeAndTab(visit)).Headline
                .Replace(AndroidInvestigationSummary.ListedBelow, "See its section for which methods did not verify them.", StringComparison.Ordinal) :
            $" Segment {segment.Number}: not tested. {segment.InputUnavailable ?? segment.Discovery.Problem ?? (segment.Done ? "" : "Exploration ended before it was tested.")}".TrimEnd()));

    /// <summary>One screen's or slide's section in an exploration report, with its heading at the given level.</summary>
    private static void ComposeVisit(InvestigationReport blocks, AndroidScreenVisit visit, int level, bool spans = false)
    {
        {
            if (visit.Screen.Relation == AndroidScreenRelation.Slide && visit.Screen.Parent is { } parent)
            {
                blocks.Heading(level, visit.Screen.Name);
                blocks.Paragraph($"A slide of {parent.Name}'s slide show {visit.Screen.ShowNumber}, investigated as a child of {parent.Name}: " +
                    "the slide was shown in the show's area, the model read the screen again, and only its proposals inside the area " +
                    "were tested here." + (visit.OutsideArea > 0 ?
                        $" {(visit.OutsideArea == 1 ? "1 proposal lay" : $"{visit.OutsideArea} proposals lay")} outside the area and " +
                            $"{(visit.OutsideArea == 1 ? "belongs" : "belong")} to {parent.Name}, so {(visit.OutsideArea == 1 ? "it is" : "they are")} " +
                            $"reported in {parent.Name}'s section." : ""));
                if (visit.Screen.SlidePicture is { Width: > 0, Height: > 0 } picture)
                {
                    var bitmap = BitmapSource.Create(picture.Width, picture.Height, 96, 96, PixelFormats.Rgb24, null, picture.Rgb.ToArray(), picture.Width * 3);
                    blocks.Add(Picture($"Slide {visit.Screen.SlideNumber} of {parent.Name}'s slide show {visit.Screen.ShowNumber}, as the quiet watch " +
                        $"took it, from recording frame {picture.Sequence}.",
                        $"Slide {visit.Screen.SlideNumber} of the slide show, as the phone showed it.",
                        bitmap, new(0, 0, picture.Width, picture.Height), null, null, maxHeight: 200));
                }
            }
            else
            {
                blocks.Heading(level, AndroidScreenUnderstandingReport.Heading(visit.Screen));
            }
            if (spans && visit.Recording is { } recording)
            {
                blocks.Paragraph(RecordingNote(recording));
            }
            ComposeUnderstanding(blocks, visit.Screen, level + 1);
            if (visit.Map is null && visit.Screen.MappingLeft is { } left)
            {
                // Not mapped on this visit, because mapping it on its first visit left the screen.
                blocks.Heading(level + 1, "Screen map");
                blocks.Paragraph("Not mapped. " + left);
            }
            if (visit.Map is { } map)
            {
                // Mapping came before the model read the screen, so its section comes first.
                blocks.Heading(level + 1, "Screen map");
                blocks.Paragraph(map.Summary);
                if (map.List is { Any: true } list)
                {
                    blocks.Heading(level + 2, "What the mapping showed about the list's items");
                    blocks.List(list.Lines());
                }
                foreach (var (earlier, at) in map.Earlier.Select((earlier, at) => (earlier, at + 1)))
                {
                    blocks.Heading(level + 2, $"Mapping {at}, which stopped at a control that holds a value");
                    blocks.Paragraph(earlier.Summary);
                    if (earlier.Steps.Count > 0)
                    {
                        blocks.List(earlier.Lines());
                    }
                }
                if (map.Steps.Count > 0)
                {
                    blocks.Heading(level + 2, "Mapping steps");
                    blocks.List(map.Lines());
                }
                if (map.Stitch is { Segments.Count: > 1 } stitch)
                {
                    blocks.Heading(level + 2, "How the segments were stitched into one screen");
                    blocks.List(stitch.Lines());
                    if (stitch.Picture is { } joined)
                    {
                        blocks.Heading(level + 2, "The stitched screen");
                        StitchedParts(blocks, joined);
                    }
                }
            }
            if (visit.Interrupted is { } first)
            {
                blocks.Paragraph("The first investigation of this screen was interrupted. " +
                    (first.Appeared?.Sentence ?? "A window appeared without input.") + " The screen was then investigated again from " +
                    "the start, with the model's first proposals matched to the screen again; the model was not asked again. " +
                    "The results below are from the second investigation, and their Android tree matches are from matching the " +
                    "proposals again. The first investigation's status: " + first.Status);
            }
            if (visit.Discovery.Detail is AndroidModelDiscoveryReport detail)
            {
                ComposeScreen(blocks, detail with
                {
                    Status = visit.Input?.Status ?? detail.Status, Input = visit.Input, InputUnavailable = visit.InputUnavailable,
                    Proposals = visit.Discovery.Proposals ?? detail.Proposals,
                    Tree = visit.Rematch ?? visit.Discovery.Tree ?? detail.Tree
                }, level + 1, visit.Elsewhere);
            }
            else
            {
                blocks.Paragraph(visit.InputUnavailable ?? visit.Discovery.Problem ?? "Not investigated.");
            }
            foreach (var segment in visit.Segments)
            {
                // Each segment further down was read by the model on mapping's picture and tested where mapping read it.
                blocks.Heading(level + 1, $"Segment {segment.Number}");
                blocks.Paragraph($"The model read segment {segment.Number} on the picture mapping took there. Targets it saw on more than " +
                    "one segment, with the same words at the same place in the stitched screen, were taken to be one and tested once, on " +
                    "the segment where the model saw it largest: this is inference from the model's boxes and the stitched offsets. " +
                    "TalkBack was turned off to scroll the list back there, as TalkBack takes a one-finger drag to explore, and the " +
                    "list was checked against mapping's tree and picture there before Explore by Touch and direct touch tested the " +
                    "segment's targets. " + (visit.Input is null ? "TalkBack swipes and Tab keys did not run: they run once for the whole " +
                        "screen, from its start, with the testing of the first segment, and nothing was tested there." :
                        "TalkBack swipes and Tab keys ran once for the whole screen, from its start."));
                if (segment.Placing.Count > 0)
                {
                    blocks.Heading(level + 2, "Scrolling the list to this segment");
                    blocks.List(segment.Placing);
                }
                if (segment.Discovery.Detail is AndroidModelDiscoveryReport seen && segment.Discovery.Proposals is { } proposals)
                {
                    ComposeScreen(blocks, seen with
                    {
                        Status = segment.Input?.Status ?? seen.Status, Input = segment.Input,
                        InputUnavailable = segment.InputUnavailable ?? (segment.Done || segment.Input is not null ? null :
                            "Exploration ended before this segment was tested."),
                        Proposals = proposals, Tree = segment.Rematch ?? segment.Discovery.Tree ?? seen.Tree
                    }, level + 2, segment.Elsewhere, SwipeAndTab(visit));
                }
                else
                {
                    blocks.Paragraph(segment.InputUnavailable ?? segment.Discovery.Problem ?? "Not tested.");
                }
            }
        }
    }

    /// <summary>
    /// A screen's focus order for each pass: the measurement, the order, each departure as a failure of WCAG 2.4.3 with
    /// the model's judgement on it, and the stops not compared and why.
    /// </summary>
    private static void ComposeFocusOrder(InvestigationReport blocks, IReadOnlyList<AndroidFocusOrderResult> orders, int level)
    {
        blocks.Heading(level, "Focus order");
        foreach (var order in orders)
        {
            blocks.Heading(level + 1, AndroidFocusOrderReport.Heading(order));
            blocks.Paragraph(order.Summary);
            if (order.Departures.Count > 0)
            {
                blocks.Heading(level + 2, "Failures of WCAG 2.4.3 Focus Order");
                blocks.List([.. order.Departures.Select(departure => AndroidFocusOrderReport.Finding(order, departure))]);
            }
            if (order.Ended is { } ended)
            {
                blocks.Paragraph($"The pass did not run to its end: {ended}.");
            }
            var hidden = AndroidFocusOrderReport.HiddenFindings(order);
            if (hidden.Any(finding => finding.List == AndroidFocusFinding.Outside))
            {
                blocks.Heading(level + 2, "Focus outside the open overlay");
                blocks.List([.. hidden.Where(finding => finding.List == AndroidFocusFinding.Outside).Select(finding => finding.Text)]);
            }
            if (hidden.Any(finding => finding.List == AndroidFocusFinding.Hidden))
            {
                blocks.Heading(level + 2, "Focus on hidden content");
                blocks.List([.. hidden.Where(finding => finding.List == AndroidFocusFinding.Hidden).Select(finding => finding.Text)]);
            }
            if (AndroidFocusOrderReport.ReachLine(order) is { } reach)
            {
                var unreached = AndroidFocusOrderReport.UnreachedFindings(order);
                string[] Of(string kind) => [.. unreached.Where(finding => finding.Kind == kind).Select(finding => finding.Text)];
                blocks.Heading(level + 2, "Content the swipes never reached");
                blocks.Paragraph(reach);
                if (Of(AndroidUnreachedFinding.Skipped) is { Length: > 0 } skipped)
                {
                    blocks.List(skipped);
                }
                if (Of(AndroidUnreachedFinding.ForReview) is { Length: > 0 } review)
                {
                    blocks.Paragraph("For review, with no judgement from the model on whether an open modal overlay hides them:");
                    blocks.List(review);
                }
                if (Of(AndroidUnreachedFinding.BehindOverlay) is { Length: > 0 } behind)
                {
                    blocks.Paragraph("Behind an open modal overlay, not failures:");
                    blocks.List(behind);
                }
                if (Of(AndroidUnreachedFinding.HiddenFromServices) is { Length: > 0 } notImportant)
                {
                    blocks.Heading(level + 2, "Text hidden from accessibility services");
                    blocks.List(notImportant);
                }
            }
            blocks.Heading(level + 2, "The order focus took");
            blocks.List(AndroidFocusOrderReport.Stops(order));
        }
    }

    /// <summary>One screen's sections, with the top heading at the given level.</summary>
    private static void ComposeScreen(InvestigationReport blocks, AndroidModelDiscoveryReport report, int level,
        IReadOnlyDictionary<int, string>? elsewhere = null, string? swipeAndTab = null)
    {
        var proposals = report.Proposals ?? [];
        var summary = AndroidInvestigationSummary.Build(proposals, report.Tree, report.Input, report.InputUnavailable, elsewhere, swipeAndTab);
        blocks.Heading(level, "Summary");
        if (report.Input is { } run)
        {
            blocks.Paragraph($"Run status: {run.Status}");
        }
        else if (report.Proposals is null)
        {
            blocks.Paragraph(report.Status);
        }
        if (report.Proposals is not null)
        {
            blocks.Paragraph(summary.Headline);
        }
        if (summary.Counts.Count > 0)
        {
            blocks.List(summary.Counts);
        }
        var ranOn = report.Input?.ListRanOn ?? [];
        if (report.Input is not null && (summary.NeedsReview.Count > 0 || ranOn.Count > 0))
        {
            blocks.Heading(level + 1, "Needs manual review");
            foreach (var group in summary.NeedsReview)
            {
                blocks.Heading(level + 2, group.Method);
                if (group.Method == AndroidInvestigationSummary.LookAlikeGroup)
                {
                    blocks.Paragraph(AndroidInvestigationSummary.LookAlikeNote);
                }
                blocks.List(group.Targets);
            }
            if (ranOn.Count > 0)
            {
                blocks.Heading(level + 2, "A list that moved on after input");
                blocks.List(ranOn);
            }
        }
        if (summary.Rows.Count > 0)
        {
            blocks.Heading(level, "Results by vision target");
            blocks.Table("Outcome of each method for each vision target",
                ["Vision target", "Android tree match", "TalkBack swipe", "Explore by Touch", "Keyboard Tab", "Direct touch"],
                summary.Rows.Select(row => (IReadOnlyList<string>)[$"{row.Number}. {row.Target}", row.TreeMatch,
                    row.Swipe, row.Explore, row.Tab, row.Touch]).ToArray());
            blocks.Paragraph("Reached: Android reported focus on the matched node. Click: Android reported " +
                "a click on the matched node. Unclear: something happened that could not be tied to this target. " +
                "No tree match: there was no clear Android node, so swipe and Tab stops could not be credited to it. " +
                "Not tested: the method did not reach this target before it ended or stopped. Each target's details follow below.");
        }

        if (report.Input is { FocusOrders.Count: > 0 } focused)
        {
            ComposeFocusOrder(blocks, focused.FocusOrders, level);
        }

        blocks.Heading(level, "How the test ran");
        blocks.Paragraph("Model proposals and Android declarations are not proof of interaction. Focus is not activation. " +
            "Proposals that share an Android node are not verified as separate controls. Untested or unverified does not mean unreachable.");
        blocks.Paragraph(report.Tree?.Summary ?? "Android tree matching not run. There was no usable model proposal list.");
        var observed = new Dictionary<int, AndroidInvestigationFinding>();
        if (report.Input is { } tested)
        {
            blocks.List(swipeAndTab is null ? [
                $"{AndroidInvestigationSummary.SwipeMethod}: {tested.Swipe}",
                $"{AndroidInvestigationSummary.ExploreMethod}: {tested.TalkBack}",
                $"{AndroidInvestigationSummary.TabMethod}: {tested.Tab}",
                $"{AndroidInvestigationSummary.TouchMethod}: {tested.DirectTouch}"] : [
                $"{AndroidInvestigationSummary.ExploreMethod}: {tested.TalkBack}",
                $"{AndroidInvestigationSummary.TouchMethod}: {tested.DirectTouch}",
                $"{AndroidInvestigationSummary.SwipeMethod} and {AndroidInvestigationSummary.TabMethod}: {swipeAndTab}"]);
            if (tested.MotionNotice is { } motion)
            {
                blocks.Paragraph(motion);
            }
            if (tested.SpeechOutputNotice is { } speech)
            {
                blocks.Paragraph(speech);
            }
            if (tested.InputResponseNotice is { } response)
            {
                blocks.Paragraph(response);
            }
            if (tested.StillScrollNotice is { } still)
            {
                blocks.Paragraph(still);
            }
            if (tested.Values.Count > 0)
            {
                // Each value a tap changed, and whether the recorder put it back (stage 3a, rule 3).
                blocks.Paragraph($"Values changed by taps: {tested.Values.Count(value => value.Restored)} put back and checked, " +
                    $"{tested.Values.Count(value => !value.Restored)} left changed.");
                blocks.List([.. tested.Values.Select(value => $"{value.Target}: {value.Detail}")]);
            }
            foreach (var scrolling in tested.ListScrolling)
            {
                blocks.Paragraph(scrolling);
            }
            foreach (var keyboard in tested.Keyboard)
            {
                blocks.Paragraph(keyboard);
            }
            if (tested.Restoration is { } restoration)
            {
                blocks.Paragraph(restoration);
            }
            foreach (var finding in tested.Findings)
            {
                if (finding.ProposalIndex is { } index)
                {
                    observed[index] = finding;
                }
            }
        }
        else
        {
            blocks.Paragraph(report.InputUnavailable ?? "No input was tested.");
        }
        if (report.InputPng is not { } png)
        {
            ComposeChanges(blocks, report, level, null, new(0, 0, 0, 0));
            return;
        }

        // Decode exactly the PNG submitted to the model, not a later live frame.
        using var stream = new MemoryStream(png, writable: false);
        var bitmap = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var full = new AndroidNodeBounds(0, 0, bitmap.PixelWidth, bitmap.PixelHeight);
        ComposeChanges(blocks, report, level, bitmap, full);
        blocks.Heading(level, "Model input screenshot");
        var input = $"Model input screenshot: recording frame {report.Frame}, {full.Right} by {full.Bottom} pixels.";
        blocks.Add(Picture(input, "The phone screenshot sent to the vision model.", bitmap, full, null, null, maxHeight: 500));

        if (proposals.Count == 0)
        {
            return;
        }
        blocks.Heading(level, "Vision target details");
        blocks.Paragraph("Solid outlines show model proposals. Dashed outlines show Android tree bounds for clear matches. " +
            "Overlapping and repeated proposals are shown as returned.");
        for (var index = 0; index < proposals.Count; index++)
        {
            var proposal = proposals[index];
            // The heading is numbered by Word's heading styles too, so the target's number is said in words.
            var title = $"{index + 1}, {proposal.Label}";
            blocks.Heading(level + 1, $"Vision target {index + 1}: {proposal.Label}");
            var bounds = proposal.NormalizedBox;
            var caption = $"Model box (0 to 1000): [{bounds.Left}, {bounds.Top}, {bounds.Right}, {bounds.Bottom}].";
            var outline = proposal.ImageBounds(full.Right, full.Bottom);
            AndroidNodeBounds? treeOutline = null;
            var match = report.Tree?.Matches is { } matches && index < matches.Count ? matches[index] : null;
            var alt = $"Screenshot crop around vision target {title}, with the model box outlined in solid lines.";
            if (match is { Kind: AndroidProposalTreeMatchKind.Matched })
            {
                var candidate = match.Candidates[0];
                blocks.Paragraph($"Android tree match: {Describe(candidate)}");
                treeOutline = Scale(candidate.Bounds, report.ScreenSize, full);
                alt = $"Screenshot crop around vision target {title}, with the model box outlined in solid lines " +
                    "and the matched Android tree bounds in dashed lines.";
            }
            else if (match is { Kind: AndroidProposalTreeMatchKind.Ambiguous })
            {
                var shown = match.PlausibleCount > match.Candidates.Count ? $" Showing {match.Candidates.Count}." : "";
                blocks.Paragraph(match.Note is { } note
                    ? $"Android tree match ambiguous. {note} Nearest by place:{shown}"
                    : $"Android tree match ambiguous: {match.PlausibleCount} plausible candidates.{shown}");
                blocks.List(match.Candidates.Select(Describe).ToArray());
            }
            else if (match is not null)
            {
                blocks.Paragraph("No clear match in the captured app tree.");
            }
            observed.TryGetValue(index, out var finding);
            var there = AndroidInvestigationSummary.ElsewhereDetail(elsewhere, index);
            blocks.List([
                $"{AndroidInvestigationSummary.SwipeMethod}: {there ?? Evidence(finding?.Swipe)}",
                $"{AndroidInvestigationSummary.ExploreMethod}: {there ?? Evidence(finding?.ExploreByTouch)}",
                $"{AndroidInvestigationSummary.TabMethod}: {there ?? Evidence(finding?.Tab)}",
                $"{AndroidInvestigationSummary.TouchMethod}: {there ?? Evidence(finding?.DirectTouch)}"]);
            var tight = treeOutline is { } treeBox
                ? new AndroidNodeBounds(Math.Min(outline.Left, treeBox.Left), Math.Min(outline.Top, treeBox.Top),
                    Math.Max(outline.Right, treeBox.Right), Math.Max(outline.Bottom, treeBox.Bottom))
                : outline;
            var pad = Math.Clamp(Math.Min(full.Right, full.Bottom) / 22, 8, 48);
            var crop = new AndroidNodeBounds(Math.Max(0, tight.Left - pad), Math.Max(0, tight.Top - pad),
                Math.Min(full.Right, tight.Right + pad), Math.Min(full.Bottom, tight.Bottom + pad));
            blocks.Add(Picture(caption, alt, bitmap, crop, outline, treeOutline, maxHeight: 320));
            if (finding is not null)
            {
                foreach (var pair in finding.TapPictures)
                {
                    blocks.Add(TapCrop(pair.Before, pair.Crop, "Before tap", title));
                    blocks.Add(TapCrop(pair.After, pair.Crop, "After tap", title));
                }
            }
        }
    }

    /// <summary>
    /// What changed on the screen with no input: each item the quiet watch found, with its evidence in words and a crop
    /// of the model input screenshot, and any window that appeared without input.
    /// </summary>
    private static void ComposeChanges(InvestigationReport blocks, AndroidModelDiscoveryReport report, int level,
        BitmapSource? bitmap, AndroidNodeBounds full)
    {
        if (report.Input is not { } run || run.QuietWatch is null && run.Appeared is null && run.Interruption is null)
        {
            return;
        }
        blocks.Heading(level, AndroidInvestigationSummary.ChangesGroup);
        if (run.QuietWatch is { } watch)
        {
            blocks.Paragraph(watch.Summary);
            if (watch.Toasts.Count > 0)
            {
                blocks.Paragraph("Toasts the app showed during the watch, by Android's notification event: " +
                    string.Join("; ", watch.Toasts.Select(toast => $"\"{toast}\"")) + ".");
            }
            if (watch.Announcements.Count > 0)
            {
                blocks.Paragraph("Announcement events from the app during the watch: " +
                    string.Join("; ", watch.Announcements.Select(text => $"\"{text}\"")) + ".");
            }
            foreach (var item in watch.Items)
            {
                blocks.Heading(level + 1, item.Name);
                var lines = new List<string>
                {
                    $"Changes seen: {item.WatchChanges} during the watch, {item.LaterChanges} while testing went on" +
                        (item.PeriodSeconds is { } period ? $", about every {AndroidWindowAppearance.Seconds(period)}." : ".")
                };
                if (item.Values.Count > 1)
                {
                    lines.Add("Values seen, in order: " + string.Join("; ", item.Values.Take(6).Select(value => $"\"{value}\"")) +
                        (item.Values.Count > 6 ? $"; and {item.Values.Count - 6} more." : "."));
                }
                if (item.Moving)
                {
                    lines.Add("Most of its area changed in the picture at once, as moving content such as a carousel does.");
                }
                lines.AddRange(new[] { item.Declaration, item.Speech, item.AnnouncementEvent, item.PauseControl, item.Stopped }
                    .Where(line => !string.IsNullOrWhiteSpace(line))!);
                if (item.SlideShow is { Named: true } show)
                {
                    lines.AddRange(show.Judged is { } judged ? [judged, .. show.Lines] : show.Lines);
                }
                else if (item.SlideShow is { NotNamed: { } notNamed } moving)
                {
                    lines.Add(notNamed);
                    if (moving.Slides.Count(slide => slide.Picture is not null) is var kept and > 0)
                    {
                        lines.Add($"Pictures of its area kept while it was followed: {kept} (observation from the picture).");
                    }
                }
                if (item.ReviewFor is { } review)
                {
                    lines.Add("For review: " + review);
                }
                blocks.List(lines);
                if (bitmap is not null)
                {
                    var outline = Scale(item.Bounds, report.ScreenSize, full);
                    var pad = Math.Clamp(Math.Min(full.Right, full.Bottom) / 22, 8, 48);
                    var crop = new AndroidNodeBounds(Math.Max(0, outline.Left - pad), Math.Max(0, outline.Top - pad),
                        Math.Min(full.Right, outline.Right + pad), Math.Min(full.Bottom, outline.Bottom + pad));
                    if (crop.Right > crop.Left && crop.Bottom > crop.Top)
                    {
                        blocks.Add(Picture($"{item.Name}: its place in the model input screenshot, which shows it as it was when the screenshot was taken.",
                            $"Screenshot crop around {item.Name}, which changed without input, outlined in solid lines.",
                            bitmap, crop, outline, null, maxHeight: 320));
                    }
                }
                foreach (var slide in item.SlideShow?.Slides ?? [])
                {
                    if (slide.Picture is { Width: > 0, Height: > 0 } frame)
                    {
                        blocks.Add(SlideCrop(item.Name, slide, frame, item.SlideShow!.Named ? "Slide" : "Picture"));
                    }
                }
            }
        }
        if (run.Interruption is { } interruption)
        {
            blocks.Paragraph(interruption.Sentence + $" It came during {interruption.Pass} of the first investigation, " +
                "which stopped there; this investigation started again from the start.");
        }
        if (run.Appeared is { } appeared)
        {
            blocks.Paragraph(appeared.Sentence + $" It came during {appeared.Pass}, and testing of the screen stopped there.");
        }
        blocks.Paragraph("The APK's timeout call sites are not read during live investigation; the APK check lists them as an " +
            "APK-wide declaration.");
    }

    /// <summary>Shows the report as selectable text, with headings and a table exposed to assistive technology.</summary>
    public static FlowDocument Render(InvestigationReport report)
    {
        var document = new FlowDocument { PagePadding = new Thickness(0) };
        List? items = null;
        var listNumber = -1;
        foreach (var block in report.Blocks)
        {
            if (block.Kind != ReportBlockKind.ListItem)
            {
                items = null;
            }
            switch (block.Kind)
            {
                case ReportBlockKind.Heading:
                    var paragraph = Line(document, block.Text, top: block.Level == 1 ? 0 : 13, bottom: 4);
                    paragraph.FontWeight = FontWeights.SemiBold;
                    paragraph.FontSize = block.Level switch { 1 => 20, 2 => 17, _ => 14 };
                    AutomationProperties.SetHeadingLevel(paragraph, block.Level switch
                    {
                        1 => AutomationHeadingLevel.Level1,
                        2 => AutomationHeadingLevel.Level2,
                        3 => AutomationHeadingLevel.Level3,
                        4 => AutomationHeadingLevel.Level4,
                        5 => AutomationHeadingLevel.Level5,
                        _ => AutomationHeadingLevel.Level6
                    });
                    break;
                case ReportBlockKind.ListItem:
                    if (items is null || block.Level != listNumber)
                    {
                        items = new List { MarkerStyle = TextMarkerStyle.Disc, Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(20, 0, 0, 0) };
                        document.Blocks.Add(items);
                        listNumber = block.Level;
                    }
                    items.ListItems.Add(new ListItem(new Paragraph(new Run(block.Text)) { Margin = new Thickness(0, 0, 0, 2) }));
                    break;
                case ReportBlockKind.Table:
                    document.Blocks.Add(ResultsTable(block.Text, block.Rows));
                    break;
                case ReportBlockKind.Image when block.Source is { } key && report.Pictures.TryGetValue(key, out var picture):
                    using (var stream = new MemoryStream(picture.Png, writable: false))
                    {
                        var image = new Image
                        {
                            Source = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad),
                            Stretch = Stretch.Uniform, Focusable = false, MaxWidth = picture.Width,
                            StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left
                        };
                        AutomationProperties.SetName(image, block.Text);
                        document.Blocks.Add(new BlockUIContainer(image) { Margin = new Thickness(0, 1, 0, 5) });
                    }
                    break;
                default:
                    Line(document, block.Text, bottom: 4);
                    break;
            }
        }
        return document;
    }

    /// <summary>
    /// The report as a Word document with its pictures embedded and their descriptions as alternative text. An exploration
    /// report, with a section for each screen, has a table of contents and numbered headings in Word's heading styles; a
    /// screen investigation report starts with its summary on page 1.
    /// </summary>
    public static byte[] Word(InvestigationReport report, string title = Title) =>
        WordReport.Write(title, report.Blocks, key => report.Pictures.TryGetValue(key, out var picture)
            ? new WordPicture(picture.Png, picture.Width / 96) : null, ["Run status:"], contents: title == ExplorationTitle);

    private static Table ResultsTable(string caption, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var table = new Table { CellSpacing = 0, Margin = new Thickness(0, 4, 0, 6) };
        AutomationProperties.SetName(table, caption);
        var columns = rows.Count == 0 ? 0 : rows.Max(row => row.Count);
        foreach (var width in new[] { 2.2, 2.2, 1.0, 1.0, 1.0, 1.1 }.Concat(Enumerable.Repeat(1.0, columns)).Take(columns))
        {
            table.Columns.Add(new TableColumn { Width = new GridLength(width, GridUnitType.Star) });
        }
        var header = new TableRowGroup();
        var body = new TableRowGroup();
        for (var index = 0; index < rows.Count; index++)
        {
            (index == 0 ? header : body).Rows.Add(Row(rows[index], isHeader: index == 0));
        }
        table.RowGroups.Add(header);
        table.RowGroups.Add(body);
        return table;

        static TableRow Row(IReadOnlyList<string> cells, bool isHeader)
        {
            var row = new TableRow();
            for (var index = 0; index < cells.Count; index++)
            {
                var paragraph = new Paragraph(new Run(cells[index])) { Margin = new Thickness(0) };
                if (isHeader || index == 0)
                {
                    paragraph.FontWeight = FontWeights.SemiBold;
                }
                row.Cells.Add(new TableCell(paragraph)
                {
                    BorderBrush = SystemColors.WindowTextBrush, BorderThickness = new Thickness(0.75),
                    Padding = new Thickness(5, 3, 5, 3)
                });
            }
            return row;
        }
    }

    private static string Evidence(IReadOnlyList<string>? evidence) =>
        evidence is { Count: > 0 } ? string.Join(" ", evidence) : "Not tested for this proposal.";

    private static ReportPicture TapCrop(AndroidLivePreviewFrame frame, AndroidInvestigationCrop crop, string caption, string target)
    {
        var bitmap = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Rgb24, null,
            frame.Rgb.ToArray(), frame.Width * 3);
        var entire = new AndroidNodeBounds(0, 0, frame.Width, frame.Height);
        var region = crop.Region;
        var box = crop.Outlines[0];
        var outline = Scale(new(box.Left - region.Left, box.Top - region.Top, box.Right - region.Left,
            box.Bottom - region.Top), (region.Right - region.Left, region.Bottom - region.Top), entire);
        var name = $"{caption}: recording frame {frame.Sequence}, with the sampled region outlined.";
        return Picture(name, $"{caption} of vision target {target}, with the tapped region outlined.",
            bitmap, entire, outline, null, maxHeight: 240);
    }

    /// <summary>One slide of a slide show, as the phone showed it once its area had settled.</summary>
    private static ReportPicture SlideCrop(string item, AndroidSlide slide, AndroidLivePreviewFrame frame, string word = "Slide")
    {
        var bitmap = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Rgb24, null, frame.Rgb.ToArray(), frame.Width * 3);
        var text = slide.TextUnavailable ? " Its text in the Android tree is unavailable: no tree read was taken while it was shown." :
            slide.Text is null ? "" : string.IsNullOrWhiteSpace(slide.Text) ? " Its text in the Android tree was empty." :
            $" Its text in the Android tree was \"{slide.Text}\".";
        return Picture($"{word} {slide.Number} of {item}, taken {AndroidWindowAppearance.Seconds(slide.SinceArrival)} after the recorder " +
            $"arrived, from recording frame {frame.Sequence}.{text}",
            $"{word} {slide.Number} of the moving content {item}, as the phone showed it.{text}",
            bitmap, new(0, 0, frame.Width, frame.Height), null, null, maxHeight: 200);
    }

    /// <summary>The stitched picture in parts one screen long, each with dashed lines where a segment's picture begins.</summary>
    private static void StitchedParts(InvestigationReport blocks, AndroidStitchedPicture joined)
    {
        var parts = joined.Parts();
        var way = joined.Sideways ? "along" : "down";
        for (var place = 0; place < parts.Count; place++)
        {
            var (start, end) = parts[place];
            var part = joined.Part(start, end);
            var bitmap = BitmapSource.Create(part.Width, part.Height, 96, 96, PixelFormats.Rgb24, null, part.Rgb.ToArray(), part.Width * 3);
            var seams = joined.Seams.Skip(1).Where(seam => seam.From is { } from && from >= start && from < end).ToArray();
            var marked = seams.Length == 0 ? " No segment's picture begins in this part." :
                " Dashed lines mark where a segment's picture begins: " +
                string.Join(", ", seams.Select(seam => $"segment {seam.Segment} at pixel {seam.From}")) + ".";
            blocks.Add(SeamPicture($"The stitched screen, part {place + 1} of {parts.Count}: pixels {start} to {end} {way} the stitched " +
                $"picture, made from the segments' recording frames.{marked}",
                $"Part {place + 1} of {parts.Count} of the mapped screen, its segments' pictures joined into one.",
                bitmap, [.. seams.Select(seam => seam.From!.Value - start)], joined.Sideways, maxHeight: 640));
        }
    }

    private static ReportPicture SeamPicture(string caption, string alternative, BitmapSource bitmap, int[] seams, bool across, double maxHeight)
    {
        var (width, height) = (bitmap.PixelWidth, bitmap.PixelHeight);
        var scale = Math.Min(1, Math.Min(MaximumImageWidth / width, maxHeight / height));
        var size = new Rect(0, 0, width * scale, height * scale);
        var group = new DrawingGroup { ClipGeometry = new RectangleGeometry(size) };
        using (var drawing = group.Open())
        {
            drawing.DrawImage(bitmap, size);
            foreach (var seam in seams)
            {
                var (from, to) = across ? (new Point(seam * scale, 0), new Point(seam * scale, size.Height)) :
                    (new Point(0, seam * scale), new Point(size.Width, seam * scale));
                drawing.DrawLine(SeamUnder, from, to);
                drawing.DrawLine(SeamOver, from, to);
            }
        }
        group.Freeze();
        var image = new DrawingImage(group);
        image.Freeze();
        return new(Png(image), image.Width, image.Height, caption, alternative);
    }

    private static string Describe(AndroidProposalTreeCandidate candidate)
    {
        var item = candidate.Item;
        var role = string.IsNullOrWhiteSpace(item.Role) ? "Android node" : item.Role;
        var enabled = item.Enabled switch { true => "reported enabled", false => "reported disabled", null => "enabled state not reported" };
        var declaration = string.IsNullOrEmpty(item.Evidence) ? "no control action declared" : $"declared: {item.Evidence}";
        var box = candidate.Bounds;
        return $"{item.Label} ({role}, node {item.NodeIndex}), {enabled}; {declaration}. " +
            $"On-screen Android bounds: [{box.Left}, {box.Top}, {box.Right}, {box.Bottom}].";
    }

    private static AndroidNodeBounds Scale(AndroidNodeBounds bounds, (int Width, int Height) source, AndroidNodeBounds target) =>
        new((int)((long)bounds.Left * target.Right / source.Width), (int)((long)bounds.Top * target.Bottom / source.Height),
            (int)(((long)bounds.Right * target.Right + source.Width - 1) / source.Width),
            (int)(((long)bounds.Bottom * target.Bottom + source.Height - 1) / source.Height));

    private static ReportPicture Picture(string caption, string alternative, BitmapSource bitmap,
        AndroidNodeBounds region, AndroidNodeBounds? box, AndroidNodeBounds? treeBox, double maxHeight)
    {
        var drawing = Draw(bitmap, region, box, treeBox, maxHeight);
        return new(Png(drawing), drawing.Width, drawing.Height, caption, alternative);
    }

    // Render at twice the layout size so outlines and text stay sharp on high-DPI displays and in saved files.
    private static byte[] Png(DrawingImage drawing)
    {
        const double density = 2;
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawImage(drawing, new Rect(0, 0, drawing.Width, drawing.Height));
        }
        var target = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(drawing.Width * density)),
            Math.Max(1, (int)Math.Ceiling(drawing.Height * density)), 96 * density, 96 * density, PixelFormats.Pbgra32);
        target.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }

    private static DrawingImage Draw(BitmapSource bitmap, AndroidNodeBounds region,
        AndroidNodeBounds? box, AndroidNodeBounds? treeBox, double maxHeight)
    {
        var width = region.Right - region.Left;
        var height = region.Bottom - region.Top;
        var scale = Math.Min(box is null ? 1 : 2, Math.Min(MaximumImageWidth / width, maxHeight / height));
        var size = new Rect(0, 0, width * scale, height * scale);
        var group = new DrawingGroup { ClipGeometry = new RectangleGeometry(size) };
        using (var drawing = group.Open())
        {
            drawing.DrawImage(bitmap,
                new Rect(-region.Left * scale, -region.Top * scale, bitmap.PixelWidth * scale, bitmap.PixelHeight * scale));
            Rect InCrop(AndroidNodeBounds bounds) => new((bounds.Left - region.Left) * scale, (bounds.Top - region.Top) * scale,
                (bounds.Right - bounds.Left) * scale, (bounds.Bottom - bounds.Top) * scale);
            if (box is not null)
            {
                var outline = InCrop(box);
                // Clip the stroke to the image, not the box, so small edge proposals stay visible.
                drawing.DrawRectangle(null, Outer, outline);
                drawing.DrawRectangle(null, Edge, outline);
                drawing.DrawRectangle(null, Center, outline);
            }
            if (treeBox is not null)
            {
                var outline = InCrop(treeBox);
                drawing.DrawRectangle(null, TreeEdge, outline);
                drawing.DrawRectangle(null, TreeCenter, outline);
            }
        }
        group.Freeze();
        var result = new DrawingImage(group);
        result.Freeze();
        return result;
    }

    private static Paragraph Line(FlowDocument document, string text, int top = 0, int bottom = 2)
    {
        var paragraph = new Paragraph(new Run(text)) { Margin = new Thickness(0, top, 0, bottom) };
        document.Blocks.Add(paragraph);
        return paragraph;
    }

    private static Pen Stroke(Brush brush, double width, bool dashed = false)
    {
        var pen = new Pen(brush, width);
        if (dashed)
        {
            // Dash distances in WPF are multiples of the pen thickness.
            pen.DashStyle = new DashStyle([6 / width, 5 / width], 0);
        }
        pen.Freeze();
        return pen;
    }
}
