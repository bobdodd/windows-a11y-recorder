# Android exploration issue ledger

This ledger lists every recorder issue found in the real-app exploration reports
from 20 to 23 December 2026, with the rounds it was seen in, the commits that
tried to fix it, whether the fix was confirmed on the phone, and the job and
conflict in the [rule register](android-exploration-rules.md) it belongs to. It
is step 2 of the revised development process. Its purpose is to give a count of
open issues that each later change has to lower, and to show where issues come
back.

Issues are described in general terms. Screen names from the real app and
recording ids are left out.

Fixture rounds, runs on the [explore fixture](../../android/explore-fixture/README.md),
are added as F rounds. A fixture round shows whether an issue happens on a
screen built to show it; it does not confirm a fix on the real app.

## Sources and evidence terms

- The rounds' reports, as converted to text, and the review written for each
  round in this work's history. The reviews quote the reports; where a review
  only inferred a cause, the ledger says so.
- The changelog's sections "fixes from the first reports across recordings" to
  "fixes from the seventh reports", and the commits named there.
- For the latest round, the report was searched again for this ledger.

Evidence terms are those of the register: observed (seen in a report),
inferred, checked in code, checked by test, and not checked.

## Rounds

Each round is a set of recordings forming one exploration, reviewed together.

| Round | Date | Recorder at | Recordings | Fixes made from it |
|-------|------|-------------|-----------|--------------------|
| R1 | 20 Dec | before ab23f6a | 3 | ab23f6a, bef7f9b, 3c6681b, 4f0d73e, 0c9eb38, 1dda262 |
| R2 | 20 Dec | 1dda262 | 3 | 9d2f8ef, 6cae998, d0988f9, 7a3b9d3 |
| R3 | 21 Dec | 7a3b9d3 | 3 | 801f69b, ddcc3fd, 2523151, 165499f |
| R4 | 22 Dec | 165499f | 3 | e9a4cd0, 8c98397, 46cc194, 6a4b191 |
| R5 | 22 Dec | 6a4b191 | 3 | f5da0c4, 68d86e2, 14b9f4e, fa491f5 |
| R6 | 22 Dec | fa491f5 | 1 | e854af1 |
| R7 | 22 Dec | e854af1 | 1 | 0f7e838, c026755, e79d4ca |
| R8 | 23 Dec | e79d4ca | 1 | a644da9, 8df9921, 0feffcc, f7326b1 |
| R9 | 23 Dec | f7326b1 | 1, carrying on from R8 | none yet |
| F1 | 23 Dec | f7326b1 | 1 on the explore fixture at e321d3c, default switches, stopped manually | 7d4e0dd (the fixture's own fault) |
| F2 | 23 Dec | f7326b1 | 1 on the explore fixture at 2b06b34, Back closes the layers card, finished with no place left to visit | e9d6746 and 7c73aa3 (the fixture's own faults) |
| F3 | 24 Dec | 7bd3e4a | 1 on the explore fixture, Back still closing the layers card from F2, other switches default, finished with no place left to visit | none yet |

The recorder versions for R6 to R9 are inferred from the build scripts made
before each round.

## Status terms

- Confirmed: a later round showed the fix working (observed).
- Partly: a later round showed it working in some cases and not others.
- Failed: a later round showed the same fault with the fix in place.
- Not tried: built, but no later round had a case for it to act on.
- Open: no fix built.
- Met on the fixture: a fixture round showed the fix acting as designed
  (observed). The fix still waits for a real-app round.

## Ledger

### Saving and carrying on

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L1 | The state was not saved between recordings, so later recordings did not join the exploration. | R1 | ab23f6a | Confirmed in R2 | N6 |
| L2 | A screen whose testing was cut short was marked investigated, and the report promised work that could not continue. | R1 | bef7f9b | Confirmed in R2 | N6 |
| L3 | A recording started from nothing without asking. Cause not found; the change records what was looked in and asks. | R2 | 7a3b9d3 | Confirmed in R3 | N6 |

### Which node is the control (register conflict 1)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L4 | A swipe, Tab or Explore by Touch stop on a row did not reach the text or icon the row holds. | R1 | 0c9eb38 | Confirmed in R2 | D6 |
| L5 | A direct-touch click on unlabelled rows is not credited: "the matched Android node was not uniquely identified". In R9 these were the drawer's rows; the R8 report has the same message at 4 points, on a screen not checked. | R8, R9 | 149f8c4 | Not tried. Not reached in F1. Not tested in F2: the fixture's drawer rows sent no click event at all, a fault in the fixture fixed in e9d6746. 149f8c4 looks for the click's source in the tree read just before the tap when the starting tree has no node for it, as after a put-back that left the content a few pixels off; a fixture test fails without it with the same message and passes with it (checked by test). That this was the cause on the phone is inferred, as the recordings were not replayed. Not met in F3, with a new message: all 6 rows gave "Android reported a click, but its source could not be tied to the sampled point". Each click event came with no source: for Notifications, a LinearLayout click with the text "Notifications" and no source node (observed). The row has no text of its own, as its text is in its child, so the rule that ties a sourceless click to a node by class and text found none (checked in code). The drawer was gone when the source was asked for, as the fixture removes it on the next frame with no closing animation, where a real drawer animates (inferred). F3 fix, 7765479: a sourceless click whose text matches no node's own text is tied to the one visible node in its window, of its class and covering the point, with no text of its own whose children's text, joined in the tree's order, is the click's text, as Android fills a view group's click event; a fixture test fails without it with the F3 message and passes with it, and a joined text that two rows share, or a row away from the point, is still not tied (checked by test). The fixture's drawer now slides away over 250 ms before a row's page opens, as a real drawer does (checked in code; the fixture not built here). Not tried on the fixture or the real app | D8, conflict 1 |
| L6 | On a full-screen prompt, a checkbox and a button each had two close candidates, a holder and the control inside it, so both were skipped as ambiguous and got no swipe or Tab credit. | R9 | 149f8c4 | Not tried. Not reached in F1. Not reproduced as ambiguity in F2: the checkbox matched the CheckBox and Continue matched the text inside its holder, each got swipe, Explore by Touch and Tab credit (observed), and Continue's click went to L43. Met on the fixture in F3: the checkbox and Continue were each credited with a click through the control holding the matched node (observed). 149f8c4 matches close candidates that are one line of nodes to the one a tap at the proposal's centre reaches; a fixture test with a check box inside its clickable holder fails without it and passes with it (checked by test) | D1, conflict 1 |
| L38 | A clickable search row and the bar holding it, which has no click action and is wider, were two close candidates, so the search row was skipped by direct touch and got no swipe or Tab credit. | F1, F2 | 149f8c4 | Not tried. In F2 it kept the Search page from being reached (observed). 149f8c4 matches the proposal to the clickable row a tap at its centre reaches; a fixture test with a clickable row inside a bar with no action fails without it and passes with it (checked by test). Met on the fixture in F3: Search places was matched and clicked, and the Search page was reached (observed) | D1, conflict 1 |
| L43 | A direct tap on a row whose match was the text inside it gave "Click on another control": the row holding the text got the click, and a click on a holder counts as elsewhere. In F2: the 4 sheet rows proposed on home and the prompt's Continue. On the Lines tab the model named both lines of each row, the match was the row itself, and each got Click, so the result depends on the model's wording (observed). | F2 | 149f8c4 | Not tried. 149f8c4 credits a click on the control holding the matched node as that control's click; a fixture test with a row holding the matched text fails without it and passes with it, and a click from a container round several rows is still elsewhere (checked by test). Met on the fixture in F3: the home sheet rows and the prompt's Continue were credited through their holder (observed) | D8, D6, conflict 1 |

### Telling screens from overlays (register C8 and conflict 4)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L47 | Whether a new full-window page is a screen or a full-screen overlay is the model's call, and it changes from run to run. Android reported each fixture page as a new activity, and the account prompt as android.app.Dialog (observed in the window events), and the answer key lists the pages as screens. In F2 the model called 8 of the 9 pages and the Search page screens and 1 page a full-screen overlay; in F3 it called all of them full-screen overlays, mostly with medium confidence, naming the Return button (observed). No code that places or names places changed between the two runs (checked in code). The placement question tells the model that a view filling the screen with its own close control or back arrow is a full-screen overlay (C8, checked in code), and Android's window class is not given to it, so a page with a Return button can go either way (inferred). A page judged an overlay is treated as transient, which bears on routes and returns (inferred; no effect on F3's steps checked). | F2, F3 | F3 fix, 7765479 | Not tried. The F3 fix lets Android decide where it can, before the model's answer is used: when the model calls a new place in a new window of the app an overlay or a screen, the class of the window's last state change is read with the resumed activity from Android's activity manager. A window of the resumed activity that fills the app's window layer as a screen is a screen; a window of another class over the resumed activity is an overlay over the last screen. Otherwise the model decides as before (checked by test). Replay on the decisions of F2, F3 and R9 (checked by replay, with the resumed activity inferred, as the recordings hold no activity-manager reading): in F3 the Search page and 8 pages, called overlays, become screens; the account prompt (android.app.Dialog) stays an overlay; 2 places in the home window stay the model's call. F2 is unchanged. In R9 a dialog window stays an overlay and 3 activity pages stay screens. The prompt's tree lists its window as a screen layer like the pages (observed), so the window layer alone cannot tell them apart | C8, B, conflict 4 |

### Where a tap went (register conflict 2)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L7 | A drawer item that opened a place was counted as closing its panel; the Back after it was reported as going astray; an overlay's close control was counted as opening another screen. | R1 | 3c6681b, then d0988f9 for items that open another window | Partly in R2, confirmed in R3 | H10, J9, J10 |
| L8 | A card over the home screen closed during mapping's setup input, and the home screen was read and tested under the card's name. | R4 | 46cc194 | Confirmed in R5 (observed: reports say where mapping left the phone) | B16 |
| L9 | A panel a tap opened late was missed, and the next tap was taken as changing the screen. | R5 | fa491f5 | Partly: in R7 the same panel was missed for another cause (L10) | A19 |
| L10 | The model placed a new panel correctly, but its answer was refused for being 1 character over a length limit, and the tree rules, which found no panel, decided. | R7 | 0f7e838, c026755 | c026755 confirmed in R8 (the panel was found by the new rule); 0f7e838 not tried | B15, C4, conflict 2 |

### Getting back (register conflicts 3, 4, 5, 10 and 11)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L11 | Back sent to a full-screen prompt in its own window leaves it shown. In R2 to R7 this was judged the app's behaviour and handled; in R9 it stopped the drawer's first visit. No return path uses the prompt's own close control. | R2, R3, R4, R7, R9, F2 | 2523151 changed the wording only | Open (not reached in F1). Reproduced in F2: Back left the prompt shown and the drawer's visit stopped; the run went on only because the prompt was then investigated and its Close was one of its tested controls (observed). Fix 3 (Decision 1) adds the close control as a way off before the tester: in the F2 and R9 trees the model's close part matches one node named Close (checked by replay); checked by fixture tests, not checked on the phone. Reproduced in F3 the same way: Back left the prompt shown, the prompt was investigated where it was, and its Close, tapped as a target, closed it (observed). The close control as a way off was not needed, so fix 3 was not met | J1, J17, C8, conflicts 3 and 4 |
| L12 | Tab raised the on-screen keyboard and the Back sent to close it closed the drawer behind it. | R4 | e9a4cd0 | Confirmed: the keyboard setting note appears in R5, R7 and R9 reports, with no keyboard stop since (observed) | F5, J14, conflict 10 |
| L13 | Back on a panel over a map changed the selected tab under it and left the panel open. | R8, F1 | 0feffcc | Met on the fixture in F1: Back changed the tab, the recorder sent Back again, and the card stayed open (observed in the report). Not met in F2 or F3, run with Back closing the card. Not tried on the real app | J11 |
| L14 | The Back-again rule does not tap a changed tab back. | R8 (limit noted when L13 was built) | none | Open. Not met in F1: the fixture's Back switches the tab each time, so the second Back put it back (observed in the tester's screenshot). Not met in F2 or F3, run with Back closing the card | J4, J11, conflict 5 |
| L15 | Each drawer item needs its own visit: after the item's screen, Back closes the drawer, the visit ends as "a screen on the way here", and the next item waits. In R9, 6 visits for 6 taps. | R1, R3, R9, F2 | 3c6681b and d0988f9 made the return correct, not shorter | Open (not reached in F1). Reproduced in F2 and F3: 6 visits for the drawer's 6 rows (observed) | N1, N2, J7, conflict 11 |
| L39 | A card over a map that Back does not close, with no point outside it clear of the controls behind, has no way out the rules allow, so the recorder asks the tester to bring the phone back. Expected since a644da9 and 8df9921 took away the tap on the map; the register has to decide the way out. | F1 | none | Open, decided: the register's Decision 1 sets every way out to try before the tester is asked; built as fix 3 (fe0ab82). Not met in F2 or F3, run with Back closing the card: in F3 the fixture's switch line still read back_closes_card=true (observed), so fix 3 was not met. In F1 at 473.5 s the route planner chose Back on the card although Back had already failed there, and the route follower refused it (observed in the report; the cause checked in code). The planner now never chooses such a Back (checked by test, not checked on the phone). Fix 3 builds Decision 1: before the tester is asked, the place's own close control, the launcher entry and a restart of the app are tried (checked by fixture tests, not checked on the phone). Replay on the F1 trees: the layers card has no part the model named close, so the launcher entry and then the restart are the expected ways out (inferred) | J15, J17, K7, conflicts 4 and 9, Decision 1 |
| L48 | The Back sent on the full-screen prompt was judged against the drawer: the run status says "The starting screen was not confirmed: Back left Overlay 10 shown", where the starting screen was the drawer, but the drawer had closed when its row opened the prompt. An overlay is transient, so nothing returns to it, and the drawer was never a possible result (observed in the report and the exploration notes). It changed no step, as the prompt was then investigated where it was (observed). | F3 | none | Open | J8, J9, J10, conflict 3 |

### Content position and the layout-change stop (register conflicts 6 and 7)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L16 | A panel the app moved to show the focused item stopped the swipe and Tab passes as a layout change. | R1 | 4f0d73e | Partly in R2 (Tab went on, swipe did not) | A17, M8 |
| L17 | A swipe after which TalkBack scrolled a container stopped as a layout change, before or without a focus move. | R2, R3 | 9d2f8ef, which failed in R3, then 801f69b | Confirmed in R4 | M9, M10 |
| L18 | A list inside followed content moved with it and stopped the pass. | R2 | 6cae998 | Partly in R3 (got further, then L19) | M11 |
| L19 | A pager inside followed content sent a scroll event of no distance and stopped the pass. | R3 | ddcc3fd, then 165499f | Confirmed in R4 | M12 |
| L20 | The layout settled a few pixels after a return (2, 8, 4, 9 and 15 pixels across rounds) and testing stopped. | R1, R2, R3, R4 | 6a4b191 | Not reported as a stop in R5 to R9 (inferred from the reviews) | M7 |
| L21 | Putting a moved sheet back stops several pixels off and testing stops: 14, 2 and 10 pixels in R4; 10, 8 and 13 in R5; 10 in R8. In F1 drags that did not reach the sheet's end moved it 20 pixels less than sent, the fixture's set loss. | R4, R5, R8, F1, F2 | f5da0c4, then f7326b1 | f5da0c4: put-backs landed exactly in R7 (observed), but a miss came back in R8. f7326b1 not tried: in F1 and F2 the put-backs ended exactly, by a scroll action after drags 20 pixels short | M2, M7, conflict 6 |
| L22 | A put-back that left the content 1 pixel off skipped every tap and ended the exploration. | R6 | e854af1 | Not tried (R7 put-backs were exact; not met in F1 or F2) | M7, conflict 6 |
| L23 | On a screen with a bottom sheet that scrolls with no scroll event, the swipe pass reaches few targets: 3 focus stops in R1; 1 of 13 targets in R8. | R1, R2, R3, R5, R8 | 4f0d73e, 9d2f8ef, 801f69b, 68d86e2 | Open: the stop is now named correctly, but the targets are still not tested by swipe. Not reproduced in F1: mapping stopped at its first step as a layout change, as on the real app, but the swipe pass reached all 4 sheet rows the model proposed (observed). Whether it reached rows below the visible part is not checked. Not reproduced in F2: the same on home, and on the Lines tab the swipe pass reached the 4 line rows proposed (observed). Not reproduced in F3: the swipe pass reached the home targets (observed) | A16, M8 to M12, conflict 7 |
| L24 | Put-backs are slow: 7 to 9 setup inputs each. In F1, 4 before each direct-touch pass. | R7, R8, F1, F2 | none | Open (efficiency, not a fault). In F2, 4 in each mapping's put-back and before each of 3 direct-touch passes (observed). In F3, mapping on home stopped at step 3 as a layout change, with 4 put-back inputs (observed) | M1, M2, conflict 6 |
| L40 | Mapping and put-back drags started inside the sheet container's bounds but above the panel that moves, on the map: in F1, 6 drags started at the same point, 4 in mapping and 1 in each put-back before direct touch, and nothing was seen to move. On a real map such a drag moves the map. In F2, 7 drags started on the map, at (540, 790) and (540, 563): 2 in each of 2 mappings and 1 in each of 3 put-backs before direct touch, and nothing moved (observed). In F3, drags again started at (540, 563) and (540, 790), 7 in all, and 5 at (540, 461) or (360, 461) (observed); whether each point was on the map in F3 is not checked. | F1, F2, F3 | none | Open | L7, H7, conflicts 6 and 8 |
| L41 | A gap smaller than what the shortest drag moves was not closed. For a 23-pixel gap, mapping sent 11 inputs both ways, including two scroll actions forward that moved the content 712 and 918 pixels further off, and ended at the sheet's down position, not the layout first seen. The 23-pixel gap came from a fault in the fixture (fixed in 7d4e0dd), but gaps of that size come from real put-backs too (L21). Whether the scroll actions forward were meant as "further from the start first" steps is not checked. | F1 | none | Open. Not reproduced in F2, as no gap that small came up: with the fixture's start fixed, each 20-pixel gap was closed by a drag further from the start, then a scroll action back (observed) | M1, M2, conflict 6 |

### Drawn content and taps outside panels (register conflicts 8 and 9)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L25 | Steps named the map drawn under a floating button, so taps on the button read as taps on the map. | R7 | e79d4ca | Not checked (the F1 report does not show step names) | H7 |
| L26 | The tap outside a card over a map landed on the map and opened a new screen. | R8 | a644da9 | Met on the fixture in F1, F2 and F3: no point outside the card was clear of the controls behind, so no tap outside was tried (observed). Not tried on the real app | H5, H6, conflict 9 |
| L27 | A direct tap hit a map marker the model proposed, and a route step tapped the map. | R8 | 8df9921 | Met on the fixture in F1 for direct touch: 2 markers were skipped as drawn content (observed); in F2 and F3, 3. Route steps not checked. Not tried on the real app | H7, K5, conflict 8 |
| L28 | The drawer's dimmed backdrop, which has no node, is filed under the screen behind "where its taps were tested", and is never tapped. | R1, the R9 report (observed; which of its two recordings not checked), F2 | none | Open (not reached in F1). Reproduced in F2: the model's "Dimmed area to close menu" was filed under home and not tapped (observed). The drawer's tap outside was not tried either, as no point outside the panel was clear of the controls behind, because the backdrop has no node and the map counts as on top there. Reproduced in F3: "Close menu scrim" was filed under home, behind the panel, and not tapped (observed) | H8, conflict 9 |
| L29 | The wording of the drawer's tap outside is inaccurate. | R8 | none | Open (not reached in F1; not met in F2 or F3, as no tap outside was tried) | H5, conflict 9 |
| L46 | A model-proposed point on the sheet's handle was skipped as drawn content, though the sheet's panel is drawn over the map there (from the fixture's code and the point). Explore by Touch at the point also reached the map. Whether the recorder's tree lists the panel at that point is not checked. | F2, F3 | none | Open, cause not checked. Reproduced in F3: the drag handle was skipped as drawn content and Explore by Touch reached the map there (observed) | H7, B5, conflict 8 |

### Explore by Touch (register group G)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L30 | In an open drawer, only 1 of 12 points gave a focus tied to an item; at others TalkBack reached the list or no focus event came. Swipe and Tab reached every row. Cause not known: the recording's events were not available. | R9 | none | Open, cause not checked (not reached in F1). Not reproduced in F2: Explore by Touch reached all 6 of the fixture drawer's rows (observed), and again in F3, so the fixture does not yet build the real app's cause | G1, possibly conflict 1 |
| L31 | On the map's floating buttons, Explore by Touch reached only a view covering the whole app window. Cause not checked; possibly drawn content. | R8, R9 | none | Open, cause not checked. Not reproduced in F1: Explore by Touch reached both of the fixture's floating buttons (observed), so the fixture does not yet build the real app's cause. Not reproduced in F2 on the buttons; the same message came at the drawer's dimmed backdrop, a point with no node, where it is correct (observed) | G1, G3, conflict 8 |

### Putting values back (register H4)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L42 | Putting a switch back after its direct tap stopped testing with "Android reported an unexpected action (TYPE_VIEW_CLICKED)", so the card's other 3 switches were not tapped. The check after the put-back tap expects no click, so the tap's own click stops it (checked in code: `AndroidValueRestore` passes no expected click). | F1, F2 | 933ed90 | Not tried. Reproduced in F2 the same way (observed). 933ed90 makes the check expect the single click whose source covers the tapped point; a fixture test with a switch that sends a click fails without it and passes with it (checked by test). Met on the fixture in F3: the switches were put back and checked, with none left changed (observed). Not yet run on the real app | H4, input stop guards |

### Which targets are tapped (register H9)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L44 | A target is skipped by direct touch when its label holds a word from a fixed list, whatever the project's instructions say. In F2 the prompt's "I accept the terms" was skipped as "a consequential action" though the instructions said every control may be tapped (observed). The list matches spellings: it holds "favorite" but not "favourite", so "Add favourite place" was tapped (checked in code). | F2 | none | Open, decided: the register's Decision 2 keeps the skip unless the tester allows the tap, asked once when nothing else is left, and matches word forms. Fix 4, 1eb3a07, builds it: in an exploration a target skipped for a risky word is held back, the tester is asked once at the end with each listed, and only allowed ones are tapped; the matcher catches regular endings, British spelling and paid, sent and bought (checked by fixture tests, not checked on the phone; the window's prompt checked by build only). Replay of the matcher on the recorded trees and 21 reports: "Add favourite place" and "Saved places" are now caught, and so is the real app's "Favorites" tab, which an exploration now holds back for permission (checked by replay). Met on the fixture in F3: "Add favourite place" (favorite), "Saved places" (save) and "I accept the terms" (accept) were held back, the tester was asked once and allowed all 3, each was tapped, what they opened was explored, and the checkbox was put back (observed) | H9, J18, Decision 2 |
| L49 | A control the model named as closing its place was tapped before the place's other controls. On the account prompt, Close was the first direct tap; it closed the prompt and ended the visit, so Continue needed a second visit, and "I accept the terms", held for permission, a third (observed). One visit and its route were spent only because of the order (inferred). | F3 | F3 fix, 7765479 | Not tried. The F3 fix taps a place's close control after its other direct-touch targets: a target whose label names closing, cancelling or dismissing, or whose node the close-control rule (J17) takes as the place's close control, comes after links and text fields, which already came after other controls. A fixture test with a named Close, a Cancel, an image button in the top right corner and a plain prompt fails for the first 3 without it and passes with it (checked by test) | H, N1, N2 |

### Stop guards and later visits (register groups A and N)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L45 | On a page with a longer line of text, the swipe pass stopped after 2 swipes on "app picture changed substantially", 9% of the picture near the bottom of the screen. The later visit ran only the methods that had not begun, so the page's Return was never tested by swipe (observed). The cause of the change is not checked; TalkBack's speech output shown on screen, larger than the part left out as speech output elsewhere in the run, is possible (inferred). | F2, F3 | none | Open, cause found in F3. Reproduced in F3 on the About page, with the same 9% in (155, 2037) to (925, 2282) after 2 swipes (observed). The change was TalkBack's speech output box: the frame before the second swipe shows a one-line box at the bottom for "Return. Button. Window About", and the frame about 0.5 s after it shows a seven-line box for the page's long line of text, which TalkBack began speaking at 1624.69 s (observed in the frames and the speech channel). The box is not listed as a window in Android's tree, so it is not left out as a window above the app (observed in the trees). The picture check leaves out a change in step with TalkBack's speech only in tiles the motion watch already marked as moving (checked in code), and the taller box covered tiles the one-line box never had, so they counted as a change outside motion (inferred; each tile's state at that check is not checked). F3 fix, 7765479: changed tiles outside motion are TalkBack's speech output box when TalkBack began speaking after the picture of the last passing check and no later than this picture, every changed tile lies in the lower half of the app's window, and they reach its lowest quarter; tiles once taken as the box stay the box for the rest of the investigation while speech is collected, as the box shows until TalkBack has finished. They are left out and reported as speech output, not as motion. A test with a box drawn once at the bottom fails without it and passes with it; a box in the top half, one that does not reach the lowest quarter, one with speech that began before the last check, and one without speech collected still stop the check (checked by test). In F3 the second swipe was sent at 1624.65 s and speech began at 1624.69 s, and the area lies in the lower half and reaches the lowest quarter, so the fix would have let the check pass (inferred; the picture check was not replayed, as the frames are not in the recording file) | A5, N3, N5, conflict 14 |

### Report wording (register conflict 13)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L32 | One focus problem behind an open drawer was counted as three failures. | R1 | none directly | Changed: R9 reports such stops as "not a failure" or "for review". Not re-assessed against the strict-reporting rule | Report |
| L33 | A swipe that lost focus was blamed on content that moves by itself, though the quiet watch saw nothing moving. | R1, R5 | 68d86e2 | Not checked | E9 |
| L34 | Stop reasons used the placement's own numbering and a doubled full stop. | R5 | 14b9f4e | Not checked | P |
| L35 | Every return not by Back is counted "from the launcher entry", including returns by tapping a tab. | R9 (checked in code), F2 | none | Open (not reached in F1). Reproduced in F2: home's line says "6 by Back, 1 from the launcher entry", where the 1 was the return from the Lines tab by tapping Nearby (observed). Reproduced in F3 with the same line; the recording has no launcher input at all (observed), so the 1 is not a launcher return | P1, conflict 13 |
| L36 | A tree read used for matching was tens of seconds older than the picture. | R1 | 1dda262 | Confirmed in R2 | A20 |
| L37 | A window event from another app for a window no tree listed stopped testing. | R4 | 8c98397 | Not reported since (not checked in detail) | A13 |

### Faults in the fixture

These are faults in the fixture app, not in the recorder, and are not counted
as issues.

| Round | Fault | Fix |
|-------|-------|-----|
| F1 | The sheet panel started 23 pixels above its down position: a later layout made the container taller and the panel was not moved down with it (the 23 pixels observed; the cause inferred from the code). It gave the gap in L41. | 7d4e0dd |
| F2 | The drawer's rows sent no click event: each row removed the drawer inside its click handler, and Android sends the click event after the handler returns, from a view no longer attached (the handler checked in code; the dropped event inferred from Android's view code). So in F2 none of the 6 rows gave a click to credit, and L5 was not tested. | e9d6746 |
| F2 | The answer key had one place for every page, inferred from another fixture. The run told the pages apart by title, with the stop pages as one item screen and the line pages as another (observed). | 7c73aa3 |

## What the ledger shows

### Counts

- 49 issues in nine real-app rounds and three fixture rounds. 30 fix commits
  were made from the real-app rounds, and 4 so far for issues from F1 and
  F2: 933ed90, 149f8c4, 90a5650 with fe0ab82, and 1eb3a07. The other
  changes after F1 and F2 were to the fixture.
- 11 fixed and confirmed by a later round: L1 to L4, L7, L8, L12, L17, L19,
  L36, and L10's c026755. 2 more partly: L16 and L18, each finished by later
  fixes. L20 is inferred fixed, as no later review reported it.
- 8 fixes are not tried on the real app: L13, L22, L26, L27, f7326b1 for L21,
  0f7e838 for L10, 933ed90 for L42 and 149f8c4 for L5, L6, L38 and L43.
  In F3, 933ed90 met on the fixture for L42, and 149f8c4 for L6, L38 and
  L43, but not for L5, which came with another message. 3 of them, for L13,
  L26 and L27, met on the fixture in F1, and L26 and L27 again in F2 and F3.
  4 are not checked in later reports: L25, L33, L34 and L37.
- 25 are open with no fix or no working fix: L5, L6, L11, L14, L15, L21, L23,
  L24, L28, L29, L30, L31, L35, L38 to L42 from F1, L43 to L46 from F2, and
  L47 to L49 from F3.
  L32 needs a fresh assessment. L39 and L44 have a decided rule in the
  register, built as fix 3 (fe0ab82) and fix 4 (1eb3a07) and not yet tried on the phone. L42 has a fix, 933ed90, and L5, L6, L38 and L43
  have one, 149f8c4. Neither is tried yet, and these issues stay open until
  a round confirms them.

Each round found new issues while fixing earlier ones, so the open count did
not fall. After R9, 13 were open and 6 fixes waited for a case. F1 added 5
open issues, and stopped before the drawer, the prompt, the second tab and the
pages, so L5, L6, L11, L15, L28 to L30 and L35 were not reached. F2, with
Back closing the card, reached every place but the Search page. It
reproduced L11, L15, L28, L35, L38, L40 and L42, did not reproduce L6 as
ambiguity, L23, L30, L31 or L41, and added 4 open issues. A fault in the
fixture kept it from testing L5.

F3, at 7bd3e4a with all four planned fixes, finished with no place left to
visit, Search included. Fixes for L6, L38, L42, L43 and L44 met on the
fixture. L5 did not: the drawer rows' clicks came with no source. L39 and
fix 3 were not met, as Back still closed the layers card. It reproduced
L11, L15, L28, L35, L45 and L46, did not reproduce L23, and added 3 open
issues, L47 to L49, so the open count rose by 3. None of the met fixes is
closed, as the ledger closes an issue only on the real app.

Four fixes were built from F3, by the tester's decisions on the F3 review:
for L5, L45, L47 and L49, in 7765479. Each starts from a test that
fails on the old code. L48 has no fix yet. For the next fixture round the
fixture is started with its switches reset, so Back no longer closes the
layers card and L39 and fix 3 can be met.

### Where issues come back

Issues are not spread evenly. Grouped by the register's jobs:

| Job | Issues | Rounds with an open issue in this job | Fix commits |
|-----|--------|---------------------------------------|-------------|
| Content position and the layout-change stop (conflicts 6, 7) | L16 to L24, L40, L41 | R1 to R8, F1 to F3 | 11 |
| Getting back (conflicts 3, 4, 5, 10, 11) | L11 to L15, L39, L48 | R1 to R4, R7 to R9, F1 to F3 | 5, with fe0ab82 and 90a5650 |
| Drawn content and taps outside (conflicts 8, 9) | L25 to L29, L46 | R1, R7 to R9, F2, F3 | 3 |
| Where a tap went (conflict 2) | L7 to L10 | R1, R4, R5, R7 | 6 |
| Telling screens from overlays (C8, conflict 4) | L47 | F2, F3 | 0 |
| Which node is the control (conflict 1) | L4 to L6, L38, L43 | R1, R8, R9, F1 to F3 | 2 |
| Putting values back (H4) | L42 | F1, F2 | 1 |
| Which targets are tapped (H9) | L44, L49 | F2, F3 | 1 |
| Stop guards and later visits (groups A and N) | L45 | F2, F3 | 0 |
| Report wording (conflict 13) | L32 to L35 | R1, R5, R9, F2, F3 | 1, with 68d86e2 counted under content position |

Three things stand out:

1. Content position had an open issue in every round up to R8, and has had 11
   fix commits.
   Each fix added an exception or a rebase for one recorded case (register
   conflict 7), and the put-back misses (L21) came back after f5da0c4 seemed to
   fix them.
2. L11 was seen in five rounds and was judged the app's own behaviour each
   time until it stopped a visit in R9. Judging it the app's behaviour was right
   for the finding, but the recorder still needed a way to leave such a place.
   It had none, because only Back is used to return (register conflict 4).
3. Control identity had only one fix until 149f8c4, but its open issues (L5, L6, and
   possibly L30) cost the most coverage in R9: every row of the drawer and the
   prompt's controls went uncredited or untested. In F2 the same job gave
   L38 again and L43, and L43 shows the result turning on the model's
   wording of a row.

### Fixes that are not tried

Eight fixes have not met a case on the phone. A phone run cannot be planned to
meet them, as the app decides which screens come up in a given state. This is
the main case for fixture screens: each untried fix gets a fixture screen that
meets it every time.

## How the ledger is used from now on

1. Each new round adds its issues here, with the round, the evidence and the
   register entry, and updates the status of the issues it met.
2. A change is built only for an open issue in the ledger, starting from a
   fixture screen that shows it failing.
3. A change is done when its fixture passes, the recorded rounds replay with no
   new difference, and the ledger's open count does not rise.
4. An issue is closed when a phone round meets it with the fix in place.

The first fixture screens, from the open issues:

| Fixture screen | Open issues it covers | Untried fixes it meets |
|----------------|-----------------------|-------------------------|
| A drawer of unlabelled clickable rows with a dimmed backdrop, whose rows open screens | L5, L15, L28, L29, L30 | none |
| A full-screen prompt in its own window that ignores Back and has a close control, with a checkbox and button drawn as holders | L6, L11 | none |
| A map drawing surface with floating buttons, a card over it, and markers | L31 | L26, L27, L25 |
| A screen with a bottom sheet that scrolls with no scroll event, with a switchable fling overshoot | L21, L23, L24 | L21 (f7326b1), L22 |
| A tab bar whose tabs change state, with a panel whose Back changes the tab | L14, L35 | L13 |

All five are built as one home screen and its places in the explore fixture
app, [android/explore-fixture](../../android/explore-fixture/README.md),
which has a switch for each hazard and gives the correct result for each
target and method. Its first run, F1, with the default switches, stopped on
the layers card (L39), so only the map, card and sheet screens were met. Its
second run, F2, with Back closing the card, reached the drawer, the prompt,
the tabs and the pages.
