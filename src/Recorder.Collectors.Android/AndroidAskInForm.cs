namespace Recorder.Collectors.Android;

/// <summary>A model question that can be asked again with the last answer to it and the rule that answer broke (L50).</summary>
public interface IAndroidCorrectableQuestion<out TSelf>
{
    /// <summary>The same question, asked again with <paramref name="content"/>, the last answer, and why it was not used.</summary>
    TSelf Corrected(string content, string problem);
}

/// <summary>A model reply that may have broken a rule of its form (L50).</summary>
public interface IAndroidFormedReply<out TSelf>
{
    string? Problem { get; }
    string? Content { get; }

    /// <summary>Whether the model answered but its answer broke a rule of its form; false for a failed question.</summary>
    bool Malformed { get; }

    /// <summary>The same reply with its problem in other words.</summary>
    TSelf WithProblem(string problem);

    string ToJson();
}

/// <summary>
/// Asking a model question again at once while its answer breaks a rule of its form (L50), in one place for every
/// question the recorder holds to a form: the explorer's questions, target proposals and the list question.
/// </summary>
public static class AndroidAnswerForm
{
    /// <summary>What a reply that made no progress when asked again adds to its problem.</summary>
    public const string NoFormProgress = "; asked again with its answer and the problem named, it broke the same rule again, which is no progress";

    /// <summary>
    /// Asks a model question, and asks it again at once while the answer breaks a rule of its form, with that answer and
    /// the rule it broke with the exact fault named, as the placement question is, until the model gives an answer in the
    /// form asked or breaks a rule it broke before for this question, which is no progress; the reply's problem then says
    /// so, and the caller's disclosed fallback holds. The rules are few, so the asks are bounded. Each answer not used is
    /// passed to <paramref name="rejected"/> with its fault, before the question is asked again; the caller keeps the
    /// last. Nothing in an answer is repaired.
    /// </summary>
    public static async Task<TReply> AskAsync<TQuestion, TReply>(Func<TQuestion, CancellationToken, Task<TReply>> ask, TQuestion question,
        Action<TReply, string>? rejected, CancellationToken token)
        where TQuestion : IAndroidCorrectableQuestion<TQuestion>
        where TReply : IAndroidFormedReply<TReply>
    {
        ArgumentNullException.ThrowIfNull(ask);
        var reply = await ask(question, token).ConfigureAwait(false);
        var broken = new HashSet<string>(StringComparer.Ordinal);
        while (reply is { Malformed: true, Content: { } content, Problem: { } problem } && !token.IsCancellationRequested)
        {
            if (!broken.Add(AndroidPlacementModelAnswer.Rule(problem)))
            {
                return reply.WithProblem(problem + NoFormProgress);
            }
            rejected?.Invoke(reply, problem);
            reply = await ask(question.Corrected(content, problem), token).ConfigureAwait(false);
        }
        return reply;
    }
}

public sealed partial class AndroidInteractionExploration
{
    /// <summary>What a reply that made no progress when asked again adds to its problem.</summary>
    internal const string NoFormProgress = AndroidAnswerForm.NoFormProgress;

    /// <summary>
    /// <see cref="AndroidAnswerForm.AskAsync"/> for the explorer's questions: each answer not used is written to the
    /// recording with the fault; the caller writes the last.
    /// </summary>
    private static Task<TReply> AskInFormAsync<TQuestion, TReply>(Func<TQuestion, CancellationToken, Task<TReply>> ask, TQuestion question,
        string about, Func<string, bool> marker, string tag, CancellationToken token)
        where TQuestion : IAndroidCorrectableQuestion<TQuestion>
        where TReply : IAndroidFormedReply<TReply> =>
        AndroidAnswerForm.AskAsync(ask, question, (reply, problem) => marker($"Recorder app exploration {tag}: the model's answer {about} " +
            $"broke a rule of its form, so it is asked again with its answer and the fault named: {problem}. Reply: {reply.ToJson()}"), token);
}
