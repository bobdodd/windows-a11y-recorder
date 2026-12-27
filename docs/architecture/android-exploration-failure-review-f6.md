# Android exploration failure review after F6

This review covers fixture round F6, the first paid round of the
[pre-retest plan](android-exploration-pre-retest-plan.md), run on main at
7ad1d22 with Rule A (parts A1 to A3) and the cached question order, on the
explore fixture with its default switches. It compares the run with the
fixture's answer key, the [issue ledger](android-exploration-issue-ledger.md)
and the [F5 review](android-exploration-failure-review-f5.md). Each statement
carries its evidence status, in the ledger's terms. Times are seconds from the
start of the recording; steps are the explorer's step numbers.

The round's measure, set by the plan, is whether each new issue's cause was
found from the recording. All five new issues below had their cause found:
four from the recording and the code, and one, L77, also by running the drag
start check again on the recorded screenshots.

## Result

- The run ended by itself after about 35 minutes (2099 s), with 12 places and
  1 tab state found and 13 investigated, as in F5 (observed in the report).
  562 steps were sent.
- Every place's kind matches the answer key: the pages are screens, the
  drawer, the Layers card and the account prompt are overlays (observed). There
  is no favourite page, which is right with default switches.
- The About page was named by the model's first answer, which was in form, so
  the ask again of L50 was not needed and not exercised (observed).
- The tester was asked once, at 1846.4 s, about 3 held controls, and allowed
  all 3 at 1950.5 s (observed).
- Model use: 132 questions and 132 answers to Claude Opus 5.5; 1,198,431 input
  tokens, 607,052 of them read from the prompt cache (about 51%) and 60,203
  written to it, and 76,613 output tokens. About US$4.08 at list prices,
  against US$6.33 with no cache (computed from the tokens in the recording).
  Placement was 92 of the questions and US$3.08 of the cost.

## Gate F6 checks on the phone

The gate's F5 checks could not be shown by the replay, so they were set for
this round.

| Check | F6 result | Evidence |
|-------|-----------|----------|
| The held tap placed on "Add favourite place" | Met. Step 530 at 1960.8 s tapped it at (540, 531), where the raised sheet had moved it from y 1651, and Android reported a click on the matched node (event 2346). "Saved places" and "I accept the terms" were held and tapped with permission too. | observed |
| The drawer's put-back drags not sent | Met for drags: no drag was sent during the drawer visit. The put-back used scroll actions instead (steps 261 to 263) and showed L57 and L58 again, below. | observed |
| A tap outside the drawer tried on the backdrop | Met. Step 266 at 828.1 s tapped `drawer_scrim` at (896, 360) under H5 and the drawer closed onto home. Step 323 tapped it as a direct-touch target, with the result that it closed its panel. | observed |

The common gate items (full suite, test copy, replays, corpus checks) were last
run at 7ad1d22 and no code changed before the round. The corpus checks were not
run on the F6 recording (not checked).

## Ledger issues checked on the phone

