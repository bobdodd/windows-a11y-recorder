using System.Text.RegularExpressions;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// A place's own close control, the second way off a place after Back (Decision 1 of the rule register). It is a part the
/// model named on the place whose name or role says close or cancel, or an X, matched to one node of the tree that is shown
/// inside the place and is named Close or Cancel, by its own words or those of a node below it, or is an image button with
/// no words in the place's top right corner, where close buttons are put in left-to-right languages. The tree gives no
/// layout direction, so the top left corner of right-to-left languages is not used. The control that opened the place is
/// never one: openers are not toggles, so tapping one again is not expected to close what it opened.
/// </summary>
internal static partial class AndroidCloseControl
{
    /// <summary>Whether the model's part names a close control: close or cancel as whole words, or an X.</summary>
    internal static bool Names(AndroidScreenUnderstanding.Part part) =>
        part.Picture == 0 && part.InTree && (Closing().IsMatch(part.Name) || Closing().IsMatch(part.Role) || Cross().IsMatch(part.Name));

    /// <summary>Whether words the model gave a part name a close control: close or cancel as whole words, or an X.</summary>
    internal static bool NamesWords(string? words) =>
        !string.IsNullOrWhiteSpace(words) && (Closing().IsMatch(words) || Cross().IsMatch(words));

    /// <summary>
    /// Why the node is the place's close control, in words, or null when it is not one. <paramref name="place"/> is the
    /// place's panel, or its window for a place with no panel.
    /// </summary>
    internal static string? Why(AndroidTreeNode node, IReadOnlyList<AndroidTreeNode> nodes, AndroidNodeBounds place)
    {
        var (x, y) = ((node.Bounds.Left + node.Bounds.Right) / 2, (node.Bounds.Top + node.Bounds.Bottom) / 2);
        if (!node.VisibleToUser || x < place.Left || x >= place.Right || y < place.Top || y >= place.Bottom)
        {
            return null;
        }
        var own = !string.IsNullOrWhiteSpace(node.Text) ? node.Text : node.ContentDescription;
        var words = !string.IsNullOrWhiteSpace(own) ? own : AndroidNavigationControl.WordsBelow(node, nodes);
        if (!string.IsNullOrWhiteSpace(words))
        {
            return Named().Match(words) is { Success: true } said ?
                $"it is named {char.ToUpperInvariant(said.Value[0])}{said.Value[1..].ToLowerInvariant()}" : null;
        }
        var image = Image(node) || nodes.Any(below => below.Parent == node.Index && Image(below));
        var corner = x >= place.Left + (place.Right - place.Left) * 3 / 4 && y < place.Top + (place.Bottom - place.Top) / 4;
        return image && corner ? "it is an image button with no words in the top right corner of the place" : null;
    }

    private static bool Image(AndroidTreeNode node) => node.ClassName?.Contains("Image", StringComparison.Ordinal) == true;

    [GeneratedRegex(@"\b(close|cancel)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Closing();

    [GeneratedRegex(@"(^|[\s(])(X|×|✕|✖)($|[\s)])", RegexOptions.CultureInvariant)]
    private static partial Regex Cross();

    [GeneratedRegex(@"\b(close|cancel)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Named();
}
