# Android exploration failure review after F5

This review covers fixture round F5, run on main at 30ba3eb with the fixture's
default switches (observed in the About page's text). It compares the run with
the fixture's answer key in [android/explore-fixture](../../android/explore-fixture/README.md)
and with the [issue ledger](android-exploration-issue-ledger.md), and looks
ahead, in the style of the [F4 review](android-exploration-failure-review.md):
for each new fault it names the cause, the nearby cases and every other place
the same pattern is built. Each statement carries its evidence status, in the
ledger's terms. Times are seconds from the start of the recording.

## Result

- All 13 places in the answer key were found: 9 screens, 1 tab state and 3
  overlays (observed in the report).
- The run ended by itself after about 35 minutes (observed).
- The tester was asked once, at 1740 s, about 3 held controls, and allowed all
  3 at 1780 s (observed).
- No model answer was refused for its form, and no fallback was used (observed:
  no such note in the explorer events).

## Ledger issues checked on the phone

| Issue | F5 result | Evidence |
|-------|-----------|----------|
| L14 | Met. At 233 s Back on the Layers card moved the tab to Lines. At 259.5 s, step 78, the recorder tapped Nearby, and the placement at 266.7 s shows Nearby selected. The card then had no way off, and the app was restarted with no tester question, as expected. | observed |
| L39 | Met: the restart was tried before any question to the tester. | observed |
| L44, L51 | Met: one question for all held controls, at the end, naming them by the model's labels ("Saved places", not the view id). | observed |
| L53 | Met: the Account row was not held for a word in the sheet row drawn under it. | observed |
| L11 | Not met. At 1042.9 s Back left the account prompt shown, and the drawer's visit ended with its starting screen not confirmed. No return path used the prompt's Close. The run went on by investigating the prompt itself. Its Close was tapped as a direct-touch test at 1090.9 s and led home. | observed |
| L28 | Reproduced, as expected with no fix built. The drawer's "Close menu (dimmed map area)" had no clear tree match, was filed under home "where its taps were tested", and was skipped by direct touch. The answer key expects "Closed its panel". | observed |
| L29 | Not reached, as no tap outside was sent. | observed |
| L40 | Reproduced, as expected with no fix built. On the return from Lines at 1429 to 1460 s, three put-back drags started at (540, 563), above the sheet's panel at y 1240 to 1254, on the map. Nothing was seen to move. | observed |
| L45 | Failed again on the About page. The swipe pass stopped after 2 swipes on "app picture changed substantially", 12% in (155, 1943) to (925, 2282). TalkBack began speaking the page's long text at 1705.70 s, and the stop came at 1708.8 s. The area is taller than F4's (from 1943, not 2037). The F4 rule takes a change as the box only within 600 ms after speech began. A box that keeps changing while TalkBack speaks would fall outside that window. | stop and speech observed; cause inferred, frames not checked |

The answer key's description of the drawer's backdrop is inexact. It says the
backdrop "has no node", but the captured tree lists `drawer_scrim` as a
visible, clickable node that is not important for accessibility (observed in
tree 590). L28's fix must therefore handle both cases: a backdrop with a node
and one without.

## New issues

### L54: a held tap is sent at the point stored when it was held

Observed:
- At 1791.4 s, step 529, the "remaining taps only" visit of home tapped
  (540, 1642) for the held "Add favourite place".
- The step names its target "Next in 24 min" (TextView), and the tap opened
  Stop details.
- Tree 1155, read at 1729.1 s, shows the sheet fully raised: "Add favourite
  place" at y 481 to 534, and Stop 8's row at y 1558 to 1695.
- (540, 1642) is where "Add favourite place" was on the first visit, with the
  sheet down.

Cause (checked in code):
- A later visit matches the model's proposals from the first visit to the
  current tree again (`RematchShownAsync`), then builds the input plan with
  `AndroidProposalInputPlan.Build`.
- `Build` starts each target's box from the model's box, which is drawn on the
  first visit's picture. Where a node matches, it uses the part of the node
  that overlaps that box, so a model-chosen place is never enlarged.
- On the later visit the node for "Add favourite place" had moved up to y 481
  to 534, so it no longer overlapped the old box at about y 1600. With no
  overlap, the box stayed the old one, and the tap went there.
- The step's name, "Next in 24 min", comes from the rule that a step names the
  item drawn on top at its point (e79d4ca).

The stale point came from an old picture, not from the tree. A control with no
node depends on the picture alone, so a rule that only placed input from the
tree would not have prevented this.

The path that matches a visit's targets again dates from 30 November and
1 December. 1eb3a07 (L44, 24 December) only sent held taps down it (checked
with git blame). In F4 the same held tap landed correctly, because the sheet
was down at the time (observed in the F4 notes and report).

Rule broken: A in the revised fix plan below.

### L55: the report credits the planned target, not the control the tap hit

Observed:
- The report gives target 9, "Add favourite place", Direct touch "Click", and
  says it "was then tapped with the tester's permission".
- Its expected result, the second way into the account prompt, was never met.
- The mis-tap is the fourth of the "4 different items there open it" listed
  for Stop details.

Cause (inferred): the result is filed under the planned target, although the
step itself named another control.

Rule broken: B in the revised fix plan below.

### L56: put-back drags start where the content does not move

Observed, in the drawer visit, steps 266, 268 and 270. Drags at x 720, from
y 563, while the drawer was open. Tree 590 shows `drawer_panel` at x 0 to 731
and `drawer_scrim`, clickable, over the whole window, so the finger landed on
the drawer's backdrop. "Nothing was seen to move" each time.

The same shape was in F2 (step 153), F3 (step 171) and F4 (step 373), found by
the corpus check after F5 (observed in those recordings). It was not reported
then, as no report names where a drag started.

On Lines, steps 3, 6 and 8 of the return at 1429 to 1460 s were drags from
(540, 563), with the sheet's panel at y 1240 to 1254 (trees 994 to 1015).
That point is inside the sheet's container but above the panel, on the map.
This is L40, open since F1, reproduced; it is not a new issue. An earlier
draft of this review counted it under L56.

Cause (checked in code in part): `DragLine` leaves out only other windows
(`Occluders`), not panels drawn inside the app's window. `StartOnContent`
moves the start onto content only when the last moving step's parts are
known. Whether `CoveredFrom` saw the scrim is not checked.

This is the drag form of the rule already set for taps: input goes only to
what is on top and visible.

Rule broken: A3 in the revised fix plan below.

### L57: a put-back a few pixels off is not taken as back

Observed:
- On the drawer visit, the scroll action at step 2 brought the start's items to
  4 pixels away. The return went on: a drag (step 3), another scroll action
  (step 4), a drag (step 5) and a scroll action forward (step 6).
- On Lines, step 5 was "slow drag further from the start first, up 226 pixels,
  for the start's items 4 pixels away", moving the content 203 pixels away.

Cause (checked in code): `RestoreAsync` takes "near" as back only after an
approach by drags (`NearAsync` needs a drag already learned). The test after a
scroll step is `AtStart` alone. So when the drags have moved nothing, a step
that lands 4 pixels off is never accepted.

This contradicts L21 and L22: every item off by the same few pixels is the
layout from then on.

Rule broken: C in the revised fix plan below.

### L58: a failed put-back leaves its last layout, not its closest one

Observed:
- The drawer return ended at step 6, a scroll action forward that moved the
  content 1120 pixels up, leaving the sheet raised.
- The Lines return ended at step 10 the same way. Its step 9 had brought the
  panel to y 1457, its resting place (trees 1016 to 1019).
- The sheet stayed raised from 756 to 1158 s and from 1460 s to the end
  (observed in every tree in those spans).
- Later visits accepted the raised layout as "the place already holds this
  state". That layout is the precondition for L54.

Cause (checked in code): the loop breaks when a step brings back a layout
already seen, after that step has been sent, and returns `current`.

Rule broken: C in the revised fix plan below.

### L59: a tab tapped to return is labelled as a test

Observed: step 78, the L14 tap back to Nearby, has activity
"testing-direct-touch", evidence true, and intent "to test it by direct
touch". It was a return step.

Cause:
- Each input takes its activity from the work in progress. That activity is
  set once, where the work starts, and held for the code it calls
  (`AsyncLocal`, checked in code).
- The L14 tap is sent within the return from a direct-touch test, and sets no
  activity of its own. So it inherits "testing-direct-touch" (inferred from
  the step and the code).

The fault is older than cc89abe. The corpus check (K6) finds the same shape in
F1 step 78 and F4 steps 73 and 287: a Back sent while returning to the screen
under test, recorded as "Press Back, to test it by direct touch", with activity
"testing-direct-touch" and evidence true (observed in the step records). That
Back comes from 0feffcc. cc89abe added one more input sent within the same
return, so it inherited the same wrong activity (checked with git blame).

Rule broken: D in the revised fix plan below.

### L60: a put-back measures against the place's first layout, not the investigation's

Observed in the trees and explorer notes; cause not checked in code:
- On Lines at 1429.4 s, steps 434 to 443 put content back after investigation
  18a21d17 had ended. The note says the content was being put back "as it was
  when investigated".
- The sheet was already as investigated. Its heading "Lines" was at y 396 in
  tree 758, the investigation's start tree, and again in tree 977, at 1429.5 s.
- The heading was at y 1520 in the place's first-seen layout.
- The 10 inputs moved the sheet down, to y 1516, and back up, to y 396 at
  1460.0 s. Measured against the investigation's start tree, the offsets
  before and after each step were 0, 1106, 903, 903, 1120, 917, 917, 714, 714,
  1120 and 0 pixels (corpus check K8).

Cause (inferred from the trees and the note): the put-back takes the place's
first-seen layout as its reference, while the investigation it follows began
from another layout. So a layout already back was taken as moved.

Rule broken: C in the revised fix plan below.

## What the recording cannot show

L54 and L55 cannot be found from the recording alone. Each step record names
the item on top at its point (e79d4ca), not the target the plan chose, so a tap
that reached another control looks like a tap on that control (observed in the
step records; the corpus check K5 finds no such case for this reason). Rules B
and D below therefore record both the planned target and the one reached.

## Which new issues recent fixes caused

None of F5's new issues is a new shape from recent code. The code at fault in
L54 to L58 and L60 dates from 30 November to 15 December (checked with git
blame). L59's shape was already in F1 and F4 (observed by the corpus check
K6); cc89abe's tab tap is one more place where it shows.

