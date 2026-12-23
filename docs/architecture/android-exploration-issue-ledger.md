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
| L5 | A direct-touch click on unlabelled rows is not credited: "the matched Android node was not uniquely identified". In R9 these were the drawer's rows; the R8 report has the same message at 4 points, on a screen not checked. | R8, R9 | none | Open (not reached in F1) | D8, conflict 1 |
| L6 | On a full-screen prompt, a checkbox and a button each had two close candidates, a holder and the control inside it, so both were skipped as ambiguous and got no swipe or Tab credit. | R9 | none | Open (not reached in F1) | D1, conflict 1 |
| L38 | A clickable search row and the bar holding it, which has no click action and is wider, were two close candidates, so the search row was skipped by direct touch and got no swipe or Tab credit. | F1 | none | Open | D1, conflict 1 |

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
| L11 | Back sent to a full-screen prompt in its own window leaves it shown. In R2 to R7 this was judged the app's behaviour and handled; in R9 it stopped the drawer's first visit. No return path uses the prompt's own close control. | R2, R3, R4, R7, R9 | 2523151 changed the wording only | Open (not reached in F1) | J1, C8, conflicts 3 and 4 |
| L12 | Tab raised the on-screen keyboard and the Back sent to close it closed the drawer behind it. | R4 | e9a4cd0 | Confirmed: the keyboard setting note appears in R5, R7 and R9 reports, with no keyboard stop since (observed) | F5, J14, conflict 10 |
| L13 | Back on a panel over a map changed the selected tab under it and left the panel open. | R8, F1 | 0feffcc | Met on the fixture in F1: Back changed the tab, the recorder sent Back again, and the card stayed open (observed in the report). Not tried on the real app | J11 |
| L14 | The Back-again rule does not tap a changed tab back. | R8 (limit noted when L13 was built) | none | Open. Not met in F1: the fixture's Back switches the tab each time, so the second Back put it back (observed in the tester's screenshot) | J4, J11, conflict 5 |
| L15 | Each drawer item needs its own visit: after the item's screen, Back closes the drawer, the visit ends as "a screen on the way here", and the next item waits. In R9, 6 visits for 6 taps. | R1, R3, R9 | 3c6681b and d0988f9 made the return correct, not shorter | Open (not reached in F1) | N1, N2, J7, conflict 11 |
| L39 | A card over a map that Back does not close, with no point outside it clear of the controls behind, has no way out the rules allow, so the recorder asks the tester to bring the phone back. Expected since a644da9 and 8df9921 took away the tap on the map; the register has to decide the way out. | F1 | none | Open, needs a register decision | J15, conflicts 4 and 9 |

