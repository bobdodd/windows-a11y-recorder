# Android exploration issues grouped by cause

The [issue ledger](android-exploration-issue-ledger.md) files each issue under
the area where it showed: where a tap went, getting back, content position,
and so on. This page files the same issues by the mistake in the recorder
that made them. An area can hold issues of several causes, and one cause can
show in several areas, so fixing one area's issue often leaves the same
mistake elsewhere. Each group below names the mistake, the rule that removes
it, the shape to look for in the code, and the corpus check that finds it in
past recordings.

The grouping covers L1 to L60. L54 to L60 come from the
[F5 review](android-exploration-failure-review-f5.md) and are not yet in the
ledger. Where an issue's cause is not checked, it is grouped by what it
shows, and the group says so.

Evidence terms are those of the [rule register](android-exploration-rules.md):
observed, inferred, checked in code, checked by test, and not checked. The
grouping itself is inferred, from the ledger's descriptions and the reviews.

## Summary

| Group | Mistake | Issues | Count | From F5 |
|-------|---------|--------|-------|---------|
| G1 | Input placed from evidence that does not show what is on top now | L25, L26, L27, L28, L40, L46, L53, L54, L56; by symptom L30, L31; predicted L62, L63, L65 | 14 | L54, L56 |
| G2 | The wrong node taken as the control, or the plan credited | L4, L5, L6, L7, L38, L43, L51, L55 | 8 | L55 |
| G3 | A change the recorder or TalkBack caused taken as the app changing | L8, L16, L17, L18, L19, L23, L33, L37, L42, L45; predicted L66 | 11 | |
| G4 | A put-back or return judged by its method or a count, not its result | L12, L13, L14, L20, L21, L22, L24, L41, L57, L58, L60 | 11 | L57, L58, L60 |
| G5 | An expected result taken from a past state of the app | L11, L15, L35, L39, L48, L49; predicted L68 | 7 | |
| G6 | A model answer refused for its form, or asked what Android knows | L10, L47, L50 | 3 | |
| G7 | A record that inherits or defaults its label or wording | L2, L29, L32, L34, L52, L59, L61 | 7 | L59, L61 |
| G8 | Evidence from different moments used as one | L9, L36; predicted L64 | 3 | |
| G9 | Other | L1, L3, L44; predicted L67 | 4 | |

60 issues in all. G1, G3 and G4 hold 32 of them. 6 of the 7 issues F5 added
are in G1, G2 and G4, the groups with the most issues before it.

The fixture hazard review of 25 Dec added 8 more: L61, seen in F5, and L62 to
L68, predicted, not seen on the phone. That makes 68 in all, with G1, G3 and G4
holding 36. L62, L63, L65 and L67 share one cause beyond their groups: a
decision made from the tree alone, which a badly built app can make wrong.

## G1: input placed from evidence that does not show what is on top now

The recorder decides where a finger goes from the tree read, from a stored
point, or from the model's box on an earlier picture. Each of those can
differ from what a person sees on top at the moment of the input: a drawer or
backdrop over the control, a sheet that has moved, a map showing through a
container, a control the tree does not list at all. Badly made apps have
interactive content with no node, so the tree alone cannot settle it.

- L25: steps named the map under a floating button.
- L26, L27: taps outside a card, and route steps, landed on the map.
- L28: the drawer's backdrop, which may or may not have a node, is never
  tapped.
- L40: drags started above the sheet's panel, on the map.
- L46: the sheet's handle, drawn over the map, was skipped as drawn content.
- L53: nodes drawn under a panel decided a tap on the panel.
- L54: a held tap was sent at the point stored when it was held.
- L56: put-back drags started on the open drawer's backdrop.
- By symptom, cause not checked: L30 (Explore by Touch in a drawer reached
  the list), L31 (Explore by Touch on floating buttons reached a whole-window
  view).

Rule: Rule A of the F5 review's revised plan. Every point is placed from the
current screen, by tree and picture together, at the moment of sending, and
must be on the item meant, on top.

Code shape: a call that sends a point (tap, hold, drag, Explore by Touch)
whose coordinates come from a stored value, a box from an earlier answer, or
a tree node's bounds with no check of what is on top. The F5 review's audit
lists 19 such call sites in 11 files, and 5 drags in `AndroidScreenMapping`
(checked in code).

Corpus checks: K1 drag start on something that cannot scroll, K2 drag moved
nothing, K3 same point on different items, K4 tap reaching drawn content or
something under a panel. Picture checks for content with no node need the
recording's video (see "What the checks cannot see").

## G2: the wrong node taken as the control, or the plan credited

Android often lists a control as several nodes: a clickable row, the text in
it, a wider bar holding it. The recorder picks one node as the control and
then credits results to it. When it picks the wrong one, or credits the node
it planned to tap instead of the node Android says was clicked, the credit
is wrong both ways.

- L4: a focus stop on a row did not reach the text or icon in it.
- L5: a click on unlabelled rows was not credited, the match not unique.
- L6, L38: a holder and the control inside it were two candidates, so both
  were skipped.
