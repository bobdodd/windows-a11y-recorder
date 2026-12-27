using System.Collections;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// The steps of one mapping, move back or scroll, with the decision every input among them is sent under: what the
/// explorer is doing, what for and the rule that placed the inputs, stated where the work begins, and, for a put-back, the
/// layout the content is put back to and how far it is from it. Each input is recorded with its decision, and each step
/// listed after one writes what came of it.
/// </summary>
internal sealed class AndroidMapSteps : IReadOnlyList<AndroidMapStep>
{
    private readonly List<AndroidMapStep> _steps = [];
    private readonly Action<AndroidInputDecision, string> _judge;
    private AndroidInputDecision? _pending;
    private int? _closest;

    public AndroidMapSteps(string activity, string? purpose, string rule, Action<AndroidInputDecision, string> judge) =>
        (Activity, Purpose, Rule, _judge) = (activity, purpose, rule, judge);

    public string Activity { get; }

    public string? Purpose { get; }

    public string Rule { get; }

    /// <summary>For a put-back, the layout the content is put back to, in words; null otherwise.</summary>
    public string? Reference { get; init; }

    /// <summary>For a put-back, how many pixels the items first seen are now from where they were, or null when not measurable.</summary>
    public Func<int?>? Distance { get; init; }

    public int Count => _steps.Count;

    public AndroidMapStep this[int index]
    {
        get => _steps[index];
        set => _steps[index] = value;
    }

    /// <summary>The decision for the next input, aimed at <paramref name="planned"/>; the step listed next is its outcome.</summary>
    public AndroidInputDecision Next(AndroidPlannedTarget planned) => Next(planned, null);

    /// <summary>
    /// The decision for the next input, as <see cref="Next(AndroidPlannedTarget)"/>, or <paramref name="own"/> where the
    /// input is sent for other work inside these steps, as a scroll action that puts back a value a step changed.
    /// </summary>
    public AndroidInputDecision Next(AndroidPlannedTarget planned, AndroidInputDecision? own) => Next(planned, own, null);

    /// <summary>
    /// The decision for the next input, as <see cref="Next(AndroidPlannedTarget, AndroidInputDecision?)"/>, with the model
    /// reading the input's placing used, in words and as read on its place, for a drag whose start was checked against it.
    /// </summary>
    public AndroidInputDecision Next(AndroidPlannedTarget planned, AndroidInputDecision? own,
        (string Words, AndroidPlaceReading Reading, string? Place)? used)
    {
        if (own is not null)
        {
            _pending = own;
            return own;
        }
        PutBackLayouts? layouts = null;
        if (Reference is { } reference)
        {
            if (Distance?.Invoke() is { } now)
            {
                _closest = Math.Min(_closest ?? int.MaxValue, Math.Abs(now));
            }
            layouts = new(reference, _closest is { } closest ?
                $"the items first seen {Pixels(closest)} from where they were, the closest so far (observation from the trees)" :
                "not measured: no tree so far had the items first seen in view to measure by");
        }
        _pending = new AndroidInputDecision(Activity, Purpose, Rule, planned)
        {
            PutBack = layouts is { } both ? new AndroidExplorerPutBack(both.Reference, both.Closest) : null,
            Reading = used?.Words,
            ReadWith = used is ({ } _, { } reading, var place) ? (reading, place) : null
        };
        return _pending;
    }

    /// <summary>Lists a step, and writes it as what came of the input sent before it.</summary>
    public void Add(AndroidMapStep step)
    {
        _steps.Add(step);
        if (_pending is not { } decision)
        {
            return;
        }
        _pending = null;
        var seen = AndroidScreenMap.Seen(step);
        var words = seen.Length > 0 ? seen : $"Not sent: the phone app answered {step.Answer}.";
        if (Reference is not null && step.Outcome != AndroidScrollOutcome.Stopped)
        {
            words += Distance?.Invoke() is { } now ?
                $" The items first seen were then {Pixels(Math.Abs(now))} from where they were (observation from the trees)." :
                " How far the items first seen then were from where they were was not measured: they were not in view.";
        }
        _judge(decision, words);
    }

    private static string Pixels(int count) => count == 1 ? "1 pixel" : $"{count} pixels";

    private readonly record struct PutBackLayouts(string Reference, string Closest);

    public IEnumerator<AndroidMapStep> GetEnumerator() => _steps.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