A recent fix did trigger them. Through L14, the tab was put back to Nearby, so
the drawer was first tested over the long Nearby sheet. In F4 it was first
tested over Lines (observed in the place names). The drawer's Tab pass then
reached behind it and raised the sheet (observed in the trees). The raised sheet
is what made the held tap miss.

The corpus check, run over F1 to F5, corrects an earlier statement here that F2
to F4 had no drag that moved nothing (checked by the check, against the trees):
- F1 had 6 drags that moved nothing, all of the L40 shape.
- F2, F3 and F4 each had 8: 7 of the L40 shape and 1 of the L56 shape, on the
  drawer's backdrop.
- F5 had 10: 7 of the L40 shape and 3 of the L56 shape.
- A put-back that came within the allowance and went on, or ended further than
  its closest layout, was found in F5 only: the drawer run (L57, L58), the
  mapping run at 14 s (L57) and the Lines run (L60).

So these faults had been in the code all along, and a newly reached state
showed them. They point to rules the code applies in some places and not in
others, which the plan below addresses.

## Revised fix plan

The plan fixes four rules everywhere they apply, not the six sites that failed.
Each rule says where its evidence comes from. None of them assumes that an
app's controls are in Android's tree: badly built apps have controls that are
drawn without a node, backdrops with no node, and lists drawn on a canvas.

