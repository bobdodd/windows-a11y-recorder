using System.Globalization;

namespace Recorder.Collectors.Android;

/// <summary>
/// What a setup drag must allow for so that Android takes it as a drag, not a touch and hold or a system gesture
/// (stage 3a, change 2 of docs/architecture/android-screen-understanding-plan.md): the phone's touch and hold delay and
/// its display density, read once from the phone, with Android's defaults where they cannot be read.
/// </summary>
/// <param name="LongPress">The touch and hold delay in milliseconds.</param>
/// <param name="LongPressFrom">Where it came from, in words.</param>
/// <param name="Dpi">The display density in dots per inch.</param>
/// <param name="DpiFrom">Where it came from, in words.</param>
internal sealed record AndroidTouchTiming(int LongPress, string LongPressFrom, int Dpi, string DpiFrom)
{
    /// <summary>Android's own touch and hold delay when the phone's setting is not set: ViewConfiguration.DEFAULT_LONG_PRESS_TIMEOUT.</summary>
    internal const int DefaultLongPress = 400;

    /// <summary>
    /// The density taken when the phone's cannot be read: 640 dpi, the highest of Android's usual density buckets, so the
    /// touch slop and the edges kept clear are taken as large as on any common phone.
    /// </summary>
    internal const int AssumedDpi = 640;

    /// <summary>How far a finger moves before Android takes a touch as a drag: ViewConfiguration.TOUCH_SLOP, 8 dp.</summary>
    private const int SlopDp = 8;

    /// <summary>
    /// How far from the left and right edges of the screen a drag stays: Android's back gesture area is 30 dp by
    /// default and the tester can widen it to 1.66 times that, so 50 dp keeps clear of it at its widest.
    /// </summary>
    private const int SideDp = 50;

    /// <summary>How far from the top and bottom edges a drag stays: Android's navigation bar height, 48 dp, where a swipe opens the notifications or goes home.</summary>
    private const int EndDp = 48;

    internal static AndroidTouchTiming Default { get; } = new(DefaultLongPress,
        $"Android's default of {DefaultLongPress} ms, as the phone's touch and hold delay was not read", AssumedDpi,
        $"{AssumedDpi} dpi taken, as the phone's density was not read");

    /// <summary>The touch slop in screen pixels.</summary>
    internal int Slop => (int)Math.Ceiling(SlopDp * Dpi / 160.0);

    /// <summary>
    /// The shortest drag sent: twice the touch slop. A drag shorter than the slop never becomes a drag, and a finger
    /// that then holds still for the touch and hold delay is a touch and hold.
    /// </summary>
    internal int Shortest => 2 * Slop;

    /// <summary>How far from the left and right edges of the screen a drag's points stay, in screen pixels.</summary>
    internal int Side => (int)Math.Ceiling(SideDp * Dpi / 160.0);

    /// <summary>How far from the top and bottom edges of the screen a drag's points stay, in screen pixels.</summary>
    internal int End => (int)Math.Ceiling(EndDp * Dpi / 160.0);

    /// <summary>
    /// The drag's length of time, no longer than lets the finger pass the touch slop within a quarter of the touch and
    /// hold delay, as the drag moves the finger at an even speed: a slow drag that is still inside the slop when the delay
    /// ends is a touch and hold, as on a dropdown that then opens its list.
    /// </summary>
    internal TimeSpan Safe(TimeSpan planned, int distance)
    {
        var longest = Math.Abs(distance) * (double)LongPress / (4.0 * Slop);
        return planned.TotalMilliseconds <= longest ? planned : TimeSpan.FromMilliseconds(Math.Max(1, Math.Floor(longest)));
    }

    /// <summary>The timing in words, for the report.</summary>
    internal string Words => $"Setup drags were timed to pass Android's touch slop of {Slop} pixels (8 dp at {Dpi} dpi, {DpiFrom}) within " +
        $"a quarter of the touch and hold delay of {LongPress} ms ({LongPressFrom}), were never shorter than twice the slop, and kept " +
        $"{Side} pixels from the sides and {End} pixels from the top and bottom of the screen, clear of Android's system gestures " +
        "(observation from the phone's settings, or Android's defaults as said).";

    /// <summary>Reads the touch and hold delay and the density from the phone, falling back to Android's defaults for each.</summary>
    internal static async Task<AndroidTouchTiming> ReadAsync(IAdb adb, string serial, CancellationToken token)
    {
        try
        {
            var result = await adb.RunAsync(["-s", serial, "shell", "echo @press; settings get secure long_press_timeout; echo @density; wm density"],
                TimeSpan.FromSeconds(4), token).ConfigureAwait(false);
            return result.ExitCode == 0 ? Parse(result.Output) : Default;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            return Default;
        }
    }

    /// <summary>
    /// What the phone printed for <see cref="ReadAsync"/>: the touch and hold delay after "@press", "null" when not set,
    /// and <c>wm density</c>'s lines after "@density", where an override density is the one in use.
    /// </summary>
    internal static AndroidTouchTiming Parse(string output)
    {
        var lines = output.Split('\n', StringSplitOptions.TrimEntries);
        var press = Array.IndexOf(lines, "@press");
        var density = Array.IndexOf(lines, "@density");
        var timing = Default;
        if (press >= 0 && press + 1 < lines.Length && int.TryParse(lines[press + 1], NumberStyles.Integer, CultureInfo.InvariantCulture,
            out var delay) && delay > 0)
        {
            timing = timing with { LongPress = delay, LongPressFrom = "the phone's touch and hold delay setting" };
        }
        else if (press >= 0 && press + 1 < lines.Length && lines[press + 1] == "null")
        {
            timing = timing with { LongPressFrom = $"Android's default of {DefaultLongPress} ms, as the phone's setting is not set" };
        }
        if (density >= 0)
        {
            int? Number(string label) => lines.Skip(density + 1).FirstOrDefault(line => line.StartsWith(label, StringComparison.Ordinal)) is { } line &&
                int.TryParse(line[label.Length..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0 ? value : null;
            if (Number("Override density:") is { } forced)
            {
                timing = timing with { Dpi = forced, DpiFrom = "the phone's display size setting" };
            }
            else if (Number("Physical density:") is { } physical)
            {
                timing = timing with { Dpi = physical, DpiFrom = "the phone's own density" };
            }
        }
        return timing;
    }
}
