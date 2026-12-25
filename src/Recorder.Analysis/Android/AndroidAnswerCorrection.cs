namespace Recorder.Analysis;

/// <summary>
/// The words that ask a model question again after its last answer broke a rule of its form (L50), in the same words
/// the placement question uses: why the last answer was not used, with the rule and the exact fault, then that answer.
/// They close the input.
/// </summary>
public static class AndroidAnswerCorrection
{
    /// <summary>
    /// The request with the correction at the end of its input, or the request unchanged when there is none. A request in
    /// parts, in the order for prompt caching, has it as a last part of its own, after the pictures, so that nothing before
    /// it changes.
    /// </summary>
    public static ModelRequest Appended(ModelRequest request, string? lastAnswer, string? lastProblem)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (lastAnswer is null || lastProblem is null)
        {
            return request;
        }
        var words = "Your last answer to this same question could not be used, because " + lastProblem +
            ". Answer the same question again, in the same JSON, keeping every rule and limit. Your last answer was:\n" + lastAnswer;
        return request.Parts is { } parts
            ? request with { Input = request.Input + words, Parts = [.. parts, ModelPart.Words(words)] }
            : request with { Input = request.Input + "\n\n" + words };
    }
}