### Rule A: input is placed from the current screen

Every tap, Explore by Touch point, Tab start point and drag is placed from the
current screen, just before it is sent. A point stored from an earlier visit,
an earlier picture or an earlier plan is never sent as it is.

A1. Find the target again, using both sources.
- Tree: when the target matched a node, find that node again by identity (role,
  words and ancestry, as the control identity concept sets out). Its place is
  then its current bounds.
- Picture: find the target's image from the reference picture in the current
  picture (see "Picture relocation" below). This is the only source for a
  target with no node.
- Both: when the target has a node, both are used. The picture must show the
  target where the tree puts it; if the two disagree, nothing is sent and the
  report says so.
- When the target cannot be found in either, nothing is sent, and the target is
  reported as not tested on this visit, with the reason.

A2. Check the point is on top, using both sources.
- Tree: the first item a touch at the point reaches, after leaving out items
  that are not visible, is the target or inside it (as today's rules already
  check for taps).
- Picture: the point is not inside a panel or dimmed area measured from the
  pictures (the measure in-window arrival already makes), not inside drawn
  content such as a map, and not inside TalkBack's speech box.
- A backdrop with no node is found from the picture's dimming. When it covers
  the point, only the backdrop itself may be the target there.
- Nothing is sent if either source shows something else on top. The route
  planner and the test plan must not choose such a target in the first place
  (they leave it out); the check before sending is the guard, not the means.

