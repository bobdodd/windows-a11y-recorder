using Recorder.Collectors.Android;

namespace Recorder.Tests;

/// <summary>
/// Whether moving content stopped is told from the time it was watched after its last change. Time when a tap was taken
/// as leaving the screen under test, and watching was paused, is not watched time. The times here are synthetic.
/// </summary>
public sealed class AndroidQuietWatchStoppedTests
{
    private const long Second = 1_000_000_000;

    [Fact]
    public void ContentWatchedQuietForLongEnoughAfterATapStoppedChangingAfterIt()
    {
        var sentence = AndroidQuietWatch.StoppedSentence([10 * Second, 14 * Second], 4, 40 * Second,
            [(15 * Second, "\"Pause\"", 150, 420)], []);
        Assert.Equal("It stopped changing after the direct tap at (150, 420) on \"Pause\", and had not changed again 26 s later " +
            "when testing ended (timing, not proof that the tap stopped it).", sentence);
    }

    [Fact]
    public void ContentNotWatchedAfterATapTakenAsLeavingTheScreenIsNotSaidToHaveStopped()
    {
        // Changing every 4 s; a tap 2 s after the last change was taken as leaving the screen, and the return was not
        // confirmed, so watching never started again.
        var sentence = AndroidQuietWatch.StoppedSentence([10 * Second, 14 * Second], 4, 80 * Second,
            [(16 * Second, "\"Show notice\"", 540, 690)], [(16 * Second, null)]);
        Assert.Equal("Its changes were not watched after the direct tap at (540, 690) on \"Show notice\", which was taken as " +
            "leaving the screen under test, because watching did not start again before testing ended, so whether it stopped " +
            "changing is unknown (observation of the recorder's watch, not of the content).", sentence);
        Assert.DoesNotContain("stopped changing after", sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void TimeAwayFromTheScreenIsNotCountedAsQuiet()
    {
        // 6 s of watching after the last change, then 30 s away and back: not long enough to say it stopped.
        Assert.Null(AndroidQuietWatch.StoppedSentence([10 * Second, 14 * Second], 4, 50 * Second,
            [(16 * Second, "\"Open\"", 100, 200)], [(20 * Second, 50 * Second)]));
        // Watched long enough besides the time away: the sentence counts only the watched time.
        var sentence = AndroidQuietWatch.StoppedSentence([10 * Second, 14 * Second], 4, 74 * Second,
            [(16 * Second, "\"Open\"", 100, 200)], [(20 * Second, 50 * Second)]);
        Assert.Equal("It stopped changing after the direct tap at (100, 200) on \"Open\", and had not changed again in 30 s of " +
            "watching when testing ended; the 30 s while the phone was away from the screen under test after a tap were not " +
            "watched and are not counted (timing, not proof that the tap stopped it).", sentence);
    }
}
