using System.Text.Json;

namespace Recorder.Collectors.Android;

/// <summary>
/// Screen understanding with names (stage 3b, changes 2 and 3 of docs/architecture/android-screen-understanding-plan.md):
/// on its first visit, once mapped, each new screen, overlay and dialog is understood and named by the model, once. The
/// answer is kept with the place and written to the recording in full. It does not change how places are matched, routed
/// or left; that is for later steps.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    private Func<AndroidUnderstandingQuestion, CancellationToken, Task<AndroidUnderstandingAnswer>>? _understand;

    /// <summary>
    /// How the recorder asks the model to understand and name a new place. Without it, the model is never asked, and places
    /// are named by their numbers alone, as before.
    /// </summary>
    public void UnderstandScreensWith(Func<AndroidUnderstandingQuestion, CancellationToken, Task<AndroidUnderstandingAnswer>>? ask) =>
        _understand = ask;

    /// <summary>
    /// Whether the place is one the model is asked about: a screen, overlay or dialog of the app, not yet asked about. Another
    /// app keeps its own name, a slide and a tab state are named from their screen, and an overlay found again over another
    /// screen keeps the first one's understanding.
    /// </summary>
    internal static bool ToUnderstand(AndroidScreenNode screen) =>
        !screen.UnderstandingAsked && screen.Kind != AndroidScreenKind.OutsideApp && screen.Relation != AndroidScreenRelation.Slide &&
        screen.SameAs is null && screen.StateOf is null;

    /// <summary>
    /// Asks the model about <paramref name="screen"/>, shown as <paramref name="shown"/> before mapping and, when mapping
    /// joined more than one segment, with each screen-long part of the stitched picture. A name already another place's is
    /// asked for once more with that place's understanding; if the answer still repeats it, the name is kept and the number
    /// tells them apart. Any failure leaves the place with its number alone and the problem for the report.
    /// </summary>
    private async Task UnderstandAsync(AndroidNavigationGraph graph, AndroidScreenNode screen, AndroidInteractionSnapshot shown,
        AndroidScreenMap? map, Func<string, bool> marker, IProgress<string>? progress, string tag, CancellationToken token)
    {
        // Not asked once exploration is stopped, so the report comes at once; Stop during the question ends it as it ends
        // every other model question.
        if (_understand is null || token.IsCancellationRequested || !ToUnderstand(screen))
        {
            return;
        }
        screen.UnderstandingAsked = true;
        if (shown.Frame is not { } frame)
        {
            screen.UnderstandingProblem = "no screenshot of it was available";
            return;
        }
        var pictures = new List<AndroidLivePreviewFrame> { frame };
        if (map?.Stitch?.Picture is { } stitched && map.Stitch.Segments.Count(segment => segment.Placed) > 1)
        {
            pictures.AddRange(stitched.Parts().Select(part => stitched.Part(part.Start, part.End)));
        }
        var place = screen.Name;
        var question = new AndroidUnderstandingQuestion(place, pictures, AndroidScreenBrief.Tree(shown.App), AndroidScreenBrief.Titles(shown.App),
            Reached(graph, screen), graph.Screens.Where(other => other.Given is not null).Select(other => other.Given!).ToArray());
        progress?.Report($"Asking the complex vision model to understand and name {place}.");
        var answer = await AskInFormAsync(question, "first", place, marker, progress, tag, token).ConfigureAwait(false);
        screen.UnderstandingModel = answer.Model;
        if (answer.Understanding is not { } understanding)
        {
            screen.UnderstandingProblem = answer.Problem ?? "the model gave no usable answer";
            return;
        }
        screen.Understanding = understanding;
        screen.UnderstandingPictures = pictures;
        var name = understanding.Name;
        if (graph.Screens.FirstOrDefault(other => !ReferenceEquals(other, screen) &&
            AndroidScreenUnderstanding.SameName(other.Given, name)) is { Understanding: { } theirs } like)
        {
            progress?.Report($"Asking the model again to name {place}, as it gave the name of {like.Name}.");
            var again = await AskInFormAsync(question with { Repeated = (name, like.Name, theirs) }, "again", place, marker, progress, tag, token)
                .ConfigureAwait(false);
            if (again.Understanding is { Name: var other } renamed && !graph.Screens.Any(known => !ReferenceEquals(known, screen) &&
                AndroidScreenUnderstanding.SameName(known.Given, other)))
            {
                // The question asked again is answered in full, so its answer is the place's understanding.
                name = other;
                screen.Understanding = renamed;
                screen.RenamedOnce = true;
            }
            else
            {
                screen.NamedLike = like;
            }
        }
        screen.Given = name;
        _places?.Named(screen);
        marker($"Recorder app exploration {tag}: {place} is named \"{name}\" by the model; this is inference.");
    }

    /// <summary>
    /// Asks the question, and asks it again at once while the answer breaks a rule of its form, with that answer and the
    /// rule it broke with the exact fault named, as the placement question is (L50), until the model gives an answer in the
    /// form asked or breaks a rule it broke before for this question, which is no progress; the problem then says so. The
    /// rules are few, so the asks are bounded. Each answer is written to the recording. Nothing in an answer is repaired.
    /// </summary>
    private async Task<AndroidUnderstandingAnswer> AskInFormAsync(AndroidUnderstandingQuestion question, string label, string place,
        Func<string, bool> marker, IProgress<string>? progress, string tag, CancellationToken token)
    {
        var answer = await AskUnderstandingAsync(question, token).ConfigureAwait(false);
        marker($"Recorder screen understanding {tag}: {place}: {AnswerJson(answer, label)}");
        var broken = new HashSet<string>(StringComparer.Ordinal);
        while (answer is { Understanding: null, Malformed: true, Content: { } content, Problem: { } problem } && !token.IsCancellationRequested)
        {
            if (!broken.Add(AndroidPlacementModelAnswer.Rule(problem)))
            {
                return answer with { Problem = problem + AndroidAnswerForm.NoFormProgress };
            }
            progress?.Report($"Asking the model again about {place}, as its answer broke a rule of its form: {problem}.");
            answer = await AskUnderstandingAsync(question with { Correction = (content, problem) }, token).ConfigureAwait(false);
            marker($"Recorder screen understanding {tag}: {place}: {AnswerJson(answer, label + ", corrected")}");
        }
        return answer;
    }

    private async Task<AndroidUnderstandingAnswer> AskUnderstandingAsync(AndroidUnderstandingQuestion question, CancellationToken token)
    {
        try
        {
            return await _understand!(question, token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !token.IsCancellationRequested)
        {
            return new("the model question failed", null);
        }
    }

    /// <summary>How the place was reached, in words for the model.</summary>
    internal static string Reached(AndroidNavigationGraph graph, AndroidScreenNode screen)
    {
        if (ReferenceEquals(screen, graph.Home))
        {
            return "This is the screen the app was on when exploration started, taken as its home.";
        }
        if (screen.AppearedOver is { } over)
        {
            return $"It appeared without any input, over {over.Name}.";
        }
        if (screen.FoundBy is { } edge)
        {
            var how = edge.Method switch
            {
                AndroidNavigationMethod.Touch => $"a tap on the control described as \"{edge.Action}\"",
                AndroidNavigationMethod.TalkBack => $"a TalkBack activation of the control described as \"{edge.Action}\"",
                AndroidNavigationMethod.Keyboard => $"a keyboard activation of the control described as \"{edge.Action}\"",
                AndroidNavigationMethod.Back => "Android Back",
                AndroidNavigationMethod.Launcher => "opening the app from its launcher entry",
                AndroidNavigationMethod.Tester => "the tester's help",
                _ => "no input"
            };
            return $"It was reached from {edge.From.Name}, by {how}.";
        }
        return "How it was reached was not recorded.";
    }

    /// <summary>
    /// The answer for the recording, as one line of JSON: which question it answered, the model, the hash of the request
    /// as sent, and the answer as the model gave it, or the problem. A replay can read the answer back from it.
    /// </summary>
    internal static string AnswerJson(AndroidUnderstandingAnswer answer, string question)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("question", question);
            writer.WriteString("model", answer.Model);
            writer.WriteString("request_sha256", answer.Request);
            writer.WriteString("problem", answer.Problem);
            writer.WriteString("answer", answer.Content);
            writer.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}