- L7: a drawer item that opened a place was counted as closing its panel.
- L43: a tap on a row matched by its text counted as a click elsewhere.
- L51: a held control was named by its view id.
- L55: the report credits the planned target, not the control the tap hit.

Rule: Rule B of the F5 review, and the register's one rule for control
identity. A result is credited to the control Android reports, and only to
the planned target when the two are the same control.

Code shape: a result or credit written from the target or proposal variable
rather than from the click event's source or the node on top at the point.

Corpus check: K5 click from another control.

## G3: a change the recorder or TalkBack caused taken as the app changing

Stop guards end testing when the screen changes. Several changes come from
the recorder's own input, from TalkBack drawing its focus box, or from the
app moving content to follow focus. When a guard does not ask what caused a
change, these stop testing for no fault.

- L8: a card closed during mapping's setup input, and the screen behind was
  then named as the card.
- L16, L17, L18, L19: content the app or TalkBack moved to follow focus
  stopped the swipe and Tab passes.
- L23: a sheet that scrolls with no scroll event stopped the swipe pass.
- L33: a lost focus was blamed on moving content no watch saw.
- L37: a window event from another app stopped testing.
- L42: the put-back tap's own click stopped testing.
- L45: TalkBack's focus box over long text stopped the swipe pass.

Rule: not yet in the register. Proposed: before a stop guard acts, the change
is matched against its known causes, the recorder's own last input, TalkBack's
drawing and announcements, and content moving with focus, and only a change
with none of these causes stops testing.

Code shape: a stop decision taken from a change measure (layout change,
picture change, window event, unexpected event) without the last input and
TalkBack's state as arguments.

Corpus check: none built. A count of stops by reason, with whether the
recorder's input or TalkBack speech came just before, would give an estimate
only (inferred), so it is left for review.

## G4: a put-back or return judged by its method or a count, not its result

Putting content back and returning to a place are judged by whether a drag,
scroll action or Back was sent, or by a step count, instead of by where the
content or the app ended. Small offsets, side effects such as a changed tab,
and runs that get worse are then missed.

- L12: Back to close the keyboard closed the drawer behind it.
- L13, L14: Back changed the selected tab, and the change was not undone.
- L20, L21, L22: a few pixels off after a return or put-back stopped testing.
- L24: put-backs are slow.
- L41: a gap smaller than the shortest drag was not closed.
- L57: a put-back a few pixels off is not taken as back after a scroll action.
- L58: a failed put-back leaves its last layout, not its closest one.
- L60: a put-back measured against the place's first layout, not the layout
  its investigation started from, so a layout already back was moved.

Rule: Rule C of the F5 review: the investigation's start as the reference,
one measure of the offset before and after every step, one allowance for close
enough, keep the closest layout, and mark what changed.

Code shape: a loop over put-back or return steps whose exit tests the step
kind, a seen layout or a step count, not the measured offset against the
start.

Corpus check: K8 put-back runs, the offset after each step against the
investigation's start tree.

## G5: an expected result taken from a past state of the app

What a Back or return should lead to is taken from where the visit began,
not from where the app is now. Overlays close and do not come back, Back on
a prompt may do nothing, and a place may have no known way off.

- L11: Back left a full-screen prompt shown, and no return used its Close.
- L15: each drawer item needed its own visit.
- L35: every return not by Back was counted from the launcher entry.
- L39: a card with no allowed way out.
- L48: the Back on a prompt was judged against a drawer that had closed.
- L49: a control that closes the place was tapped before the others.

Rule: the register's Decisions 1 and 3, and the F4 note that an overlay is
transient: the expected result is taken from the current place and its known
ways off, never from an overlay that has closed.

Code shape: an expected place set at the start of a visit or route and
compared after later inputs, with no update when an overlay closed.

Corpus check: none built. The notes name expected places in free text, so a
check would depend on wording.

## G6: a model answer refused for its form, or asked what Android knows

- L10, L50: an answer was refused for one value over a length limit, and the
  tree rules decided instead.
- L47: whether a page is a screen or an overlay was left to the model, which
  answered differently between runs, where Android's window and activity
  facts decide it.

Rule: the register's rule that Android's facts come first and a refused
answer is asked again with the broken rule named.

Code shape: an answer check that drops the whole answer for one field.

Corpus check: none built.

## G7: a record that inherits or defaults its label or wording

- L2: a screen cut short was marked investigated.
- L29, L34: report wording inexact, doubled full stops.
- L32: one focus problem counted as three failures.
- L52: TalkBack was turned off with no activity set.
- L59: inputs sent while returning inherited the testing activity: a Back
  since F1, and the tab tap since F5.

Rule: Rule D of the F5 review: each input and record states its own purpose
as a required argument.

Code shape: an activity or label held in ambient state (`CurrentDoing`) and
read by the code that records an input.

