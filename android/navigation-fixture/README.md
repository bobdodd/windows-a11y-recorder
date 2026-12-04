# Android navigation fixture

A small installable **Navigation Fixture** app for testing what screen investigation does when a tap takes the phone away from the screen under test. Its first screen has controls that open Android Settings in its own task, with and without an Android click, a control that stays on the screen, and a control that opens a second screen of the app. The screens after the first give app exploration a small, known navigation graph: a list whose items open one screen, a dialog, a cycle, a screen that catches Back, panels drawn inside a screen's own window, and two tabs. It contains synthetic data only and is separate from the other fixture apps, so their committed test inputs are unchanged.

## Build

From a Windows checkout, build it with the existing pinned Android toolchain:

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
& "$env:USERPROFILE\windows-a11y-recorder\scripts\Build-CompanionApp.ps1" -App navigation-fixture
```

The output is `artifacts\navigation-fixture-app\output\a11yrecorder-navigation-fixture.apk`, signed with its own key in `%LOCALAPPDATA%\Windows A11y Recorder Build\navigation-fixture-signing`. The app requests no permissions and makes no network requests.

## First screen

One native Views screen, portrait only, with no scrolling and no motion. From top to bottom:

| Case | Control | How it is built |
| --- | --- | --- |
| | **Navigation fixture** heading, then status text | The status text is not exposed. Only Count taps writes to it. |
| 1 | **Open Android settings**, a button | A `Button` whose click handler opens Android Settings with `Settings.ACTION_SETTINGS` in its own task. Android reports a click, then another app comes to the front. |
| 2 | **Date and time**, a full-width blue bar | A custom view that opens Android's date and time settings with `Settings.ACTION_DATE_SETTINGS` in their own task, through `onTouchEvent` only. It is not clickable or focusable, has no label and never calls `performClick`, so Android reports no click. |
| 3 | **Count taps**, a button | A `Button` that stays on this screen and writes the number of taps to the status text. |
| 4 | **Open next screen**, a button | A `Button` that opens a second screen of this app, **Next screen**, in the app's own task. That screen has a **Return to start** button that closes it, so Back is never needed. Its other controls are described under [Screens after the first](#screens-after-the-first). |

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

## Screens after the first

Every screen after the first is a native Views screen in the app's own task, portrait only, with a heading, a short note and full-width buttons. None needs Back to leave it.

| Screen | Controls, top to bottom | What each does |
| --- | --- | --- |
| **Next screen** | Return to start; Open list; Show dialog; Open caught Back screen; Open overlays screen; Open tabs screen | Return to start closes the screen. Open list opens **List**. Show dialog shows **Fixture dialog**. Open caught Back screen opens **Caught Back**. Open overlays screen opens **Overlays**. Open tabs screen opens **Tabs**. |
| **List** | A `ListView` of Item 1, Item 2 and Item 3 | Each item opens the item screen with its own number. |
| **Item 1**, **Item 2** or **Item 3** | Return to list; Open next screen again | Return to list closes the screen. Open next screen again goes back to the existing **Next screen** and closes the screens above it, a cycle. |
| **Fixture dialog** | OK; Cancel | A dialog of this app over **Next screen**. Back, OK or Cancel closes it. |
| **Caught Back** | Return to next screen | Return to next screen closes the screen. Back does not: it shows a **Leave this screen?** dialog with Stay, which closes the dialog, and Leave, which closes the screen. |
| **Overlays** | Show reachable panel; Show modal panel; Show bottom sheet; Count taps, then the status line | Each Show button opens a panel drawn inside this screen's own window, over a layer that darkens the whole window. Count taps counts in the status line. Back closes an open panel, or the screen when none is open. |
| **Reachable panel** | Close panel | The fault: the screen behind stays in the tree and in the keyboard order, and the layer lets taps through to it. The panel has no pane title and takes no focus. Close panel or Back closes it. |
| **Modal panel** | Close panel | Done correctly: while it is open the screen behind is hidden from accessibility services (`importantForAccessibility` no-hide-descendants) and from the keyboard (descendant focus blocked). It has the pane title Modal panel, TalkBack's focus moves to its heading and input focus to Close panel, and a tap on the darkened layer outside it closes it. Close panel or Back closes it, and the focus goes back to Show modal panel. |
| **Bottom sheet** | Small; Large; Close sheet | A sheet along the bottom with the heading Choose a size, done as the modal panel is, with the pane title Bottom sheet. Its node is dismissable and has the Dismiss action, which closes it. Small and Large write the size to the status line and close it. |
| **Tabs** | Summary and Details tabs, then the tab's content | A bar of two tabs that stays in place. Each tab reports the class name `android.app.ActionBar$Tab`, its place in a one-row collection and its selected state, as the platform's tab bars do, and the selected one is bold on a blue background. Summary shows a line and Count visits; Details shows a line, Show tip and Show second tip, each a toast. Summary is selected when the screen opens. Back closes the screen from either tab. |

## Expected navigation graph

**Explore app** in the live preview should find these nodes and edges from the first screen as home, read from the recorder's screen-matching rule (window kind, type and title plus the shape of the Android tree). Node numbers follow the order found, so they can differ.

- **Home**: Open Android settings and Date and time each lead to one other-app node for Android Settings, which is never explored. Count taps stays on home. Open next screen leads to **Next screen**.
- **Next screen**: Return to start leads to home. Open list, Show dialog, Open caught Back screen, Open overlays screen and Open tabs screen lead to **List**, **Fixture dialog**, **Caught Back**, **Overlays** and **Tabs**. Back leads to home, as expected.
- **List**: all three items lead to one **Item** node, because the item screens differ only in their words. Back leads to **Next screen**.
- **Item**: Return to list and Back lead to **List**. Open next screen again leads to **Next screen**, a cycle.
- **Fixture dialog**: a dialog node, because it is over **Next screen** and narrower than the display. OK, Cancel and Back lead to **Next screen**.
- **Caught Back**: Return to next screen leads to **Next screen**. Back leads to a **Leave this screen?** dialog node, not to **Next screen** as expected, so the report lists it as a Back that arrived elsewhere. That Back is how the dialog was found, and the dialog is investigated where it is, without the tester.
- **Leave this screen?**: Stay leads to **Caught Back** and Leave to **Next screen**.
- **Overlays**: Show reachable panel, Show modal panel and Show bottom sheet lead to **Reachable panel**, **Modal panel** and **Bottom sheet**, each an overlay under **Overlays**, named "Overlay N" in the report. Count taps stays on it. Back leads to **Next screen**, as expected.
- **Reachable panel**, **Modal panel** and **Bottom sheet**: each control and Back lead to **Overlays**. On **Reachable panel** the controls of **Overlays** stay in the tree behind it, so its passes can reach them; they are not tapped there, because their taps are tested on **Overlays**. A tap outside the panel, at a point clear of the controls behind it, leaves **Reachable panel** open, because its layer takes no taps, and closes **Modal panel** and **Bottom sheet** onto **Overlays**.
- **Tabs**: the Details tab leads to the Details tab, a tab beside **Tabs**, and tapping Summary leads back. Count visits, Show tip and Show second tip stay. Back leads to **Next screen** from **Tabs**.

The panels and the Details tab are drawn inside the window of the screen they open on. That is 11 screens, three of them overlays and one a tab, and 2 dialogs inside the app, plus the other-app node. Every node but **Leave this screen?** is first reached by a direct tap; that dialog is reached only by Back.

The run at cdb5136 showed the recorder before stage 2 recording these in-window changes as staying on the screen, because it checked only the window and the app: testing of **Reachable panel** stopped at the picture check, and after the Details tab the tester was asked for home. The README's earlier expectation, that each would be a screen of its own, was wrong for that reason. With stage 2 as built (**inference** from the plan and the code):

- **The panels are overlays.** Each is listed under **Overlays** in the report's Screen hierarchy. Only **Reachable panel** is expected under "Reached behind the panel", with a review item because its background is darkened. **Modal panel** has a pane title and **Bottom sheet** a pane title and a node that can be dismissed; both hide the screen behind, so no stop is expected behind them.
- **The Details tab is a tab beside Tabs.** The walk returns from it by tapping Summary, not by Back, so the tester is not asked for home because of it.

The run at 6adbd9b found **Reachable panel** and **Modal panel** as overlays, but stopped after 12 investigations that counted return visits, so **Tabs** and **Bottom sheet** were not investigated. It also matched **Modal panel** to the overlay of **Reachable panel**, because their layouts are the same; did not call the background of **Reachable panel** darkened, because the status bar and navigation bar, which a layer in the app's window does not darken, were measured; and listed Close panel for review, because its tap removed it before Android sent a click. All four are fixed. A rerun should investigate all three panels as separate overlays and **Tabs** with its Details tab, show **Reachable panel**'s background as darkened, credit each Close panel as "Closed its panel", and list the targets of **Overlays** seen through a panel under "Reached behind the panel" rather than as needing review. There is no limit on the number of screens or visits, and Stop exploration gives a report marked as stopped manually.

## Expected exploration walk

First run on a phone at 9f317b9: steps 1 to 3 went as below, and the tester was asked for home after the caught Back. Two early stops on Tab 1 then left **List** and **Fixture dialog** partly investigated, so **Item** was never found. On **List**, Android's list sent a scroll event with no scroll distance when Tab focused it. On **Fixture dialog**, the button bar was shaded for input focus in the starting picture, and the shading went when Tab moved focus to Cancel. Both are fixed; a rerun should follow every step. Start Explore app on the fixture's first screen. A run started on **Next screen** takes it as home, and Back on the first screen then closes the fixture; the recorder opens it again from its launcher entry once and, as the first screen is not home, asks the tester for **Next screen**. A later run on the first screen walked steps 1 and 2, then stopped twice on a still screen after a window slid into place: the phone only repeated its last picture, and no new picture followed the window's last move. That is fixed. The next run, at 68c7cf9, walked every step below. In its report, Cancel and OK on **Fixture dialog** showed no Android click: closing the dialog removed its window before Android could read the clicked node. On **List**, Tab reached no item: the list keeps input focus and Tab moves its selection. Both are fixed, and a rerun should credit those taps and the three items. The run at 91220a9 credited both dialog taps and Items 2 and 3, but not Item 1, whose selection event came just after the tree read for the list's focus, and OK was not reached by swipe because the swipe pass started on it as the last stop. Both are fixed. The run at aad0468 reached every item by every method and gave Date and time its expected result; only Return to list on **Item** was not credited, because Android read its click's source while the screen slid away, with bounds below the display. That is fixed. The run at 8524a53 gave every node the result set out below: every target passed every method except Date and time, the tester was asked for home once after the caught Back, and **Leave this screen?** was left not investigated. The run at 226348b made the modal panel and the bottom sheet overlays and showed three faults, now fixed: Tab stopped on both because Android reported the card's focus change as a window state change from its pane, Explore by Touch skipped every point over the unnamed darkening layer, which looked like the window's own containers, and **Leave this screen?** was not investigated, because a Back that opens a screen was not a way to reach it. The run at eb1a9c9 investigated every screen and dialog without the tester and showed two faults, now fixed: Date and time was skipped as covered by motion, because the slide back from Settings was counted while the phone only repeated its still picture, and Close panel on **Reachable panel** and **Modal panel** was not credited, because text of **Overlays** whose middle lies under the panel stayed after it closed. The run at adb5190 gave Date and time its expected result and credited every panel's Close control, and showed two faults, now fixed: the tap outside **Bottom sheet** landed on the app bar, which is drawn above the darkening layer, so the sheet stayed open, and the dimmed background the model proposed on **Bottom sheet** was listed as on **Overlays** and not tapped. The run at 5c36cdf held both fixes and listed Open tabs screen on **Next screen** as reached by swipe only while not shown: the one tree read after its focus event reported the whole window's content below the screen, though the event had it on screen. That is fixed. Its report also said every screen had repeated visual motion over 1 to 5% of the window: that was TalkBack's speech output box at the bottom of the screen, which changes just after each line TalkBack speaks. Such changes are now reported apart, as in step with TalkBack's speech, and should no longer be called video or animation. The run at a3e6158 reported them apart on three screens, but the motion notice stayed on ten: on this phone the box sits over the navigation bar, which the check already leaves out, and most of the flagged changes were the app's responses to the recorder's own taps and focus moves, such as press feedback, selection highlights, the darkening layer fading and screens sliding. Changes that come each time within 1 s after the recorder's input and stop within 1 s are now reported apart as responses to input, so a rerun should report such changes in that note, not as video or animation. With the first screen as home, the walk should go:

1. **Home** gets every pass. Both Settings controls reopen the app from its launcher entry, Count taps stays, and Open next screen adds **Next screen**, which Back returns from.
2. **Next screen** gets every pass. Return to start goes to home, which is on the way there, so the taps after it wait for a later visit.
3. The recorder taps Open next screen and sends the remaining taps, touch only. Open list and Show dialog add **List** and **Fixture dialog**, each left with Back. Open caught Back screen adds **Caught Back**, but its Back arrives at **Leave this screen?**, which is investigated there and then, with no request to the tester. Stay and Leave are tapped; Back on **Caught Back** is not sent again to go back to **Next screen**. Open overlays screen and Open tabs screen add **Overlays** and **Tabs**, each left with Back.
4. **List**, **Item**, **Fixture dialog**, **Caught Back**, **Overlays**, its three panels, **Tabs** and its Details tab are investigated, nearest first. Each panel is opened from **Overlays** and left with Back; after a panel's investigation one tap is tried outside it, and when a control inside closed the panel first, the walk opens it again for that tap. The Details tab is left by tapping Summary. A control that goes to a screen on the way, such as Return to list or OK, leaves the rest for a short touch-only visit.
5. The run ends with every app screen and dialog investigated, **Leave this screen?** among them, where the Back on **Caught Back** opened it.

The order in step 4 can differ with the model's proposal order. The report's App navigation section should match the graph above.