| Issue | F6 result | Evidence |
|-------|-----------|----------|
| L14 | Met again: at 249.1 s, step 74, the recorder tapped Nearby to undo the tab change Back made on the Layers card. | observed |
| L28 | Met: the drawer's backdrop was a direct-touch target (step 323) and its result is that it closed its panel, as the answer key expects. | observed |
| L29 | Met: step 266's outcome says where the tap outside landed and what it closed, "on the backdrop the model read beside it, closed it onto Screen 1". | observed |
| L39 | Met again: the Layers card had no known way off at 492.9 s, so the app was opened again and then restarted, and home was reached at 508.2 s with no question to the tester. The answer key gives this card's way off as an open question. | observed |
| L40 | Reproduced under Rule A. On the put-back from Lines, steps 437, 440 and 442 at 1520.7 to 1535.7 s started at (540, 563), above the sheet's panel at y 1240 to 1254 and later 1051, on the map (observed in trees 1021, 1031 and 1041 and screenshots 316 and 320). Nothing was seen to move. These are the same points as in F5. Cause in L77. | observed |
| L11 | Reproduced, as expected with no fix built (F8): Back on the account prompt at 1055.6 s left the prompt shown and Back was not sent again; the prompt's Close was not used in the return. | observed |
| L45 | Failed again, with its fixes 7765479 and dd51857 in place. This row first said no fix was built, which was wrong; corrected on 26 Dec. The About page's swipe pass stopped at 1815.4 s on "app picture changed substantially", 12% in (155, 1943) to (925, 2282). | observed |
| L47 | Met: every page a screen, every overlay an overlay. | observed |
| L50 | Not exercised: the first answer was in form. | observed |
| L54, L73 | Met for the tap: the held control was found where it had moved and tapped there. | observed |
| L55 | Not checked: whether the held tap's credit is right is Rule B's, for F7. | not checked |
| L56 | Not reproduced: no drag on the drawer or its backdrop. No drag was sent on the drawer visit and no drag start was refused, so A3 had no case here and its fix is not shown. | observed |
| L44 | Met again: one question at 1846.4 s for the 3 held controls, allowed at 1950.5 s. | observed |
| L52 | Met: step 163, at 492.9 s, turned TalkBack off with the finding-place activity before the ways off, and every one of the 562 steps has an activity. Added on 26 Dec. | observed |
| L59 | Met: all 26 returns, 23 Backs and 3 tab taps under J4, are recorded as returning with evidence false, and evidence is true only for the 389 steps of the four test passes. Added on 26 Dec. | observed |
| L57, L58 | Reproduced twice, as expected with Rule C not built (F7). On the drawer visit, step 261 brought the content to 4 pixels off, step 262 moved nothing, and step 263, a scroll forward, moved it 1120 pixels up, ending 1124 pixels off. On Lines, step 443 brought it to 4 pixels off and step 444, a scroll forward, moved it 1120 pixels up, ending 1124 pixels off. Both returns ended on a layout seen already, not the closest. | observed |
| L60 | Not checked. | not checked |
| L74, L75 | Not seen: no drag start was refused at all, and no layer was lost when followed (no such line in any visit's drags). L74 not checked. | observed for L75 |

## New issues

### L77: a drag may start where the followed reading shows nothing

Steps 437, 440 and 442 started on the map. The decision records say the
drag-start check (Rule A part A3) allowed them (observed: no refusal line, the
drags were sent). The check was run again offline on the recorded screenshots
(314 as read, 316, 318 and 320 as current) with the placement's reading at
1517.7 s, and allowed (540, 563) each time (checked by test on recorded data;
screenshots stand in for the live preview frames the explorer used).

The cause is in `AndroidDragStarts.Refused` (checked in code). It refuses a
start only for a reason it can name: outside the app, near a layer's edge, on a
drawing area, on a backdrop, or on a modal layer the content is not on. The
reading at 1517.7 s had the Lines sheet fully expanded, over [0, 335] to
[1080, 2147], and the map read only as the strip left showing, "Map (mostly
hidden behind sheet)", over y 161 to 342. Once the sheet was followed down to
y 1240, the area it uncovered had no layer and no drawing area in the reading,
so the point was "plain" and allowed. The model never read what is under a
layer, so an area a layer leaves is unknown, not plain.

The plan's A3 says a drag starts only where the dragged content's layer is on
top. The code tests the negative cases instead. The general rule is the
positive one: a start must be on the layer the dragged content lies on, by the
followed reading, and inside its edges; anything else is refused with its
reason.

### L78: a drag may start on a layer that is not modal and not the content's

