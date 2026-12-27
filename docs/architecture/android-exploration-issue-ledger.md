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
- The test-side twin of the explore fixture, `Twin` in the Seen in column: a
  whole exploration of the fixture's places run in the test suite with a stub
  model and no phone. An issue it finds is checked by test, not seen on a phone.
- The corpus checks, `ExploreReplay checks`, run over the recordings of F1 to
  F5 and one real-app recording after F5. They read the trees, Android events
  and the explorer's records, and find an issue's shape in rounds whose reports
  did not show it (observed in the recordings). The checks and their results are
  in [issues grouped by cause](android-exploration-issue-groups.md).
- The [fixture hazard review](android-explore-fixture-hazard-review.md),
  `Review` in the Seen in column: each part of the explore fixture checked
  against the recorder's code for how the exploration may fail on it. An issue
  it finds is predicted, and its evidence is the code and the fixture's source.
- Replays of a recording with the model asked, `Replay` in the Seen in column:
  the replay tool sends the recording's own pictures and trees to the model
  at each recorded decision. An issue it finds is observed in the model's
  answers, not on a phone.
- Building a Phase 1 step, `Build` in the Seen in column: an issue found while
  building a shared means of the [plan](android-exploration-pre-retest-plan.md),
  from its tests and from a check on a past recording's pictures with no model
  asked. It is predicted for the explorer, which does not use the means yet.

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
| F3 | 24 Dec | 7bd3e4a | 1 on the explore fixture, Back still closing the layers card from F2, other switches default, finished with no place left to visit | 7765479 |
| F4 | 24 Dec | abf047a | 1 on the explore fixture at abf047a with its switches reset, so Back does not close the layers card, finished with no place left to visit | dd51857, cc89abe |
| F5 | 25 Dec | 30ba3eb | 1 on the explore fixture at 30ba3eb, default switches, finished by itself after about 35 minutes | Phases 0 to 2 of the pre-retest plan, run in F6 |
| F6 | 26 Dec | 7ad1d22 | 1 on the explore fixture, default switches, finished by itself after about 35 minutes ([review](android-exploration-failure-review-f6.md)) | none yet |

The recorder versions for R6 to R9 are inferred from the build scripts made
before each round. F4's is inferred the same way: the abf047a fixture and
recorder builds were made 23 and 11 minutes before the run began, and the
recording file holds no commit. F5's is observed in the About page's text,
which gives the build.

## Status terms

