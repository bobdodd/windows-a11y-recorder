using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// The exploration report's words for screen understanding (stage 3b, changes 2 and 3 of
/// docs/architecture/android-screen-understanding-plan.md): each place's heading, its line in the summary, and what the
/// model judged it to be. Every part of the model's understanding is said to be inference.
/// </summary>
public static class AndroidScreenUnderstandingReport
{
    /// <summary>What the report says of names, once, when any place was named.</summary>
    public const string NamesNote = "Each screen, overlay and dialog of the app was named once, on its first visit, by the complex " +
        "vision model, from the project's description, the place's pictures and its Android tree. The names, and everything the " +
        "model said a place is and does, are inference. The number before each name is the recorder's identifier for the place, " +
        "and the name never decides which place is which.";

    /// <summary>
    /// The place's heading: its number and the model's name, or, with no name, its number and the label the recorder took
    /// from its Android titles, as before.
    /// </summary>
    public static string Heading(AndroidScreenNode screen) =>
        screen.Relation == AndroidScreenRelation.Slide || NamedOwn(screen) ? screen.Name : $"{screen.Name}: {screen.Label}";

    /// <summary>The place's name at the start of its line in the summary.</summary>
    public static string SummaryName(AndroidScreenNode screen) =>
        screen.Relation == AndroidScreenRelation.Slide || NamedOwn(screen) ? screen.Name : $"{screen.Name}, {screen.Label}";

    // An overlay found again keeps the first one's name, which its Name already gives.
    private static bool NamedOwn(AndroidScreenNode screen) => screen.Given is not null || screen.SameAs?.Given is not null;

    /// <summary>
    /// The paragraph that opens the place's understanding: the model's name, kind and purpose, or why there is none. Null
    /// when the model was never asked about it, as for another app, a slide, or an overlay found again; for a tab state, that its
    /// screen's section has it.
    /// </summary>
    public static string? Opening(AndroidScreenNode screen)
    {
        if (screen.SameAs is { } same)
        {
            return same.Given is null ? null :
                $"The same overlay as {same.Numbered}, found again over another screen, so it keeps that overlay's name and understanding.";
        }
        if (screen.StateOf is { } of)
        {
            return $"A state of {of.Numbered}, with \"{screen.StateTab}\" selected: the model names and describes the place, which is " +
                "that screen, so its understanding is in that screen's section.";
        }
        if (!screen.UnderstandingAsked)
        {
            return null;
        }
        var model = screen.UnderstandingModel is { } name ? $"The complex vision model, {name}," : "The complex vision model";
        if (screen.Understanding is not { } understanding)
        {
            return $"The model's name is missing: {screen.UnderstandingProblem ?? "the model gave no usable answer"}. " +
                "The place is named by its number and its Android titles, as before.";
        }
        var over = understanding.IsOverlay && understanding.Over is { Length: > 0 } words ? $", over {words}" : "";
        return $"{model} named it \"{screen.Given ?? understanding.Name}\" and judged it {understanding.KindWords}{over}: " +
            $"{understanding.Purpose.TrimEnd('.')}. This is inference.";
    }

    /// <summary>
    /// The notes beside the opening: where the model's kind differs from how the recorder told the place apart, and how a
    /// name that was another place's was settled. Each is said to be inference or observed as it is.
    /// </summary>
    public static IReadOnlyList<string> Notes(AndroidScreenNode screen)
    {
        var notes = new List<string>();
        if (screen.Understanding is not { } understanding)
        {
            return notes;
        }
        var recorder = Recorded(screen);
        var agrees = understanding.Kind switch
        {
            "screen" or "loading" => recorder == "a screen",
            "overlay" or "full_screen_overlay" => recorder is "an overlay" or "a dialog",
            "other_app_window" => recorder == "another app's window",
            _ => true
        };
        if (!agrees)
        {
            notes.Add($"The model judged it {understanding.KindWords}, but the recorder told it apart as {recorder}, by its " +
                "window and tree. Both are inference; the recorder's judgement decides how it was explored in this run.");
        }
        if (screen.RenamedOnce)
        {
            notes.Add("The model first gave it the name of another place, so it was asked once more, with that place's " +
                "understanding, and gave this name; the understanding here is from that second answer.");
        }
        if (screen.NamedLike is { } like)
        {
            notes.Add($"The model gave it the same name as {like.Numbered}, also when asked again with that place's understanding, " +
                "so the two places share a name and their numbers tell them apart. That the model took them to be alike is inference.");
        }
        return notes;
    }

    /// <summary>The place's parts, the facts that can change on it, and what opens overlays, as the model gave them.</summary>
    public static IReadOnlyList<string> Lines(AndroidScreenUnderstanding understanding)
    {
        var lines = new List<string>();
        foreach (var part in understanding.Parts)
        {
            lines.Add($"Part: {part.Name}, {part.Role}" + (part.InTree ? "." : ", which the model judged no node of the tree stands for."));
        }
        foreach (var state in understanding.States)
        {
            lines.Add($"Can change: {state.Fact}; now {state.Value}; seen from {state.Seen.TrimEnd('.')}.");
        }
        foreach (var opens in understanding.OpensOverlays)
        {
            lines.Add($"Likely opens an overlay: {opens.TrimEnd('.')}.");
        }
        return lines;
    }

    /// <summary>
    /// A box of the model's, 0 to 1000 on a picture, in that picture's pixels; null where it is empty or not inside the
    /// picture, which the report then does not draw.
    /// </summary>
    public static AndroidNodeBounds? Pixels(AndroidNodeBounds box, int width, int height)
    {
        if (width <= 0 || height <= 0 || box.Left < 0 || box.Top < 0 || box.Right > 1000 || box.Bottom > 1000 ||
            box.Right <= box.Left || box.Bottom <= box.Top)
        {
            return null;
        }
        return new((int)((long)box.Left * width / 1000), (int)((long)box.Top * height / 1000),
            (int)(((long)box.Right * width + 999) / 1000), (int)(((long)box.Bottom * height + 999) / 1000));
    }

    /// <summary>Which picture a box is on, in words: the screenshot, or a part of the stitched picture.</summary>
    public static string PictureWords(int picture, int pictures) =>
        picture == 0 ? "the screenshot" : $"part {picture} of {pictures - 1} of the stitched screen";

    private static string Recorded(AndroidScreenNode screen) => screen.Kind switch
    {
        AndroidScreenKind.Dialog => "a dialog",
        AndroidScreenKind.OutsideApp => "another app's window",
        _ when screen.Relation == AndroidScreenRelation.Overlay => "an overlay",
        _ when screen.StateOf is not null => "a tab state of a screen",
        _ when screen.Relation == AndroidScreenRelation.Tab => "a tab beside another screen",
        _ => "a screen"
    };
}
