using System.Net;
using System.Text;

namespace Recorder.Collectors.Android;

/// <summary>
/// One part of a screen investigation report. The window and the saved file
/// render the same blocks, so a saved report says exactly what was shown.
/// </summary>
public abstract record AndroidReportBlock;

public sealed record AndroidReportHeading(int Level, string Text) : AndroidReportBlock;

public sealed record AndroidReportParagraph(string Text) : AndroidReportBlock;

public sealed record AndroidReportList(IReadOnlyList<string> Items) : AndroidReportBlock;

/// <summary>A table whose first column names each row.</summary>
public sealed record AndroidReportTable(string Caption, IReadOnlyList<string> Headers,
    IReadOnlyList<IReadOnlyList<string>> Rows) : AndroidReportBlock;

/// <summary>A PNG with its visible caption and a text alternative. Size is in device-independent pixels.</summary>
public sealed record AndroidReportPicture(byte[] Png, double Width, double Height, string Caption, string Alternative)
    : AndroidReportBlock;

public static class AndroidInvestigationReportHtml
{
    /// <summary>Writes one self-contained HTML page with the screenshots embedded.</summary>
    public static string Write(string title, IEnumerable<AndroidReportBlock> blocks)
    {
        var html = new StringBuilder();
        html.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n")
            .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n")
            .Append("<title>").Append(Encode(title)).Append("</title>\n<style>\n")
            .Append(":root { color-scheme: light dark; }\n")
            .Append("body { font-family: \"Segoe UI\", system-ui, sans-serif; line-height: 1.45; margin: 1.5rem; max-width: 62rem; }\n")
            .Append("table { border-collapse: collapse; margin: 0.5rem 0 1rem; }\n")
            .Append("caption { text-align: left; font-weight: 600; padding-bottom: 0.25rem; }\n")
            .Append("th, td { border: 1px solid; padding: 0.3rem 0.5rem; text-align: left; vertical-align: top; }\n")
            .Append("thead th { font-weight: 600; }\n")
            .Append("figure { margin: 0.25rem 0 1rem; }\n")
            .Append("figcaption { margin-bottom: 0.25rem; }\n")
            .Append("img { max-width: 100%; height: auto; }\n")
            .Append("p, li { overflow-wrap: anywhere; }\n")
            .Append("</style>\n</head>\n<body>\n<main>\n");
        foreach (var block in blocks)
        {
            switch (block)
            {
                case AndroidReportHeading heading:
                    var level = Math.Clamp(heading.Level, 1, 6);
                    html.Append($"<h{level}>").Append(Encode(heading.Text)).Append($"</h{level}>\n");
                    break;
                case AndroidReportParagraph paragraph:
                    html.Append("<p>").Append(Encode(paragraph.Text)).Append("</p>\n");
                    break;
                case AndroidReportList list:
                    html.Append("<ul>\n");
                    foreach (var item in list.Items)
                    {
                        html.Append("<li>").Append(Encode(item)).Append("</li>\n");
                    }
                    html.Append("</ul>\n");
                    break;
                case AndroidReportTable table:
                    html.Append("<table>\n<caption>").Append(Encode(table.Caption)).Append("</caption>\n<thead>\n<tr>");
                    foreach (var header in table.Headers)
                    {
                        html.Append("<th scope=\"col\">").Append(Encode(header)).Append("</th>");
                    }
                    html.Append("</tr>\n</thead>\n<tbody>\n");
                    foreach (var row in table.Rows)
                    {
                        html.Append("<tr>");
                        for (var cell = 0; cell < row.Count; cell++)
                        {
                            html.Append(cell == 0 ? "<th scope=\"row\">" : "<td>").Append(Encode(row[cell]))
                                .Append(cell == 0 ? "</th>" : "</td>");
                        }
                        html.Append("</tr>\n");
                    }
                    html.Append("</tbody>\n</table>\n");
                    break;
                case AndroidReportPicture picture:
                    html.Append("<figure>\n<figcaption>").Append(Encode(picture.Caption)).Append("</figcaption>\n")
                        .Append("<img src=\"data:image/png;base64,").Append(Convert.ToBase64String(picture.Png))
                        .Append($"\" width=\"{Math.Max(1, (int)Math.Round(picture.Width))}\" height=\"{Math.Max(1, (int)Math.Round(picture.Height))}\" alt=\"")
                        .Append(Encode(picture.Alternative)).Append("\">\n</figure>\n");
                    break;
            }
        }
        html.Append("</main>\n</body>\n</html>\n");
        return html.ToString();
    }

    private static string Encode(string text) => WebUtility.HtmlEncode(text);
}