A3. Place drags on content that moves.
- A drag starts only where, by A2, the container's content is on top.
- When the container's items have nodes, the start is on an item that moved
  whole with the last step that moved the content.
- When they have none, as in a list drawn on a canvas, the start is where the
  picture showed movement on the last step that moved the content.
- When no such start exists, no drag is sent. Scroll actions are used if the
  container offers them; if it does not, the put-back ends and Rule C4 applies.

### Rule B: a result is credited from what happened

A tap's result is credited to its target only on evidence that the target
received it, in this order:
1. Android's click event with the target's node as its source (observed).
2. A change in the tree or the picture at the target only, such as its state or
   look (observed, and the credit is inferred).
3. A new window or place, credited to the target only when, by Rule A, the
   target was on top at the point when the tap was sent (inferred).

Otherwise, the result is filed as "the tap reached another control", naming
what was on top, and no edge of the navigation graph is credited to the target.
Each step records both the planned target and the item on top that the tap
reached, so a miss can be found from the recording.
A target with no node is credited only from 2 or 3, always marked inferred.

### Rule C: a put-back is judged by where the content ends

C0. The right reference. A put-back after an investigation puts back the layout
that investigation started from, not the place's first-seen layout (L60). The
layout is measured before the first step, and a layout already back sends
nothing.

C1. One measure. Each layout is measured against the reference layout by the
same function, whatever step produced it:
- items with nodes: their offset from the reference, by the tree;
- content without nodes: the offset of reference bands of the container's
  picture, by picture relocation along the container's axis.

C2. Back means close enough. After any step, a layout whose items are all off by
the same amount, within the allowance L21 set, is taken as back, and the offset
is recorded. Every input placed afterwards uses Rule A, so the offset cannot
send a tap to the wrong place.

C3. Keep the closest layout. The put-back records the closest layout it has
reached. When it ends without reaching back, it returns to that layout by
inverse steps (a scroll action the other way, or a drag measured from the
recorded offset). It does not stay on its last layout.

C4. Say when the layout has changed. When even the closest layout cannot be
restored, the place is marked as holding a changed layout. Later visits do not
take that layout as the place's state, and Rule A still places every input.

### Rule D: each input states its own purpose

The work that sends an input states its activity when it sends it. An input
does not take its activity from enclosing work, which may be a test pass
around a return. Concretely, the activity becomes a required argument of each
send. A new send that states none then fails to build, rather than inheriting a
wrong label. The send also states its planned target, beside the item on top
at its point (Rule B).

## Picture relocation

The recorder has no way today to find part of an earlier picture in a later
one. Its picture checks compare the same place in two frames: changed pixels,
whole-frame difference, same or changed area, and darkening (checked in code).
The first visit's picture is kept with the model's proposals
(`Discovery.Frame`), so the reference exists.

One new function serves Rules A and C:

- Input: the reference picture, a box in it, the current picture, and areas to
  leave out (speech box, password fields, areas the motion watch marks as
  moving).
- Patch: the box, grown by a margin of surrounding pixels, so that look-alike
  controls, such as list rows of one design, are told apart by their text and
  neighbours.
- Search: zero-mean normalised cross-correlation over the app window. The
  search looks first at the offset the tree suggests, when the target's
  neighbours with nodes moved, and then over the whole window. Pictures are
  compared at the device's own size, as both come from the same phone.
