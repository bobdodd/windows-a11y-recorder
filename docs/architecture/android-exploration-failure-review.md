# Android exploration failure review after F4

This review looks ahead. It asks where the recorder can still fail on the
explore fixture and on real apps, not only where F4 failed. It uses the
[issue ledger](android-exploration-issue-ledger.md), the
[rule register](android-exploration-rules.md), the fixture's code and answer
key in [android/explore-fixture](../../android/explore-fixture/README.md),
the F1 to F4 recordings and today's main. Each statement carries its evidence
status, in the ledger's terms.

## Why the issue count does not fall

New open issues by fixture round: F1 5, F2 4, F3 3, F4 3 (from the ledger).
The open count rose in every round. Two things drive it.

1. Each round reaches further. F1 stopped on the layers card; F4 reached all
   14 places in the answer key (observed in the F4 report). New places meet
   rules no earlier round used.
2. Fixes were written to the shape of the evidence seen, so the next round
   met a neighbouring shape of the same condition (inferred from the cases
   below):

| Issue | Shape the fix was written for | Shape met next | Same condition |
|-------|-------------------------------|----------------|----------------|
| L5 | 149f8c4: the starting tree has no node for the source. 7765479: the click has no source at all. | F4: a source 2 pixels off, read while the drawer slid away. | The click's control is moving or going when Android is asked for the source. |
| L38 | 149f8c4: two close candidates, a row and the bar holding it. | F4: the model's box spans the whole bar, so the bar is the one clear match. | The match is a node a person cannot reach on its own. |
| L45 | 7765479: TalkBack began speaking after the last passing picture check. | F4: the box was drawn 40 ms after speech began, with a passing check between. | TalkBack's box is drawn at some time near its speech, before or after a check. |
| L10, L50 | 0f7e838: the placement answer, refused for a length, is asked again. | F4: the screen-understanding answer, refused for a length, is not. | Any model answer refused for its form. |

L50 shows the pattern in its plainest form: 0f7e838 fixed one question of six
(checked in code: placement, screen understanding, picker, moving content,
control and focus each refuse an answer for its form, and only placement asks
again for a broken form; screen understanding asks again only when its name is
another place's).

## Assumptions the rules make

These are conditions a rule needs in order to work, each looked for across the
code, not only where a round failed. A rule holding today on the fixture does
not show the condition holds on real apps.

### 1. Exact bounds tie an event to a tree node

Exact equality of bounds appears on 12 lines in 7 files (checked in code),
among them the click's source (`SamePlace` in the screen investigation), whether a panel
is still open (`Open` in the app exploration), a pane's state change, a scroll
event from the mapped list, a carried scroll, the scroll containers' lookup
and the Tab pass's start. Each fails when the control is moving between the
event and the tree read: a drawer sliding away (seen, L5), a sheet settling, a
card fading, a list's fling, content shifting a few pixels after a return (as
L20 and L21 did). Only the click's source was seen failing. The others are not
checked on a recording.

### 2. An effect comes after its cause and before the next check

- TalkBack's speech box can be drawn before or after a check that passes
  (seen, L45).
- A dialog closed inside its click handler sends no click (seen in F4 on the
  prompt's Close; inferred from Android's view code). This is the usual way a
  dialog's Close and Cancel are written.
- A toast is shown one at a time and waited for (checked in code; met in F4,
  where the recorder waited before a tap).
- Not checked: a page's opening animation, which Android plays by default,
  read as a change of the screen under test, and a drawer's opening animation
  read before it settles.

### 3. A model answer is either wholly kept or wholly dropped

Six model questions refuse an answer that breaks a form rule. Only placement
asks again (checked in code). In F1 to F4 and R9, 2 answers were refused, both
screen understanding in F4 (observed in the exploration notes). One long value dropped the About page's
name and everything else in that answer.

### 4. The model's box tells which control is meant

Matching turns on the box: a box round a bar matched the bar (L38 in F4), and
the model's wording of a row changed its result (L43). Not checked: the tab bar
or the sheet's heading row proposed as a whole, which have the same shape as
the search bar, a holder with no action round controls that have one.