Corpus checks: K6 test evidence sent outside any investigation or while
returning to the screen under test, K7 input with its activity not known.

## G8: evidence from different moments used as one

- L9: a panel a tap opened late was missed.
- L36: a tree used for matching was tens of seconds older than the picture.

L5's F4 shape, a click source read while the drawer slid away, and L54 also
use evidence from another moment; they are filed under G2 and G1 by what they
broke.

Rule: evidence used together is read for the same moment, or the later one
is waited for.

Code shape: a tree and a picture, or a node and an event, compared with no
check of their times.

Corpus check: none built.

## G9: other

- L1, L3: saving the exploration between recordings, and starting from
  nothing without asking.
- L44: a fixed list of risky words, decided in the register.

## Corpus checks

The checks run over a recording with `ExploreReplay checks`. They use the
recording's trees, Android events and the explorer's own records, and know no
app.

| Check | Finds | Group |
|-------|-------|-------|
| K1 | A drag whose start, routed as Android routes a touch over the latest tree, reaches a node that takes touches and cannot scroll, with no scrolling ancestor | G1 |
| K2 | A drag after which no node of the app's window moved | G1 |
| K3 | The same point sent on the same place on different visits, reaching different items | G1 |
| K4 | A tap reaching a drawing surface, or a node other than the step's target, where the target is under it | G1 |
| K5 | A tap whose click event came from a node other than the one the touch reaches; a tap with no click; a click whose source is not given or not in the tree | G2 |
| K6 | A step marked as evidence between an investigation's end and the next start, or while returning to the screen under test | G7 |
| K7 | A step with its activity not known | G7 |
| K8 | Put-back runs that came within the allowance and went on, or ended further than their closest | G4 |

Their touch routing is their own, not the recorder's: the window is the
highest layer at the point, leaving out accessibility overlays, and within it
the children drawn last are visited first, to the deepest node shown at the
point that takes the touch. The tree used is the last one read before the
step was sent, by the phone's clock where both times are known.

## What the checks found

Run over the fixture rounds F1 to F5 and one recording of the real app, with
an allowance of 8 pixels (observed in the check output; the allowance is a
setting of the check, not the recorder's value):

| Check | F1 | F2 | F3 | F4 | F5 | Real app |
|-------|----|----|----|----|----|----------|
| K1 drag reaches something that cannot scroll | 0 | 1 | 1 | 1 | 3 | 1 |
| K2 drag moved nothing | 6 | 8 | 8 | 8 | 10 | 2 |
| K5 click from another node | 0 | 0 | 0 | 0 | 0 | 0 |
| K5 tap with no click | 0 | 7 | 1 | 1 | 1 | 4 |
| K5 click source not given | 0 | 0 | 6 | 0 | 0 | 1 |
| K5 click source not in the tree | 0 | 0 | 0 | 1 | 0 | 6 |
| K6 evidence while returning | 1 | 0 | 0 | 2 | 1 | 0 |
| K7 activity not known | 0 | 0 | 0 | 2 | 0 | 0 |
| K8 put-back went on or ended further | 0 | 0 | 0 | 0 | 3 runs | 0 |

What they mean:
- K1 in F2 to F5 is the drag on the drawer's backdrop (L56), latent since F2.
  In the real app it is a mapping drag that started on a drawer's menu row.
- The K2 drags that are not K1 all started on the sheet's container above
  its panel, where the map shows through (L40): 6 in F1 and 7 in each of F2
  to F5. The ledger's own counts were 6 in F1 and 7 in F2.
- K5 routing agreed with Android's click event on every tap whose click
  source was in the tree: 3, 28, 35, 39 and 43 taps in F1 to F5, and 4 in the
  real app. This is the check of the routing itself (checked by the check).
  F2's 7 taps with no click are the fixture's known drawer fault. The single
  ones in F3 to F5 are on the account prompt's Close; their cause is not
  checked. The click sources not given (F3) and not in the tree (F4) are L5's
  two shapes.
- K6 is L59's shape in F1, F4 and F5.
- K7 in F4 is L52.
- K8 in F5: the drawer run (L57, L58), the mapping run at 14 s (L57) and the
  Lines run (L60).
- K3 and K4 found nothing.

The checks are new code, so their tests could not first fail on older code.
Their tests use made-up trees: a backdrop over a drawer, a container over a
button, drawing order ties, the layout measure, and each step check.

## What the checks cannot see

- Content with no node. The checks route touches over the tree only. A
  control drawn with no node, or a panel the tree lists as a larger container,
  is not seen; in F5 the map above the sheet's panel was inside the
  container's node (L40). Picture checks need the recording's video file,
  which the recording keeps beside the MCAP file, not inside it (checked in
  the F5 recording's video records).
- A tap that missed its planned target. Each step names the item on top at
  its point, not the target the plan chose, so K4 and K5 cannot find L54 or
  L55. Rules B and D of the F5 review add the planned target to the record.
- Groups G3, G5, G6 and G8 have no check built.