Each issue has one counted status, given in the table at the start of
[Counts](#counts). The issue's status cell keeps the history of its rounds and
fixes; older cells use "Not tried" for a fix with no case yet and "Open" for an
issue with no fix, and the counted status replaces those words in the counts.
The counted status is set by the issue's latest fix and the latest round that
had a case for it. A fix replaced by a newer one takes the newer one's status,
and a fix met on the fixture that a later round shows failing is Failed.

- Confirmed: a later round on the real app showed the fix working (observed).
  The issue is closed.
- Partly or inferred: a later real-app round showed the fix working in some
  cases, and a later confirmed fix finished it, or no later review reported it
  again (inferred). Counted as closed, on weaker evidence than Confirmed.
- Met on the fixture: the latest fix acted as designed in a fixture round
  (observed), and no later round showed the fault with it in place. The issue
  stays open until a real-app round confirms it.
- Failed: a round showed the same fault with the latest fix in place
  (observed). Open.
- Fix built, not shown: a fix is built, but no round since has had a case for
  it, or the round's review did not check it. Open.
- Needs assessment: the behaviour changed, but has not been judged against the
  current rules. Open.
- No fix: seen in a round, by the test-side twin or in a replay, with no fix
  built for its cause. Open.
- Predicted, no fix: found by reviewing the fixture and the recorder's code,
  before any round shows it (decided 25 Dec), so that failures are predicted,
  not only reacted to. Open. It keeps its number when a round shows it, and
  its status then says which round. A predicted issue with a fix built is
  counted under that fix's status, and the counts also give predicted issues
  separately.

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
| L5 | A direct-touch click on unlabelled rows is not credited: "the matched Android node was not uniquely identified". In R9 these were the drawer's rows; the R8 report has the same message at 4 points, on a screen not checked. | R8, R9 | 149f8c4, then dd51857 | Not tried. Not reached in F1. Not tested in F2: the fixture's drawer rows sent no click event at all, a fault in the fixture fixed in e9d6746. 149f8c4 looks for the click's source in the tree read just before the tap when the starting tree has no node for it, as after a put-back that left the content a few pixels off; a fixture test fails without it with the same message and passes with it (checked by test). That this was the cause on the phone is inferred, as the recordings were not replayed. Not met in F3, with a new message: all 6 rows gave "Android reported a click, but its source could not be tied to the sampled point". Each click event came with no source: for Notifications, a LinearLayout click with the text "Notifications" and no source node (observed). The row has no text of its own, as its text is in its child, so the rule that ties a sourceless click to a node by class and text found none (checked in code). The drawer was gone when the source was asked for, as the fixture removes it on the next frame with no closing animation, where a real drawer animates (inferred). F3 fix, 7765479: a sourceless click whose text matches no node's own text is tied to the one visible node in its window, of its class and covering the point, with no text of its own whose children's text, joined in the tree's order, is the click's text, as Android fills a view group's click event; a fixture test fails without it with the F3 message and passes with it, and a joined text that two rows share, or a row away from the point, is still not tied (checked by test). The fixture's drawer now slides away over 250 ms before a row's page opens, as a real drawer does (checked in code; the fixture not built here). Partly on the fixture in F4: 5 of the 6 rows were credited with a click on the matched node, each click coming with its source, as the drawer now stays attached while it slides away (observed), so 7765479's rule for a sourceless click was not needed and was not met. The first row, Notifications, gave the old message. Its click event's source had the bounds [37, 317, 690, 454], 2 pixels left of [39, 317, 692, 454] in the starting tree and in the tree read just before the tap (observed in the event and the trees): the drawer had begun to slide away when Android was asked for the source (inferred). The source still covered the point, so it was not taken as moved off it, and the lookup by identity and bounds found no node in either tree, while all 6 rows share one view id (checked in code). Not tried on the real app. F4 fix, for the condition that the click's control is moving or going when Android reads its source: a source whose bounds are no node's in the tree read before the tap, though it still covers the point, is tied by its window, class and text, or its children's text, to the one node that covers the point; a source that matches one node exactly is still taken as itself. Tests: a source shifted left, right and down, an exact source, two rows of one text, a source elsewhere and a relabelled row (checked by test). Not checked on the phone. F5 and F6: not checked in the reviews | D8, conflict 1 |
| L6 | On a full-screen prompt, a checkbox and a button each had two close candidates, a holder and the control inside it, so both were skipped as ambiguous and got no swipe or Tab credit. | R9 | 149f8c4 | Not tried. Not reached in F1. Not reproduced as ambiguity in F2: the checkbox matched the CheckBox and Continue matched the text inside its holder, each got swipe, Explore by Touch and Tab credit (observed), and Continue's click went to L43. Met on the fixture in F3: the checkbox and Continue were each credited with a click through the control holding the matched node (observed). 149f8c4 matches close candidates that are one line of nodes to the one a tap at the proposal's centre reaches; a fixture test with a check box inside its clickable holder fails without it and passes with it (checked by test) | D1, conflict 1 |
| L38 | A clickable search row and the bar holding it, which has no click action and is wider, were two close candidates, so the search row was skipped by direct touch and got no swipe or Tab credit. | F1, F2 | 149f8c4, then dd51857 | Not tried. In F2 it kept the Search page from being reached (observed). 149f8c4 matches the proposal to the clickable row a tap at its centre reaches; a fixture test with a clickable row inside a bar with no action fails without it and passes with it (checked by test). Met on the fixture in F3: Search places was matched and clicked, and the Search page was reached (observed). Failed on home in F4, for a cause 149f8c4 does not cover: the model's box for Search places, [28, 76, 972, 131], covered the whole bar with the menu button in it, so the bar, node 5, was the one clear match and not a close candidate (observed in the report). Node 5 cannot take focus, TalkBack focus or a tap; the tap at its centre, Explore by Touch and TalkBack's focus all reached the search row, node 7, which holds the text "Search places" (observed in the trees and events). So the tap gave "Click on another starting node" and swipe and Tab found nothing to credit. On the Lines tab the model's box was the row's own, [132, 77, 970, 131], and all four methods were credited, so the result again turns on the model's box (observed) F4 fix, for the condition that a match is a node a person cannot reach on its own: such a node, a holder with no action, focus or words of its own, or words inside a control focused or tapped as one item, is never the match. The proposal is the control a tap at its centre reaches, or the node TalkBack reads there, when that node has the proposal's words, and has no clear match otherwise. Tests: a box round the holder, the control, both or the words, a longer name, another control's name and no name, the tab bar as a whole and one tab, and a heading row (checked by test). Not checked on the phone. F5 and F6: not checked in the reviews | D1, conflict 1 |
| L43 | A direct tap on a row whose match was the text inside it gave "Click on another control": the row holding the text got the click, and a click on a holder counts as elsewhere. In F2: the 4 sheet rows proposed on home and the prompt's Continue. On the Lines tab the model named both lines of each row, the match was the row itself, and each got Click, so the result depends on the model's wording (observed). | F2 | 149f8c4 | Not tried. 149f8c4 credits a click on the control holding the matched node as that control's click; a fixture test with a row holding the matched text fails without it and passes with it, and a click from a container round several rows is still elsewhere (checked by test). Met on the fixture in F3: the home sheet rows and the prompt's Continue were credited through their holder (observed) | D8, D6, conflict 1 |

### Telling screens from overlays (register C8 and conflict 4)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L47 | Whether a new full-window page is a screen or a full-screen overlay is the model's call, and it changes from run to run. Android reported each fixture page as a new activity, and the account prompt as android.app.Dialog (observed in the window events), and the answer key lists the pages as screens. In F2 the model called 8 of the 9 pages and the Search page screens and 1 page a full-screen overlay; in F3 it called all of them full-screen overlays, mostly with medium confidence, naming the Return button (observed). No code that places or names places changed between the two runs (checked in code). The placement question tells the model that a view filling the screen with its own close control or back arrow is a full-screen overlay (C8, checked in code), and Android's window class is not given to it, so a page with a Return button can go either way (inferred). A page judged an overlay is treated as transient, which bears on routes and returns (inferred; no effect on F3's steps checked). | F2, F3 | F3 fix, 7765479 | Not tried. The F3 fix lets Android decide where it can, before the model's answer is used: when the model calls a new place in a new window of the app an overlay or a screen, the class of the window's last state change is read with the resumed activity from Android's activity manager. A window of the resumed activity that fills the app's window layer as a screen is a screen; a window of another class over the resumed activity is an overlay over the last screen. Otherwise the model decides as before (checked by test). Replay on the decisions of F2, F3 and R9 (checked by replay, with the resumed activity inferred, as the recordings hold no activity-manager reading): in F3 the Search page and 8 pages, called overlays, become screens; the account prompt (android.app.Dialog) stays an overlay; 2 places in the home window stay the model's call. F2 is unchanged. In R9 a dialog window stays an overlay and 3 activity pages stay screens. The prompt's tree lists its window as a screen layer like the pages (observed), so the window layer alone cannot tell them apart. Met on the fixture in F4: the Search page and the 8 pages from rows were screens, and the account prompt an overlay in its own window (observed). Not tried on the real app Gate F6 re-ask on 26 Dec, model alone, with no activity-manager reading: F2 and F4 had every page a screen; F3 had 7 pages and F5 8 pages full-screen overlays, each with medium confidence (observed in the replay). F6: met on the fixture, live, with every page a screen and every overlay an overlay (observed) | C8, B, conflict 4 |
| L50 | The model's whole answer about a place was refused because one of its state values was 163 characters, over the limit of 120, so the place got no name from it: the About page has no name in the report (observed in the answer and the report). The placement question is asked again with the broken rule named when its answer breaks a rule; the question that names a place and its states is not, and its answer is dropped whole (checked in code). | F4 | dd51857 | Open. F4 fix, for the condition that any model answer can be refused for its form, swept across every question held to a form: screen understanding, picker, moving content, route control, focus, target proposals and the list question now ask again at once with the last answer and the rule it broke, with the exact fault named, as placement does, until an answer is in form or breaks a rule it broke before, which is no progress, when the caller's disclosed fallback holds. Nothing is repaired, and each answer not used is reported with its fault. Tests for each question, and that an answer in form is not asked again (checked by test). Not checked on the phone. Gate F6 re-ask on 26 Dec: every one of the 4 answers about the About page, in F2 to F5, broke the limit again, at 129 to 162 characters, so the model breaks this rule here every time (observed in the replay; whether the live ask again gets an answer in form is not checked, see L76). F6: not exercised; the About page's first answer was in form (observed) | C4, B15 |
| L76 | The replay's naming question is not asked again when its answer breaks a rule of its form, as the live explorer's has been since dd51857, so a replay shows a place with no name where the phone would ask again: the About page in the Gate F6 re-ask of F2 to F5 (observed in the replay; checked in code, `ShadowReplay.Understand`). A fault in the replay tool, not in the explorer. | Replay | none | Open | C4 |

### Where a tap went (register conflict 2)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L7 | A drawer item that opened a place was counted as closing its panel; the Back after it was reported as going astray; an overlay's close control was counted as opening another screen. | R1 | 3c6681b, then d0988f9 for items that open another window | Partly in R2, confirmed in R3 | H10, J9, J10 |
| L8 | A card over the home screen closed during mapping's setup input, and the home screen was read and tested under the card's name. | R4 | 46cc194 | Confirmed in R5 (observed: reports say where mapping left the phone) | B16 |
| L9 | A panel a tap opened late was missed, and the next tap was taken as changing the screen. | R5 | fa491f5 | Partly: in R7 the same panel was missed for another cause (L10) | A19 |
| L10 | The model placed a new panel correctly, but its answer was refused for being 1 character over a length limit, and the tree rules, which found no panel, decided. | R7 | 0f7e838, c026755 | c026755 confirmed in R8 (the panel was found by the new rule); 0f7e838 not tried | B15, C4, conflict 2 |
| L54 | A held tap was sent at the point stored on the target's first visit: at 1791.4 s, step 529, the visit that sends only pending taps tapped (540, 1642) for the held "Add favourite place", where it was with the sheet down, but the sheet was raised (tree 1155: the target at y 481 to 534), so the tap reached "Next in 24 min" and opened Stop details (observed). The plan starts each target's box from the model's box on the first visit's picture and narrows it to the node only where they overlap; the node had moved clear of the old box, so the old box was kept (checked in code). A control with no node would depend on the picture alone, so a fix from the tree only would not cover it (inferred). | F5 | Rule A part A1 | A fix, Rule A part A1, is built: on the visit that sends the pending taps, each control is found again in the current picture, by picture relocation where its place looks different, and tapped where it is now; a control not found, or not found uniquely, is not tapped, with the reason recorded (checked by test on the twin, with no node and with one). Not run on the phone. Open. The path dates from 30 November and 1 December; 1eb3a07 sent held taps down it (checked with git blame). In F4 the same tap landed, with the sheet down (observed). The recording cannot show this shape, as each step names the item on top at its point, not the planned target. Reproduced on the test-side twin on 26 Dec, with the sheet raised when the tester is asked: the held tap for a control with no node was sent at its old point and reached the row now there; for the control with a node, see L73 (checked by test, Phase 2 tests that fail on the code before Phase 2). F6: met on the fixture: step 530 at 1960.8 s tapped Add favourite place at (540, 531), where the raised sheet had moved it from y 1651, and Android reported a click on the matched node (observed) | Rule A of the F5 review, H9, J18, conflict 2 |
| L55 | The report credited the mis-tap of L54 to the planned target: target 9, "Add favourite place", Direct touch "Click", "then tapped with the tester's permission", though its expected result was never met and the step named another control (observed). The result is filed under the planned target (inferred). | F5 | none | Open, cause not checked in code. Since 1dfd286 (Phase 1 step 3), each step records its planned target beside what the latest reading showed on top at its point, and an outcome record names what came of the tap, so the next round can tell a mis-tap from the planned one (checked by test; not yet on the phone). F6: not checked; whether the held tap's credit is right is Rule B's, for F7 | Rule B of the F5 review, H10, conflict 2 |
| L62 | A route step taps its control where the tree finds it again, after checking only that the point is not on drawn content (checked in code). A control under something drawn over it, such as a floating button under a raised sheet, is tapped through it, and the tap reaches the cover, which may open another place. | Review | Rule A part A2 | A fix, Rule A part A2, is built: a route step whose control's point the latest reading shows under a layer it does not lie on is not tapped, and every route through it stops (checked in code; no twin test reaches this case yet). Not run on the phone. Predicted, not seen on the phone. In F5 no route step went to the layers card while the sheet was raised (observed in the steps). F6: not checked | Rule A of the F5 review, HR3 of the hazard review |
| L63 | A view that takes touches but has no words and no declared action counts as see-through when the recorder works out what is on top: the test counts only nodes with words, or that are clickable, long-clickable, focusable, checkable or editable (checked in code). So on a card's padding the item on top is the control under the card, and on a drawer panel's empty area it is the backdrop, whose tap closes the drawer. A tap or drag planned there reaches something else, and the step is named for it. | Review | none | Predicted, not seen on the phone. The fixture's card, drawer panel and sheet panel each take touches with no click flag (checked in the fixture's source) | Rule A of the F5 review, HR12 |
| L70 | Picture relocation (Phase 1, step 2) finds a box only when every tile of the box is as it was. A control whose own words change while it stays shown, such as a row with a live arrival time or a counter, is then not found, so a stored reading cannot be confirmed for it (checked by test for one changed character in the box; the live-time case is inferred). Words that change in a neighbour, inside the margin only, do not lose the box (checked by test). | Build | none | Predicted, not seen on the phone. Phase 2 must say what each site does with "not found" for a control the model may still see, such as asking the model where it is now | HR4, HR10 |

