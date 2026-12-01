# Android dynamic fixture

A small installable **Dynamic Fixture** app for the quiet watch of stage 1 in [Live Android investigation: complete screens and screen understanding](../../docs/architecture/android-screen-understanding-plan.md). Its one screen changes without input in known ways: a status line that is announced, one that is not, a carousel that moves on by itself, and a dialog that appears by itself after a delay. Two buttons give responses that do come from input, so the report can tell the two apart. It contains synthetic data only and is separate from the other fixture apps, so their committed test inputs and expected results are unchanged.

## Build

From a Windows checkout, build it with the existing pinned Android toolchain:

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
& "$env:USERPROFILE\windows-a11y-recorder\scripts\Build-CompanionApp.ps1" -App dynamic-fixture
```

The output is `artifacts\dynamic-fixture-app\output\a11yrecorder-dynamic-fixture.apk` in the checkout, signed with its own key in `%LOCALAPPDATA%\Windows A11y Recorder Build\dynamic-fixture-signing`. The app requests no permissions and makes no network requests.

## Screen

One native Views screen, portrait only, with no scrolling. The timers run only while the screen is in front, and each period is shorter than the 5 second quiet watch, so every status line and the carousel change at least once during it. From top to bottom:

| Item | What it is | How it changes |
| --- | --- | --- |
| **Dynamic fixture** | Heading | Never. |
| **Download progress: N%** | Text in a polite live region | Goes up by 10% every 4 seconds, from 0% to 100% and round again. Android sends each change to TalkBack as a live region change, so TalkBack announces it. |
| **New messages: N** | Text with no live region | Goes up by one every 3 seconds. Nothing announces it. |
| **Show notice** | Button | Each tap shows the toast "Notice shown". The toast is its only response. |
| **Slide N of 3** | A coloured card with white text, not a control | Moves to the next of Morning offers, Weekend events and New arrivals, changing colour, every 4 seconds. The interval is Android's recommended accessibility timeout for a 4 second base, so it is longer if the phone's "Time to take action" setting is longer. |
| **Pause slides** | Button | Stops the carousel and becomes **Play slides**; a second tap starts it again. |
| **Session ending** | Dialog with a **Continue** button | Appears by itself once per opening of the screen, 25 seconds after the screen first came to the front, counting only time in front. Continue, Back or a tap outside it closes it, and it does not come back until the app is opened again. |

## Expected results

### With the quiet watch (stage 1, built)

These are what stage 1 of the plan should produce. They are read from the plan, the fixture's code and the stage 1 unit tests, not from a phone run with the stage 1 build, which the owner chooses.

| Item | Quiet watch, 5 seconds | During testing |
| --- | --- | --- |
| Download progress | Changed by itself once or twice. Declared a live region; TalkBack spoke the new text (observation from its log). | Each later change is reported as changing by itself and is never credited to an input. |
| New messages | Changed by itself once or twice. No live region, and TalkBack did not speak it. Listed for review as a change without input that was not announced. | As for Download progress. |
| Slide card | Changed by itself once or twice, about every 4 seconds, with its moving region. A pause control is proposed by the model and matched to Pause slides, marked as inference. | Its changes are not credited to taps. If the model proposes the card as a control, a tap on it gives no response of its own, so it may appear in the **Looks like a control, but isn't** group. |
| Show notice | Did not change. | Its tap is credited: an Android click on the button, and the toast arriving after it. |
| Pause slides | Did not change. | Its tap is credited: an Android click, the button's new text, and the carousel no longer changing. |
| Session ending | Not yet shown, because 25 seconds have not passed. | Appears without input about 25 seconds after arrival, during testing. It becomes its own node, "appeared without input", with its time since arrival and since the last input. The pass in progress ends and says it was interrupted. The dialog is investigated where it is; its Continue is the way back to the screen. The screen is then investigated again from the start, once, with the model's first proposals; the dialog does not come back, because it appears once per opening. |

The run is expected to finish on the screen with every control tested. The only items for review are the unannounced New messages line, any proposed look-alike card, and the Session ending dialog as a change without input.

The button was first labelled Show message. "Message" is one of the words that mark a consequential action (`SensitiveAction` in `AndroidScreenInvestigation.cs`, **Checked**), so the recorder did not tap it, and it was renamed Show notice on 2026-12-01 so its tap and toast are tested.

First phone run with the stage 1 build, Explore app at 0c11c54 on 2026-12-01 (**observed** in its report): the quiet watch found both status lines and the slide, and testing went on past them. The dialog appeared about 16 seconds after the recorder arrived, during the swipe pass, became its own node and was investigated, and the screen was investigated again from the start. Show message, as the button was then labelled, was not tapped, as above. Four faults showed, each since fixed and checked by unit tests: the slide lost its tree match on the second investigation because its words had changed; TalkBack reading New messages when its focus reached it was counted as speech of the change, so the line was not listed for review; the dialog was not listed as a change without input on the second investigation; and the dialog's run status read as a stop after its Continue tap, its last planned tap.

### With the recorder as built today

At 329cfd4 the recorder has no quiet watch. This is **inference** from the screen investigation code, for comparison only:

- The status lines and the slide card change the picture during input. Depending on how much of the app picture changes outside detected motion, the picture check may stop input on the screen early.
- The Session ending dialog is a change of window. If it arrives during testing, input stops with "The active Android app or window changed."
- A status line change that lands during a tap's wait is not told apart from a response to the tap.

First phone run, Explore app with the 1401696 recorder build: the first point happened. Discovery stopped before any input was sent, with "The app picture changed substantially during discovery. About 15% of sampled app points changed outside detected motion, within (47, 460) to (1033, 1118) in picture pixels." That area runs from the status lines to the bottom of the slide card. Every target was reported Not tested, and the screen was the only node, partly investigated. The Session ending dialog never appeared, because the run ended before 25 seconds. The model proposed Show message, Pause slides and the slide card, as the card row above allows, and did not propose the status lines. The cause is **inference** from `AndroidPreviewMotion.cs` and the recording's timing. A point counts as motion when it changed 3 times within the last 2.2 seconds, or 3 times over at least 1 second for ongoing motion. Discovery took about 2.9 seconds and testing 1.1 seconds, so each item changed only once, and neither rule fired. Each change was taken as a change outside motion.

### APK evidence

The app calls Android's recommended accessibility timeout once, for the carousel. The APK check is expected to list that call site as an APK-wide declaration. That it is found is **inference** until the APK check is run on this build.

## What it tests

- **A change without input is not a response.** Taps are credited only for their own clicks and toasts, never for the status lines, the carousel or the dialog.
- **Announced and unannounced changes are told apart**, with the live region declaration, TalkBack's speech and announcement events kept as separate items.
- **Periodic motion is described**, with its period and the pause control.
- **A window that appears by itself is its own node**, not a result of the last input, and the pass it interrupts says so.