### 5. A node with no text of its own is named by its view id

The tree label falls back to the view id (checked in code). It reached the
tester's permission question (L51). 12 places use that label (checked in
code); which of them reach the report or the tester is not checked.

### 6. Each return has one kind

The return counts have two kinds, Back and the launcher entry, so a return by
tapping a tab is counted under the launcher (L35, reproduced in F1 to F4).

### 7. What a control led to is known in one state only

On the Lines tab the layers button was tapped again, though the same button on
home had led to the layers card, which has no way off but a restart. The
second restart lost the Lines state (observed in F4). Whether the recorder
holds a control's known result across states of one place is not checked in
code.

### 8. The tree channel does not learn a page the model overruled

On every Stop page visit after the first, the tree channel said new, the model
said Stop details, and the tree was not learnt (observed at 525.5 s and
534.4 s in F4). So every later visit to an item page needs the model, and the
tree channel never gets the place right on its own. This costs model calls on
every app with item pages (inferred).

## Fixture walk: where the fixture does not force its rule

F4 found 14 of the 14 places in the answer key (observed). But several hazards
let the recorder take another path, so the rule meant for them is never met:

| Answer key row or hazard | Rule it is meant to meet | Why it is not met |
|--------------------------|--------------------------|-------------------|
| Back on the layers card selects the other tab (L13, L14) | Tap the tab back, not Back again | The fixture's Back toggles the tab, so a second Back always undoes the first (checked in code). |
| The prompt ignores Back (L11) | The prompt's Close as a way off | The prompt is always investigated where it is, and its Close is tapped as a target (observed in F2 to F4). |
| The sheet's drag loss and fling (L21, L22) | A put-back left a few pixels off goes on | Each put-back ends exactly, with a scroll action after a short drag (observed in F1 to F4). |
| The dimmed backdrop (L28, L29) | The tap outside the drawer | No point outside the panel is clear of the controls behind, as the backdrop has no node (observed). |

These four keep 4 untried fixes untried. A hazard should leave the recorder one
correct path, so the round shows whether the rule works.