### Content position and the layout-change stop (register conflicts 6 and 7)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L16 | A panel the app moved to show the focused item stopped the swipe and Tab passes as a layout change. | R1 | 4f0d73e | Partly in R2 (Tab went on, swipe did not) | A17, M8 |
| L17 | A swipe after which TalkBack scrolled a container stopped as a layout change, before or without a focus move. | R2, R3 | 9d2f8ef, which failed in R3, then 801f69b | Confirmed in R4 | M9, M10 |
| L18 | A list inside followed content moved with it and stopped the pass. | R2 | 6cae998 | Partly in R3 (got further, then L19) | M11 |
| L19 | A pager inside followed content sent a scroll event of no distance and stopped the pass. | R3 | ddcc3fd, then 165499f | Confirmed in R4 | M12 |
| L20 | The layout settled a few pixels after a return (2, 8, 4, 9 and 15 pixels across rounds) and testing stopped. | R1, R2, R3, R4 | 6a4b191 | Not reported as a stop in R5 to R9 (inferred from the reviews) | M7 |
| L21 | Putting a moved sheet back stops several pixels off and testing stops: 14, 2 and 10 pixels in R4; 10, 8 and 13 in R5; 10 in R8. In F1 drags that did not reach the sheet's end moved it 20 pixels less than sent, the fixture's set loss. | R4, R5, R8, F1 | f5da0c4, then f7326b1 | f5da0c4: put-backs landed exactly in R7 (observed), but a miss came back in R8. f7326b1 not tried: in F1 the put-backs before direct touch ended exactly, by a scroll action | M2, M7, conflict 6 |
| L22 | A put-back that left the content 1 pixel off skipped every tap and ended the exploration. | R6 | e854af1 | Not tried (R7 put-backs were exact; not met in F1) | M7, conflict 6 |
| L23 | On a screen with a bottom sheet that scrolls with no scroll event, the swipe pass reaches few targets: 3 focus stops in R1; 1 of 13 targets in R8. | R1, R2, R3, R5, R8 | 4f0d73e, 9d2f8ef, 801f69b, 68d86e2 | Open: the stop is now named correctly, but the targets are still not tested by swipe. Not reproduced in F1: mapping stopped at its first step as a layout change, as on the real app, but the swipe pass reached all 4 sheet rows the model proposed (observed). Whether it reached rows below the visible part is not checked | A16, M8 to M12, conflict 7 |
| L24 | Put-backs are slow: 7 to 9 setup inputs each. In F1, 4 before each direct-touch pass. | R7, R8, F1 | none | Open (efficiency, not a fault) | M1, M2, conflict 6 |
| L40 | Mapping and put-back drags started inside the sheet container's bounds but above the panel that moves, on the map: in F1, 6 drags started at the same point, 4 in mapping and 1 in each put-back before direct touch, and nothing was seen to move. On a real map such a drag moves the map. | F1 | none | Open | L7, H7, conflicts 6 and 8 |
| L41 | A gap smaller than what the shortest drag moves was not closed. For a 23-pixel gap, mapping sent 11 inputs both ways, including two scroll actions forward that moved the content 712 and 918 pixels further off, and ended at the sheet's down position, not the layout first seen. The 23-pixel gap came from a fault in the fixture (fixed in 7d4e0dd), but gaps of that size come from real put-backs too (L21). Whether the scroll actions forward were meant as "further from the start first" steps is not checked. | F1 | none | Open | M1, M2, conflict 6 |

### Drawn content and taps outside panels (register conflicts 8 and 9)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L25 | Steps named the map drawn under a floating button, so taps on the button read as taps on the map. | R7 | e79d4ca | Not checked (the F1 report does not show step names) | H7 |
| L26 | The tap outside a card over a map landed on the map and opened a new screen. | R8 | a644da9 | Met on the fixture in F1: no point outside the card was clear of the controls behind, so no tap outside was tried (observed). Not tried on the real app | H5, H6, conflict 9 |
| L27 | A direct tap hit a map marker the model proposed, and a route step tapped the map. | R8 | 8df9921 | Met on the fixture in F1 for direct touch: 2 markers were skipped as drawn content (observed). Route steps not checked. Not tried on the real app | H7, K5, conflict 8 |
| L28 | The drawer's dimmed backdrop, which has no node, is filed under the screen behind "where its taps were tested", and is never tapped. | R1, and the R9 report (observed; which of its two recordings not checked) | none | Open (not reached in F1) | H8, conflict 9 |
| L29 | The wording of the drawer's tap outside is inaccurate. | R8 | none | Open (not reached in F1) | H5, conflict 9 |

### Explore by Touch (register group G)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L30 | In an open drawer, only 1 of 12 points gave a focus tied to an item; at others TalkBack reached the list or no focus event came. Swipe and Tab reached every row. Cause not known: the recording's events were not available. | R9 | none | Open, cause not checked (not reached in F1) | G1, possibly conflict 1 |
| L31 | On the map's floating buttons, Explore by Touch reached only a view covering the whole app window. Cause not checked; possibly drawn content. | R8, R9 | none | Open, cause not checked. Not reproduced in F1: Explore by Touch reached both of the fixture's floating buttons (observed), so the fixture does not yet build the real app's cause | G1, G3, conflict 8 |

### Putting values back (register H4)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L42 | Putting a switch back after its direct tap stopped testing with "Android reported an unexpected action (TYPE_VIEW_CLICKED)", so the card's other 3 switches were not tapped. The check after the put-back tap expects no click, so the tap's own click stops it (checked in code: `AndroidValueRestore` passes no expected click). | F1 | none | Open | H4, input stop guards |

