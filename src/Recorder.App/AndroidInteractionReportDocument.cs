using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.App;

internal static class AndroidInteractionReportDocument
{
    private const double MaximumImageWidth = 560;
    private static readonly Pen Outer = Stroke(Brushes.White, 5);
    private static readonly Pen Edge = Stroke(Brushes.Black, 3.5);
    private static readonly Pen Center = Stroke(Brushes.Yellow, 1.5);
    private static readonly Pen TreeEdge = Stroke(Brushes.Black, 4, dashed: true);
    private static readonly Pen TreeCenter = Stroke(Brushes.Cyan, 2, dashed: true);

    public const string Title = "Screen investigation report";

    /// <summary>Builds the report once, so the window and a saved file show the same content and pictures.</summary>
    public static IReadOnlyList<AndroidReportBlock> Compose(AndroidModelDiscoveryReport report, DateTimeOffset created)
    {
        var blocks = new List<AndroidReportBlock> { new AndroidReportHeading(1, Title) };
        var context = $"Created {created:yyyy-MM-dd HH:mm} (UTC{created:zzz})." +
            (report.Frame is { } frame ? $" Recording frame {frame}." : "") +
            (report.Model is { } model ? $" Complex vision model: {model}." : "");
        blocks.Add(new AndroidReportParagraph(context));

        var proposals = report.Proposals ?? [];
        var summary = AndroidInvestigationSummary.Build(proposals, report.Tree, report.Input, report.InputUnavailable);
        blocks.Add(new AndroidReportHeading(2, "Summary"));
        if (report.Input is { } run)
        {
            blocks.Add(new AndroidReportParagraph($"Run status: {run.Status}"));
        }
        else if (report.Proposals is null)
        {
            blocks.Add(new AndroidReportParagraph(report.Status));
        }
        if (report.Proposals is not null)
        {
            blocks.Add(new AndroidReportParagraph(summary.Headline));
        }
        if (summary.Counts.Count > 0)
        {
            blocks.Add(new AndroidReportList(summary.Counts));
        }
        if (report.Input is not null && summary.NeedsReview.Count > 0)
        {
            blocks.Add(new AndroidReportHeading(3, "Needs manual review"));
            foreach (var group in summary.NeedsReview)
            {
                blocks.Add(new AndroidReportHeading(4, group.Method));
                blocks.Add(new AndroidReportList(group.Targets));
            }
        }
        if (summary.Rows.Count > 0)
        {
            blocks.Add(new AndroidReportHeading(2, "Results by vision target"));
            blocks.Add(new AndroidReportTable("Outcome of each method for each vision target",
                ["Vision target", "Android tree match", "TalkBack swipe", "Explore by Touch", "Keyboard Tab", "Direct touch"],
                summary.Rows.Select(row => (IReadOnlyList<string>)[$"{row.Number}. {row.Target}", row.TreeMatch,
                    row.Swipe, row.Explore, row.Tab, row.Touch]).ToArray()));
            blocks.Add(new AndroidReportParagraph("Reached: Android reported focus on the matched node. Click: Android reported " +
                "a click on the matched node. Unclear: something happened that could not be tied to this target. " +
                "No tree match: there was no clear Android node, so swipe and Tab stops could not be credited to it. " +
                "Not tested: the method did not reach this target before it ended or stopped. Each target's details follow below."));
        }

        blocks.Add(new AndroidReportHeading(2, "How the test ran"));
        blocks.Add(new AndroidReportParagraph("Model proposals and Android declarations are not proof of interaction. Focus is not activation. " +
            "Proposals that share an Android node are not verified as separate controls. Untested or unverified does not mean unreachable."));
        blocks.Add(new AndroidReportParagraph(report.Tree?.Summary ?? "Android tree matching not run. There was no usable model proposal list."));
        var observed = new Dictionary<int, AndroidInvestigationFinding>();
        if (report.Input is { } tested)
        {
            blocks.Add(new AndroidReportList([
                $"{AndroidInvestigationSummary.SwipeMethod}: {tested.Swipe}",
                $"{AndroidInvestigationSummary.ExploreMethod}: {tested.TalkBack}",
                $"{AndroidInvestigationSummary.TabMethod}: {tested.Tab}",
                $"{AndroidInvestigationSummary.TouchMethod}: {tested.DirectTouch}"]));
            if (tested.MotionNotice is { } motion)
            {
                blocks.Add(new AndroidReportParagraph(motion));
            }
            if (tested.Restoration is { } restoration)
            {
                blocks.Add(new AndroidReportParagraph(restoration));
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
            blocks.Add(new AndroidReportParagraph(report.InputUnavailable ?? "No input was tested."));
        }
        if (report.InputPng is not { } png)
        {
            return blocks;
        }

        // Decode exactly the PNG submitted to the model, not a later live frame.
        using var stream = new MemoryStream(png, writable: false);
        var bitmap = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var full = new AndroidNodeBounds(0, 0, bitmap.PixelWidth, bitmap.PixelHeight);
        blocks.Add(new AndroidReportHeading(2, "Model input screenshot"));
        var input = $"Model input screenshot: recording frame {report.Frame}, {full.Right} by {full.Bottom} pixels.";
        blocks.Add(Picture(input, "The phone screenshot sent to the vision model.", bitmap, full, null, null, maxHeight: 500));

        if (proposals.Count == 0)
        {
            return blocks;
        }
        blocks.Add(new AndroidReportHeading(2, "Vision target details"));
        blocks.Add(new AndroidReportParagraph("Solid outlines show model proposals. Dashed outlines show Android tree bounds for clear matches. " +
            "Overlapping and repeated proposals are shown as returned."));
        for (var index = 0; index < proposals.Count; index++)
        {
            var proposal = proposals[index];
            var title = $"{index + 1}. {proposal.Label}";
            blocks.Add(new AndroidReportHeading(3, title));
            var bounds = proposal.NormalizedBox;
            var caption = $"Model box (0 to 1000): [{bounds.Left}, {bounds.Top}, {bounds.Right}, {bounds.Bottom}].";
            var outline = proposal.ImageBounds(full.Right, full.Bottom);
            AndroidNodeBounds? treeOutline = null;
            var match = report.Tree?.Matches is { } matches && index < matches.Count ? matches[index] : null;
            var alt = $"Screenshot crop around vision target {title}, with the model box outlined in solid lines.";
            if (match is { Kind: AndroidProposalTreeMatchKind.Matched })
            {
                var candidate = match.Candidates[0];
                blocks.Add(new AndroidReportParagraph($"Android tree match: {Describe(candidate)}"));
                treeOutline = Scale(candidate.Bounds, report.ScreenSize, full);
                alt = $"Screenshot crop around vision target {title}, with the model box outlined in solid lines " +
                    "and the matched Android tree bounds in dashed lines.";
            }
            else if (match is { Kind: AndroidProposalTreeMatchKind.Ambiguous })
            {
                var shown = match.PlausibleCount > match.Candidates.Count ? $" Showing {match.Candidates.Count}." : "";
                blocks.Add(new AndroidReportParagraph($"Android tree match ambiguous: {match.PlausibleCount} plausible candidates.{shown}"));
                blocks.Add(new AndroidReportList(match.Candidates.Select(Describe).ToArray()));
            }
            else if (match is not null)
            {
                blocks.Add(new AndroidReportParagraph("No clear match in the captured app tree."));
            }
            observed.TryGetValue(index, out var finding);
            blocks.Add(new AndroidReportList([
                $"{AndroidInvestigationSummary.SwipeMethod}: {Evidence(finding?.Swipe)}",
                $"{AndroidInvestigationSummary.ExploreMethod}: {Evidence(finding?.ExploreByTouch)}",
                $"{AndroidInvestigationSummary.TabMethod}: {Evidence(finding?.Tab)}",
                $"{AndroidInvestigationSummary.TouchMethod}: {Evidence(finding?.DirectTouch)}"]));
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
        return blocks;
    }

    /// <summary>Shows the blocks as selectable text, with headings and a table exposed to assistive technology.</summary>
    public static FlowDocument Render(IReadOnlyList<AndroidReportBlock> blocks)
    {
        var document = new FlowDocument { PagePadding = new Thickness(0) };
        foreach (var block in blocks)
        {
            switch (block)
            {
                case AndroidReportHeading heading:
                    var paragraph = Line(document, heading.Text, top: heading.Level == 1 ? 0 : 13, bottom: 4);
                    paragraph.FontWeight = FontWeights.SemiBold;
                    paragraph.FontSize = heading.Level switch { 1 => 20, 2 => 17, _ => 14 };
                    AutomationProperties.SetHeadingLevel(paragraph, heading.Level switch
                    {
                        1 => AutomationHeadingLevel.Level1,
                        2 => AutomationHeadingLevel.Level2,
                        3 => AutomationHeadingLevel.Level3,
                        _ => AutomationHeadingLevel.Level4
                    });
                    break;
                case AndroidReportParagraph text:
                    Line(document, text.Text, bottom: 4);
                    break;
                case AndroidReportList list:
                    var items = new List { MarkerStyle = TextMarkerStyle.Disc, Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(20, 0, 0, 0) };
                    foreach (var item in list.Items)
                    {
                        items.ListItems.Add(new ListItem(new Paragraph(new Run(item)) { Margin = new Thickness(0, 0, 0, 2) }));
                    }
                    document.Blocks.Add(items);
                    break;
                case AndroidReportTable table:
                    document.Blocks.Add(ResultsTable(table));
                    break;
                case AndroidReportPicture picture:
                    Line(document, picture.Caption, top: 4, bottom: 2);
                    using (var stream = new MemoryStream(picture.Png, writable: false))
                    {
                        var image = new Image
                        {
                            Source = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad),
                            Stretch = Stretch.Uniform, Focusable = false, MaxWidth = picture.Width,
                            StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left
                        };
                        AutomationProperties.SetName(image, picture.Alternative);
                        document.Blocks.Add(new BlockUIContainer(image) { Margin = new Thickness(0, 1, 0, 5) });
                    }
                    break;
            }
        }
        return document;
    }

    private static Table ResultsTable(AndroidReportTable source)
    {
        var table = new Table { CellSpacing = 0, Margin = new Thickness(0, 4, 0, 6) };
        AutomationProperties.SetName(table, source.Caption);
        foreach (var width in new[] { 2.2, 2.2, 1.0, 1.0, 1.0, 1.1 }.Take(source.Headers.Count))
        {
            table.Columns.Add(new TableColumn { Width = new GridLength(width, GridUnitType.Star) });
        }
        var header = new TableRowGroup();
        header.Rows.Add(Row(source.Headers, isHeader: true));
        table.RowGroups.Add(header);
        var body = new TableRowGroup();
        foreach (var row in source.Rows)
        {
            body.Rows.Add(Row(row, isHeader: false));
        }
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

    private static AndroidReportPicture TapCrop(AndroidLivePreviewFrame frame, AndroidInvestigationCrop crop, string caption, string target)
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

    private static AndroidReportPicture Picture(string caption, string alternative, BitmapSource bitmap,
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
