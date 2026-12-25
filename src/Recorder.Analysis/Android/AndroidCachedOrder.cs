namespace Recorder.Analysis;

/// <summary>
/// What the Explore questions share in the order for prompt caching (phase P of
/// docs/architecture/android-exploration-pre-retest-plan.md). Anthropic reads from its cache only a start of the prompt
/// that is the same, byte for byte, as one sent before, and a change to the answer's schema empties it; so each question's
/// instructions hold nothing that changes from one ask to the next, and the project description, the same for every ask,
/// follows them with a cache point. What changes, such as the rows the pictures show or how many there are, opens the
/// input after the cache point; the pictures follow, and the words that ask again after an answer out of form come last.
/// Every cache point sits on text: on 19 Dec a cache point on a picture was not honoured on another route.
/// </summary>
internal static class AndroidCachedOrder
{
    /// <summary>The project description, as every Explore question gives it, with a cache point after it.</summary>
    public static ModelPart Description(ProjectDescription? description) => ModelPart.Words(DescriptionWords(description), cachePoint: true);

    /// <summary>The project description in the words every Explore question gives it in; the password is never part of it.</summary>
    public static string DescriptionWords(ProjectDescription? description) =>
        "Project description, written by the tester. It describes the app's purpose and its general design; it does not describe each place.\n" +
        "Purpose: " + (description?.Purpose ?? "(none given)") + "\n" +
        "Example content: " + (description?.ExampleContent ?? "(none given)") + "\n" +
        "Instructions for the recorder: " + (description?.Instructions ?? "(none given)") + "\n\n";

    /// <summary>The request in these parts, for the complex vision model.</summary>
    public static ModelRequest Request(string template, int version, string instructions, IEnumerable<ModelPart> parts,
        bool cacheInstructions = false) =>
        ModelRequest.InParts(template, version, instructions, [.. parts], [], new HashSet<string>(), cacheInstructions)
            with { Use = AndroidInteractionVision.ModelUse };

    /// <summary>Each picture as a part of its own, in order.</summary>
    public static IEnumerable<ModelPart> Pictures(IEnumerable<ModelImage> images) => images.Select(image => ModelPart.Picture(image));
}
