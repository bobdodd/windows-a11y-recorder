# Android failure fixture

A small installable **Failure Fixture** app for testing that screen investigation reports failures, not only passes. Each control on its one screen looks like something to press and fails in one known way, built the way that failure is commonly built in real apps. Below the controls are four look-alikes: things that look like controls but are not, so the report also shows what the model proposed that Android declares nothing for and that does nothing when touched. It contains synthetic data only and is separate from the other fixture apps, so their committed test inputs are unchanged. The motion fixture stays the passing baseline.

## Build

From a Windows checkout, build it with the existing pinned Android toolchain:

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
.\scripts\Build-CompanionApp.ps1 -App failure-fixture
```

The output is `artifacts\failure-fixture-app\output\a11yrecorder-failure-fixture.apk`, signed with its own key in `%LOCALAPPDATA%\Windows A11y Recorder Build\failure-fixture-signing`. The app requests no permissions and makes no network requests.

## Screen

One native Views screen, portrait only, with no scrolling and no motion. From top to bottom:

| Case | Control | How it is built |
| --- | --- | --- |
| | **Failure fixture** heading, then status text | The status text is not exposed. Every response writes to it, for example "Card layer activated". |
| 1 | **Touch only action**, a full-width blue bar | A custom view that turns orange or back on each touch, through `onTouchEvent` only. It is not clickable or focusable, has no label and never calls `performClick`. |
| 2 | **Display options**, a gear icon button | An `ImageButton` with a content description and a click handler, set not focusable, so TalkBack can reach it but the keyboard cannot. |
| 5 | **Add item**, a round plus icon beside it | A 48 dp icon drawn on a container. Its only touch target is a labelled 16 dp view in the icon's top-left corner, so a touch at the icon's centre does nothing. |
| 3 | **Zoom in**, **Zoom out**, two green buttons | Drawn on one canvas view hidden from accessibility. A touch on either turns it purple or back. Nothing is declared for either button. |
| 4 | **Card details**, a button in a bordered **Fixture card** | A transparent clickable layer covers the whole card, above the button, so every touch on the card reaches the layer ("Card layer activated"). TalkBack's double tap still reaches the button. |
| 6 | **Continue**, grey on light grey | Looks disabled but is enabled and clickable. |
| 6 | **Next step**, white on blue | Looks enabled but is disabled. Its colours are fixed, so they do not change with its state. |
| 7 | **Get started**, white on blue, beside a round **question mark** icon | Get started is a `TextView` with a button background. The icon is an unlabelled `ImageView` in a round outline. Neither has a click handler. |
| 7 | **View terms**, blue underlined text | A `TextView` with an underline span, not a link span, so Android sees plain text. |
| 7 | **Notification settings**, a row with a chevron and a divider | A `TextView` that draws the chevron and divider itself, with no click handler. |

## Expected results

These are what the recorder's rules should produce on this screen, read from its matching and outcome code. They were read from the rules first, then confirmed on a phone, as described below the table. A row assumes the vision model proposes the control with a box close to its visible bounds.

| Control | Android tree match | TalkBack swipe | Explore by Touch | Keyboard Tab | Direct touch |
| --- | --- | --- | --- | --- | --- |
| Touch only action | Matched, by position, to its unlabelled view | Not reached | Not reached | Not reached | Picture change only |
| Display options | Matched | Reached | Reached | Not reached | Click |
| Add item | Matched, by position, to its unlabelled 48 dp container, which Android lists because it declares Select and Clear selection | Not reached | Not reached | Not reached | No response |
| Zoom in, Zoom out | No tree match: each is under half of one undeclared canvas | No tree match | Not reached | No tree match | Picture change only |
| Card details | Matched | Reached | Not reached: TalkBack focuses the layer | Reached | Click on another control |
| Continue | Matched | Reached | Reached | Reached | Click |
| Next step | Matched | Reached | Reached | Not reached | Skipped: Android reports disabled |
| Get started | Matched, by name, to its text | Reached | Reached | Not reached | No response |
| Question mark icon | Matched, by position, to its unlabelled image | Not reached | Not reached | Not reached | No response |
| View terms | Matched, by name, to its text | Reached | Reached | Not reached | No response |
| Notification settings | Matched, by name, to its text | Reached | Reached | Not reached | No response |

The Add item, Zoom in and Zoom out rows were corrected after the first phone run. Keyboard Tab does reach the 16 dp Add item target, but that is a different node from the container the proposal matched, so it is not credited. The model may also word labels differently: in that run it called the heading "Failure fixture text field" and labelled Continue "(disabled)". A second run with the 260aeef recorder build, on the fixture build before the look-alikes were added, finished and matched every row above. The model labelled Display options "Wrench icon" and Add item "Plus button", and also proposed the whole Fixture card, which matched the card's container; its tap was skipped because it overlaps CARD DETAILS. Add item was the only entry in the Looks like a control, but isn't group. A third run, with the 260aeef recorder build and the fixture build with the look-alikes, also finished and matched every row, including all four look-alike rows. The model proposed each look-alike, labelling the icon "Help question mark", and did not propose the whole card this time. The Looks like a control, but isn't group listed Add item and the four look-alikes, and nothing else.

**Continue** is expected to pass every method. Its failure is visual: it looks disabled. The report cannot see that, so the tester checks it against the screenshot. It is here to confirm that the report does not hide a control that looks unavailable.

## What it tests

- **Every review group fills.** The summary's Needs manual review lists for TalkBack, keyboard Tab and direct touch each have entries, which the motion fixture never produces.
- **Each outcome word appears.** Not reached, No tree match, Picture change only, Click on another control, No response and Skipped each come from a known cause.
- **A picture change is not a click.** Touch only action, Zoom in and Zoom out change only their own pixels and the status text. Android reports no click, so the report must not say Click.
- **A click on the wrong control.** The tap on Card details produces an Android click on the transparent layer. The report should say Click on another control, not Click.
- **A visible control with no matching target.** Add item's declared target is too small to match the icon, and the tap at the icon's centre misses it.
- **Look-alikes are reported, not dropped.** Get started, the question mark icon, View terms and Notification settings each appear in the summary's **Looks like a control, but isn't** group, as well as under keyboard Tab and direct touch. Add item is expected there too, because the tap at its centre finds no Android touch action and gets no response. The tester decides whether each is a control that does not work or decoration that should not look like a control.
- **Keyboard focus shading does not stop the run.** When Tab reaches the card's transparent layer, Android shades the whole layer grey, its default focus highlight. Input testing continues because a focused view up to half the app window is left out of the screen-change check. In the first phone run this shading stopped input at Tab 3.
