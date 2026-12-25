namespace Recorder.Analysis;

/// <summary>
/// The words that ask a model question again after its last answer broke a rule of its form (L50), in the same words
/// the placement question uses: why the last answer was not used, with the rule and the exact fault, then that answer.
/// They close the input.
/// </summary>
public static class AndroidAnswerCorrection
{
    /// <summary>The request with the correction at the end of its input, or the request unchanged when there is none.</summary>
    public static ModelRequest Appended(ModelRequest request, string? lastAnswer, string? lastProblem)
    {
        ArgumentNullException.ThrowIfNull(request);
        return lastAnswer is null || lastProblem is null ? request : request with
        {
            Input = request.Input + "\n\nYour last answer to this same question could not be used, because " + lastProblem +
                ". Answer the same question again, in the same JSON, keeping every rule and limit. Your last answer was:\n" + lastAnswer
        };
    }
}
