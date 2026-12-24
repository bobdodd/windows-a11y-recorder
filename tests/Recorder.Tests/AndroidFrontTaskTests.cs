using Recorder.Collectors.Android;

namespace Recorder.Tests;

public sealed class AndroidFrontTaskTests
{
    // Shaped as Android 12 and later print "dumpsys activity activities": a task, its history from the top, then the
    // resumed activity of the display.
    private const string InsideTask = """
        ACTIVITY MANAGER ACTIVITIES (dumpsys activity activities)
        Display #0 (activities from top to bottom):
          * Task{4e1c2d0 #23 type=standard A=10234:org.example.app U=0 visible=true mode=fullscreen translucent=false sz=3}
            mLastPausedActivity: ActivityRecord{7a1b2c3 u0 org.example.app/.SignInActivity t23}
            * Hist  #2: ActivityRecord{5f0e9d8 u0 com.example.browser/org.example.browser.CustomTabActivity t23}
              packageName=com.example.browser processName=com.example.browser
            * Hist  #1: ActivityRecord{7a1b2c3 u0 org.example.app/.SignInActivity t23}
              packageName=org.example.app processName=org.example.app
            * Hist  #0: ActivityRecord{9c8d7e6 u0 org.example.app/.MainActivity t23}
              packageName=org.example.app processName=org.example.app
          * Task{1a2b3c4 #1 type=home A=10087:com.example.launcher U=0 visible=false mode=fullscreen sz=1}
            * Hist  #0: ActivityRecord{3d4e5f6 u0 com.example.launcher/.Launcher t1}
          ResumedActivity: ActivityRecord{5f0e9d8 u0 com.example.browser/org.example.browser.CustomTabActivity t23}
        """;

    [Fact]
    public void AnotherAppsActivityOnTopOfTheAppsTaskIsReadAsOpenedInsideTheApp()
    {
        var task = AndroidFrontTask.Parse(InsideTask)!;

        Assert.Equal(23, task.Id);
        Assert.Equal(["com.example.browser", "org.example.app", "org.example.app"], task.Packages);
        Assert.Equal("com.example.browser", task.Top);
        Assert.True(task.OpenedInside("org.example.app"));
        Assert.False(task.OpenedInside("com.example.browser"));
        Assert.False(task.OpenedInside("org.example.other"));
    }

    [Fact]
    public void TheResumedActivitysClassIsReadInFullWhetherAndroidShortensItOrNot()
    {
        // Android prints a class in the app's own package from its dot, and any other in full.
        Assert.Equal("org.example.browser.CustomTabActivity", AndroidFrontTask.Parse(InsideTask)!.TopActivity);
        Assert.Equal("org.example.app.MainActivity", AndroidFrontTask.Parse("""
              * Task{4e1c2d0 #23 type=standard sz=1}
                * Hist  #0: ActivityRecord{9c8d7e6 u0 org.example.app/.MainActivity t23}
              ResumedActivity: ActivityRecord{9c8d7e6 u0 org.example.app/.MainActivity t23}
            """)!.TopActivity);
    }

    [Fact]
    public void AnotherAppInItsOwnTaskIsNotOpenedInsideTheApp()
    {
        var task = AndroidFrontTask.Parse("""
              * Task{2b3c4d5 #40 type=standard A=10111:com.example.browser U=0 visible=true sz=1}
                * Hist  #0: ActivityRecord{1112131 u0 com.example.browser/.BrowserActivity t40}
              * Task{4e1c2d0 #23 type=standard A=10234:org.example.app U=0 visible=false sz=1}
                * Hist  #0: ActivityRecord{9c8d7e6 u0 org.example.app/.MainActivity t23}
              ResumedActivity: ActivityRecord{1112131 u0 com.example.browser/.BrowserActivity t40}
            """)!;

        Assert.Equal(40, task.Id);
        Assert.Equal(["com.example.browser"], task.Packages);
        Assert.False(task.OpenedInside("org.example.app"));
    }

    [Fact]
    public void TheOlderFormatWithMResumedActivityAndHistoryLinesWithoutAStarIsRead()
    {
        var task = AndroidFrontTask.Parse("""
              Stack #5: type=standard mode=fullscreen
                Task id #23
                  Hist #1: ActivityRecord{5f0e9d8 u0 com.example.browser/org.example.browser.CustomTabActivity t23}
                  Hist #0: ActivityRecord{9c8d7e6 u0 org.example.app/.MainActivity t23}
                mResumedActivity: ActivityRecord{5f0e9d8 u0 com.example.browser/org.example.browser.CustomTabActivity t23}
            """)!;

        Assert.Equal(23, task.Id);
        Assert.True(task.OpenedInside("org.example.app"));
    }

    [Fact]
    public void AFinishingActivityIsLeftOutAndAnActivityListedTwiceIsCountedOnce()
    {
        var task = AndroidFrontTask.Parse("""
              * Task{4e1c2d0 #23 type=standard sz=3}
                * Hist  #2: ActivityRecord{abcdef0 u0 com.example.browser/.Tab t23 f}}
                * Hist  #1: ActivityRecord{9c8d7e6 u0 org.example.app/.MainActivity t23}
                * Hist  #1: ActivityRecord{9c8d7e6 u0 org.example.app/.MainActivity t23}
              ResumedActivity: ActivityRecord{9c8d7e6 u0 org.example.app/.MainActivity t23}
            """)!;

        Assert.Equal(["org.example.app"], task.Packages);
        Assert.False(task.OpenedInside("org.example.app"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Permission Denial: can't dump ActivityManager from pid=1, uid=2000")]
    // A resumed activity whose task has no history line.
    [InlineData("  ResumedActivity: ActivityRecord{5f0e9d8 u0 com.example.browser/.Tab t23}\n" +
        "    * Hist  #0: ActivityRecord{9c8d7e6 u0 org.example.app/.MainActivity t24}")]
    // A history whose top is not the resumed activity's package is not read as the task in front.
    [InlineData("    * Hist  #1: ActivityRecord{9c8d7e6 u0 org.example.app/.MainActivity t23}\n" +
        "  ResumedActivity: ActivityRecord{5f0e9d8 u0 com.example.browser/.Tab t23}")]
    // History lines without a resumed activity.
    [InlineData("    * Hist  #0: ActivityRecord{9c8d7e6 u0 org.example.app/.MainActivity t23}")]
    public void NothingIsAssumedWhenTheTaskInFrontIsNotPrinted(string text) =>
        Assert.Null(AndroidFrontTask.Parse(text));

    [Fact]
    public void WindowsLineEndingsAreRead()
    {
        var task = AndroidFrontTask.Parse(InsideTask.Replace("\n", "\r\n", StringComparison.Ordinal))!;

        Assert.True(task.OpenedInside("org.example.app"));
    }
}