### Report wording (register conflict 13)

| ID | Issue | Seen in | Fixes | Status | Register |
|----|-------|---------|-------|--------|----------|
| L32 | One focus problem behind an open drawer was counted as three failures. | R1 | none directly | Changed: R9 reports such stops as "not a failure" or "for review". Not re-assessed against the strict-reporting rule | Report |
| L33 | A swipe that lost focus was blamed on content that moves by itself, though the quiet watch saw nothing moving. | R1, R5 | 68d86e2 | Not checked | E9 |
| L34 | Stop reasons used the placement's own numbering and a doubled full stop. | R5 | 14b9f4e | Not checked | P |
| L35 | Every return not by Back is counted "from the launcher entry", including returns by tapping a tab. | R9 (checked in code) | none | Open (not reached in F1) | P1, conflict 13 |
| L36 | A tree read used for matching was tens of seconds older than the picture. | R1 | 1dda262 | Confirmed in R2 | A20 |
| L37 | A window event from another app for a window no tree listed stopped testing. | R4 | 8c98397 | Not reported since (not checked in detail) | A13 |

### Faults in the fixture

These are faults in the fixture app, not in the recorder, and are not counted
as issues.

| Round | Fault | Fix |
|-------|-------|-----|
| F1 | The sheet panel started 23 pixels above its down position: a later layout made the container taller and the panel was not moved down with it (the 23 pixels observed; the cause inferred from the code). It gave the gap in L41. | 7d4e0dd |

## What the ledger shows

### Counts

- 42 issues in nine real-app rounds and one fixture round. 30 fix commits
  were made from the real-app rounds; none yet from F1.
- 11 fixed and confirmed by a later round: L1 to L4, L7, L8, L12, L17, L19,
  L36, and L10's c026755. 2 more partly: L16 and L18, each finished by later
  fixes. L20 is inferred fixed, as no later review reported it.
- 6 fixes are not tried on the real app: L13, L22, L26, L27, f7326b1 for L21
  and 0f7e838 for L10. 3 of them, for L13, L26 and L27, met on the fixture in
  F1. 4 are not checked in later reports: L25, L33, L34 and L37.
- 18 are open with no fix or no working fix: L5, L6, L11, L14, L15, L21, L23,
  L24, L28, L29, L30, L31, L35, and L38 to L42 from F1. L32 needs a fresh
  assessment.

Each round found new issues while fixing earlier ones, so the open count did
not fall. After R9, 13 were open and 6 fixes waited for a case. F1 added 5
open issues, and stopped before the drawer, the prompt, the second tab and the
pages, so L5, L6, L11, L15, L28 to L30 and L35 were not reached.

### Where issues come back

Issues are not spread evenly. Grouped by the register's jobs:

| Job | Issues | Rounds with an open issue in this job | Fix commits |
|-----|--------|---------------------------------------|-------------|
| Content position and the layout-change stop (conflicts 6, 7) | L16 to L24, L40, L41 | R1 to R8, F1 | 11 |
| Getting back (conflicts 3, 4, 5, 10, 11) | L11 to L15, L39 | R1 to R4, R7 to R9, F1 | 3 |
| Drawn content and taps outside (conflicts 8, 9) | L25 to L29 | R1, R7 to R9 | 3 |
| Where a tap went (conflict 2) | L7 to L10 | R1, R4, R5, R7 | 6 |
| Which node is the control (conflict 1) | L4 to L6, L38 | R1, R8, R9, F1 | 1 |
| Putting values back (H4) | L42 | F1 | 0 |
| Report wording (conflict 13) | L32 to L35 | R1, R5, R9 | 1, with 68d86e2 counted under content position |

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
3. Control identity has only one fix, but its open issues (L5, L6, and
   possibly L30) cost the most coverage in R9: every row of the drawer and the
   prompt's controls went uncredited or untested.

### Fixes that are not tried

Six fixes have not met a case on the phone. A phone run cannot be planned to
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
the layers card (L39), so only the map, card and sheet screens were met. A
run with Back closing the card is needed to reach the drawer, the prompt and
the tabs.