### Getting back (register conflicts 3, 4, 5, 10 and 11)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L11 | Back sent to a full-screen prompt in its own window leaves it shown. In R2 to R7 this was judged the app's behaviour and handled; in R9 it stopped the drawer's first visit. No return path uses the prompt's own close control. | R2, R3, R4, R7, R9, F2, F5 | 2523151 changed the wording only | Open (not reached in F1). Reproduced in F2: Back left the prompt shown and the drawer's visit stopped; the run went on only because the prompt was then investigated and its Close was one of its tested controls (observed). Fix 3 (Decision 1) adds the close control as a way off before the tester: in the F2 and R9 trees the model's close part matches one node named Close (checked by replay); checked by fixture tests, not checked on the phone. Reproduced in F3 the same way: Back left the prompt shown, the prompt was investigated where it was, and its Close, tapped as a target, closed it (observed). The close control as a way off was not needed, so fix 3 was not met. Reproduced in F4 the same way, with Close tapped last (L49); the close control as a way off was again not needed (observed) In the fixture since the F4 review, home's Add favourite place opens the prompt too, so its second arrival finds it investigated and the way off must be its Close. In the test-side twin the prompt was left by its Close at least twice in each of three timings (checked by test), not checked on the phone. Reproduced in F5: at 1042.9 s Back left the prompt shown, and the drawer's visit ended with its starting screen not confirmed; no return path used the prompt's Close. The prompt was then investigated where it was, and its Close, tapped as a direct-touch test at 1090.9 s, led home (observed). So the way off by the close control was again not met. F6: reproduced: Back on the account prompt at 1055.6 s left the prompt shown and Back was not sent again, and the prompt's Close was not used in the return (observed). No fix is built for the return's cause; fix 3 is a way off a stuck place, not a return path | J1, J17, C8, conflicts 3 and 4 |
| L12 | Tab raised the on-screen keyboard and the Back sent to close it closed the drawer behind it. | R4 | e9a4cd0 | Confirmed: the keyboard setting note appears in R5, R7 and R9 reports, with no keyboard stop since (observed) | F5, J14, conflict 10 |
| L13 | Back on a panel over a map changed the selected tab under it and left the panel open. | R8, F1 | 0feffcc | Met on the fixture in F1: Back changed the tab, the recorder sent Back again, and the card stayed open (observed in the report). Not met in F2 or F3, run with Back closing the card. Met again in F4: Back changed the tab, and Back again changed it back with the card still open (observed). Not tried on the real app | J11 |
| L14 | The Back-again rule does not tap a changed tab back. | R8 (limit noted when L13 was built) | cc89abe | Open. Not met in F1: the fixture's Back switches the tab each time, so the second Back put it back (observed in the tester's screenshot). Not met in F2 or F3, run with Back closing the card. Not met in F4, as the second Back put the tab back again (observed). Since the F4 review the fixture's Back moves the tab one way only (`back_tab_toggles` false), so a second Back cannot put it back. Measured failing in the test-side twin: the tab is not put back by tapping it, in both timings tried (checked by test). Fixed by cc89abe, not yet run on the phone: when Back leaves the phone on the place it was sent on with the selected tab moved, as the two trees show, the tab selected before is tapped, and Back is not sent again for it. Only a tab a person can see and tap is tapped: not inside the panel Back was sent on, not drawn under another item, not on a drawing surface, enabled, with a control there that declares a touch and no tap restriction. A tab that cannot be tapped, or whose tap leaves the tab still moved, is treated as any other state Back only changed (J11). Met in the twin with Back moving the tab one way, with Back toggling it, with the card over the tab bar, where the tab is not tapped, and with a tab tap that closes the card, recorded as the tap's return, not Back's, in both timings (checked by test). Met on the fixture in F5: at 233 s Back on the layers card moved the tab to Lines; at 259.5 s, step 78, the recorder tapped Nearby, and the placement at 266.7 s shows Nearby selected. The card then had no way off, and the app was restarted with no tester question, as expected (observed). The tab tap was recorded as a direct-touch test, not as returning (L59). Not tried on the real app. F6: met again: at 249.1 s, step 74, the recorder tapped Nearby to undo the tab change Back made on the Layers card, and the tap is recorded as returning, not as a test (observed) | J4, J11, conflict 5 |
| L15 | Each drawer item needs its own visit: after the item's screen, Back closes the drawer, the visit ends as "a screen on the way here", and the next item waits. In R9, 6 visits for 6 taps. | R1, R3, R9, F2 | 3c6681b and d0988f9 made the return correct, not shorter | Open (not reached in F1). Reproduced in F2, F3 and F4: 6 visits for the drawer's 6 rows (observed) | N1, N2, J7, conflict 11 |
| L39 | A card over a map that Back does not close, with no point outside it clear of the controls behind, has no way out the rules allow, so the recorder asks the tester to bring the phone back. Expected since a644da9 and 8df9921 took away the tap on the map; the register has to decide the way out. | F1 | none | Open, decided: the register's Decision 1 sets every way out to try before the tester is asked; built as fix 3 (fe0ab82). Not met in F2 or F3, run with Back closing the card: in F3 the fixture's switch line still read back_closes_card=true (observed), so fix 3 was not met. In F1 at 473.5 s the route planner chose Back on the card although Back had already failed there, and the route follower refused it (observed in the report; the cause checked in code). The planner now never chooses such a Back (checked by test, not checked on the phone). Fix 3 builds Decision 1: before the tester is asked, the place's own close control, the launcher entry and a restart of the app are tried (checked by fixture tests, not checked on the phone). Replay on the F1 trees: the layers card has no part the model named close, so the launcher entry and then the restart are the expected ways out (inferred). Met on the fixture in F4, twice, and the tester was not asked (observed). The first time, from home, the recorder opened the app from its launcher entry, the phone was still on the card, and it then restarted the app, which reached home. The second time, when the Lines tab's direct-touch pass tapped the layers button again, it restarted the app at once, without the launcher entry, and home came back on the Nearby tab, so the Lines state was lost (observed in the exploration notes). Not tried on the real app. Met again in F5: the restart was tried before any question to the tester (observed). F6: met again: the Layers card had no known way off at 492.9 s, so the app was opened again and then restarted, and home was reached at 508.2 s with no question to the tester (observed) | J15, J17, K7, conflicts 4 and 9, Decision 1 |
| L48 | The Back sent on the full-screen prompt was judged against the drawer: the run status says "The starting screen was not confirmed: Back left Overlay 10 shown", where the starting screen was the drawer, but the drawer had closed when its row opened the prompt. An overlay is transient, so nothing returns to it, and the drawer was never a possible result (observed in the report and the exploration notes). It changed no step, as the prompt was then investigated where it was (observed). | F3, F4 | none | Open. Reproduced in F4: "Back on Overlay 11 ... left the phone on it, not on Overlay 5, Fixture menu ... as expected" (observed) | J8, J9, J10, conflict 3 |
| L52 | Before looking for a way off a place with no known way off, TalkBack was turned off with no activity set, so the Explorer lane shows the input as "activity-not-known", twice (observed in the recording). The no-way-off branch turns TalkBack off before it sets the finding-place activity (checked in code). | F4 | dd51857 | Open. F4 fix: turning TalkBack off sets its own activity, which ends with the call, and both places that turn it off for one step use it; the exploration tests now fail if any input is sent with no activity (checked by test). Not checked on the phone. F6: met on the fixture: step 163, at 492.9 s, turned TalkBack off with the finding-place activity before the ways off, and every one of the 562 steps has an activity (observed in the recording) | Explorer timeline |
| L59 | Inputs sent while returning to the screen under test were recorded as tests: the Back again of 0feffcc as "Press Back, to test it by direct touch", with activity "testing-direct-touch" and evidence true, in F1 step 78 and F4 steps 73 and 287, and the L14 tab tap of cc89abe the same way in F5 step 78 (observed in the step records, found by the corpus checks). The same tab tap was recorded the same way in the 25 Dec fixture recording, step 78 at 248.3 s, Nearby tapped from the Map layers card (observed, found by the corpus checks in the step 3 replay comparison; the recorder build it was made with not checked). Each input takes its activity from the work in progress, set once where the work starts and held for the code it calls (checked in code: `AsyncLocal`); the return inside a direct-touch test sets none of its own (inferred). | F1, F4, F5, 25 Dec fixture recording | 1dfd286 (Phase 1 step 3) | Not tried. The held activity is removed: every send states its decision, and each return states Returning (checked by test, including a whole exploration of the test-side twin with no return recorded as evidence). No phone round before F6. F6: met on the fixture: all 26 returns, 23 Backs and 3 tab taps under J4, are recorded as returning with evidence false, and evidence is true only for the 389 steps of the four test passes (observed in the recording) | Rule D of the F5 review, Explorer timeline |
| L80 | After a return confirmed from the tree, the next steps carry the other screen's place and reading. The step's place, its reading and what the reading was read on are set only by a placement (checked in code, `Placed`), and a return confirmed by the tree makes none. In F6, 14 of the 16 testing steps sent just after such a return carry the wrong place: taps on the Lines rows, steps 417 to 431, are recorded on the Line details screen with its reading, and taps on home's stop rows, steps 171 to 175, on the Stop details screen (observed). Each tap hit its own control (observed), but Rule A judged them against a screen not shown (inferred). | F6 | Phase 2b L80 fix | Fix built, not shown. Built 26 Dec in Phase 2b: each place keeps, for each of its screen nodes, such as its tab states, its last placement's words, reading and the tree and picture the reading was read on; when the investigation confirms a return to the screen under test, the steps from then on take that screen's own, followed from there, and with none recorded on that node, the place's name and no reading, so another place's or tab state's reading is never lent to it. Phase 2b test 11 failed before the fix, 4 of 4 returns in each of two timing cases, and passes after it (checked by test). Predicted: after a return, a tap's drawn-content check now reads the screen under test's last reading, which may be older than the latest placement and is not followed for taps, as before for the latest placement; it can only allow a tap the tree refuses where the model read a layer over a drawing area at the point (checked in code). Not checked on the phone | Rule A, Rule D |
| L64 | An input sent while a panel is still closing can do nothing. In the fixture, while the drawer closes over 250 ms, Back, a menu tap and a row tap each do nothing (checked in the fixture's source). A route that taps the menu just after a Back would count a failure that is only timing, and a Back sent again once the drawer has gone leaves the app. How long the recorder waits after Back before its next input is not checked. | Review | none | Predicted, not seen on the phone. The Back-again shape of L59 is related (observed in F1 and F4) | HR15, L59 |
| L67 | A close control is found from the tree only: a node named close or cancel, or an X, or a node of an image class with no words in the top right quarter of the place; a part the model names as closing is used only when it is in the tree (checked in code). A close control with no node, or drawn by a view whose class is not an image class, is not found as a way off, and the top left corner is not tried for right-to-left layouts. | Review | none | Predicted, not seen on the phone. The fixture's prompt Close is labelled and has a node, so no round has met this | J17, HR18 |

### Content position and the layout-change stop (register conflicts 6 and 7)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L16 | A panel the app moved to show the focused item stopped the swipe and Tab passes as a layout change. | R1 | 4f0d73e | Partly in R2 (Tab went on, swipe did not) | A17, M8 |
| L17 | A swipe after which TalkBack scrolled a container stopped as a layout change, before or without a focus move. | R2, R3 | 9d2f8ef, which failed in R3, then 801f69b | Confirmed in R4 | M9, M10 |
| L18 | A list inside followed content moved with it and stopped the pass. | R2 | 6cae998 | Partly in R3 (got further, then L19) | M11 |
| L19 | A pager inside followed content sent a scroll event of no distance and stopped the pass. | R3 | ddcc3fd, then 165499f | Confirmed in R4 | M12 |
| L20 | The layout settled a few pixels after a return (2, 8, 4, 9 and 15 pixels across rounds) and testing stopped. | R1, R2, R3, R4 | 6a4b191 | Not reported as a stop in R5 to R9 (inferred from the reviews) | M7 |
| L21 | Putting a moved sheet back stops several pixels off and testing stops: 14, 2 and 10 pixels in R4; 10, 8 and 13 in R5; 10 in R8. In F1 drags that did not reach the sheet's end moved it 20 pixels less than sent, the fixture's set loss. | R4, R5, R8, F1, F2 | f5da0c4, then f7326b1 | f5da0c4: put-backs landed exactly in R7 (observed), but a miss came back in R8. f7326b1 not tried: in F1 and F2 the put-backs ended exactly, by a scroll action after drags 20 pixels short. Since the F4 review the fixture's panel rests only at whole steps of 7 pixels once moved (`panel_step_px`), so no put-back can end exactly and the few-pixels-off rule is forced; not yet run on the phone. | M2, M7, conflict 6 |
| L22 | A put-back that left the content 1 pixel off skipped every tap and ended the exploration. | R6 | e854af1 | Not tried (R7 put-backs were exact; not met in F1 or F2) Forced by the same fixture change as L21; not yet run on the phone. | M7, conflict 6 |
| L23 | On a screen with a bottom sheet that scrolls with no scroll event, the swipe pass reaches few targets: 3 focus stops in R1; 1 of 13 targets in R8. | R1, R2, R3, R5, R8 | 4f0d73e, 9d2f8ef, 801f69b, 68d86e2 | Open: the stop is now named correctly, but the targets are still not tested by swipe. Not reproduced in F1: mapping stopped at its first step as a layout change, as on the real app, but the swipe pass reached all 4 sheet rows the model proposed (observed). Whether it reached rows below the visible part is not checked. Not reproduced in F2: the same on home, and on the Lines tab the swipe pass reached the 4 line rows proposed (observed). Not reproduced in F3: the swipe pass reached the home targets (observed) | A16, M8 to M12, conflict 7 |
| L24 | Put-backs are slow: 7 to 9 setup inputs each. In F1, 4 before each direct-touch pass. | R7, R8, F1, F2 | none | Open (efficiency, not a fault). In F2, 4 in each mapping's put-back and before each of 3 direct-touch passes (observed). In F3, mapping on home stopped at step 3 as a layout change, with 4 put-back inputs (observed) | M1, M2, conflict 6 |
| L40 | Mapping and put-back drags started inside the sheet container's bounds but above the panel that moves, on the map: in F1, 6 drags started at the same point, 4 in mapping and 1 in each put-back before direct touch, and nothing was seen to move. On a real map such a drag moves the map. In F2, 7 drags started on the map, at (540, 790) and (540, 563): 2 in each of 2 mappings and 1 in each of 3 put-backs before direct touch, and nothing moved (observed). In F3, drags again started at (540, 563) and (540, 790), 7 in all, and 5 at (540, 461) or (360, 461) (observed); whether each point was on the map in F3 is not checked. | F1, F2, F3, F4, F5 | Rule A part A3 | A fix, Rule A part A3, is built: before each drag, the latest reading is followed to where its layers are now, by the picture of each layer's top edge and, where the picture cannot tell, by the tree's words nearest that edge; a drag does not start on a backdrop, on a drawing area, on a modal layer what it moves is not on, or within 12 pixels of a layer's edge, and a refused drag is moved along its line to the nearest start allowed (checked by test on the twin). Not run on the phone. Open. Reproduced in F5: on the return from Lines at 1429 to 1460 s, three put-back drags started at (540, 563), above the sheet's panel at y 1240 to 1254, on the map, and nothing was seen to move (observed). The corpus checks count the drags of this shape that moved nothing: 6 in F1 and 7 in each of F2 to F5, all on the sheet's container above its panel (observed in the trees). Reproduced on the test-side twin on 26 Dec with the map showing through the sheet's container: 1 of 4 drags started at y 393, above the panel's top at y 400 (checked by test, a Phase 2 test that fails on the code before Phase 2). F6: reproduced under Rule A. Steps 437, 440 and 442 started at (540, 563) on the map, above the sheet's panel at y 1240 to 1254 and then 1051, as in F5, and step 152 started inside the Layers card (observed). Causes in L77 and L78 | L7, H7, conflicts 6 and 8 |
| L41 | A gap smaller than what the shortest drag moves was not closed. For a 23-pixel gap, mapping sent 11 inputs both ways, including two scroll actions forward that moved the content 712 and 918 pixels further off, and ended at the sheet's down position, not the layout first seen. The 23-pixel gap came from a fault in the fixture (fixed in 7d4e0dd), but gaps of that size come from real put-backs too (L21). Whether the scroll actions forward were meant as "further from the start first" steps is not checked. | F1 | none | Open. Not reproduced in F2, as no gap that small came up: with the fixture's start fixed, each 20-pixel gap was closed by a drag further from the start, then a scroll action back (observed) | M1, M2, conflict 6 |
| L56 | Put-back drags started on the open drawer's backdrop, where nothing moves: in F5 steps 266, 268 and 270 at x 720 from y 563, with `drawer_panel` at x 0 to 731 and `drawer_scrim`, clickable, over the whole window (observed in tree 590). Drag starts leave out only other windows, not panels drawn inside the app's window, and are moved onto content only when the last moving step's parts are known (checked in code in part; whether the covered-item check saw the backdrop is not checked). | F2, F3, F4, F5 | Rule A part A3 | A fix, Rule A part A3, is built: before each drag, the latest reading is followed to where its layers are now, by the picture of each layer's top edge and, where the picture cannot tell, by the tree's words nearest that edge; a drag does not start on a backdrop, on a drawing area, on a modal layer what it moves is not on, or within 12 pixels of a layer's edge, and a refused drag is moved along its line to the nearest start allowed (checked by test on the twin). Not run on the phone. Open. Found in F2 step 153, F3 step 171 and F4 step 373 by the corpus checks (observed in the trees); no report named where a drag started, so it was not reported then. Reproduced on the test-side twin on 26 Dec: 6 drags started on the open drawer or its backdrop (checked by test, a Phase 2 test that fails on the code before Phase 2). F6: not reproduced; no drag on the drawer or its backdrop (observed). A3 had no case here in F6: no drag was sent on the drawer visit and no drag start was refused, so the fix is not shown (observed) | Rule A of the F5 review, L7, H7, conflict 8 |
| L75 | A drag is refused on a sheet the model's reading leaves out. With Rule A part A3, a start is judged by the reading followed to now; where the reading has no sheet over the map, the map under it refuses every start on the sheet, so the sheet's mapping and put-backs send no drag, and the drags' notes say why (checked in code). The same holds for a sheet that moved and could not be followed, which is left out of the reading on purpose, as the refusal is the safe way (checked by test). L69's readings left the sheet out in 7 of 9 answers before prompt version 4 and in none after it (observed in replays) | Review | none | Predicted, not seen on the phone. A put-back that cannot drag leaves the screen moved, and the explorer's existing handling of a failed put-back then applies (inferred). F6: not seen; no drag start was refused and no layer was lost when followed (observed). Phase 2b test 8, written 26 Dec, asks that the drags' notes say the reading has no layer for what the drag moves; on the code before the rule no drag was sent but no note said so (checked by test). | Rule A of the F5 review, L69 |
| L77 | A drag may start where the followed reading shows nothing. The drag-start check refuses a start only for a reason it can name (outside the app, near a layer's edge, on a drawing area, on a backdrop, on a modal layer the content is not on), so a point with no layer and no drawing area is allowed (checked in code, `AndroidDragStarts.Refused`). The model reads only what is shown, so the area a moved layer uncovers has no reading: in F6 the Lines sheet was read fully expanded with the map as the strip above it, and once the sheet was followed down to y 1240, steps 437, 440 and 442 started at (540, 563) on the map (observed in trees 1021 to 1041 and screenshots 316 and 320; the check run again on the recorded screenshots allowed the point each time, checked by test on recorded data). | F6 | none | Open. The general rule is the plan's own wording for A3: a start must be on the layer the dragged content lies on, by the followed reading, and inside its edges; anything else is refused with its reason. Planned first for F7, as Phase 2b of the pre-retest plan, tests first. Tests written 26 Dec, Phase 2b tests 1, 4, 7 and 9, each failing on the code before the rule (checked by test): on the sliding panel rig with the map read only where it showed, 1 of 4 drags started at y 388 with the panel's top at 400. | Rule A part A3, L40 |
| L78 | A drag may start on a layer that is neither modal nor the dragged content's. Step 152 in F6, putting the Nearby sheet back, started at (540, 921) inside the Layers card, whose modality the model read as unclear, with the sheet's panel at y 1233 (observed in tree 367 and screenshot 81). The check followed the card correctly and allowed the point, as only a modal layer is refused (checked by test on recorded data, and in code). A finger acts on whatever is on top, modal or not. | F6 | none | Open. Same rule as L77. Planned first for F7, as Phase 2b of the pre-retest plan, tests first. Tests written 26 Dec, Phase 2b tests 2 and 3, each failing on the code before the rule (checked by test). | Rule A part A3, L40 |
| L57 | A put-back a few pixels off is not taken as back after a scroll action: on the drawer visit, a scroll action brought the start's items to 4 pixels away and the return went on with 4 more inputs; on Lines, a drag was sent "for the start's items 4 pixels away" and moved the content 203 pixels away (observed). Near is taken as back only after an approach by drags, and the test after a scroll step is exact (checked in code: `RestoreAsync`, `NearAsync`, `AtStart`). It contradicts the rule of L21 and L22 that items all off by the same few pixels are the layout from then on. | F5 | none | Open. The corpus checks find the same shape in F5's mapping run at 14 s, which began 4 pixels off and went on for 7 inputs (observed in the trees). F6: reproduced on the drawer visit (step 261 to 4 pixels off, then on) and on Lines (step 443 to 4 pixels off, then on) (observed). Rule C, for F7 | Rule C of the F5 review, M2, M7, conflict 6 |
| L58 | A put-back that failed left its last layout, not its closest one: the drawer return ended with a scroll action forward that moved the content 1120 pixels up, though it had been 4 pixels off; the Lines return ended the same way after its step 9 had brought the panel to its resting place (observed in trees 1016 to 1019). The sheet stayed raised from 756 to 1158 s and from 1460 s to the end, and later visits took the raised layout as the place's state, which set up L54 (observed). The loop stops when a step brings back a layout already seen, after that step is sent, and keeps the current layout (checked in code). | F5 | none | Open. F6: reproduced twice; both returns ended 1124 pixels off after a scroll forward, though each had been 4 pixels off (observed). Rule C, for F7 | Rule C of the F5 review, M2, conflict 6 |
| L60 | A put-back after an investigation measured against the place's first-seen layout, not the layout the investigation started from, so content already back was moved: on Lines at 1429.4 s, steps 434 to 443, "putting it back as it was when investigated", the sheet's heading was already at y 396, as in the investigation's start tree 758, against y 1520 when the place was first seen. The 10 inputs moved it down to y 1516 and back to 396 at 1460.0 s, offsets 0, 1106, 903, 903, 1120, 917, 917, 714, 714, 1120 and 0 pixels against the start tree (observed in the trees and notes, and by the corpus checks). The reference is inferred from these; the code is not checked. | F5 | none | Open, cause not checked in code. Since 1dfd286 (Phase 1 step 3), each put-back step records the layout it puts back to and the closest layout so far (checked by test; not yet on the phone). Reading the code for these records: the put-back after an investigation clears the place and goes through the placing for a screen not found, which moves content back to the layout the place was first seen with (`moved.Signature.Nodes`), and its steps now say so; the put-back between passes inside an investigation uses the layout the investigation started from (checked in code). This supports the inferred cause; no fix is built | Rule C of the F5 review, M4, M14, conflict 6 |

### Drawn content and taps outside panels (register conflicts 8 and 9)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L25 | Steps named the map drawn under a floating button, so taps on the button read as taps on the map. | R7 | e79d4ca | Not checked (the F1 report does not show step names) | H7 |
| L26 | The tap outside a card over a map landed on the map and opened a new screen. | R8 | a644da9 | Met on the fixture in F1, F2 and F3: no point outside the card was clear of the controls behind, so no tap outside was tried (observed). Not tried on the real app | H5, H6, conflict 9 |
| L27 | A direct tap hit a map marker the model proposed, and a route step tapped the map. | R8 | 8df9921 | Met on the fixture in F1 for direct touch: 2 markers were skipped as drawn content (observed); in F2 and F3, 3. Route steps not checked. Not tried on the real app | H7, K5, conflict 8 |
| L28 | The drawer's dimmed backdrop, which TalkBack does not reach, is filed under the screen behind "where its taps were tested", and is never tapped. | R1, the R9 report (observed; which of its two recordings not checked), F2, F3, F4, F5 | Rule A part A2 | A fix, Rule A part A2, is built: with a backdrop in the model's reading, the tap outside the drawer is placed on it, at least 48 pixels from the panel, off any drawing area on or above the backdrop and off any drawing surface the tree shows on top, and it closed the drawer onto home with the backdrop as a node and with none (checked by test on the twin). Not run on the phone. Open (not reached in F1). Reproduced in F2: the model's "Dimmed area to close menu" was filed under home and not tapped (observed). The drawer's tap outside was not tried either, as no point outside the panel was clear of the controls behind, because the backdrop has no node and the map counts as on top there. Reproduced in F3: "Close menu scrim" was filed under home, behind the panel, and not tapped (observed). Reproduced in F4 with "Dimmed area to close menu" (observed) Reproduced in F5: "Close menu (dimmed map area)" had no clear tree match, was filed under home and was skipped by direct touch (observed). The backdrop has a node, `drawer_scrim`, visible and clickable but not important for accessibility (observed in the F5 trees), so the fix must handle a backdrop with a node and one without. Cause checked in code on 25 Dec: the rule that chooses the point for a tap outside lets through only the panel's own node and its ancestors, so the backdrop, the panel's sibling, counts as a control behind the panel and covers the whole window, and the map under it counts as drawn content, so no point qualifies (AndroidInWindowArrival.OutsidePoint). The fix chooses the point from the model's reading of the panel and its backdrop (HR14). Reproduced on the test-side twin on 26 Dec, with the backdrop as a node and with none: the drawer's tap outside is not tried, with the same words (checked by test, the Phase 2 test of the tap outside the drawer, which fails on the code before Phase 2). F6: met on the fixture. The backdrop was a direct-touch target, step 323, and its result is that it closed its panel (observed) | H8, conflict 9 |
| L29 | The wording of the drawer's tap outside is inaccurate. | R8 | none | Open (not reached in F1; not met in F2 to F5, as no tap outside was tried). The tap outside is never tried on the drawer for L28's cause (checked in code), so its wording cannot be met until L28 is fixed. F6: met on the fixture. Step 266's outcome says where the tap outside landed and what it closed: "A tap outside the panel, at (896, 360), on the backdrop the model read beside it, closed it onto Screen 1" (observed) | H5, conflict 9 |
| L46 | A model-proposed point on the sheet's handle was skipped as drawn content, though the sheet's panel is drawn over the map there (from the fixture's code and the point). Explore by Touch at the point also reached the map. Whether the recorder's tree lists the panel at that point is not checked. | F2, F3 | none | Open, cause not checked. Reproduced in F3: the drag handle was skipped as drawn content and Explore by Touch reached the map there (observed). Reproduced in F4 the same way (observed) | H7, B5, conflict 8 |
| L65 | Drawn content is recognised from the tree: a tap is refused on a drawing surface node or a node below one (checked in code). A map drawn with no surface node, as in a web view or by ordinary views, is not seen as drawn content, and every surface is refused alike, whether or not it shows a map. | Review | none | Predicted, not seen on the phone. Decided on 25 Dec: the model's reading decides whether a drawing area shows a map, and no input lands on a map for now | H7, HR22 |
| L66 | A drag that reaches a map pans it on a real app: the picture changes and the tree does not, so the drag can be taken as the app changing by itself, or as a drag that moved nothing. The fixture's map does not pan, so no round can show it. | Review | none | Predicted, not seen on the phone | L7, HR1 |
| L69 | The model's reading of a place left out the place's own parts drawn over its map. In a replay of the 25 Dec fixture recording (9 placement answers, Claude Opus 5.5), the bottom sheet over the map was listed in 2 of the 9 readings where it shows, and the floating search bar was never listed (observed). Two of those pictures are byte-identical: one reading lists the sheet and the other does not (observed; same hash). The words asked for layers "over the place's own content", and a part always there is the place's own content (inferred). With no layer over a point, the reading gives the map under it (checked in code), so a tap on the search bar would read as on the map (inferred). | Replay | dcd561a | Open. Fix: the words now ask for every layer drawn over other content or over a drawing area, whether always there or opened, with a bottom sheet, a floating search bar and a floating button over a map as examples, and a part beside the rest, such as a tab bar, as not a layer; prompt version 4. A test of the words fails without it and passes with it, and a point on a listed bar over a map is not on the map (checked by test). A second replay of the same recording with version 4 (the same 9 placement and 4 naming questions) listed the sheet and the search bar in all 9 readings where they show, and the two round buttons in every reading where the layers card does not cover them (observed). The places and verdicts were the same as before (observed). Not checked on the phone. F6: not checked | HR22 |
| L71 | Picture relocation compares the see-through parts of a box too, so content that changes behind them counts against the box. On the 25 Dec fixture recording, the sheet header moved with its sheet, and the map showing through its rounded corners made those tiles differ by up to 17.7 levels, under the setting of 20, so it was found (observed). In a synthetic test whose map had stronger contrast, the same corners differed by 37 levels and the header was not found (observed, before the test's map was made like the fixture's). A round floating button or a pill-shaped search bar over a map that panned has larger see-through parts, so it may not be found (inferred). | Build | none | Predicted, not seen on the phone. Not found is the safe answer: nothing is sent from a stale reading | HR10, L66 |
| L72 | When the model names home's controls it sees dimmed beside an open drawer, the backdrop's own proposal is dropped as a target: "Skipped: overlaps proposal 9 without a clearly separate touch target" (checked by test, with the backdrop as a node and with none). The overlap rule treats a covered control's proposal as a rival target, so the one target a tap there reaches is the one left out (inferred from the skip reason; the code path is not checked). | Twin | Rule A part A2 | A fix, Rule A part A2, is built: a target the reading shows under the backdrop is skipped before the overlap ranking, with a reason naming the backdrop, so the backdrop's own proposal is no longer dropped for overlapping it (checked by test, with the backdrop as a node and with none). Not run on the phone. Open. Found on 26 Dec by the Phase 2 test of controls under the drawer's backdrop. Rule A part A2 makes the backdrop the only target where it covers a point. F6: not checked | HR12, HR14, L28 |

### Explore by Touch (register group G)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L30 | In an open drawer, only 1 of 12 points gave a focus tied to an item; at others TalkBack reached the list or no focus event came. Swipe and Tab reached every row. Cause not known: the recording's events were not available. | R9 | none | Open, cause not checked (not reached in F1). Not reproduced in F2: Explore by Touch reached all 6 of the fixture drawer's rows (observed), and again in F3, so the fixture does not yet build the real app's cause | G1, possibly conflict 1 |
| L31 | On the map's floating buttons, Explore by Touch reached only a view covering the whole app window. Cause not checked; possibly drawn content. | R8, R9 | none | Open, cause not checked. Not reproduced in F1: Explore by Touch reached both of the fixture's floating buttons (observed), so the fixture does not yet build the real app's cause. Not reproduced in F2 on the buttons; the same message came at the drawer's dimmed backdrop, a point with no node, where it is correct (observed) | G1, G3, conflict 8 |

### Putting values back (register H4)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L42 | Putting a switch back after its direct tap stopped testing with "Android reported an unexpected action (TYPE_VIEW_CLICKED)", so the card's other 3 switches were not tapped. The check after the put-back tap expects no click, so the tap's own click stops it (checked in code: `AndroidValueRestore` passes no expected click). | F1, F2 | 933ed90 | Not tried. Reproduced in F2 the same way (observed). 933ed90 makes the check expect the single click whose source covers the tapped point; a fixture test with a switch that sends a click fails without it and passes with it (checked by test). Met on the fixture in F3: the switches were put back and checked, with none left changed (observed). Met again in F4 (observed). Not yet run on the real app | H4, input stop guards |

### Which targets are tapped (register H9)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L44 | A target is skipped by direct touch when its label holds a word from a fixed list, whatever the project's instructions say. In F2 the prompt's "I accept the terms" was skipped as "a consequential action" though the instructions said every control may be tapped (observed). The list matches spellings: it holds "favorite" but not "favourite", so "Add favourite place" was tapped (checked in code). | F2 | none | Open, decided: the register's Decision 2 keeps the skip unless the tester allows the tap, asked once when nothing else is left, and matches word forms. Fix 4, 1eb3a07, builds it: in an exploration a target skipped for a risky word is held back, the tester is asked once at the end with each listed, and only allowed ones are tapped; the matcher catches regular endings, British spelling and paid, sent and bought (checked by fixture tests, not checked on the phone; the window's prompt checked by build only). Replay of the matcher on the recorded trees and 21 reports: "Add favourite place" and "Saved places" are now caught, and so is the real app's "Favorites" tab, which an exploration now holds back for permission (checked by replay). Met on the fixture in F3: "Add favourite place" (favorite), "Saved places" (save) and "I accept the terms" (accept) were held back, the tester was asked once and allowed all 3, each was tapped, what they opened was explored, and the checkbox was put back (observed). Met again in F4 the same way (observed); the tester's question named Saved places by its view id (L51) In the test-side twin, Add favourite place, Saved places and I accept the terms were each held, the tester was asked once and the three were tapped with permission, in each of three timings (checked by test). Met again in F5: one question at 1740 s for all 3 held controls, allowed at 1780 s (observed). The held tap on Add favourite place went to its first visit's point and opened Stop details instead (L54). F6: met again: one question at 1846.4 s for the 3 held controls, allowed at 1950.5 s (observed) | H9, J18, Decision 2 |
| L49 | A control the model named as closing its place was tapped before the place's other controls. On the account prompt, Close was the first direct tap; it closed the prompt and ended the visit, so Continue needed a second visit, and "I accept the terms", held for permission, a third (observed). One visit and its route were spent only because of the order (inferred). | F3 | F3 fix, 7765479 | Not tried. The F3 fix taps a place's close control after its other direct-touch targets: a target whose label names closing, cancelling or dismissing, or whose node the close-control rule (J17) takes as the place's close control, comes after links and text fields, which already came after other controls. A fixture test with a named Close, a Cancel, an image button in the top right corner and a plain prompt fails for the first 3 without it and passes with it (checked by test). Met on the fixture in F4: on the prompt, Continue was tapped first, "I accept the terms" was held for permission, and Close was the last tap, so one visit tested both controls not held back (observed). Close's tap came with no click event, as the prompt's Close dismisses its dialog inside its click handler and Android sends the click event after the handler returns (the handler checked in code; the dropped event inferred from Android's view code); the report says no click was matched and another window came to the front, which is what was observed, so this is not counted as an issue. Not tried on the real app | H, N1, N2 |
| L51 | The tester's permission question for a held-back target named an unlabelled row by its Android view id: Saved places was listed as "io.github.bobdodd.a11yrecorder.explorefixture:id/drawer_row", where the model had named it Saved places (observed in the question and the exploration notes). The hold uses the tree's label for the matched node, which falls back to the view id when the node has no text of its own (checked in code). The same question says "Add favourite place" holds the risky word "favorite", the list's spelling, not the label's (observed). | F4 | dd51857 | Open. F4 fix: a held target is named by the model's name, with the tree's words added when they differ, and the tree's view id or stand-in label is used only when there is no other name; the risky word is looked for first in the words a person sees and given as the label spells it, so "favourite", not "favorite". Tests for the held name and the word forms fail on the old code, 11 of 24 cases, and pass now (checked by test). Not checked on the phone. Met on the fixture in F5: the question named the held controls by the model's labels, "Saved places", not the view id (observed). Not tried on the real app | H9, J18, Decision 2 |
| L53 | A control drawn under a panel decided the tap on the panel: Android lists every node at a point, including those drawn under a drawer or card in the same window, and the risky-word hold and the check of a declared touch looked at them all, so a drawer row was held for the risky word of the sheet row drawn under it, and a disabled control under a panel could do the same (checked in code; found by the test-side twin, where the drawer's Account row was held for "favourite" from home's Add favourite place row behind it, so the tester was asked twice). | Twin | dd51857 | Open. F4 fix: the nodes at a tap point are those a tap there reaches, leaving out those the tree shows drawn under the top item, with a shared parent and a lower drawing order where their branches part; the hold, the declared-touch check and the rows at the point use them. The tap check that compares what a tap touched still counts covered nodes, which can only refuse a tap, never send a wrong one (checked in code). Tests: a covered risky word, a covered disabled control, the same drawing order, no shared parent, and the holder's own word, plus a tree-led investigation; they fail on the old code and pass now (checked by test). Not checked on the phone. Met on the fixture in F5: the drawer's Account row was not held for a word in the sheet row drawn under it (observed). Not tried on the real app | H9, conflict 1 |
| L73 | A held tap the tester allowed was not sent, and no record says why. On the test-side twin, with the sheet raised when the tester is asked, the held "Add favourite place", which has a node, was allowed, and the graph says it was not sent before the exploration ended (checked by test). Cause, observed in the twin's report: the visit that sends only the held taps did reach home, and the tap was skipped there with "the starting Android match could not be uniquely reverified at this point", as the sheet had moved its node away from the stored point. The refusal was safe, but the report's line for held taps took no account of a refusal, and no record of the exploration named the tap (checked in code). | Twin | 5d9f141, then Rule A part A1 | Fixed on the twin, not run on the phone. The report now gives the refusal's reason ("the tester allowed the tap, but it was not sent: ..."), and the exploration records the refusal when it happens (checked by test). With Rule A part A1 the control is found again where the picture shows it, the tree's match there is checked to be the same control, and the tap is sent (checked by test on the twin). The tree-only check for drawn content had also refused it, as the map's drawing surface reaches under the raised sheet; the check now uses the model's reading where both read the drawing under a layer (checked in code). Not run on the phone. F6: met on the fixture with L54: the allowed held tap was sent where its control was now (observed) | H9, J18, L54 |
| L74 | With an open drawer whose panel has no node, the place's area is taken to be the whole window ("the trees showed no panel, so its area is the whole window"), so home's controls the model sees dimmed beside the drawer are chosen as targets and tapped through the backdrop, and the graph credits an edge from the drawer to each (checked by test: 6 controls in each case). With the backdrop as a node, each such tap is matched to the backdrop's node but still planned as the dimmed control (checked by test). A badly written app can leave a panel out of the tree, so the tree's panel cannot be what keeps covered controls out (Rule A ground rule 1). | Twin | Rule A part A2 | A fix, Rule A part A2, is built: each target is checked against the model's reading, not the tree's panel, so the dimmed controls are skipped as under the backdrop and no edge is credited to them (checked by test). Not run on the phone. Open. Found on 26 Dec by the Phase 2 test with the twin's drawer panel left out of the tree. With the panel's node present, the same controls are kept out only by the tree's panel bounds (checked in code). F6: not checked | HR12, L53, conflict 2 |

### Stop guards and later visits (register groups A and N)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L45 | On a page with a longer line of text, the swipe pass stopped after 2 swipes on "app picture changed substantially", 9% of the picture near the bottom of the screen. The later visit ran only the methods that had not begun, so the page's Return was never tested by swipe (observed). The cause of the change is not checked; TalkBack's speech output shown on screen, larger than the part left out as speech output elsewhere in the run, is possible (inferred). | F2, F3, F4, F5 | dd51857 | Open, cause found in F3. Reproduced in F3 on the About page, with the same 9% in (155, 2037) to (925, 2282) after 2 swipes (observed). The change was TalkBack's speech output box: the frame before the second swipe shows a one-line box at the bottom for "Return. Button. Window About", and the frame about 0.5 s after it shows a seven-line box for the page's long line of text, which TalkBack began speaking at 1624.69 s (observed in the frames and the speech channel). The box is not listed as a window in Android's tree, so it is not left out as a window above the app (observed in the trees). The picture check leaves out a change in step with TalkBack's speech only in tiles the motion watch already marked as moving (checked in code), and the taller box covered tiles the one-line box never had, so they counted as a change outside motion (inferred; each tile's state at that check is not checked). F3 fix, 7765479: changed tiles outside motion are TalkBack's speech output box when TalkBack began speaking after the picture of the last passing check and no later than this picture, every changed tile lies in the lower half of the app's window, and they reach its lowest quarter; tiles once taken as the box stay the box for the rest of the investigation while speech is collected, as the box shows until TalkBack has finished. They are left out and reported as speech output, not as motion. A test with a box drawn once at the bottom fails without it and passes with it; a box in the top half, one that does not reach the lowest quarter, one with speech that began before the last check, and one without speech collected still stop the check (checked by test). In F3 the second swipe was sent at 1624.65 s and speech began at 1624.69 s, and the area lies in the lower half and reaches the lowest quarter, so the fix would have let the check pass (inferred; the picture check was not replayed, as the frames are not in the recording file). Failed on the fixture in F4: the About page stopped again after 2 swipes with the same 9% in (155, 2037) to (925, 2282) (observed). TalkBack focus moved to the page's long text at phone time 572806532 ms and its speech began at 572806561.4 ms; the recording's frames at 572806561.8 and 572806590.3 ms show no box, the one at 572806601.4 ms shows the seven-line box, and it stays to the stop (observed in the events, the speech channel and the frames). So the box came 40 ms after speech began, with two frames between. The F3 rule takes changed tiles as the box only when speech began after the picture of the last passing check, so a check that passed on either frame between makes the box fail it (checked in code; which frames the live check compared is not recorded, so that it passed on one of them is inferred). The box is in no window of Android's tree (observed). The page's later visit again ran only the methods that had not begun (observed) F4 fix, for the condition that TalkBack's box is drawn at some time near its speech: a still change low on the screen is the box when TalkBack began speaking within 600 ms before the picture, whatever checks passed between, and a part that grows the box upward for a longer line is the box without reaching the lowest quarter itself. Tests: a check passed between speech and box, a box later than the lead, speech after the picture, a growing box, a box in the top half, one not reaching the lowest quarter, and no speech collected (checked by test). Not checked on the phone. Failed again on the fixture in F5: the About page's swipe pass stopped after 2 swipes on "app picture changed substantially", 12% in (155, 1943) to (925, 2282). TalkBack began speaking the page's long text at 1705.70 s and the stop came at 1708.8 s, outside the F4 rule's 600 ms (observed). A box that keeps changing while TalkBack speaks would fall outside that window (inferred; the frames not checked). F6: failed again with both fixes in place: the About page's swipe pass stopped at 1815.4 s on "app picture changed substantially", 12% in (155, 1943) to (925, 2282) (observed) | A5, N3, N5, conflict 14 |
| L68 | A control's result can depend on other state: in the fixture, Continue's message depends on whether the checkbox was ticked (checked in the fixture's source). The result is recorded without that state, so two visits can give different results for the same tap. Whether the recorder compares results across visits is not checked. | Review | none | Predicted, not seen on the phone | HR19 |

### Report wording (register conflict 13)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L32 | One focus problem behind an open drawer was counted as three failures. | R1 | none directly | Changed: R9 reports such stops as "not a failure" or "for review". Not re-assessed against the strict-reporting rule | Report |
| L33 | A swipe that lost focus was blamed on content that moves by itself, though the quiet watch saw nothing moving. | R1, R5 | 68d86e2 | Not checked | E9 |
| L34 | Stop reasons used the placement's own numbering and a doubled full stop. | R5 | 14b9f4e | Not checked | P |
| L35 | Every return not by Back is counted "from the launcher entry", including returns by tapping a tab. | R9 (checked in code), F2 | none | Open (not reached in F1). Reproduced in F2: home's line says "6 by Back, 1 from the launcher entry", where the 1 was the return from the Lines tab by tapping Nearby (observed). Reproduced in F3 with the same line; the recording has no launcher input at all (observed), so the 1 is not a launcher return. Reproduced in F4: a later home visit says "3 by Back, 1 from the launcher entry", where the 1 was the return from the Lines tab by tapping Nearby at 549.8 s, after the visit began at 484.9 s, after the app's restart (observed) | P1, conflict 13 |
| L36 | A tree read used for matching was tens of seconds older than the picture. | R1 | 1dda262 | Confirmed in R2 | A20 |
| L37 | A window event from another app for a window no tree listed stopped testing. | R4 | 8c98397 | Not reported since (not checked in detail) | A13 |
| L61 | Steps and their intents name a clickable holder by its own empty label, as "Unlabelled LinearLayout (search_bar)" and "Unlabelled LinearLayout (drawer_row)", though it shows words in a child, while the focus results name the same holders "Unlabelled LinearLayout holding "Search places"". So one control has two names in the report. | F5 | none | Open. Observed in F5 at steps 184 and 463 to 540 (observed in the steps and the report). The step name is the item on top by the tree with its own words only (checked in code, TopAt); the model's reading is not used | P, HR2 |
| L79 | A drag's decision record shows the reading as it was at the placement, not as followed, and leaves out the reading the check used. In F6 the records of steps 3, 5, 65, 67 and 150 say a map was on top at the start, though each started on the moved sheet and moved it (observed; step 3 at y 1268, 14 pixels inside the panel's top at 1254 in tree 7). `onTopByReading` is unfollowed by design and the `reading` field is empty for every drag (checked in code). | F6 | Phase 2b L79 fix | Fix built, not shown. Built 26 Dec in Phase 2b: the drag-start check keeps the reading it used, followed to where its layers were when the start was checked, and the drag sent next takes it, so each drag's record states that reading in its `reading` field, with any layer that could not be followed, and its `onTopByReading` is read from it, naming the place it was read on. Every drag is sent just after its start is checked, at all five places drags are sent (checked in code), and a drag sent with no reading states none. Phase 2b test 10 failed before the fix and passes after it (checked by test); on the sliding panel rig a drag at y 412 is recorded on the sheet followed to y 400, where before it read the placement's reading as it was (checked by test). Not checked on the phone | Rule D, Rule A part A3 |
| L81 | A step's intent names the tester question where the ways off came first: step 163 in F6, turning TalkBack off, says "to ask the tester to put the app on home" under J15, but the app was opened again and restarted and the tester was not asked (observed). | F6 | none | Open | Rule D, J15 |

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

Counted status after F6 (26 Dec), updated for the L80 and L79 fixes built after it, each issue in exactly one row:

| Counted status | Count | Issues |
|----------------|-------|--------|
| Confirmed | 11 | L1 to L4, L7, L8, L10, L12, L17, L19, L36 |
| Partly or inferred | 4 | L9, L16, L18, L20 |
| Met on the fixture | 19 | L6, L13, L14, L26 to L29, L39, L42 to L44, L47, L49, L51 to L54, L59, L73 |
| Failed | 2 | L40, L45 |
| Fix built, not shown | 16 | L5, L21, L22, L25, L33, L34, L37, L38, L50, L56, L62, L69, L72, L74, L79, L80 |
| Needs assessment | 1 | L32 |
| No fix | 19 | L11, L15, L23, L24, L30, L31, L35, L41, L46, L48, L55, L57, L58, L60, L61, L76 to L78, L81 |
| Predicted, no fix | 9 | L63 to L68, L70, L71, L75 |
| All | 81 | |

So 15 are closed and 66 are open. Of the 66, 19 wait only for a real-app
round, 2 failed with their latest fix, 16 have a fix not yet shown, 1 needs
assessment, and 28 have no fix, 19 seen and 9 predicted. 10 issues are
predicted in all: the 9 with no fix and L62, whose fix is built.

This replaces the earlier split, last given as 57 open and 24 not open. That
split counted as not open 9 issues whose fixes had met on the fixture or had
not been checked (L13, L22, L25 to L27, L32 to L34 and L37), while it kept as
open 16 others whose fixes had met on the fixture the same way. It also left
L9 out of its list of issues fixed in part.

F6 by counted status: L28, L29, L52, L54, L59 and L73 met on the fixture for
the first time, and L14, L39, L44 and L47 again (observed). L40 failed with
its first fix, Rule A part A3, and L45 failed again with both its fixes in
place (observed). L77 to L81 were added with no fix. The fixes built since F5,
for L28 (with L29), L40, L54, L56, L59, L62, L69, L72, L73 and L74, gave 5
met (L28, L29, L54, L59, L73), 1 failed (L40) and 5 not shown (L56, L62, L69,
L72, L74). L56 is not shown because no drag was sent on the drawer visit and
no drag start was refused, so A3 had no case there.

The bullets below give how the counts were reached round by round, in the
earlier split.


- 60 issues up to F5: 59 in nine real-app rounds and five fixture rounds, and
  1, L53, found by the fixture's test-side twin. The hazard review's 8 are
  counted below. 30 fix commits were made from the
  real-app rounds, and 5 so far for issues from F1 to F3: 933ed90, 149f8c4,
  90a5650 with fe0ab82, 1eb3a07 and 7765479. The other changes after F1 to F3
  were to the fixture. The F4 fixes are one commit, dd51857, not yet run on the
  phone before F5. The L14 fix is one more, cc89abe. Both ran in F5.
- 11 fixed and confirmed by a later round: L1 to L4, L7, L8, L12, L17, L19,
  L36, and L10's c026755. 2 more partly: L16 and L18, each finished by later
  fixes. L20 is inferred fixed, as no later review reported it.
- 8 fixes are not tried on the real app: L13, L22, L26, L27, f7326b1 for L21,
  0f7e838 for L10, 933ed90 for L42 and 149f8c4 for L5, L6, L38 and L43.
  In F3, 933ed90 met on the fixture for L42, and 149f8c4 for L6, L38 and
  L43, but not for L5, which came with another message. 3 of them, for L13,
  L26 and L27, met on the fixture in F1, and L26 and L27 again in F2 to F4.
  4 are not checked in later reports: L25, L33, L34 and L37.
- 28 are open with no fix or no working fix: L5, L6, L11, L14, L15, L21, L23,
  L24, L28, L29, L30, L31, L35, L38 to L42 from F1, L43 to L46 from F2,
  L47 to L49 from F3, and L50 to L52 from F4. L53, from the twin, makes 29,
  and L54 to L60 from F5 make 36.
  The F4 fixes give L5, L38, L45, L50, L51, L52 and L53 a fix not yet run on
  the phone before F5, and cc89abe gives L14 one. In F5, L14, L51 and L53 met
  on the fixture and L45 failed again; L5, L38 and L50 were not checked in the
  F5 review. None of them is closed.
  L32 needs a fresh assessment. L39 and L44 have a decided rule in the
  register, built as fix 3 (fe0ab82) and fix 4 (1eb3a07), and both met on
  the fixture in F4, and again in F5. L42 has a fix, 933ed90, and L5, L6, L38 and L43
  have one, 149f8c4. These issues stay open until a round on the real app
  confirms them.
- 8 more from the fixture hazard review of 25 Dec: L61, seen in F5, is open,
  and L62 to L68 are predicted, not seen on the phone.
- 1 more from the replay of the 25 Dec fixture recording with the model
  asked: L69, observed in the model's answers, is open.
- 2 more found while building picture relocation (Phase 1, step 2) on 25 Dec:
  L70 and L71, predicted, not seen on the phone.
- 3 more found by the test-side twin's Phase 2 tests on 26 Dec: L72 to L74,
  open.
- 1 more found while building Rule A part A3 on 26 Dec: L75, predicted, not
  seen on the phone.
- 1 more from the Gate F6 re-ask of the replay corpus on 26 Dec: L76, a fault
  in the replay tool, observed in the replay. So 76 issues in all, with 52
  open: 40 seen in a round or found by the twin, 2 found by a replay, and 10
  predicted.
- 5 more from fixture round F6 on 26 Dec: L77 to L81, all seen in F6 with
  their cause found from the recording. So 81 issues in all, with 57 open: 45
  seen in a round or found by the twin, 2 found by a replay, and 10 predicted.
  In F6, L28 and L29 met on the fixture for the first time, and L14, L39 and
  L47 again; none is closed before the real app.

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
for L5, L45, L47 and L49, in 7765479.

F4, at abf047a with the fixture's switches reset, finished with no place
left to visit, and the tester was not asked to bring the phone back. Fix 3
for L39 met twice, with the launcher entry and a restart, and the F3 fixes
for L47 and L49 met. L42, L44 and L13 met again. L5 was partly met: 5 of
the 6 drawer rows were credited, and the sixth failed on a click source 2
pixels off, read while the drawer slid away. L38 failed on home for a cause
149f8c4 does not cover, and the F3 fix for L45 failed: TalkBack's box came
40 ms after its speech began. It reproduced L11, L15, L28, L35, L46 and L48, and
added 3 open issues, L50 to L52, so the open count rose by 3.

The F4 fixes were built by the review's four points: each names the condition
rather than the shape seen, with tests for the neighbouring shapes; each site
built the same way was looked at and fixed or noted as safe; the fixture was
changed so that L11, L14, L21 and L22 are forced; and a test-side twin of the
fixture's places runs whole explorations with a stub model, with the waits and
the window's top varied. The twin found L53, so the open count rose by 1 before
any phone round. It met every rule it checks but L14, which had no fix
(checked by test). With the L14 fix, cc89abe, it meets every rule it checks, L14
included, in each timing tried (checked by test).

F5, at 30ba3eb with the fixture's default switches, found all 13 places in
the answer key and ended by itself, with one question to the tester for the 3
held controls. L14, L39, L44, L51 and L53 met on the fixture. L11, L28 and L40
were reproduced, and L45 failed again. It added 7 open issues, L54 to L60, so
the open count rose by 7. The L14 fix brought the drawer's first test over the
long Nearby sheet, and its Tab pass raised the sheet behind it; the raised
sheet, never put back (L58), made the held tap miss (L54).

The corpus checks, run after F5, show that F5's new issues are not new shapes
from recent code. L56's drag on the drawer's backdrop was in F2, F3 and F4;
L59's label was in F1 and F4; and the code at fault in L54 to L58 and L60
dates from 30 November to 15 December (checked with git blame). Recent fixes
made the run reach states in which old faults show. The issues are grouped by
their cause in [issues grouped by cause](android-exploration-issue-groups.md),
and the [F5 review](android-exploration-failure-review-f5.md) gives the four
rules that address them.

### Where issues come back

Issues are not spread evenly. Grouped by the register's jobs:

| Job | Issues | Rounds with an open issue in this job | Fix commits |
|-----|--------|---------------------------------------|-------------|
| Content position and the layout-change stop (conflicts 6, 7) | L16 to L24, L40, L41, L56 to L58, L60 | R1 to R8, F1 to F5 | 11 |
| Getting back (conflicts 3, 4, 5, 10, 11) | L11 to L15, L39, L48, L52, L59; predicted L64, L67 | R1 to R4, R7 to R9, F1 to F5 | 6, with fe0ab82, 90a5650 and cc89abe |
| Drawn content and taps outside (conflicts 8, 9) | L25 to L29, L46; predicted L65, L66, L71 | R1, R7 to R9, F2 to F5 | 3 |
| Where a tap went (conflict 2) | L7 to L10, L54, L55; predicted L62, L63, L70 | R1, R4, R5, R7, F5 | 6 |
| Telling screens from overlays (C8, conflict 4) | L47, L50 | F2 to F4 | 1, 7765479 |
| Which node is the control (conflict 1) | L4 to L6, L38, L43 | R1, R8, R9, F1 to F4 | 3, with 7765479 |
| Putting values back (H4) | L42 | F1, F2 | 1 |
| Which targets are tapped (H9) | L44, L49, L51, L53 | F2 to F4, Twin | 2, with 7765479 |
| Stop guards and later visits (groups A and N) | L45; predicted L68 | F2 to F5 | 2, 7765479 and dd51857 |
| Report wording (conflict 13) | L32 to L35, L61 | R1, R5, R9, F2, F3, F5 | 1, with 68d86e2 counted under content position |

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

Eight fixes had not met a case on the phone when this section was written; at
F6, 14 issues have a fix built and not yet shown (see [Counts](#counts)). A phone run cannot be planned to
meet them, as the app decides which screens come up in a given state. This is
the main case for fixture screens: each untried fix gets a fixture screen that
meets it every time.

## How the ledger is used from now on

1. Each new round adds its issues here, with the round, the evidence and the
   register entry, updates the status of the issues it met, and moves each
   issue to its counted status in the table under Counts.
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
