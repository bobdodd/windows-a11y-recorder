using System.Globalization;
using System.Text.Json;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

public sealed record AndroidVisionProposal(string Label, AndroidNodeBounds NormalizedBox)
{
    // Round outward so that even the smallest valid normalized box can be drawn.
    public AndroidNodeBounds ImageBounds(int width, int height) => new(
        (int)((long)NormalizedBox.Left * width / 1000), (int)((long)NormalizedBox.Top * height / 1000),
        (int)(((long)NormalizedBox.Right * width + 999) / 1000), (int)(((long)NormalizedBox.Bottom * height + 999) / 1000));
}

public static class AndroidVisionProposals
{
    /// <summary>The most targets accepted when no other cap is given, the project setting's default.</summary>
    public const int DefaultLimit = 40;

    /// <summary>The longest label a target may have.</summary>
    public const int LabelLimit = 80;

    // Validate the structured answer, but keep its order, values, and duplicates. An answer listing more targets than
    // the cap the model was asked to keep to is not used.
    public static IReadOnlyList<AndroidVisionProposal>? Parse(string content, int limit = DefaultLimit) => Read(content, limit).Proposals;

    /// <summary>
    /// Reads the answer as <see cref="Parse"/> does, and when it is not used, names the rule it broke and, after a colon, the
    /// exact fault (L50), so the question can be asked again with both: one target out of form loses every target.
    /// </summary>
    public static (IReadOnlyList<AndroidVisionProposal>? Proposals, string? Problem) Read(string content, int limit = DefaultLimit)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        JsonElement root;
        try
        {
            using var json = JsonDocument.Parse(content, new JsonDocumentOptions { MaxDepth = 6 });
            root = json.RootElement.Clone();
        }
        catch (JsonException)
        {
            return (null, "its answer was not JSON");
        }
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 1 || !root.TryGetProperty("targets", out var entries))
        {
            return (null, "its answer did not have the form asked for, targets and nothing else" +
                AndroidAnswerFaults.Detail(root.ValueKind != JsonValueKind.Object ? "it was not an object" :
                    "it had the fields " + string.Join(", ", root.EnumerateObject().Select(field => field.Name))));
        }
        if (entries.ValueKind != JsonValueKind.Array)
        {
            return (null, "its targets were not a list");
        }
        if (entries.GetArrayLength() > limit)
        {
            return (null, string.Create(CultureInfo.InvariantCulture,
                $"its answer listed more targets than the {limit} it was asked for at most: it listed {entries.GetArrayLength()}"));
        }
        var result = new List<AndroidVisionProposal>(entries.GetArrayLength());
        var at = 0;
        foreach (var target in entries.EnumerateArray())
        {
            at++;
            if (AndroidAnswerFaults.FieldsFault(target, ["label", "box"]) is { } fields)
            {
                return (null, Entry("a target was not an object with only a label and a box", at, fields));
            }
            var named = target.GetProperty("label");
            if (named.ValueKind != JsonValueKind.String || named.GetString() is not { } label ||
                label.Length is 0 or > LabelLimit || label.Any(char.IsControl) || !label.Any(char.IsLetterOrDigit))
            {
                return (null, Entry($"a target's label was empty, not on one line, or longer than {LabelLimit} characters", at,
                    "label " + (named.ValueKind != JsonValueKind.String ? "was not text" : named.GetString()!.Length > LabelLimit ?
                        string.Create(CultureInfo.InvariantCulture, $"was {named.GetString()!.Length} characters long") :
                        named.GetString()!.Any(char.IsControl) ? "was not on one line" : "had no letters or digits")));
            }
            const string boxRule = "a target's box was not four whole numbers from 0 to 1000, left before right and top before bottom";
            var box = target.GetProperty("box");
            if (box.ValueKind != JsonValueKind.Array || box.GetArrayLength() != 4)
            {
                return (null, Entry(boxRule, at, box.ValueKind != JsonValueKind.Array ? "box was not a list" :
                    string.Create(CultureInfo.InvariantCulture, $"box had {box.GetArrayLength()} numbers")));
            }
            var coords = new int[4];
            for (var i = 0; i < coords.Length; i++)
            {
                if (box[i].ValueKind != JsonValueKind.Number || !box[i].TryGetInt32(out coords[i]) || coords[i] is < 0 or > 1000)
                {
                    return (null, Entry(boxRule, at, "box was " + box.GetRawText()));
                }
            }
            if (coords[0] >= coords[2] || coords[1] >= coords[3])
            {
                return (null, Entry(boxRule, at, "box was " + box.GetRawText()));
            }
            result.Add(new(label, new(coords[0], coords[1], coords[2], coords[3])));
        }
        return (result, null);
    }

    private static string Entry(string rule, int at, string fault) =>
        rule + string.Create(CultureInfo.InvariantCulture, $": entry {at}'s {fault}");
}

/// <summary>The target-proposal question about one screenshot, which is asked again when its answer breaks a rule of its form (L50).</summary>
public sealed record AndroidProposalQuestion : IAndroidCorrectableQuestion<AndroidProposalQuestion>
{
    /// <summary>The last answer to this question and the rule it broke with the exact fault, when it is asked again.</summary>
    public (string Content, string Problem)? Correction { get; init; }

    public AndroidProposalQuestion Corrected(string content, string problem) => this with { Correction = (content, problem) };
}

/// <summary>The model's reply to a target-proposal question: the targets, or why there are none.</summary>
public sealed record AndroidProposalReply(string? Problem) : IAndroidFormedReply<AndroidProposalReply>
{
    public IReadOnlyList<AndroidVisionProposal>? Proposals { get; init; }
    public string? Content { get; init; }
    public bool Malformed { get; init; }

    /// <summary>Whether the answer was longer than the project's answer cap, or stopped short of its end.</summary>
    public bool TooLong { get; init; }

    public AndroidProposalReply WithProblem(string problem) => this with { Problem = problem };

    /// <summary>The reply as one line of JSON.</summary>
    public string ToJson() => JsonSerializer.Serialize(new { problem = Problem, content = Content });
}
