# Android navigation fixture

A small installable **Navigation Fixture** app for testing what screen investigation does when a tap takes the phone away from the screen under test. Its one screen has controls that open Android Settings in its own task, with and without an Android click, a control that stays on the screen, and a control that opens a second screen of the app. It contains synthetic data only and is separate from the other fixture apps, so their committed test inputs are unchanged.

## Build

From a Windows checkout, build it with the existing pinned Android toolchain:

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
& "$env:USERPROFILE\windows-a11y-recorder\scripts\Build-CompanionApp.ps1" -App navigation-fixture
```

The output is `artifacts\navigation-fixture-app\output\a11yrecorder-navigation-fixture.apk`, signed with its own key in `%LOCALAPPDATA%\Windows A11y Recorder Build\navigation-fixture-signing`. The app requests no permissions and makes no network requests.

## Screen

One native Views screen, portrait only, with no scrolling and no motion. From top to bottom:

| Case | Control | How it is built |
| --- | --- | --- |
| | **Navigation fixture** heading, then status text | The status text is not exposed. Only Count taps writes to it. |
| 1 | **Open Android settings**, a button | A `Button` whose click handler opens Android Settings with `Settings.ACTION_SETTINGS` in its own task. Android reports a click, then another app comes to the front. |
| 2 | **Date and time**, a full-width blue bar | A custom view that opens Android's date and time settings with `Settings.ACTION_DATE_SETTINGS` in their own task, through `onTouchEvent` only. It is not clickable or focusable, has no label and never calls `performClick`, so Android reports no click. |
| 3 | **Count taps**, a button | A `Button` that stays on this screen and writes the number of taps to the status text. |
| 4 | **Open next screen**, a button | A `Button` that opens a second screen of this app, **Next screen**, in the app's own task. That screen has a **Return to start** button that closes it, so Back is never needed. |

## Expected results

These are what the recorder's rules should produce on this screen, read from its matching, outcome and return code. They are not yet confirmed on a phone. A row assumes the vision model proposes the control with a box close to its visible bounds. Direct taps run from the top of the screen down, after the TalkBack and Tab passes, which never activate anything.

| Control | Android tree match | TalkBack swipe | Explore by Touch | Keyboard Tab | Direct touch |
| --- | --- | --- | --- | --- | --- |
| Open Android settings | Matched | Reached | Reached | Reached | Click |
| Date and time | Matched, by position, to its unlabelled view | Not reached | Not reached | Not reached | Opened another screen or app |
| Count taps | Matched | Reached | Reached | Reached | Click |
| Open next screen | Matched | Reached | Reached | Reached | Click |

What happens on each tap:

1. **Open Android settings.** Android reports a click on the button, then Android Settings comes to the front. The target's direct-touch evidence says another app came to the front. The recorder opens the fixture again from its launcher entry, Android reports that it brought the existing task to the front, the starting screen is confirmed, and testing continues. The outcome stays Click, because the click was matched.
2. **Date and time.** Android reports no click, and Android Settings comes to the front again. The outcome is **Opened another screen or app**, with the reason that another app came to the front. It is listed under direct touch in Needs manual review and not in the **Looks like a control, but isn't** group. The fixture is opened again and testing continues.
3. **Count taps.** Android reports a click on the button and the status text changes. This shows testing continued after both returns.
4. **Open next screen.** Android reports a click, then the second screen of the fixture comes to the front. Opening the fixture again shows that second screen, because it is on top of the fixture's own task, so the app comes back in a different window. The run stops with a status that says the starting screen was not confirmed, the app came back in a different window, and the last action before the stop was opening the app again. The phone is left on **Next screen**; tap **Return to start** to close it.

The direct-touch line should say that 3 taps left the screen, that the starting screen was confirmed after the first 2 and not after the last, and that testing stopped. The touch details for Open next screen should say the starting screen was not confirmed after that tap. The recording markers should show each step, and they should not name Android Settings.

## What it tests

- **A tap that opens another app is a result, not a stop.** Taps 1 and 2 bring Android Settings to the front. The run continues after each.
- **A navigation without a click is not no response.** Date and time gives no Android click, so the change of app is the only result, and the report says so.
- **The app is opened again without Back.** Back can end an app, so the recorder opens the fixture from its launcher entry, the way the apps display does, and never force-stops it.
- **Testing continues only on the same screen.** Count taps is tapped after both returns, so its click shows the run went on.
- **A second screen inside the app stops the run.** Open next screen leaves a second screen on top of the fixture's task, so opening the app again cannot show the starting screen, and the run stops and says why.
