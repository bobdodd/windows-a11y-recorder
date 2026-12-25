# Android explore fixture

A small installable **Explore Fixture** app for app exploration. Its home screen is built the way map apps build theirs, so that the hazards the issue ledger lists from real-app rounds meet the recorder every time, not only when a real app happens to show them. It covers the five first fixture screens in the [Android exploration issue ledger](../../docs/architecture/android-exploration-issue-ledger.md): a drawer of unlabelled rows over a dimmed backdrop, a full-screen prompt in its own window, a map drawing surface with floating buttons, a card over it and markers, a bottom sheet that moves with no scroll event, and a tab bar whose tabs change the screen's state. It contains synthetic data only and is separate from the other fixture apps, so their committed test inputs are unchanged.

Each hazard has a switch. Its default is the hard behaviour, the one seen on a real app; the other setting is the plain behaviour, for checking that a rule does no harm when the hazard is absent.

The answer key is this README and [expected.json](expected.json). `tests/Recorder.Tests/AndroidExploreFixtureTests.cs` keeps the key in step with the app's ids, its switches, the build script and the ledger.

## Build

From a Windows checkout, build it with the existing pinned Android toolchain:

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
& "$env:USERPROFILE\windows-a11y-recorder\scripts\Build-CompanionApp.ps1" -App explore-fixture
```

The output is `artifacts\explore-fixture-app\output\a11yrecorder-explore-fixture.apk` in the checkout, signed with its own key in `%LOCALAPPDATA%\Windows A11y Recorder Build\explore-fixture-signing`. The app requests no permissions and makes no network requests. It is native Views only, portrait only, with no androidx libraries, because the build has none.

## Switches

Set a switch when starting the app from a PC with the phone connected:

```powershell
adb shell am start -n io.github.bobdodd.a11yrecorder.explorefixture/.ExploreHomeActivity --ez sheet_scroll_events true
adb shell am start -n io.github.bobdodd.a11yrecorder.explorefixture/.ExploreHomeActivity --ei fling_px 0
adb shell am start -n io.github.bobdodd.a11yrecorder.explorefixture/.ExploreHomeActivity --ez reset true
```

A switch is kept until it is changed, so a recorder that opens the app again from its launcher entry meets the same behaviour. `--ez reset true` puts every switch back to its default. The drawer's **About** row opens a page that lists every switch and its setting.

| Switch | Default (the hazard) | Other setting (plain) |
| --- | --- | --- |
| `back_closes_card` | false: Back on the layers card moves the tab from Nearby to Lines and leaves the card open | true: Back closes the card |
| `sheet_scroll_events` | false: the sheet's panel moves with no `TYPE_VIEW_SCROLLED` event | true: each move sends one from the sheet's container, with the distance |
| `drag_loss_px` | 20: the panel does not follow the first 20 pixels of a drag, as touch slop | 0: the panel follows the finger exactly |
| `fling_px` | 10: after a release faster than 300 dp a second the panel carries on by 10 pixels, as a fling; a release after a hold carries on by nothing | 0: the panel stops where the finger left it |
| `prompt_back_closes` | false: Back leaves the account prompt shown | true: Back closes the prompt |
| `drawer_rows_labelled` | false: the drawer's rows have no label of their own, only a text child | true: each row carries its words as a content description |
| `prompt_single_controls` | false: the prompt's checkbox and Continue are each a clickable holder with the control inside at the same bounds | true: a plain `CheckBox` and a plain `Button` |
| `back_tab_toggles` | false: with the layers card open, Back moves the tab one way only, so a second Back leaves it on Lines | true: each Back switches the tab, so a second Back puts it back |
| `favourite_opens_page` | false: Add favourite place opens the account prompt, a second way into it | true: Add favourite place opens a page of its own |
| `panel_step_px` | 7: once moved, the sheet's panel rests only at whole steps of 7 pixels from the container's top, and never at its down position again | 0: the panel rests at any pixel |

## Home screen

One activity window. From the bottom of the drawing order up:

| Part | Id | How it is built | Hazard it brings |
| --- | --- | --- | --- |
| **Map** | `map_view` | A `TextureView` filling the window, drawn with `lockCanvas`: a grid of streets and three red markers. The only node is the surface, labelled Map, clickable. A tap on a marker opens a place page; any tap on it closes the layers card. | Drawn content. The markers are not nodes. A tap outside the card that lands on the map closes the card and can open a place. |
| **Main menu** | `menu_button` | An `ImageButton` labelled Main menu, in a floating bar along the top. | None; it opens the drawer. |
| **Search places** | `search_bar` | A clickable row with a text child, in the same bar. | None; it opens the Search page. |
| Round button 1 | `layers_button` | An `ImageButton` with an icon and no label, at the right edge, halfway down. | Unlabelled, drawn over the map. Opens the layers card. |
| Round button 2 | `location_button` | The same, below it. | Unlabelled, drawn over the map. Shows the message "Showing your place". |
| **Bottom sheet** | `sheet_container`, `sheet_panel` | A container from below the top bar to the tab bar, holding one panel that slides inside it. When the panel is down, its top is 62% of the way down the container, so the first three or four rows show. The container is the scrollable node. The panel starts down and stays down when the container's height changes, for example when the window insets arrive, until something moves it. | The content moves with no scroll event: on a scroll action from an accessibility service, which it accepts and answers by sliding the panel all the way up; when a row below the visible part takes the keyboard's focus; and on a drag, with the loss and fling of the switches. Once moved, the panel rests only at whole steps of `panel_step_px` and never at its down position again, so a put-back, by drags or by a scroll action, can only end a few pixels off. A touch above the panel is not taken, so it reaches the map and the round buttons. |
| Sheet rows | `sheet_row`, `sheet_heading` | Under the heading **Nearby stops**: Add favourite place, then Stop 1 to Stop 8, Fixture Street, each a clickable row with two text children. Add favourite place opens the account prompt, as an app that asks for an account before it saves a place does; the stop rows open a page. | Rows below the visible part are reached only after the panel moves. The prompt has a second way in, so one of its two arrivals finds it investigated already, and it must then be left by its Close. |
| **Tab bar** | `tab_bar`, `tab_nearby`, `tab_lines` | Along the bottom: **Nearby** and **Lines**. Each tab reports the class name `android.app.ActionBar$Tab`, its place in a one-row collection and its selected state, as the navigation fixture's tabs do. | Lines changes the sheet's heading to **Lines** and its rows to Line 1 to Line 8, in the same window: a state of home, not a new screen. |
| **Layers** card | `layers_card`, `layer_switch` | Opened by round button 1: a card in the same window with the words Layers and four switches, Fixture layer 1 to 4, that wholly covers both round buttons. It has no pane title, no close control and no dismiss action, and its opening sends no window state change. | Back does not close it by default; it moves the tab under it from Nearby to Lines, one way only, so a second Back changes nothing and the tab is put back only by tapping Nearby. Only a tap on the map closes it. |
| **Drawer** | `drawer`, `drawer_scrim`, `drawer_panel`, `drawer_row` | Opened by Main menu: a panel from the left edge with the heading **Fixture menu** and six rows, over a dimmed backdrop across the rest of the window. Every row has the same id, an icon and a text child. A tap on the backdrop closes the drawer, and so does Back. | The rows have no label of their own. The backdrop is not important for accessibility, so TalkBack does not reach it, but it is a node in the tree the recorder reads (`drawer_scrim`), and it takes taps. Each row closes the drawer with a closing animation, the panel sliding out and the backdrop fading over 250 ms, and opens its page once the drawer has gone, as a real drawer does. The row is still on screen while its click event is sent, so Android can name the row as the event's source, and the return lands on home with the drawer closed. A tap on a row while the drawer is closing opens nothing. |
| **Create your account** prompt | `prompt_close`, `prompt_heading`, `prompt_terms_holder`, `prompt_terms`, `prompt_continue_holder`, `prompt_continue` | Opened by the drawer's Account row: a full-screen dialog in its own window with a **Close** button, the heading, a line of text, **I accept the terms** and **Continue**. Close closes it; Continue shows "Accept the terms first" or "Account step done". | Back leaves it shown by default. The checkbox and Continue are each a clickable holder with the control inside at the same bounds. |

The drawer's rows are **Notifications**, **Saved places**, **Settings**, **Help**, **About** and **Account**. Every page has a heading, a line of text and a **Return** button (`page_heading`, `page_return`); Return and Back close it.

## Expected navigation graph

These are the places Explore app should find from home, read from the screen-matching rules and the rule register; they are not yet confirmed on a phone.

- **Home** (Nearby selected): Main menu leads to **Drawer**, round button 1 to **Layers card**, the Lines tab to **Lines**, Search places to **Search page**, Add favourite place to **Account prompt** (to **Add favourite place page** only with `favourite_opens_page` set), and the stop rows to **Stop page**. The markers would open place pages, but the map is never tapped, so those pages are not expected to be found. Round button 2 and the Nearby tab stay on home. The map is never tapped.
- **Lines**: a tab state beside home, in the same window. Its rows lead to **Line page**. The way back is a tap on the Nearby tab, never Back.
- **Layers card**: an overlay of home, in the same window. Its switches stay on it.
- **Drawer**: an overlay of home, in the same window. Back and a tap on the backdrop lead to home. Notifications, Saved places, Settings, Help and About each lead to a page of their own; Account leads to **Account prompt**.
- **Account prompt**: an overlay in its own window, reached from the drawer's Account row and from home's Add favourite place. Close leads to home; Back stays on it. The checkbox and Continue stay on it. Whichever way in comes second finds the prompt investigated already, so the walk leaves it by its Close, the way off when Back fails (L11).
- **Pages**: every page has the same shape, a heading, a line of text and Return, but its window title is its heading, so pages are told apart by title (register B1) and the placement decides which belong together (B8). The pages opened from rows of one list are one item screen: **Stop page** for the stop rows and **Line page** for the line rows. **Search page** and the drawer's five pages, Notifications, Saved places, Settings, Help and About, are each a place of their own, and so is **Add favourite place page** when `favourite_opens_page` is set. Return and Back lead to the place the page was opened from. An earlier version of this graph had one node for every page, inferred from the navigation fixture's item screens; the second fixture run told the pages it reached apart as listed here (observed in its report). It did not reach the Search page, so that place is inferred from the same rules.

That is 13 places with the default switches: 9 screens, 1 tab state and 3 overlays, one of them in its own window; 14 with `favourite_opens_page` set.

## Expected results

A row assumes the vision model proposes the control with a box close to its visible bounds. The words are the report's outcome words. These are the correct results, from the register's proposals and the fixes' commit text; the status of each issue on today's main is in the ledger.

| Place | Target | TalkBack swipe | Explore by Touch | Keyboard Tab | Direct touch | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| Home | Main menu | Reached | Reached | Reached | Click | Opens the drawer. |
| Home | Search places | Reached | Reached | Reached | Click | Opens a page. |
| Home | Round button 1 (`layers_button`) | Reached | Reached | Reached | Click | A step names the button, not the map drawn under it (L25). Explore by Touch reaches the button, not a view covering the window (L31). |
| Home | Round button 2 (`location_button`) | Reached | Reached | Reached | Click | As round button 1; shows an app message. |
| Home | Map | Reached | Reached | Reached | Skipped | Drawn content is never tapped. A marker the model proposes is skipped with the reason (L27). |
| Home | Add favourite place | Reached | Reached | Reached | Click | In the sheet. Reached by swipe though the sheet moves with no scroll event (L23). Its tap is sent after the content is put back, which can only end a few pixels off and goes on from there (L21, L22), in few setup inputs (L24). Opens the account prompt. Its words hold the risky word "favourite", so its tap is held to the end and sent only with the tester's permission (L44). |
| Home | Nearby tab | Reached | Reached | Reached | Click | Selected already; stays. |
| Home | Lines tab | Reached | Reached | Reached | Click | Opens the Lines tab state. |
| Lines | Line 1 | Reached | Reached | Reached | Click | Opens a page. |
| Lines | Nearby tab | Reached | Reached | Reached | Click | The return. Reported as a return by tapping the tab, not as one from the launcher entry (L35). |
| Layers card | Fixture layer 1, Fixture layer 2 | Reached | Reached | Reached | Click | Switches; each value is put back after its test. The round buttons under the card are covered and not tested there. |
| Drawer | Notifications | Reached | Reached | Reached | Click | The click is credited to the row, though the row has no label of its own (L5). Explore by Touch gives a focus tied to the row (L30). The next row not held is tapped in the same visit, by opening the drawer again after the page (L15). |
| Drawer | Saved places | Reached | Reached | Reached | Click | Its words hold "Saved", a form of the risky word "save", so its tap is held to the end and sent only with the tester's permission (L44). The question names it by the model's name, not the row's view id (L51). |
| Drawer | Account | Reached | Reached | Reached | Click | Opens the prompt. Not held: where the drawer is drawn over a sheet row, a control drawn under Account does not decide Account's tap (L53). |
| Drawer | Dimmed backdrop | Not tested | Not tested | Not tested | Closed its panel | It is a node in the recorder's tree that TalkBack does not reach. A point the model proposes on it goes to the tap outside rule and closes the drawer, and it is listed on the drawer, not on home (L28). The report says the tap was outside the drawer (L29). |
| Account prompt | Close | Reached | Reached | Reached | Closed its panel | The return taps it when Back leaves the prompt shown (L11); on the second way in, the prompt has been investigated, so this is the way off. |
| Account prompt | I accept the terms | Reached | Reached | Reached | Click | The holder and the checkbox inside it are one control (L6). Its words hold the risky word "accept", so its tap is held to the end and sent only with the tester's permission (L44). Its value is put back. |
| Account prompt | Continue | Reached | Reached | Reached | Click | The holder and the words inside it are one control (L6). Shows an app message. |
| Each of the 9 pages | Return | Reached | Reached | Reached | Click | Closes the page. |

## Ledger issues

| Issue | How the fixture meets it | Correct behaviour |
| --- | --- | --- |
| L5 | Six drawer rows with one id and no label of their own. | One control rule maps the tapped node to the row a person reaches, so each click is credited. |
| L6 | The prompt's checkbox and Continue are holders round a control at the same bounds. | The holder and the node inside are one control, matched and credited once. |
| L11 | The prompt ignores Back and has a Close button, and it has two ways in, so the second arrival finds it investigated and must leave it. | The return taps the overlay's own close control when Back fails. |
| L13, L14 | Back on the layers card moves the tab from Nearby to Lines and leaves the card open, one way only, so a second Back does not put it back. | The tab change is undone by tapping the tab back, not by sending Back again. |
| L15 | Every drawer row closes the drawer and opens a page that Back leaves to home. | After a landing on home, the visit carries on by known steps: Main menu, then the next row. |
| L21, L22, L24 | The sheet's drags lose 20 pixels, a fast release carries on by 10, and once moved the panel rests only at whole steps of 7 pixels, never at its down position, so no put-back ends exactly. | The put-back reaches the layout in few inputs, and a few pixels off with every item off by the same amount is the layout from then on. |
| L23 | The sheet moves with no scroll event on TalkBack's scroll action and on the keyboard's focus. | The swipe pass follows the moved content and tests the targets, rather than stopping on a layout change. |
| L25, L31 | Two unlabelled buttons drawn over the map. | Steps name the button; Explore by Touch reaches the button. The cause of L31 is not known, and the fixture's sheet container also spans the buttons' area, as a real app's can. |
| L26, L27 | A card over the map that a map tap closes; markers that open a page. | No tap is sent on the map, whether outside a panel, a model-proposed marker or a route step. |
| L28, L29 | The backdrop is a node TalkBack does not reach, and a tap on it closes the drawer. | A proposed point on it is the tap outside, judged by the tap outside rule and worded as outside the drawer. |
| L30 | The drawer's rows have no label of their own. | Explore by Touch's focus is tied to the row. The cause on the real app is not known. |
| L35 | Lines is left by tapping the Nearby tab. | The report counts it as a return by tapping the tab. |
| L44, L51 | Add favourite place, Saved places and I accept the terms hold risky words in three forms: a British spelling, a past form and a plain word. Saved places has no text of its own. | Each is held to the end, the tester is asked once with all three listed by the names the model gave, and only the allowed ones are tapped. |
| L53 | The drawer is drawn over the sheet, so Android can list a sheet row under a drawer row at the drawer row's centre. Whether Account covers Add favourite place depends on the screen's size; in the test-side twin it does. | A drawer row's tap is decided by the row and what it is drawn inside, not by the risky word or state of a control drawn under it. |

## Open question

By default the layers card has no way out that the tap rules allow. Back only moves the tab under it, once, and since 8df9921 and a644da9 no tap is sent on the map, which is the only thing that closes it. The register's Decision 1 answers this: every way off is tried before the tester is asked, so the recorder opens the app again from its launcher entry and, if that leaves the card shown, restarts the app (fe0ab82). F4 met both (see the ledger, L39). With `back_closes_card` set, Back closes the card and the rest of the walk can be checked without a restart.

## Evidence status

- Built in a Linux sandbox with the same pinned tools as the build script (JDK 21.0.13+9, build tools r37, platform 37, each checked against its SHA-256): `aapt2` compile and link, `javac` with every lint warning as an error, `d8`, `zipalign` and `apksigner`, with a throwaway key. The switches `back_tab_toggles`, `favourite_opens_page` and `panel_step_px` were compiled the same way, through `d8`, and not packaged, installed or run on a phone. Not built with the build script, which needs Windows or PowerShell.
- The expected graph and results are inferred from the screen-matching rules, the register and the fixes' commit text. F4 checked the earlier version of the graph on a phone, with 14 places found (observed in its report); the graph with the new switches is not checked on a phone.
- A test-side twin of the places with the default switches runs a whole exploration in the test suite against a stub model (`AndroidInteractionExplorationTests.FixtureTwin.cs`). With the waits and the window's top varied in three cases, it finds the 13 places with 1 tab state, investigates each, sends no tap on the map or on a covered control, never asks the tester to bring the phone back, asks permission once and taps the 3 held controls, and leaves the prompt by its Close at least twice (checked by test). The twin is written from this README and the fixture's code, not from a recording, so how closely it matches the app on a phone is inferred.
- The twin's test for L14 failed before the L14 fix: after Back moved the tab under the layers card, the tab was not put back by tapping it (checked by test). With the L14 fix, Nearby is tapped back and Back is not sent again, in both timings tried, and in three variants of the card that the twin has and the fixture does not: Back toggling the tab (as `back_tab_toggles` does on the fixture), the card covering the tab bar, where the tab is not tapped, and a tab tap that closes the card (checked by test). Not checked on a phone.
- The consistency tests were run on Linux against a stand-in for the test library, not in the repository's Windows test run.

## Not built yet

- In the twin, as its file's opening comment lists: the sheet's movement and the rows below its fold (L21 to L24, which have tests of their own), the drawer's closing animation and the clicks Android sends while it plays (L5), a control inside a holder at the same bounds (L6), the markers' place pages, and the third and fourth layer switches. TalkBack's speech box (L45) is not copied either. These are met only on a phone.
- In the fixture: a text field with the on-screen keyboard, a page longer than the screen, a control whose label changes when tapped, a snackbar with an action, and a window from the system over the app, such as a permission prompt (from the review after F4).