Step 152 at 417.7 s, putting the Nearby sheet back during the Layers card
visit, started at (540, 921), inside the Layers card at x 475 to 1060, y 909 to
1494, while the sheet's panel was at y 1233 (observed in tree 367 and
screenshot 81). Nothing moved. Run again offline, the check allowed the point:
the card was followed correctly and was on top there, but the model read its
modality as "unclear", and only a modal layer is refused (checked by test on
recorded data, and in code). 12 pixels inside the card's top edge is exactly
the edge margin, so the start search had stepped down from refused points to the
first one allowed (inferred).

A finger acts on whatever is on top where it lands, modal or not. The same
positive rule as L77 covers it.

### L79: a drag's decision record shows the reading as it was, not as followed

The records of steps 3, 5, 65, 67 and 150 say the map was on top at the start
("drawn area ... (a map), by the model's reading of the latest placement"), yet
each drag started on the moved sheet and moved it (observed: step 3 started at
y 1268, 14 pixels inside the panel's top at 1254 in tree 7). The record's
`onTopByReading` is read from the placement's reading unfollowed, by design
("only as current as that placement"), and the `reading` field is empty for
every drag, though A3 placed each one from the followed reading (checked in
code). So a record can say a drag started on a map when the check judged it on
the sheet, and the reading the check used is not written. Rule D asks for the
reasons the input was placed; for a drag that is the followed reading at its
start and the check's verdict.

### L80: after a return confirmed by the tree, steps carry the other screen's place and reading

When a direct tap opens another screen, the explorer places the phone there,
sends Back and confirms the starting screen from the tree, with no new
placement (checked in code: `Placed` is the only writer of the step's place,
its reading and the tree and picture the reading was read on). So the next
steps are recorded with the other screen's place and judged against the other
screen's reading. In F6, 14 of the 16 testing steps sent just after such a
return carry the wrong place (observed): taps on the Lines rows, steps 417 to
431, are recorded "on Screen 11, Line details" with its reading ("the content
under every layer, with nothing drawn there"), and taps on home's stop rows,
steps 171 to 175, "on Screen 5, Stop details". Each tap hit its own control
(observed in the outcomes), so no wrong input followed in this run. But Rule A
then checks those inputs, and follows layers, against a screen that is not
shown, which can let a tap through on a map or refuse a good one (inferred).
The general rule: a reading belongs to its place, and a step on a place whose
reading is not the latest takes that place's own last reading, followed, or none.

### L81: a step's intent names the tester question where ways off came first

Step 163 at 492.9 s, turning TalkBack off, says "to ask the tester to put the
app on home", with rule J15, but the next steps opened the app again and then
restarted it, and the tester was never asked (observed). The intent names the
last resort, not the way off it was sent for. A wording fault in the decision
record (Rule D), with no effect on input.

## What F6 shows about Rule A

- A1 (held tap found again) worked where the content had moved (observed).
- A2 kept taps off covered controls: no tap in the run hit a covered control
  (observed in the outcomes; every tap's outcome names its matched node or the
  backdrop). L80 means some of A2's judgements were made against the wrong
  reading (checked in code).
- A3 kept drags off the drawer, but not off the map or a card (L77, L78). The
  plan's sentence for A3 is right; the code tests only the cases it lists.
- The decision records made every one of these causes findable from the
  recording, though L79 and L80 show two places where a record says less, or
  something different, than what decided the input.

## Counts

5 new issues, L77 to L81, all seen in F6 and all with their cause found. With
the 76 before, 81 issues in all; 57 open. L28 and L29 met on the fixture for
the first time, and L14, L39, L47 again; none is closed before the real app.

By the ledger's counted statuses, added on 26 Dec after this review: L28,
L29, L52, L54, L59 and L73 met on the fixture for the first time, and L14,
L39, L44 and L47 again; L40 failed with its first fix and L45 again with both
of its fixes. Of the 81, 15 are closed and 66 open: 19 met on the fixture, 2
failed, 14 with a fix not yet shown, 1 needing assessment, and 30 with no
fix, 21 seen and 9 predicted.