- Accepted: one clear best place. Its score must pass a threshold, and must
  beat the best place that does not overlap it by a margin. Both values are
  settings, measured on the fixture and the corpus of past recordings, not
  constants.
- Result: the box's place now, and its score and margin for the report. Or
  "not found", or "not unique", with the two best places.
- When the result is "not unique", the model is asked once where the target is
  now, with the reference crop and the current picture. Its answer is checked
  by Rule A2 like any other. When the result is "not found", the target is
  taken as not shown, and nothing is sent.

Speed: the patch search is cheap next to a model question, and runs only when
input is about to be sent to a target found on an earlier picture.

## Audit of every place that sends input or credits a result

The audit checks each of these places against Rules A to D. A place may pass
the audit unchanged, but each must be listed with its answer:
- where its point comes from;
- whether that point is current;
- whether it uses both the tree and the picture;
- what it credits a result from;
- what activity it sends.

Places that send a point (checked in code; 19 call sites in 11 files, plus 5
drags):
- direct-touch tests and their pending-tap and remaining-methods visits
  (AndroidScreenInvestigation, AndroidAppExploration);
- route steps, the L14 tab tap, ways off a place, and value put-backs
  (AndroidAppExploration, AndroidWaysOff, AndroidValueRestore);
- Explore by Touch points (AndroidScreenInvestigation, AndroidSwipeInvestigation);
- Tab starts (AndroidScreenInvestigation, AndroidTabRecheck,
  AndroidAfterListChecks);
- slide and slide-child taps (AndroidSlideShowInvestigation,
  AndroidSlideChildren);
- every drag in mapping, return to start, approach and put-back
  (AndroidScreenMapping).

Places that credit a result: the direct-touch outcome, the edges recorded in
the navigation graph, and the report's target table and summaries.

## Build order

Each step starts with tests that fail on 30ba3eb.

1. Picture relocation, on its own, with synthetic pictures:
   - a control moved within a sheet;
   - one of several look-alike rows;
   - a control covered by a panel;
   - a control no longer shown.
2. Rule A in the plan builder and at every send in the audit:
   - L54's held tap after the sheet moved, for a target with a node and for one
     with none;
   - a target under a backdrop with a node and under one with none;
   - a drag start over a drawer (L56), and over a map showing through the
     container (L40).
3. Rule B: a tap that reaches another control is not credited (L55), and a
   target with no node is credited only as inferred.
4. Rule C:
   - a scroll action that lands 4 pixels off, with drags that move nothing
     (L57);
   - a last step that undoes the best layout (L58);
   - a put-back after an investigation that began from a layout other than
     the place's first, which must send nothing when that layout is shown
     (L60);
   - the same two cases for content drawn without nodes.
5. Rule D: the activity becomes a required argument, and the L14 tap is
   labelled as returning (L59).
6. Each fix is replayed on F4 and F5 before the phone. For F5, the replay must
   show the held tap placed on "Add favourite place", and the drawer's drags
   not sent.

## Fixture and twin changes, to look ahead

So far, rounds have met a known screen in a state no test had covered. The
twin and fixture should cover those states first.

- The twin runs each place in each state the fixture can reach:
  - the sheet down and raised;
  - either tab selected;
  - the drawer open and closed over each of these;
  - a layout changed between visits.
- The fixture gains a switch for a backdrop with no node at all, beside today's
  backdrop node that is not important for accessibility. With it, Rule A2 is
  tested from the picture alone.
- The fixture gains a control drawn with no node in the sheet, so that Rules A
  and B are tested for a moving target with no node.
- The answer key's description of the drawer's backdrop is corrected: it has a
  node that is not important for accessibility.

## Still open from earlier reviews

- The J11 fallback for a tab that cannot be tapped back.
- The moved-tab check at the other places Back is sent.
- The unsafe `Open` panel-closed check.

## Not checked in this review

- The focus-order results (34 WCAG 2.4.3 failures and 63 stops behind
  overlays) were not compared with F4.
- The 4 home targets and 1 Lines target left for manual review are markers and
  the drag handle, which have no nodes. The report is probably right to leave
  them for review (inferred).
