using System.Globalization;

namespace Recorder.Analysis;

/// <summary>
/// The tokens a set of model answers used, as the service counted them: the answers received, those that gave their
/// input and output token counts, the input tokens, the output tokens, and of the input tokens those read from the
/// prompt cache and those written to it, from the answers that gave the cache counts. Only answers received are counted:
/// a call that failed before an answer gave no counts.
/// </summary>
public sealed record ModelUsage(int Answers, int Counted, long Input, long Output, int CacheCounted, long CacheRead, long CacheWrite)
{
    /// <summary>No answers.</summary>
    public static ModelUsage None { get; } = new(0, 0, 0, 0, 0, 0, 0);

    /// <summary>
    /// One answer's use. Its input and output count only where the service gave both; its cache reads and writes only
    /// where it gave either, a missing one then being none.
    /// </summary>
    public static ModelUsage Of(ModelResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var counted = response.PromptTokens is not null && response.CompletionTokens is not null;
        var cached = counted && (response.CacheReadTokens is not null || response.CacheWriteTokens is not null);
        return new(1, counted ? 1 : 0, counted ? response.PromptTokens!.Value : 0, counted ? response.CompletionTokens!.Value : 0,
            cached ? 1 : 0, cached ? response.CacheReadTokens ?? 0 : 0, cached ? response.CacheWriteTokens ?? 0 : 0);
    }

    public static ModelUsage operator +(ModelUsage left, ModelUsage right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return new(left.Answers + right.Answers, left.Counted + right.Counted, left.Input + right.Input, left.Output + right.Output,
            left.CacheCounted + right.CacheCounted, left.CacheRead + right.CacheRead, left.CacheWrite + right.CacheWrite);
    }

    /// <summary>
    /// The use in words, as the recording and the report give it: the answers, the input tokens with the cache reads and
    /// writes within them, the output tokens, and any answers that gave no counts, never estimated.
    /// </summary>
    public string Words()
    {
        if (Answers == 0)
        {
            return "no model answer";
        }
        var text = Plural(Answers, "answer");
        if (Counted == 0)
        {
            return text + (Answers == 1 ? ", which gave no token counts" : ", none of which gave token counts");
        }
        text += $": {Number(Input)} input tokens";
        text += CacheCounted == 0 ? ", with no prompt cache counts given," :
            $", of which {Number(CacheRead)} read from the prompt cache and {Number(CacheWrite)} written to it" +
            (CacheCounted < Counted ? $" (cache counts given by {CacheCounted} of the {Counted} answers counted)," : ",");
        text += $" and {Number(Output)} output tokens";
        if (Counted < Answers)
        {
            text += $" ({Plural(Answers - Counted, "answer")} gave no token counts)";
        }
        return text;
    }

    internal static string Plural(int count, string noun) =>
        count.ToString("N0", CultureInfo.InvariantCulture) + " " + noun + (count == 1 ? "" : "s");

    private static string Number(long value) => value.ToString("N0", CultureInfo.InvariantCulture);
}

/// <summary>
/// The model use of one question, or of one run by kind of question, added to as answers arrive; safe to add to from
/// questions asked at the same time.
/// </summary>
public sealed class ModelUsageTally
{
    private readonly object _gate = new();
    private readonly List<(string Kind, int Questions, ModelUsage Usage)> _kinds = [];
    private ModelUsage _answers = ModelUsage.None;

    /// <summary>One answer to this question, a first ask or an ask again.</summary>
    public void Add(ModelResponse response)
    {
        var usage = ModelUsage.Of(response);
        lock (_gate)
        {
            _answers += usage;
        }
    }

    /// <summary>One time a question of a kind was asked, with the use of all its answers, for a run's tally.</summary>
    public void Add(string kind, ModelUsage usage)
    {
        ArgumentException.ThrowIfNullOrEmpty(kind);
        ArgumentNullException.ThrowIfNull(usage);
        lock (_gate)
        {
            var at = _kinds.FindIndex(entry => entry.Kind == kind);
            if (at < 0)
            {
                _kinds.Add((kind, 1, usage));
            }
            else
            {
                _kinds[at] = (kind, _kinds[at].Questions + 1, _kinds[at].Usage + usage);
            }
        }
    }

    /// <summary>All the answers added, one by one or with their questions.</summary>
    public ModelUsage Total
    {
        get
        {
            lock (_gate)
            {
                return _kinds.Aggregate(_answers, (sum, entry) => sum + entry.Usage);
            }
        }
    }

    /// <summary>The questions added, by kind, in the order each kind was first asked.</summary>
    public IReadOnlyList<(string Kind, int Questions, ModelUsage Usage)> Kinds
    {
        get
        {
            lock (_gate)
            {
                return [.. _kinds];
            }
        }
    }

    /// <summary>
    /// A run's use in words: the times the model was asked, the total, then each kind of question with its times asked
    /// and use; or that no model question was asked. A question asked again after an answer not in the form asked is
    /// asked again through the same call, a time of its own, except discovery's, which asks again within one time.
    /// </summary>
    public string RunWords()
    {
        var kinds = Kinds;
        if (kinds.Count == 0)
        {
            return "no model question was asked.";
        }
        var asked = kinds.Sum(entry => entry.Questions);
        return $"the model was asked {Times(asked)}, with {Total.Words()}. By kind of question: " +
            string.Join("; ", kinds.Select(entry => $"{entry.Kind}, asked {Times(entry.Questions)}, with {entry.Usage.Words()}")) + ".";

        static string Times(int count) => count == 1 ? "once" : ModelUsage.Plural(count, "time");
    }
}