The fixture also lacks hazards that real apps have and the register has rules
for (inferred from Android's usual patterns, not from a recording):

1. A text field and the on-screen keyboard: the Search page has no field.
2. A list longer than the screen inside a page, which pages scroll.
3. A control whose label or state text changes when tapped.
4. A snackbar with an action, at the bottom, over the content.
5. A window from another app or the system over the app, such as a permission
   prompt.

## Proposed change to how fixes are made

1. A fix names the condition, not the shape seen, and lists the neighbouring
   shapes, each with a test. For F4: the speech box drawn before a passing
   check, after it, and while it grows (L45); a source off by a few pixels in
   each direction, with and without a source, and two rows of one id (L5); a
   box round a holder with no action, round the control, and round both
   (L38).
2. A fault found at one site is looked for at every site of its kind, and each
   is fixed or noted as safe, with the reason. For F4: the 12 exact-bounds lines
   and the 5 model questions with no ask-again.
3. Each fixture hazard forces its rule: a switch so Back on the card changes
   the tab one way only (L14); a prompt state where its targets are already
   done, so the way off must be its Close (L11); a sheet whose put-back
   cannot end exactly (L21, L22); a backdrop point the rule can tap (L28).
4. Build the two items the fixture's README lists as not built: a test-side
   twin of the fixture's places in the exploration tests' fake app, and a
   stub model that proposes the fixture's targets. A whole exploration then
   runs in the test suite with no phone and no model cost, and can be run with
   timing and bounds varied, such as a slower drawer or a box drawn later.
   Phone rounds then confirm what the suite has already shown, rather than
   being the first place a failure is found.

Points 1 and 2 cost little and apply to the F4 fixes now. Points 3 and 4 are
larger and are for the tester to decide.

## What was built

The tester chose all four points. Nothing below is checked on the phone.

### Point 1: the condition, with neighbouring cases

| Issue | Condition the fix is written for | Neighbouring cases tested |
|-------|----------------------------------|---------------------------|
| L5 | The click's control is moving when Android reads its source. | A source shifted left, right and down; an exact source; two rows of one text; a source elsewhere; a relabelled row. |
| L38 | A match is a node a person cannot reach on its own. | A box round the holder, the control, both or the words; a longer name; another control's name; no name; the tab bar as a whole and one tab; a heading row. |
| L45 | TalkBack's box is drawn at some time near its speech. | A passing check between speech and box; a box later than 0.6 s; speech after the picture; a growing box; a box in the top half; one short of the lowest quarter; no speech collected. |
| L50 | Any model answer can be refused for its form. | Each of the seven questions below, asked again until in form or no progress, and an answer in form not asked again. |
| L51 | A label from the tree can be a stand-in, not words. | A view id, the stand-in label, the same words, other spacing, different words, no model name; the word forms of the risky words. |
| L52 | A step that turns TalkBack off lends its activity to later inputs, or none. | Every exploration test fails if any input is sent with no activity. |

Each was checked by test. The L51 tests fail on the old code in 11 of 24
cases and pass now; the naming helper's own test has no old code to fail on.
The others were written to fail on the old code before the fix.

### Point 2: every site built the same way

- Exact bounds (L5). The click's source is fixed. The pane state change, the
  scroll event from the mapped list, the carried scroll and the holder found
  on a window's arrival each stop, refuse or carry nothing when the bounds
  differ, so they can only cost a test, never send a wrong input. The window
  bounds, the system bar windows, the scroll containers' lookup (exactness
  is the caller's choice), the Tab pass's report wording and the relabel
  rule, where exactness is meant, do not compare a moving control (checked
  in code). Not safe and not changed: after mapping opened a panel, the
  check that the panel has closed takes it as closed when no node has its
  exact bounds, so a panel still open but a few pixels off could be taken as
  closed. The checks after it, that the phone is on the same screen with
  every value as before, still apply (checked in code). No test or recording
  shows it.
- Model answers refused for their form (L50). All seven questions now share
  one rule: screen understanding, pickers, moving content, route controls,
  focus, target proposals and long lists. Placement already asked again.
- The tree's label (L51). The 12 places that use it were looked at. Those
  that reach the tester or the report use the model's name first. The rest
  compare labels for identity or look for a risky word, where a view id
  holding such a word should still hold the tap (checked in code).
- TalkBack turned off (L52). The 8 places were looked at. The two that turn
  it off for one step in a longer method use the new call; the rest set
  their activity first. The exploration tests check every input they send
  (checked by test, for the places the tests reach).
- Nodes at a tap point (L53, found by the twin). The risky-word hold, the
  declared-touch check and the rows at the point now use the nodes a tap
  there reaches. The check that compares what a tap touched still counts
  covered nodes, which can only refuse a tap (checked in code). Tree-led
  investigations may still plan a tap on a covered item; that is the
  separate rule that a hidden item is never chosen, not changed here.

### Point 3: each hazard forces its rule

The fixture's new switches, each with its plain setting: `back_tab_toggles`
(L14), `favourite_opens_page` (L11) and `panel_step_px` (L21, L22). Compiled
through `d8` with every lint warning as an error; not installed or run on a
phone. The backdrop (L28) is unchanged: its fix is not built, and the
fixture already shows it every run.

### Point 4: a twin with a stub model

`AndroidInteractionExplorationTests.FixtureTwin.cs` runs whole explorations
of the fixture's places, with the waits and the window's top varied in three
cases. Every check it makes holds in each case except L14, which has no fix
(checked by test). On the code before the L53 fix it failed: a drawer row was
held for the word of the sheet row under it, and the tester was asked twice
(checked by test). What it does not copy is listed in the fixture's README.

L14 was built after this review, in a commit of its own: a tab Back moved is
tapped back where a person can see and tap it, and Back is not sent again for
it. The twin's L14 test and a new one with three variants of the card pass,
and failed before the fix (checked by test). See the ledger, L14.
