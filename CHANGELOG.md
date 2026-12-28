# Changelog

This project uses semantic version numbers for product releases. Protocol and
archive schema versions are compatibility contracts and advance independently
from the product version.

## Unreleased

Changes on `main` since 1.1.0, not yet released.

### Explore fixture: home screen laid out as the real app's

- The home screen is one page filling the window, the scrollable node, as on the real app: a map from the top to the sheet's divider, redrawn as the divider moves and keeping its centre; a grip on the divider over the map's foot; the round buttons riding above the grip; and the sheet below with the tabs in its header. The bottom tab bar is gone. The top bar is pushed off the top as the sheet rises over it.
- Scroll forward expands the sheet to the window's top, so the map has no height, and backward collapses it to its header, each animated over 250 ms. Neither brings back the first layout, and an action is accepted even where nothing moves. A drag on the grip or the sheet moves the divider with the switches' loss, fling and resting steps; a drag that starts on the map above the grip moves nothing.
- The drawer is as wide as the window less 60 dp and slides in from the left over 250 ms as its backdrop darkens.
- The layout's numbers are worked out in `HomeGeometry.java` and checked by `HomeGeometryCheck.java`, written first and failing on the old code. The app is compiled with every lint warning as an error and not run on a phone; the test-side twin is not updated.
- The answer key now lists L85 to L88 on the home screen, and the ledger's fixture table gains the rebuilt home screen.

### Exploration: a later visit puts moved content back first (L85)

- Added L85 to the issue ledger from the R10 real-app run on cab29ae: the home screen's page scrolls with no scroll event, so mapping took it as a change of layout. Testing raised the page and stopped, and later visits tapped the boxes read on the first picture.
- Before a later visit to a screen whose mapping found its layout changes, content of its container that is away from where it was when the model read the screen is moved back once, as mapping does. It must be away in the picture and in the tree together. The first visit's tree is kept with the model's picture for this; a state saved before has none, so nothing is moved.
- Content a move back left is not moved back again, as when the content cannot be moved or the drags landed it as close as they could.
- The sliding panel test rig gains a page shape: below the place first seen the map grows with its button left in place; above it the page scrolls and carries the map and its button off the top. Android sends no scroll event either way.
- New tests: a later visit puts back a page the first visit's testing left raised and taps the banner where it is (fails on cab29ae), and a later visit with nothing moved puts nothing back.
- Withdrawn from d52b3b9: the tap test, whose Tab key moved the page without moving focus and which passes on cab29ae once focus moves as on the phone; and the test that mapped the page as one long screen, with its guard, as only the tree could tell a scrolled page from a slid panel there.
- Pushed to `origin/main` on 27 Dec, after a fetch showed no new commits there, as two commits: the L85 ledger entry and first tests (`d52b3b9`) and the later-visit put-back fix (`f52222d`).

### Exploration: a moved layer is followed by the picture (L83)

- The drag-start check now follows a layer the model read by the picture
  alone, with the tree only proposing. The picture looks for the layer's top
  band, then shorter bands down to 24 pixels, without neighbours, and only
  where no layer read above it covers the band.
- Where the picture shows the band at more than one place, a move from the
  tree's words counts only where the picture confirms it.
- A layer the picture cannot place is left out. The tree-only
  words fallback is removed, and so is the bottom-edge check from the tree's
  words (L82).
- A new picture check tells whether a box is shown as it was at a given
  place.
- Run offline on the sixth fixture round's screenshots and trees: with the
  pictures, every drag-start verdict is as before. From the tree's words
  alone, more drags that moved the content are refused, and three starts
  on the map are now allowed, as a layer left out leaves the content on no
  layer. That is a new issue, L84, with no fix yet. The live explorer
  never runs the check without pictures, as no drag is placed without the
  current picture, so only a layer the picture cannot place is left.
- The following with no pictures is removed, with its seven test cases:
  a layer is followed only with both pictures, and should a picture ever
  be missing, no drag start is allowed.
- Pushed to `origin/main` on 27 Dec, after a fetch showed no new commits
  there, as six commits: the L40 sheet tests (`75fbb78`), the L83 tests
  (`6dec6e1`), the L83 fix (`cf5985c`), the offline F6 check and L84
  (`0a4b496`), the L84 correction (`55c4a27`) and the removal of the path
  with no pictures (`402011e`).

### Tests: drag starts that go off a sheet (L40, L83)

- Seven tests run a whole exploration on a sliding sheet over a map and
  check that no drag starts on a card over the sheet or above the sheet,
  and that the sheet ends where it was first seen. The test-side sheet can
  now show a card over the map and the sheet, in the tree or not.
- With a card over the sheet, all three cases fail on the build of the
  sixth fixture round and pass on the current code.
- With the sheet read fully open and then lowered by mapping, the next drag
  still starts on the map just above the sheet, on both builds. The cause is
  a new issue, L83: when the picture cannot find the sheet, the tree's words
  follow it by the map view under it, which did not move. It is now fixed
  (below).
  Three guard cases, with the sheet first read half open or closed, pass on
  both builds.

### Exploration: a layer's bottom edge is followed on its own (L82)

- A layer the model read is still followed by its top edge, and its bottom
  edge now stays where it was when the layer rests on something that stayed.
  A sheet over a bar of the screen itself, such as a tab bar, grows when
  raised and shrinks when lowered, so its rows stay on it and a put-back
  can start on them.
- It rests when the strip just below its bottom edge, off every drawing
  area and on no other layer, looks as it did, comparing the strip alone,
  or, with no pictures, when words in that strip are at the same place in
  both trees. Otherwise the layer moves whole, as before: a card over a map
  still moves whole.
- The tests were written first: four failed on the code before the fix and
  pass with it, and three guards pass on both. All Android tests pass. The
  ledger counts L82 as a fix built, not yet shown.
- Run offline on the F6 recording's trees and screenshots, the fix allows
  all 16 drags that moved the content, including the two put-backs the
  positive rule had refused, and still refuses the four F6 starts on the
  map and the Layers card. From the tree's words alone, with no pictures,
  it still refuses the two put-backs: the tab bar's words start one pixel
  above the sheet's bottom edge as the model read it, and the fix counts
  only words at or below the edge.
- The words check now allows for a model's reading error at the edge: a
  control with words counts when its top lies within 12 pixels of the
  edge, either side, and more of it lies below the edge than above by at
  least 12 pixels, so a sheet's own row clipped at its edge does not count.
  Its tests were written first: three failed before the change and pass
  with it, and a guard passes on both.
- Run again offline on the F6 recording, from the tree's words alone, the
  fix now allows all 16 drags that moved the content, the two put-backs
  among them, and still refuses the four F6 starts on the map and the
  Layers card. With the pictures, nothing changed. The ledger still counts
  L82 as a fix built, not yet shown on a phone.

### Exploration: a drag starts only on the dragged content's own layer (L77, L78)

- The drag-start check is now positive: a drag starts only where the
  followed reading has the dragged content's own layer on top, at least 12
  pixels inside every layer edge near the point and off every drawing area.
  Where the content lies on no layer, a start must be off every layer and
  drawing area the reading lists. Every other point is refused with its
  reason, so a part of the screen a moved sheet uncovered, which the model
  never read, and a card or bar of any modality over the content no longer
  take a drag. The exception for non-modal layers is removed.
- The content's layer is found from what the drag moves, not from its
  container's box: the items the last step saw move with the content, or
  else the container's shown items with words, leaving out drawn surfaces.
  Where the reading has no layer for what moves, as when it leaves out a
  sheet over a map, no drag is sent and the mapping summary says why.
- The old check on the container's box alone is removed. Its tests now give
  what moves, with their expectations unchanged; test 8's exploration test
  now reads the mapping summary, where a drag's notes are kept.
- All Phase 2b tests and all Android tests pass. The ledger counts L77 and
  L78 as fixes built, not yet shown.
- Run offline on the F6 recording's trees and screenshots, the rule refuses
  the four F6 starts on the map and the Layers card, and allows 14 of the 16
  drags that moved the content. It refuses the other 2, put-backs of a fully
  raised sheet, as the sheet is followed as a whole and its bottom edge,
  which rests on a tab bar, is moved up with its top. The ledger adds this
  as L82, predicted, with no fix yet.

### Exploration: each drag record states the reading its start used (L79)

- A drag's record now states, in its `reading` field, the model's reading
  its start was checked against, followed to where its layers were then,
  with any layer that could not be followed. Its `onTopByReading` is read
  from that followed reading, so a drag that started on a moved sheet is
  no longer recorded as on the map. Before, the field was empty for every
  drag and what was on top was read from the placement as it was.
- Phase 2b test 10 now passes. The ledger counts L79 as a fix built, not
  yet shown.

### Exploration: steps after a return name the screen under test (L80)

- After a return confirmed from the tree, which makes no placement, the
  explorer's step records now name the screen under test and read what is on
  top against its own last reading, not the screen the way back was sent
  from. Each place keeps, for each of its screen nodes, such as its tab
  states, its last placement's words, reading and what the reading was read
  on; a node with none recorded takes the place's name and no reading.
  Rule A's drag and drawn-tap checks after a return use the same reading.
- Phase 2b test 11 now passes in both timing cases; no other Android test
  changed. The ledger counts L80 as a fix built, not yet shown.

### Exploration: failing tests for Phase 2b (tests)

- Eleven Phase 2b tests are written before the code, in
  `tests/Recorder.Tests/AndroidDragStartContentTests.cs` (unit tests of the
  drag-start check) and
  `tests/Recorder.Tests/AndroidInteractionExplorationTests.PositiveDrag.cs`
  (the sliding panel rig and the whole fixture twin). They cover the
  positive drag rule (ledger L77, L78), the note when the reading has no
  layer for what the drag moves (L75), a drag record that states its
  followed reading (L79), and steps after a return confirmed from the tree
  that name the screen under test, not the screen left (L80).
- The drag-start check gains a signature that is given what the drag moves,
  `AndroidDragStarts.Refused(reading, AndroidDragContent, x, y)`. For now it
  passes the container's box to the existing rule, so it changes no
  behaviour; the positive rule replaces it.
- On the current code, the 9 tests marked as failing fail (10 cases), each
  at its own case, and the 2 guards pass. On the rig with the map read only
  where it showed, 1 of 4 drags started 12 pixels above the panel. On the
  twin, 4 of 4 checked returns recorded the next test on the screen left.
  The rest of the suite is unchanged; its other failures in this
  environment need PostgreSQL binaries or Windows.
- The plan's Phase 2b records these results, adds tests 10 and 11 and the
  build order for the L80 and L79 fixes, and corrects two claims: before the
  rule, a drag whose reading left out the sheet was refused as on the map,
  not placed; and the A3 twin test passed because its stub reading listed
  the map under every layer (checked in code).

### Exploration: plan Phase 2b, the positive drag-start rule (documentation)

- The pre-retest plan's F7 work now starts with Phase 2b: a drag starts only
  where the followed reading shows the dragged content's own layer on top,
  inside its edges, off any drawing area, and every other point is refused
  with its reason (ledger L77 and L78, behind L40 in F6). It lists nine
  tests, seven that must fail on the current code and two guards, written
  before the rule, and adds the Phase 2b checks to Gate F7. Gate F7 names
  the offline test file for the check on the F6 screenshots,
  `tests/Recorder.Tests/ZzF6DragStartProbe.cs`, which is not committed.
  No code changed.

### Exploration: counted issue statuses in the ledger (documentation)

- The issue ledger gives each of its 81 issues one counted status: Confirmed,
  Partly or inferred, Met on the fixture, Failed, Fix built but not shown,
  Needs assessment, No fix, or Predicted with no fix. Fixture results now
  show in the totals: after F6, 15 are closed and 66 open, of which 19 met
  on the fixture and wait for a real-app round, and 2 failed with their
  latest fix. This replaces the earlier split of 57 open and 24 not open,
  which put some fixture results under open and others under not open, and
  left out L9.
- The F6 results for L44, L52 and L59 are added (each met on the fixture,
  observed in the recording), and L55 and L56 are marked as not shown. The
  F6 review's L45 row is corrected: both L45 fixes were in place when it
  failed again. No code changed.

### Exploration: fixture round F6 review (documentation)

- Fixture round F6, at 7ad1d22, met the three F5 checks of Gate F6 on the
  phone, and found 5 new issues, L77 to L81, each with its cause found from
  the recording. The drag-start check lets a drag start where the followed
  reading shows nothing or on a layer that is not modal (L77, L78), so L40
  reproduced. A drag's record gives the reading unfollowed (L79), and steps
  after a return confirmed by the tree carry the other screen's place and
  reading (L80). The review is
  `docs/architecture/android-exploration-failure-review-f6.md`. No code
  changed.

### Exploration: Gate F6 corpus re-ask (documentation)

- The replay corpus was asked again in the cached question order: 356
  questions, 36.1% of input read from the prompt cache, about 29% less than
  with no cache at list prices. The report is
  `docs/architecture/android-exploration-gate-f6-reask.md`. No code changed.
- The replay's naming question does not ask again when its answer breaks a
  rule of its form, unlike the live explorer (ledger L76, open).

### Exploration: a drag starts only where the dragged content is on top (Rule A, part A3)

- Before each drag, the model's latest reading of the place is followed to
  where its layers are now: by the picture of each layer's top edge, and by
  the tree's words nearest that edge where the picture cannot tell. A layer
  that moved and is not found again is left out, and the drag's notes say so.
- A drag does not start on a backdrop, on an area the app draws itself such
  as a map, on a modal layer what it moves is not on, such as an open drawer
  over a sheet, or within 12 pixels of a layer's edge. A refused drag is
  moved along its line to the nearest start the reading allows; where there
  is none, no drag is sent and the notes say why (ledger L40, L56).
- Without a reading, drags are placed as before.
- Tests: the two drag tests of Phase 2 pass, and 6 new unit tests cover the
  start check and following a layer. Predicted: a reading that leaves out a
  sheet over a map refuses every drag on it (ledger L75).

### Exploration: a held tap is found again where its control is now (Rule A, part A1)

- On the visit that sends the taps still pending, such as those the tester
  allowed through the risky-word question, each control is found again in
  the current picture before it is tapped. Where its place looks as it did
  when the model read it, it is kept; otherwise picture relocation finds it
  and the tap goes where it is now, as after a sheet was raised (ledger L54,
  L73). A control not found, or not found uniquely, is not tapped, and its
  skip reason says so.
- A control that had a node is tapped only where the tree's match at its new
  place has the same words and role; otherwise nothing is sent and the
  reason says the tree and the picture disagree.
- The drawn-content check for a tap, a route step and the tap outside a
  panel also uses the model's latest reading: where the tree shows a drawing
  surface reaching under a layer the model reads on top, and the model reads
  the drawing under that layer too, the tap is not refused. Where the model
  read no drawing there, the tree's refusal stands.
- Tests: the two held-tap tests of Phase 2 pass, 4 cases, and 2 new unit
  tests cover the unchanged-place check. The test-side twin now draws each
  control's words with a brightness pattern of their own, as two of its
  labels looked alike to relocation.

### Exploration: a control the model sees covered is never chosen (Rule A, part A2)

- With the model's reading of the place, each target the explorer plans to
  tap is checked at its tap point. A target under a layer it does not lie on,
  such as a control dimmed under a drawer's backdrop, is never chosen, and its
  skip reason names the layer; under a backdrop, only the backdrop itself is
  a target (ledger L72, L74). A route step whose control is covered is not
  tapped (L62).
- The tap outside a panel is placed on the backdrop the model read beside it,
  away from the panel and off any drawing area on top, so it is tried where
  the tree alone found no clear point (L28).
- Without a reading the plan is made as before.
- Tests: the four drawer tests and the tap-outside test of Phase 2 now pass,
  and 5 new unit tests cover the two checks. One older test's made-up reading
  put a banner over the control it taps; the banner was moved clear of it.

### Exploration: an allowed held tap that is refused says why

- When the tester allows a control held back for a risky word and its tap
  is then refused on the visit that sends it, as when its control is no
  longer where its tap was planned, the report gives the refusal's reason
  instead of saying the tap was not sent before the exploration ended, and
  the exploration records the refusal when it happens (ledger L73). The
  tap itself is still not sent; finding the control again comes with Rule
  A's held-tap part.
- Tests: one new, two cases, which failed on the code before the change.

### Exploration: failing tests for where input is placed (Phase 2, Rule A)

- Tests only; the explorer is not changed. The test-side twin of the
  explore fixture can publish a picture of each place and answer with the
  model's reading of its layers, and gains hazard switches: the sheet raised
  when the tester is asked, a control drawn with no node, the drawer's
  backdrop as a node, the model naming controls it sees dimmed beside the
  drawer, and the drawer's panel left out of the tree.
- Seven new tests, 16 cases, each failing on the current code for the
  reason it tests: held taps after the sheet moved, with a node and without;
  controls under the drawer's backdrop, with the drawer's panel in the tree
  and without; the tap outside the drawer; and drag starts on the map
  showing through the sheet's container and on the open drawer. One more
  test checks that the twin with pictures and readings is still explored
  whole, and passes.
- Three issues found by these tests are added to the issue ledger: L72 (the
  backdrop dropped as a target for overlapping the controls it covers), L73
  (an allowed held tap not sent, with no record of why) and L74 (with no
  panel node, controls under the backdrop chosen and tapped).

### Exploration: a decision record for every input (Phase 1, step 3)

Commit `1dfd286`.

- Every input the explorer sends states its decision: the activity, the
  purpose, the rule and the planned target. A send with none does not
  build. The activity held for the code a piece of work calls is removed,
  so an input sent by other work inside it no longer takes that work's
  label: returns inside a direct-touch test were recorded as tests (ledger
  L59). Back, Back again, the tab tap back, the leave from another app and
  the launcher reopen now state Returning themselves.
- Each step record gains the rule by its register id and its form, the
  planned target with its box, node and source, what the latest model
  reading shows on top at the step's point, and for a put-back the layout
  it puts back to and the closest layout so far. Fields for the picture
  match and the tree's refusal are defined and not yet filled. Recordings
  made before this change stay valid.
- A new outcome record, `explorer-outcome`, follows a step where the
  explorer judges what came of it, and the timeline shows it. The
  properties panel shows each step's rule, planned target and put-back.
- Fourteen rules the code already followed had no register id; they now
  have ids: E10, F6, F7, G5, H12, H13, J19, J20, O4 to O7 for slide shows,
  and a new group Q for the accessibility modes (Q1, Q2). A test checks
  that every rule a step records names an id the register holds.
- Tests: eight new. The first seven were written first, and six of them
  failed on the code before the change; the register test fails on a rule
  with no id and on an id the register lacks. They include a whole exploration of the test-side twin in which
  every input has its decision and no return is recorded as evidence.

### Exploration: picture relocation (Phase 1, step 2)

- A new function finds a box from an earlier picture in the current one, by
  its look, which includes the words drawn in it and the rows beside it. It
  answers found here, not unique or not found, with the place, its score,
  the best two places and the reason in words. It searches only the app's
  part of the screen, compares no pixel in areas left out (such as a speech
  box), uses no tree and asks no model. Places that may match are found by
  correlation, coarse first and then refined to the phone's own size; each
  is then compared tile by tile and by its shade, because correlation alone
  hardly notices one changed character and ignores a dimming backdrop. The
  box's own tiles decide; the margin only tells apart places whose boxes
  all match. Its values are settings. Nothing uses it yet: Phase 2 does.
- Synthetic-picture tests at a phone's size: unchanged, moved within a
  sheet, look-alike rows told apart by one character, twins told apart by
  their neighbours, a neighbour's live time changing, identical twins (not
  unique), covered by a panel, under a dimming and a light dimming backdrop,
  no longer shown, scrolled partly out, a copy in an area left out, a box
  with no detail, a sheet header over a changed map, and pictures of
  different sizes. Each was written before the code it tests. Three pass on
  a function that always answers not found (covered, no longer shown,
  scrolled partly out), and the twins and sheet header tests passed on the
  version before the change they guard; the rest failed first. Checked by
  test.
- A check with no model asked on the 25 Dec fixture recording's pictures:
  1,224 boxes on a grid over the 45 pairs of consecutive pictures that
  differ. Unchanged parts were identical to the pixel; 462 boxes were found
  where they were and 59 found moved (a sample of 8 moves and every found
  box whose pixels changed were looked at, and none was a wrong place);
  432 were not unique, either too plain or look-alikes such as blocks of
  the drawn street grid; 271 were not found. Each search took 41 ms at the
  median and 275 ms at most (Release build, in the sandbox). Observed.
- Ledger L70 and L71, predicted: a control whose own words change is not
  found, and see-through parts over content that changed can lose a box.

### Exploration: the model's reading of a place (Phase 1, step 1)

- The reading's words now ask for every layer drawn over other content or
  over a drawing area, whether it is always there or was opened, such as a
  bottom sheet, a floating search bar or a floating button over a map; a
  part beside the rest with nothing drawn under it, such as a tab bar, is
  not a layer. A replay of the 25 Dec fixture recording with the model
  asked found the bottom sheet over the map in only 2 of 9 readings and
  the floating search bar in none, even for byte-identical pictures
  (observed), under the old words, "over the place's own content". A point
  on an unlisted bar over a map reads as on the map (checked in code). The
  question is now prompt version 4; the reading's marker text and the
  answer reader's problem text say "the content under every layer" for
  layer 0. Checked by unit tests. A second replay of the same recording
  with version 4 listed the sheet and the search bar in all 9 readings
  where they show, and the round buttons wherever the layers card does not
  cover them, with the same places and verdicts as before (observed). Not
  checked on the phone. Ledger L69.
- The plan's Phase 2 section now says what the reading gives that phase
  (where it is kept, what it answers and how each Phase 2 item uses it)
  and what is still to settle there: a control's own layer, a reading
  gone stale after content moves, the latest reading against the arrival
  reading, what a site does with no reading, and that only visible parts
  are read.

- The placement question in the caching order now also asks for the
  model's reading of the place, judged from picture 0 with the tree only
  where it agrees: the layers over the place's own content, from the top
  down, each a panel, card, sheet, drawer, menu, dialog, banner, keyboard,
  backdrop or other, with a name, a box and whether it is modal; and the
  areas the app draws itself, each with a name, a box, the layer it is
  drawn on and whether it is a map. No new question is asked. The words
  are fixed, so the cached start does not change between asks. The
  question is prompt version 3; the old order is byte for byte as before,
  pinned by its hash. Checked by unit tests.
- The answer's reader takes both lists and refuses a list out of form or
  past its limits (10 entries, 120 characters a name, as settings), naming
  the list, so the model is asked again. Checked by unit tests.
- A new reading record gives the boxes in phone pixels over the app's rows,
  what is on top at a point (the top layer there, then what is drawn on
  it, then the place's own content) and the layers over a box. Which
  controls a layer covers is worked out from the boxes, not asked for.
  Each placement line in the recording now ends with the reading in
  words. Checked by unit tests.
- Each visit keeps the reading from the last placement before it began,
  when that placement put the phone on the same screen, taken before any
  setup input; it is empty otherwise, never carried over from another
  screen or an earlier visit. It is saved with the exploration; a state
  saved before this change still loads, with no reading (checked in code).
  Checked by unit tests and a scripted exploration.
- The replay tool's `--cached-order` now asks version 3, so answers to
  version 2 from the 25 Dec caching run are not replayed in that order.
  Nothing decides from the reading yet; Phase 2 does. The extra cost is
  estimated at about US$0.002 to 0.005 per placement answer (inferred,
  not measured). Not checked on the phone or by replay.

### Exploration: prompt caching measured on the first exploration sent to Anthropic (phase P)

- The plan's Phase P status and the cloud models doc now give the caching
  measured on 25 Dec, on one Explore Fixture exploration of about 5.5
  minutes, stopped by hand, with the build of `63e1b8a`. The figures are
  from the recording's notes (observed); the costs are the recorder's
  estimate from the service's counts at list prices, not the bill.
- 20 questions: 125,535 input tokens, of which 39,117 read from the cache
  and 14,483 written to it, and 10,911 output tokens. US$0.5862, against
  US$0.7204 with no prompt cache: about 19% less in all and about 27% less
  on the input. The output, about 30% of the cost, is not cached.
- Placement was about 26% less, with both of its cache points read.
  Screen understanding, picker and discovery wrote their start once and
  read it at every later ask, about 16%, 12% and 9% less. Focus order,
  asked once, only wrote, and cost about 3.5% more.
- The cached starts estimated from length were low by about half: picker
  and discovery, at 1,044 and 958 tokens, are well over the 512-token
  minimum, not near it, as the docs said. The list, route control and
  moving content questions were not asked in the run, so they are still
  not measured.
- The cloud models doc's lines saying the first, second and fifth parts
  were not yet sent to Anthropic now point to the measured figures.
- Docs only (`2320ff8`).

### Exploration: the plan's status for prompt caching (phase P)

- The plan before the next phone test now gives Phase P's status as a list:
  the five parts in the order they were pushed, each with its commit and
  what checked it: the request and the answer (`25f9243`), placement
  (`ff0f010`), model use per question and per run (`066c537`), the cost
  estimate (`8219c98`) and the other Explore questions (`44766f7`).
- It also gives the old question forms kept for replay, and which
  questions the replay tool's `--cached-order` option covers (placement
  and screen understanding in the shadow replay, focus order in the focus
  replay); what is not built, the third cache point after the screen and
  one shared answer schema; and what is not settled.
- Not settled when it was written: nothing had been sent to Anthropic, so
  no cache read or write was measured, and the cached starts were
  estimated from length, the list question's under the 512-token minimum
  and four others near it. The entry above gives the measured figures and
  corrects the estimate. The focus question's cache is read only when the
  same passes ran as at the last ask.
- The section no longer says the model client sends no caching
  instruction; that was true only before Phase P.
- Docs only (`7a94ca9`; the commit list added in `2320ff8`).

### Exploration: the other Explore questions in the caching order (phase P, fifth part)

- Screen understanding, route control, moving content, picker and focus
  order are now asked in the order for prompt caching: the fixed
  instructions, then the project description with a cache point after it,
  then the rest of the input, then the pictures, and any words that ask
  again after an answer out of form last, as a part of their own.
- What changed from one ask to the next was in their instructions, so the
  cache could never be read: how many pictures follow, the phone rows the
  pictures show, whether a reference picture is given, how many pictures
  of a moving area were kept, and whether a window or a panel opened. These
  now open the input after the cache point, and the instructions say the
  input gives them.
- Discovery and the list question, which have no project description, now
  have a cache point after their instructions; the list question's count of
  views and views to a row moved from the instructions into the input.
- Each is a new prompt version. Without the caching order each is asked
  byte for byte as before, checked by tests that pin the old questions'
  hashes on the code before the change, so stored answers to past
  recordings are still found. The live Explore app always asks in the new
  order; the replay tool's `--cached-order` option now also selects it for
  screen understanding and, in the focus replay, focus order.
- Limits, disclosed: the focus question's pass names are in its
  instructions and its answer schema, as the answer is held to them, so
  its cache is read only when the same passes ran as at the last ask. The
  list question's instructions are likely under Anthropic's 512-token
  minimum, so it is likely never cached; the picker, moving content,
  route control and discovery prefixes are near that minimum (estimated
  from their length, not measured). A question asked less often than every
  five minutes pays the write price without a read, which the estimate
  with no prompt cache will show. Questions of different kinds do not
  share a cached start, as their instructions and schemas differ.
- Checked by unit tests, including each failing with the caching order
  forced off; the app's wiring by building it; not yet sent to Anthropic.

### Exploration: the cost estimate at the cache prices (phase P, fourth part)

- A Claude profile's prices may hold `"cache"`, with `writePerMillion` and
  `readPerMillion` in US dollars, and so may Haiku 5.5's long-prompt
  prices. The offered models hold them, from Anthropic's pricing page read
  on 25 Dec: Opus 5.5 $5 and $0.20, Sonnet 5.5 $2.50 and $0.10, Haiku 5.5
  $0.125 and $0.01, or $0.625 and $0.05 for a prompt over 100,000 tokens.
  Writes are priced at the five-minute rate, the only one the recorder
  asks for.
- Each Explore model question's note "ended", and the run's totals, now
  give an estimated cost at the profile's prices, with what the same
  answers would have cost with no prompt cache. Input read from the cache
  is priced at the read price, input written to it at the write price, and
  the rest at the input price.
- A profile made before cache prices were listed, whose model and other
  prices are the recorder's own, is priced with the recorder's cache
  prices, and the note says so. An answer that used the cache under a
  profile with no cache prices otherwise, or under a profile with no
  prices, is not priced, and the note says how many were not.
- It is an estimate from the service's token counts; the service's bill is
  the record of what was charged.
- Checked by unit tests; the app's wiring by building it.

### Exploration: model use per question and per run (phase P, third part)

- Each Explore model question's note "ended" in the recording gives the
  tokens its answers used: input, of which read from the prompt cache and
  written to it, and output, as the service counted them.
- The run's totals, overall and by kind of question, are a last note in the
  recording and a line of the exploration report's summary.
- An answer that gave no counts is said to have given none; nothing is
  made up for it. Only answers received are counted.
- The tally is checked by unit tests; the app's wiring by building it.

### Models: the placement question in the caching order (phase P, second part)

- The Explore app asks where the phone is in the order chosen on 19 Dec:
  the fixed instructions, the project description with a cache point, the
  known places in words with a cache point, then the reference pictures
  with their places and states, the screen now, its picture, and the
  question last. Only the part after the cache points changes from one
  decision to the next, until a place is learnt or described.
- The instructions no longer count the reference pictures, so they stay the
  same as places gain pictures.
- The replay tool asks in the old order, byte for byte as before, so stored
  answers are still found; `--cached-order` selects the new one. A question
  it writes out gives its input in the order sent.
- Checked by unit tests against a stand-in for Anthropic; not yet sent to
  Anthropic.

### Models: prompt caching in the request (phase P, first part)

- A model request may be sent in parts, texts and pictures in a set order,
  with a cache point after any part or after the instructions, at most 4.
  To Anthropic each cache point is a five-minute `cache_control` on the
  part's last block; a local model is sent the same parts in the same order
  without them. A request not in parts is sent and recorded exactly as
  before, so stored answers are still reused.
- An answer from Anthropic gives the tokens read from and written to the
  prompt cache apart, within its input tokens.
- The question hash a replay uses holds the order of a request's parts, not
  its cache points.
- No question uses parts yet, so nothing is cached. Checked by unit tests
  against a stand-in for Anthropic's API; not yet sent to Anthropic.

### Exploration: fixture hazard review and plan before the next phone test (L61 to L68)

- A review of each part of the explore fixture against the recorder's code
  lists how the exploration may fail on it, HR1 to HR23, under one principle:
  the accessibility tree is never used alone, only with the model's reading of
  the screen picture. A plan orders the work before the next phone rounds:
  records first, then prompt caching, then the model's reading of a place and
  Rules A to D, with three paid fixture rounds and a real-app round after them.
- The ledger has a new status, predicted, not seen on the phone, for issues
  found by review before a round shows them. They count as open and keep their
  number when a round shows them. L62 to L68 are predicted: a route tap sent
  through a cover (L62), views that take touches with no words or declared
  action taken as see-through (L63), input sent during a panel's closing
  animation (L64), a map with no surface node and every surface refused alike
  (L65), a drag that pans a map (L66), the close control found from the tree
  alone (L67), and a result that depends on other state (L68). L61, seen in
  F5, is open: a step names a holder by its own empty label while the focus
  results name it by the words it shows. 68 issues, 44 open, 7 of them
  predicted.
- L28's cause is checked in code: the tap-outside point rule lets through
  only the panel's node and its ancestors, so the drawer's backdrop counts as
  a control behind the panel and no point qualifies. L29 cannot be met until
  L28 is fixed.
- The register adds the ground rule that the tree is never used alone, and two
  decisions of 25 December: a drawing area is not a map, and no input lands on
  a map for now, decided by the model's reading (Decision 3); and a tap
  outside lands on plain screen or a drawing area that is not a map, at a
  point the model chooses, judged by its outcome (Decision 4). It notes that
  step naming must change to name what the model sees.
- The fixture's README, expected results and source comment no longer say the
  drawer's backdrop has no node: TalkBack does not reach it, but it is a node
  in the tree the recorder reads.

### Exploration: corpus checks and the fifth fixture round (L54 to L60)

- The replay tool has a checks mode, `ExploreReplay checks RECORDING_FILE
  OUTPUT_FILE [--allowance PIXELS]`. It runs eight checks over a recording's
  trees, Android events and the explorer's own records, and knows no app:
  drags that reach nothing that scrolls or move nothing, the same point
  reaching different items, taps on drawn content, clicks from another node,
  test input sent while returning or outside an investigation, input with no
  activity, and put-backs that went on after coming close enough or ended
  further than their closest layout. Its touch routing is its own: the
  highest window at the point, then the children drawn last, to the deepest
  node shown there that takes the touch. On F1 to F5 it agreed with Android's
  click event on every tap whose click source was in the tree. The allowance
  is a setting of the check, 8 pixels by default.
- Run over F1 to F5, the checks found issue shapes the reports did not show:
  drags on a drawer's backdrop since F2 (L56), drags on the map above a
  sheet's panel in every round (L40), and returns recorded as tests since F1
  (L59). The results are in the new page of issues grouped by cause, which
  files L1 to L60 under nine causes, each with its rule, code shape and
  check.
- The ledger and register add F5's issues, L54 to L60, all open: a held tap
  sent at a stored point (L54), the report crediting the planned target
  (L55), put-back drags on a backdrop (L56), a put-back a few pixels off not
  taken as back (L57), a failed put-back left at its last layout (L58),
  returns recorded as tests (L59), and a put-back measured against the
  place's first layout (L60). The F5 review proposes four rules for them,
  not built: input placed from what is on top now (A), results credited from
  what happened (B), put-backs judged by where content ends (C), and each
  input stating its own purpose (D). The register adds conflict 15 for D.
- In F5, L14, L39, L44, L51 and L53 met on the fixture; L11, L28 and L40 were
  reproduced; and L45 failed again.

### Exploration: a tab Back moved is tapped back (L14)

- When Back on a panel leaves the panel open and moves the tab selected under
  it, the recorder now taps the tab that was selected before, read from the
  trees before and after Back, and does not send Back again for the change.
  Back again could move the tab further, or put it back only by chance when
  Back toggles it (L14, J4, conflict 5).
- Only a tab a person can see and tap is tapped: found once in the tree,
  enabled, in the app's window and under no other window, outside the panel,
  not drawn under another item, not on a drawing surface, with a control at
  its middle that declares a touch and no tap restriction. A tab that cannot
  be tapped, or whose tap leaves it still moved, is treated as any other state
  Back only changed, and Back is sent again as before (J11).
- Back is recorded as staying on the panel, and the tab tap as the way back,
  so a tab tap that also closes the panel is recorded as the tap's return.
- The test-side twin of the explore fixture has three new variants of the
  card: Back toggling the tab, the card over the tab bar, and a tab tap that
  closes the card. Not checked on the phone.

### Exploration: fixes from the fourth fixture round (L5, L38, L45, L50 to L53)

Each fix is written for the condition behind the fault, with tests for its
neighbouring cases, and each place built the same way was looked at.

- A direct-touch click whose source Android read while its control was
  moving, such as a drawer row as the drawer slides away, is now credited:
  a source whose bounds are no node's in the tree read before the tap, but
  which still covers the point, is tied by its window, class and text to the
  one node that covers the point (L5). The other places that compare bounds
  exactly were looked at, and all but one stop or refuse when the bounds
  differ. The one left, the check after mapping that a panel it opened has
  closed, could take a panel that moved a few pixels as closed; it is noted
  in the review after F4 and not changed.
- A model proposal is never matched to a node a person cannot reach on its
  own, such as a search bar with no action round its clickable row. It is
  matched to the control a tap at its centre reaches, or the node TalkBack
  reads there, when that node has the proposal's words, and to nothing
  otherwise (L38).
- TalkBack's speech output box is now left out of the picture check when
  TalkBack began speaking within 0.6 seconds before the picture, whatever
  checks passed between, and a box that grows upward for a longer line
  stays the box. It had stopped the swipe pass again when the box was drawn
  40 ms after its speech began (L45).
- Every model answer refused for its form is now asked again at once, with
  the answer and the rule it broke, with the exact fault named, as the
  placement answer already was: screen understanding, pickers, moving
  content, route controls, focus, target proposals and long lists. It is
  asked until an answer is in form or breaks a rule it broke before; then
  the disclosed fallback holds and the report says why. Nothing in an
  answer is repaired. One long value had cost a page its name (L50).
- The tester's permission question names a held control by the model's
  name, with the tree's words added when they differ, not by its Android
  view id, and gives the risky word as the label spells it, "favourite",
  not "favorite" (L51).
- Turning TalkBack off for one step now sets that step's activity, so the
  Explorer lane no longer shows those inputs as "activity-not-known" (L52).
- A control drawn under a panel no longer decides a tap on the panel. A
  drawer row had been held for the risky word of the sheet row drawn under
  it, and a disabled control under a panel could stop a tap the same way.
  The nodes at a tap point that decide this are now those a tap there
  reaches (L53).
- The explore fixture now forces the rules its hazards are for: Back on the
  layers card moves the tab one way only, so only a tap on the tab puts it
  back (L14); Add favourite place opens the account prompt, a second way in,
  so the prompt must be left by its Close (L11); and the sheet's panel
  rests only at whole steps of 7 pixels once moved, so no put-back ends
  exactly (L21, L22). Each has a switch for the plain behaviour.
- A test-side twin of the fixture's places runs a whole exploration in the
  test suite with a stub model and no phone, with the waits and the
  window's top varied. It found L53. It checks that every place is found
  and investigated, no tap is sent on the map or on a covered control, the
  tester is never asked to bring the phone back, permission is asked once
  for the three held controls, and the prompt is left by its Close.
- Checked by tests that fail on the old code. The twin's test for L14 fails,
  as L14 has no fix yet. Not checked on the phone.

### Exploration: fixes from the third fixture round (L5, L45, L47, L49)

- A direct-touch click whose event came with no source, as when the click
  closed its window first, is now tied to a row with no text of its own when
  the row's children's text, joined in order, is the click's text, as
  Android fills a row's click event. Such a click on a drawer row is now
  credited instead of "its source could not be tied to the sampled point".
  A joined text that two rows share, or a row away from the tap, is still
  not tied (L5).
- Whether a new full-window place is a screen or an overlay is now decided
  by Android where it can, before the model's answer is used: a new window
  of the app's resumed activity that is a screen layer is a screen, and a
  new window of another class, such as a dialog, over the resumed activity
  is an overlay. Otherwise the model decides as before. A replay of the
  recorded placement decisions found the fixture's pages, which the model
  called overlays in the third fixture round, now taken as screens, and
  dialogs still taken as overlays (L47).
- Direct touch now taps a place's close control after its other controls:
  a control named Close, Cancel or Dismiss, or one the close-control rule
  takes as the place's close control. Tapping it first had closed the place
  and needed another visit for the rest (L49).
- TalkBack's speech output box is now left out of the picture check when it
  is drawn once rather than seen as motion: a still change in the lower
  half of the app's window that reaches its lowest quarter, and came as
  TalkBack began speaking, counts as speech output, and so does a later
  change in the same area. It had stopped the swipe pass on a page with a
  long line of text (L45).
- The explore fixture's drawer now slides away over 250 ms before a row's
  page opens, as a real drawer does, so a row's click can come after the
  drawer has begun to close.
- Checked by tests that fail on the old code. Not checked on the phone.

### Exploration: controls with risky words are tapped last, with permission (L44)

- A risky word is now caught by its form, not one spelling: a listed word
  with a regular ending (s, es, ed, d or ing), in British spelling, or as
  paid, sent or bought. "Add favourite place", "Saved places" and
  "Favorites" are now caught; "postcode" and "callback" are not. The skip
  reason names the word.
- In an exploration, a control skipped for a risky word is held back on its
  screen. When nothing else is left to explore, the tester is asked once,
  in the Explore window, with every held control listed by its label, its
  word and its screen, each with a check box, unchecked at first. Allowed
  controls are tapped on a later visit to their screens, and what they open
  is explored as usual. A later request, at the end again, lists only
  controls not asked about before. Stop exploration on the request ends the
  exploration.
- A control the tester does not allow is never tapped, and its result and
  the navigation section say so. The report also says when a control was
  tapped with permission, allowed but not sent before the end, or not asked
  because the exploration ended first.
- Held controls and answers are kept in the saved state, so a later
  recording of the exploration does not ask about them again.
- The project's instructions still never allow a risky tap on their own.
  The screen investigation on its own still skips risky controls, as it has
  no end of an exploration to ask at.
- Not covered yet: a control on a segment further down a long screen, or on
  a slide of a slide show, stays skipped and is not held back.
- In the real app, the "Favorites" tab is now held back until the end and
  needs the tester's permission (checked by replay of the reports).
- Checked by fixture tests and a word form test. The prompt in the Explore
  window is checked by build only. Not checked on the phone.

### Exploration: every way off a place is tried before the tester (L39, L11)

- Before the tester is asked to bring the phone back, the recorder now
  tries the ways off the place it is on that are not yet known to fail
  there, in this order, checking where the phone lands after each
  (Decision 1 in the rule register, rule J17):
  1. The place's own close control. This is a part the model named on the
     place as close, cancel or an X, matched to one node of the tree. That
     node must be visible inside the place, and either be named Close or
     Cancel (by its own words or a node below it) or be an image button
     with no words in the place's top right corner. The control that
     opened the place, and any control already tapped there that left the
     phone where it was, are never chosen. A tap that leaves the place is
     recorded, so later routes take it.
  2. The app's launcher entry, except on a place the launcher entry has
     just opened the app on.
  3. A restart of the app: Android's force-stop, then the launcher entry.
     Whatever the app was holding, such as half-filled fields, is lost;
     its stored data is kept.
- Landing on the first screen, or on any known screen with a route from
  it, counts as a way off: overlays are transient, so the exploration goes
  on from there. A way that fails on a place is not tried there again.
- The report says which way took the phone off a place with no known way
  off, and the timeline records the restart as its own step, "Close the
  app fully and open it again".
- Checked by fixture tests: a prompt left by its close control, a card
  left by a restart, the tester asked only after the launcher entry and a
  restart, and a hidden close control or a part that does not say close
  never chosen. Not checked on the phone.

### Exploration: routes never plan a step known to be unusable (L39)

- The route planner now leaves out any step it already knows cannot be
  used. It never plans Back on a place where Back already went somewhere
  other than the step expects. A tap is only ever planned on a control the
  recorder tapped on that same place, where it was a visible target, and
  that has not been lost there since; a control hidden under a panel or in
  another window is never chosen. Before, with no control known to leave
  such a place, the planner still planned Back, and the route follower
  then refused to send it and asked the tester, as at 473.5 s in F1.
- A place with no known way off: when the only places left to investigate
  are past a place whose Back went elsewhere and from which no tap is known
  to lead off, no route is planned. The report says the place "has no
  known way off", and the tester is asked to return the app to its first
  screen straight away. Places that the stuck place itself opens are still
  routed to first.
- A Back that once found a place but has since gone somewhere else is no
  longer planned as the way to reach that place.
- The route follower no longer has its own refusal for such a Back, since
  the planner never chooses one. The check that Back is never sent on the
  app's first screen stays.
- Decision 1's close control, launcher entry and restart ways out are
  built in the change above; tapping outside a place stays rule H5.

### Exploration: one rule for which node is the control (L5, L6, L38, L43)

- A node that does not respond to a touch now belongs to the nearest node
  at or above it that does, which is where Android sends a tap on it. One
  rule decides this for every pass: matching a proposal to the tree,
  crediting focus, crediting a click and saving a route's control. Before,
  each pass had its own rule, so a row and the text inside it could be one
  control to one pass and two to another (rule register, conflict 1).
- Matching: when the close candidates for a proposal are one line of
  nodes, each holding the next, and a tap at the proposal's centre reaches
  one of them, the proposal matches that one. Before, the proposal was
  left ambiguous and not tested, as with a row and its label (L38, L6).
- Clicks: a click that Android reports on the control holding the matched
  node is now the matched control's click. Before, it was reported as "a
  click on another starting node", as with a sheet row whose text was
  matched (L43).
- Clicks after content moved: when no node of the starting tree has the
  click's source, as when testing went on after a put-back left the
  content a few pixels off, the source is looked for in the tree read
  just before the tap. Before, the click was "not uniquely identified"
  (L5). That this was the cause of L5 on the phone is inferred, not
  checked: the recordings are not replayed here.
- Checked by test: fixture tests for each case fail without the change
  and pass with it. Other cases show what stays apart: a click from a
  container round several rows is still elsewhere, and candidates side by
  side, or nested with no node that responds to a touch, stay ambiguous.
  Not yet tried on the phone.

### Exploration: putting a switch back expects its click (L42)

- When the recorder puts a changed value back by tapping its control, the
  check after that tap now expects the control's own click, as the check
  after a test tap does. Before, any click stopped testing with "Android
  reported an unexpected action (TYPE_VIEW_CLICKED)", so a switch that
  sends a click when tapped stopped the pass after the first switch.
- The click expected is the single one whose source covers the tapped
  point, sent after the tap started. Any other click still stops testing.
  The put-back step says when the click was reported.
- Checked by test: a fixture test with a switch that sends a click on each
  tap fails without the change and passes with it. Not yet tried on the
  phone.

### Exploration: two decided rules in the register

- The rule register adds a Decisions section for open ledger issues. Not
  built yet.
- Decision 1 (L39): when Back does not leave a place, the recorder tries
  every way out before asking the tester: Back again for a state, the
  place's own close control, a safe tap outside, the app's launcher entry
  and then the route, and a restart of the app and then the route. This
  changes J1 and J2, which allow the launcher only when Back has closed
  the app.
- Decision 2 (L44): the project's instructions alone never allow a tap on
  a target with a consequential word. Such targets wait until nothing else
  is left, then the tester is asked once and only the targets allowed are
  tapped. The word list is matched by word form, not one spelling.

### Exploration: ledger round F2, the second fixture run

- The issue ledger adds F2, the second run on the explore fixture, with
  Back closing the layers card. It finished with no place left to visit
  and reached every place but the Search page.
- Reproduced: L11, L15, L28, L35, L38, L40 and L42. Not reproduced: L6 as
  ambiguity, L23, L30, L31 and L41. L26 and L27 met on the fixture again.
  L5 was not tested, because of a fault in the fixture.
- Four new open issues: L43, a tap on a row matched to its text counted
  as a click on another control; L44, a fixed list of words skips a
  target whatever the project's instructions say, and matches spellings
  (checked in code); L45, a swipe pass stopped by a picture change is not
  run again on the later visit; and L46, a point on the sheet's handle
  skipped as drawn content. The open count is now 22.
- The faults table adds the fixture's drawer rows that sent no click
  (fixed in e9d6746) and the answer key's single page place (fixed in
  7c73aa3).

### Exploration: explore fixture answer key lists every page

- The explore fixture's answer key, `expected.json`, and its README now
  list the pages as 9 places, not one: the Search page, the Add favourite
  place page, one item screen for the stop pages, one for the line pages,
  and a page of its own for each of the drawer's five page rows. Every
  page has the same shape, but its window title is its heading, and the
  placement decides which pages belong together. The single page place
  was inferred from the navigation fixture; the second fixture run told
  the pages it reached apart this way (observed in its report). It did
  not reach the Search page (L38), so that place is inferred from the
  same rules. The graph is now 14
  places. The markers' place pages are left out, as the map is never
  tapped. No recorder behaviour changed.

### Exploration: explore fixture drawer rows send their click

- The explore fixture's drawer rows now close the drawer and open their
  page just after the click, as a real drawer closes with an animation
  after it. Before, each row removed the drawer inside its click handler,
  so the row was no longer attached when Android sent its click event: in
  the second fixture run none of the 6 rows gave a click to credit
  (observed in the report). That the event was dropped for this reason is
  inferred from Android's view code, not measured. Built with the pinned
  tools; not yet run on a phone. No recorder behaviour changed.

### Exploration: ledger round F1, the first fixture run

- The issue ledger adds F1, the first run on the explore fixture, as a
  fixture round, which shows whether an issue happens on a screen built
  for it but does not confirm a fix on the real app. A new status, met on
  the fixture, says a fix acted as designed there.
- Fixes for L13, L26 and L27 met on the fixture. L21 and L24 came back;
  L23 and L31 did not. The run stopped on the layers card, so the drawer,
  prompt, second tab and pages were not reached.
- Five new open issues: L38, a search row ambiguous with the bar holding
  it; L39, a card over a map with no way out the rules allow; L40, drags
  that start above the moving sheet, on the map; L41, a small gap the
  put-back does not close; and L42, putting a switch back stops testing
  because its own click is not expected (checked in code). The open count
  is now 18.
- A new table lists faults in the fixture itself, starting with the sheet's
  start position, fixed in 7d4e0dd.

### Exploration: explore fixture sheet starts down

- The explore fixture's sheet panel now starts at its down position and
  stays there when the container's height changes after the first
  layout, until something moves it. Before, a later layout that made the
  container taller left the panel above its down position: in the first
  fixture run the recorder's first mapping step, a scroll action back,
  moved the panel 23 pixels down (observed in the report). The change in
  height is inferred from the code, not measured. Built with the pinned
  tools; not yet run on a phone. No recorder behaviour changed.

### Exploration: explore fixture app

- `android/explore-fixture` is a new fixture app, built with
  `scripts/Build-CompanionApp.ps1 -App explore-fixture`, for the five
  first fixture screens in the exploration issue ledger. Its home screen
  is a map drawn on a `TextureView` with markers that are not nodes, two
  unlabelled floating buttons, a layers card that covers them, a bottom
  sheet whose panel moves with no scroll event, and two tabs that change
  the sheet in place. Main menu opens a drawer of rows with no label of
  their own over a dimmed backdrop with no node, and its Account row
  opens a full-screen prompt in its own window that ignores Back and
  whose checkbox and button are holders round the control.
- Each hazard has a switch, set with `adb shell am start` extras and kept
  until changed: whether Back closes the card, whether the sheet sends
  scroll events, the pixels of a drag the sheet does not follow, the
  pixels a fast release carries on, whether Back closes the prompt,
  whether the drawer's rows are labelled, and whether the prompt's
  controls are single controls.
- The README and `expected.json` give the expected navigation graph and
  the correct result for each target and method, and name the ledger
  issue each part covers. `AndroidExploreFixtureTests` keeps the key in
  step with the app's ids, switches, the build script and the ledger.
- Built with the pinned tools outside the build script; not yet run on a
  phone. No recorder behaviour changed.

### Exploration: issue ledger

- `docs/architecture/android-exploration-issue-ledger.md` lists the 37
  recorder issues found in nine rounds of real-app exploration reports,
  with the rounds each was seen in, the 30 fix commits made from them,
  whether each fix was confirmed on the phone, and the rule register job
  and conflict each belongs to. After the latest round 13 issues are
  open and 6 fixes have not met a case on the phone. Content position
  had an open issue in every round up to the eighth, with 11 fix
  commits. The ledger names the first fixture screens and how each new
  round and change is recorded. No behaviour changed.

### Exploration: rule register and conflict review

- `docs/architecture/android-exploration-rules.md` lists the rules the
  Explore app follows, by job, with the commit that added each, where it
  lives and whether it was checked in code or taken from commit text. It
  names 14 places where rules overlap or contradict each other, among
  them four ways of deciding which node is a control, two classifiers of
  where a tap went, Back sent from eight places with their own success
  tests, and tolerances of exact, 1 pixel, 2 pixels and "as close as
  drags land" for the same question. Each conflict has a proposed merge
  and the fixture screen that would prove it. No behaviour changed.

### Exploration: fixes from the seventh reports across recordings

- The tap outside a panel is never on a map or other drawing surface
  behind it. On a recorded run the tap outside a card drawn over a map
  landed on the map, which opened a place on the map and a new screen.
  The panel was stored at its first visit and found a pixel lower at a
  later one, so its own node was not found, and every control whose box
  holds the panel was let through as if it were the layer the panel is
  drawn on, the clickable map among them. Now the panel's own node is
  found to within a pixel at each edge. When it is found, only it and
  the nodes above it in the tree are let through; when it is not, a
  node whose box holds the panel is let through unless it is a drawing
  surface or below one. The point is never on a drawing surface or a
  node below one. Across eight recorded runs, 185 panels, the old rule
  put the point on the map for 38 and the new rule for none, with none
  lost; the card over the map gets no point, as a full-screen layer is
  drawn above its branch, and its tap outside is not tried.
- No tap is sent where the item drawn on top is a map or other drawing
  surface, or an item below one, as a marker on a map. On a recorded
  run the direct-touch pass tapped a map marker the model proposed, and
  a route step tapped the map where an earlier tap outside a panel had
  landed. Now the item drawn on top at the point, by the tree's drawing
  order as a step's name is found, is checked on the tree read just
  before each direct tap, tap outside a panel and route step. A direct
  tap there is skipped with that reason. A route step sends nothing and
  gives up every screen reached through that control, with the reason,
  as for a control not found again. Explore by Touch still touches such
  points, as it only reads them. Across eight recorded runs, 91 taps,
  exactly the 3 on the map are held back.
- Back is sent again when the Back sent to return leaves the phone on
  the place it was sent on with only a state of it changed. On a
  recorded run Back on a layers panel over a map changed the tab
  selected under the panel and left the panel open, and testing of the
  screen stopped there. Now, when the check after the return places the
  phone on the place Back was sent on, and the state the placement reads
  in the tree, such as the tab selected, differs from the state each
  Back of this return was sent in, Back is sent again and the return is
  checked again. This ends when a Back leaves a state one of these Backs
  was already sent in, the screen under test is reached, or the phone
  lands elsewhere. Each Back is a step, with a marker giving the states
  before and after. Across eight recorded runs, 38 Backs, the rule
  fires once, on that panel.
- A move back whose drags stop improving a few pixels off no longer
  stops testing when the content as they left it can be taken as the
  layout. On recorded runs the moves back of a sliding panel stopped
  testing 4 to 13 pixels off. Now, once the drags stop improving, the
  screen as they left it is taken as the layout when every item that
  moved with the content is off by the same amount, to within 2 pixels,
  leaving out drawn content, across the container's way only; and every
  target in the container is found once, moved by that amount or where
  it was, wholly on screen, with nothing drawn over it that was not
  over it when testing began. A target on a map need only stay on the
  map. Each planned point in the container then moves with the content,
  except on a target that stayed where it was, such as a search bar
  drawn over the panel; Explore by Touch points now move too, as direct
  taps did. Otherwise testing stops as before, with the reason added.
  Across the seven recorded stops of this kind, the items moved alike
  at all seven, and testing would have gone on at six; at the seventh a
  departure time changed during the drags.

### Exploration: fixes from the sixth reports across recordings

- A placement answer not in the form asked is asked again, with that
  answer and the exact fault named. Across seven recorded runs, 6 of
  165 placement answers were refused for their form, each 1 or 2
  characters over a length limit, and then the tree channel decided
  alone. Three of those answers were a correct new overlay, the map
  layers panel, which the tree channel took as the screen it was
  opened over. Now the problem names the fault exactly, as "entry 1 was
  121 characters long", and the same question is asked again at once
  with the refused answer and that problem, asking for the same JSON
  under the same rules and limits. Nothing in an answer is repaired. A
  rule broken again for the same reading is no progress, and the tree
  channel decides with that reason given; a cap set for asking again
  holds as before. An answer given in the form asked is kept for that
  reading. Only the placement question is asked again this way.
- A new branch that wholly covers a control that stayed is a panel,
  without a window state change. On recorded runs the Map layers tap
  opened a card drawn over the map's own buttons, with no pane title, no
  dismiss declaration, no window state change and no darkened
  background, so the tree rules found no panel and only the placement
  model could say it was an overlay. Now a new branch, holding nodes of
  its own and drawn over content that stayed, is a panel when a control
  that stayed in the tree with the same class, id, words and bounds,
  and that a person could act on, lies wholly inside it and is drawn
  under it. A control partly covered, changed, not visible, drawn over
  the branch or holding it does not count. Across seven recorded runs,
  1018 reads, the rule changed only the reads after the Map layers taps
  (six taps), each the card.
- A step names the item drawn on top at its point, not the smallest item
  with words there. On recorded runs every tap on the map's two floating
  buttons, which have no words, was named by the map drawn under them,
  so the steps read as taps on the map. Now, of the items shown at the
  point that have words or that a person can act on, the step names the
  one drawn on top, by the tree's drawing order; an item without words
  is named by its kind and id, as "Unlabelled FloatingActionButton
  (fab_layers)". Across seven recorded runs, 200 points, the old rule
  gave each recorded name, and the new one changed 51: 22 taps on the
  map's buttons, 7 touches on the open main menu that had named the
  screen under it, 20 items without words that had no name, and 2 taps
  outside the main menu to close it, which now name the list under the
  menu's dimmed backdrop, as the backdrop is not in the tree.

### Exploration: fixes from the fifth reports across recordings

- A move of content back to where it was tries a drag correction it
  has just learnt before stopping short. On recorded runs, putting a
  sliding panel back after testing followed it stopped testing three
  times, 8, 10 and 13 pixels off, after the same three drags: a long
  drag that fell 20 pixels short, a drag away because 20 pixels is too
  little to drag, and a drag back, sent with the 20 learnt, that fell
  about 30 short. That last drag also taught the 30, but the rule that
  ends the approach once a drag away and back could land no closer
  compared with where it had landed with the old correction, so it
  stopped. Now each landing is kept with the correction it was sent
  with. When the correction that way has changed since and the drag
  back after a shortest drag away would be sent the whole distance with
  it, not held to a length, the drag away and back is sent; a correction
  already sent is judged by where its own drags landed. Two drags in a
  row that come no closer still end the approach, as before.
- The swipe pass names its own scroll, not content that moves by
  itself, when that is what took TalkBack's focus off the screen. On a
  recorded run one right swipe had TalkBack scroll the screen's scroll
  view about 1010 pixels with no scroll event and no move of its focus,
  and later swipes left the focus on an item not shown. The quiet watch
  had seen nothing on that screen changing by itself, yet the report
  said content that moves by itself took the focused item away, and 9
  of 14 targets on one screen and 12 of 13 on another were listed as
  not tested by swipe for that reason. Now, when a swipe of the same
  pass scrolled content that way and the quiet watch saw nothing
  changing by itself, or nothing where the lost item was, the summary,
  the sweep from the other end of the screen, the focus order notes and
  each target's reason name that swipe's scroll instead. The content is
  not put back during the pass: drags are not sent while TalkBack is
  on, and the same swipe would scroll it again. Those targets are still
  listed as not tested by swipe, not as not reached.
- A stop reason that quotes the placement now names screens as the
  report does. When the check after a return, or the check whether a
  tap left the screen, found the phone somewhere else, the reason read
  "a new overlay over Place 1 ... the tree channel says Place 1.." with
  the placement's own numbering and a doubled full stop. Each numbered
  place with a screen is now named by that screen, and the reason ends
  once.
- A panel a tap opens with a delay is found and returned from. On a
  recorded run the Map layers tap opened the app's map layers panel
  twice. On one screen the read just after the tap showed no change, so
  the panel was missed, and the next tap, which closed it, was taken as
  changing the screen. On the other the read of where the tap arrived
  still matched the screen under test, so no return input was sent, and
  the check that followed found a new overlay and stopped testing. Now a
  tap whose first read shows no change is read again once motion has
  settled, whether or not the picture changed yet; and when the check
  after a return that sent nothing finds the phone somewhere else, where
  the tap arrived is judged again on the screen as it is then, the tap's
  record as staying on the screen is taken back, and the place it opened
  is recorded and returned from as any other. Each tap that changes
  nothing now waits about a second longer before the next.
- A put-back that leaves the content a pixel off no longer skips every
  tap. On a recorded run the move back before direct touch left the
  bottom panel's items about 1 pixel from where they were, within the
  movement check's limit, so testing went on; but each tap's check
  matches items by their exact bounds, so 11 of the screen's 14
  targets were skipped as not reverified or as their touch targets
  changed, the rest for their labels or for sharing a point, no tap was
  sent, no other screen was found, and the exploration ended. Now, when the move
  back is accepted with the items off by that pixel, the screen as it
  came back is the layout from then on, as after a confirmed return,
  with each planned point in that container moved with it, and the
  report says so.

### Exploration: fixes from the fourth reports across recordings

- The keyboard pass hides Android's on-screen keyboard instead of
  closing it with Back. Tab stands in for a physical keyboard, and with
  one Android does not show the on-screen keyboard by default. Before
  the first Tab the phone app, now at companion protocol 14, asks
  Android's soft keyboard controller to hide the keyboard, which changes
  only whether it is shown, so no input reaches the app; Android's
  reported setting is read back. After the pass, and whenever testing
  ends or stops, the setting is put back as the phone had it and
  checked, as for TalkBack; the phone app also puts it back when its
  connection closes. On a recorded run Tab raised the keyboard with no
  text field focused, and the Back sent to close it went to the app
  instead, closing a drawer, and testing stopped. While Android reports
  the keyboard hidden, a keyboard window that still shows is waited for
  and, if it stays, stops testing without Back. When Android does not
  hide it, the pass closes a keyboard Tab raised with Back as before,
  and the keyboard notes say why. A setting not put back after the pass
  stops testing before direct taps, and one not put back at the end is
  reported with the TalkBack restoration. A keyboard already open when
  the investigation began is left as it is, setting included. The
  recorder needs the companion app built from this version.
- A window event from another app for a window that no window list
  Android gave showed is a note, not a stop, when the picture of the
  app's window passes the same check it gets after every input. On a
  recorded run, just after Tab 1, a system service reported a window
  state change for a window that no tree read during the recording ever
  listed, and testing stopped with "Android reported a window change".
  Each tree read records the windows it lists, and the rule applies only
  to an event with a known window id from an app other than the one
  under test, while no tree has been missed since the investigation
  began, in investigations whose picture is checked on every round.
  Whether Android lists the window is judged on a tree read after the
  event; when none has come, one is asked for and waited for as for a
  scroll event, and with none the event still stops testing. The note
  is held until that picture check passes, and is then described
  with the layout notes. A tree that lists the window, a changed
  picture, or a window of the app's own still stops testing, and listed
  windows, toasts, bars, panes and the keyboard keep their rules.
- After mapping a place by scrolling, the recorder checks that the phone
  still shows that place before the model reads it. On a recorded run a
  card over the home screen closed during mapping's setup input, with no
  window change, and the model was asked to read, and the tests ran on,
  the home screen under the card's name. The check places the phone by
  the same rule every arrival is placed by, and adds nothing to the
  graph. When the phone is on another place, or on one the recorder does
  not know, the visit tests nothing and is not kept, what that map
  taught about the place is forgotten, the place is still named from its
  picture before mapping, and it stays to be investigated: its route
  brings the phone back, and that later visit tests it as it is
  reached, without mapping, so the same setup input cannot leave it
  again. The navigation section and the place's Screen map section say
  where mapping left the phone, after how many setup inputs, in which
  window and tree.
- After a confirmed return from a direct tap, the screen as it came back
  is the layout from then on. On a recorded run, Back after a direct tap
  returned to the home screen with the content of its scroll view 9
  pixels lower than when testing began, with no scroll event; the return
  passed its placement and picture checks, but the check before the next
  tap compared the tree with the starting one and stopped testing with
  "The screen's layout changed with no scroll event". Now, only right
  after a confirmed return, a container whose content moved is measured
  against the tree the layout checks last used, with no pixel tolerance
  of its own: the checks that confirmed the return are the limit. The
  tree read at the return becomes the layout baseline, its picture
  becomes the picture baseline in that container's area, and each
  planned tap point inside the container moves with it. A target matched
  to an Android node is checked at the node as it came back. The tapped
  target's touch result and the layout notes say what moved and by how
  much. Swipes, Tab presses and taps that do not leave the screen are
  checked as before, and a move found then still stops testing.

### Exploration: fixes from the third reports across recordings

- A TalkBack swipe after which TalkBack scrolled a container itself and
  moved its focus nowhere is taken as the swipe's result, not as a
  change of layout. When TalkBack's log shows that, since the swipe, it
  asked the app to scroll the container whose content moved
  (ACTION_SCROLL_FORWARD or ACTION_SCROLL_BACKWARD) and the app
  accepted, and Android reported no scroll event from that container
  and no move of TalkBack's focus over the rounds a fresh tree is given,
  the content moved and TalkBack read nothing new, as it would for
  anyone swiping there. The swipe reaches no new stop, so the swipes
  that way end as after any such swipe; the pass goes on with the move
  followed, that container's area left out of the picture checks, and
  the recorder puts the content back before the next method. Each such
  swipe is described under "Scrolled by a swipe that moved no focus"
  for review, with TalkBack's action, how far the content moved and
  where the focus stayed. A move after TalkBack only brought a view on
  screen, or after a focus event elsewhere, is still a stop at the
  swipe.
- A scroll event of no distance from a view inside the container whose
  content testing follows no longer stops the pass. When a swipe or Tab
  has moved that container's content to show the item focus went to, a
  view inside it, such as a pager, can report a scroll as its box is
  carried along. Such an event is taken as part of the followed move when
  it reports no scroll distance on either axis, the view is inside the
  followed container in both trees compared, and each of the view's own
  items, found by the tree's parent links, that is shown whole in both
  trees is where it was within the view's box, with the same words. The
  trees compared are the one the last check passed and one read after the
  event, as for the mapped list's still scroll events; when the tree in
  use was read before the event, a fresh one is asked for. Views that only
  lie within the box, such as a panel of another container drawn over it,
  are not counted, and items cut by the window's edge are left out, as
  Android cuts their boxes there. Any scroll distance, any of the view's
  own items that moved within its box, changed its words, appeared or
  went, or no tree read after the event, still stops testing. The event
  is described with the layout notes, as observed from the event and the
  trees. A first version of this rule compared the view with the tree
  from when testing began and took everything within its box; on a
  recorded run it did not let through the pager event it was made for,
  because the pager's box had been cut at the bottom of the window then,
  an alert card and a floating panel lay within its box, and departure
  times had changed.
- Back that leaves the window a tap opened as the app's active window is
  now described by that window. When a tap opened a page or dialog in an
  Android window of its own and Back, sent there to return, left that
  same window active, the run status says that Back left that page
  shown, with the window observed from the trees, instead of only that
  the app was in a different window, such as another screen or dialog. The navigation graph's line for
  that Back says the window Back was sent in was still active after
  Back, as observed from the trees, before what the placement found,
  which stays an inference. Saved states from before this change load
  with that observation not made.

### Exploration: fixes from the second reports across recordings

- A TalkBack swipe after which TalkBack scrolled a container itself is
  judged on the focus TalkBack moves once its scroll is done. TalkBack
  scrolls first and moves its focus after, so the tree that shows the
  content moved can come before the focus event, and the swipe was
  stopped as a layout change. When TalkBack's log shows that, since the
  latest input, it scrolled the container whose content moved, or
  brought it on screen, and the app accepted, the pass reads the tree
  again over the rounds a fresh read is given, and follows the move once
  the focus is inside that container. With no focus moved into it by
  then, the move is still a stop at the swipe.
- A scroll container inside the container whose content testing follows
  is judged by how far that container moved. Its own box slides with
  the followed content, as a list inside a page does, so it was taken
  for another change of layout and stopped the pass. It now counts only
  if its own box stayed where it was, as is already done after the
  mapped list has scrolled.
- Back from a place in another window, opened by an item of an overlay
  such as a navigation drawer, is placed before the overlay is taken
  to be on screen again. An overlay shares its window with the screen
  it is over, so coming back to that window does not show which of the
  two is on screen. When the app closed the drawer as its item opened
  the page, the return was checked only on the window and then on the
  picture, so it stopped the overlay's testing as a change of picture,
  or, with no picture change to see, took the screen under the drawer
  for the drawer. The return is now placed, as a return in the same
  window is: Back to the screen the overlay is over is recorded as
  where it should go, and the overlay's remaining taps are sent on a
  later visit that opens it again by its route.
- Explore app says what it looked in when it starts. The project, each
  of its recordings in the order they were made, and for each whether
  its folder holds a saved state, whether that state was removed, or
  that the folder could not be looked in, are written to the Explorer
  lane and to the report's opening, with the recording carried on from,
  or the reason none was. With no earlier recording holding a state
  that was not removed, it asks before starting from nothing, as a run
  expected to carry on may not have, instead of starting at once. New
  exploration is recorded as the tester's choice in the same places.

### Exploration: fixes from the first reports across recordings

- A tap on an overlay's item that opens another place is counted as
  opening it. Before, a navigation drawer's item that opened a page was
  counted as only closing its panel, since the drawer's items left the
  tree as the page came; the graph already knew the page as new. Once
  the placement has found where the tap went, the tap's result says it
  opened that place.
- A tap that puts the phone on the screen an overlay is over is counted
  as closing the overlay. Before, the close control of an overlay in a
  window of its own was counted as opening another screen or app,
  because another window came to the front.
- Back on the place an overlay's item opened, when it returns to the
  screen the overlay is over, goes where it should: the app closed the
  overlay as the item opened the place, as navigation drawers do once
  an item is chosen. That Back is no longer reported as going astray,
  and the overlay's taps left are sent on a later visit, which opens it
  again by its route.
- Back that leaves the phone on the place it was sent on is reported as
  leaving it there, not as going to it.
- A swipe or Tab key that moves focus to an item inside a panel, when
  the app then moves the panel's content to show that item with no
  scroll event, no longer stops testing. The app does this for anyone
  who moves focus there, as bottom sheets do, so the pass goes on with
  the content where the app put it. The panel's area is left out of the
  picture checks, and the recorder moves the content back before the
  next method, as setup input, and stops if the screen is not as it was
  when testing began. A focus event from that input is needed: content
  that moves with no focus moved into it is still a stop at the input.
  The report says what moved, which focus event and tree show it, and
  how the content was put back. Stops reached in the moved content are
  placed for the focus order check where the screen showed them when
  testing began, or are left out of it when the screen did not show
  them then.
- A swipe, Tab or Explore by Touch stop on an item now reaches the
  targets it holds that have no stop of their own. Before, a target was
  reached only when its Android match was the stop's own node, so when
  the match was a row's text, or an icon drawn as a part of a button,
  and TalkBack or Tab focused the row or the button as one item, the
  target was reported as not reached though the stop was on it. A part
  that can be focused or tapped on its own is a stop of its own and is
  still reached only on its own stop. The target's details name the
  item that held it.
- Before the model's reading of a newly found screen is matched to the
  Android tree, the recorder now asks for a fresh tree read when the
  latest read started more than 1 second before the screen's picture
  first appeared. Trees are read when Android sends an event, so when an
  app changes what it shows without one, the latest read could describe
  the screen as it was tens of seconds earlier, and the model's targets
  were matched to nodes that were no longer shown. The fresh read is
  used when it comes for the same window with its picture unchanged;
  otherwise the older tree is kept and the run's markers say so.

### Exploration: one exploration across a project's recordings

- Every run saves its state at its end, however it ends, in its
  recording's folder as `exploration-state`: the graph, places, route
  failures, values put back, slide shows' runs and notes, and every
  screen's visits with their results, with each picture once as a PNG.
  A completeness test names every field as saved, given again by the
  next run, or that run's own.
- An exploration is one piece of work over several recordings of a
  project. Each recording starts on Screen 1. Explore app carries on
  from the newest recording in the project whose state was saved and
  not removed, and says which before any input is sent. Finished work
  is not done again, and a screen with work left does only that, on a
  later visit. New exploration starts from nothing. "Continue from a
  recording" is gone.
- Stop keeps every result of the screen under test, and leaves its taps
  with no result and the methods that had not begun for a later visit.
  The method running at Stop is not run again. An error is the one case
  where that screen is tested again from the start.
- A visit that runs the methods left marks its screen partly tested
  only when a method had begun on an earlier visit and was cut short.
- A screen whose testing was cut short stays partly tested however its
  later visits end. Before, a later visit that only sent the taps left
  at a Stop marked the screen investigated when it finished, though
  swipes or Tab keys cut short on an earlier visit were never run
  again, and the note still said the taps continued on a later visit.
  The graph now keeps, for each screen, whether work was lost for good:
  the method running when testing stopped, unless it was direct touch
  with its taps left for later; taps neither sent nor left; or methods
  left that were then not run. Once a later visit has done all that was
  left, the note says so and that what was cut short is not tested
  again. Seen in a phone run's report, where a home screen whose swipes
  and Tab keys were cut short was marked investigated once the next
  recording sent its taps left. When testing stops just after Explore by
  Touch ends and before swipes begin, Explore by Touch is counted as cut
  short, since the visit keeps no record of its end; this errs towards
  partly tested.
- The saved state is now in form 3, which keeps that mark. A state in
  form 2 is refused, as it cannot say which screens had testing cut
  short, so carrying on from it could mark one investigated; start a
  new exploration instead.
- Each report covers the whole exploration so far. Each screen section
  names the recording of its first visit, and a later visit in another
  recording names it, as do focus order lines.
- Remove last recording, in the live preview window, takes the last
  recording of the exploration out of it, after asking, so the next one
  carries on from the recording before it. The recording and its state
  are kept, with a `removed.json` note; its state is refused and
  Explore app skips it. Only the last can be removed, and removing
  again steps back one more. It waits until the investigation window is
  closed.
- A state that cannot be read whole is refused with the reason, never
  repaired, as is one with work left on a screen it holds no visit of.
  States saved by `ebdb9db` hold no visits and are refused.
- A run that mapped a scrolling screen now saves its state. The save
  failed on the phone with "holds a ReadOnlyCollection`1, which the
  saved state cannot hold", because mapping keeps each scroll step's
  tree as the live feed gives it, in a read-only view, and the save did
  not know read-only views. A read-only collection, dictionary or set
  is now saved as the collection it shows and read back as the same
  kind of view over it, comparing as before. The fake phone's tests
  never saved a screen that scrolls; one now does.
- Commits `ebdb9db`, `ce98c56`, `91c2c85` and `ab23f6a`. Checked
  offline only: the test suite passed apart from 181 known database,
  browser and worker failures outside this change. Not yet checked on
  a phone.

### Exploration: loading and transitions are states of a found place

- Placement no longer answers "loading" in place of a place. The model
  places the view as in any state and says what it is waiting on:
  loading, when a loading message, spinner, progress bar or loading
  animation shows; transition, when the view itself is still moving
  into place, such as a drawer sliding or a page sliding in; or none.
  When both show, it is loading. The answer also gives the indicator
  in words and its area in the picture, and is parsed strictly.
- The explorer waits a loading place out until it loads or the tester
  stops the run, with no cap by default; a cap is the setting
  `LoadingWaitCap`. The progress line says what it is waiting for and
  for how long. A transition is only waited out, until the view is
  still.
- During a wait the model is asked again only when the tree changes,
  the picture changes outside the indicator's area and the area seen
  moving, or that movement stops. A spinner turning in place, or a
  loading message standing still, asks nothing new.
- The first reading that showed loading is kept on the place as a
  loading state, apart from its loaded references, with the indicator,
  its area, the progress bars the tree reported, and when it was first
  and last read. No checks of it are built yet. The place is named,
  understood and held from the loaded reading, and "loading" is no
  longer an understanding kind.
- When there is a model answer, it decides loading; a progress bar the
  tree reports visible counts only when there is none. The replay tool
  cannot read again, so it keeps the recorded loading state without
  waiting.
- Commit `1b44369`. Checked offline only: the test suite passed apart
  from 181 known database, browser and worker failures outside this
  change. The model was asked again about the corpus's loading
  decisions and 20 others: each loading indicator came out as loading
  and each drawer or panel as a transition, and the 20 others were
  unchanged. Not yet checked on a phone.

### Exploration: focus behind an open overlay, and content the swipes never reached

- Each focus stop is measured for content the tree draws over it, and a
  stop at least half covered, or outside an open panel, is put to the
  model with the screen's picture. Focus outside an overlay the model
  judges modal is a failure of WCAG 2.4.3; a Tab stop it judges entirely
  hidden is a failure of WCAG 2.4.11; partly hidden stops and stops
  with no judgement are listed for review.
- For a swipe pass that ran to its end, each visible text no stop read
  and TalkBack never spoke is one finding: a failure of WCAG 1.3.2 when
  the tree holds it, and of WCAG 1.3.1 when Android hides it from
  accessibility services. Text the model judges behind an open modal
  overlay is not a failure, and text with no judgement is listed for
  review. The model also says whether the text carries information
  found nowhere else, which never removes a failure.
- The Focus order section and the run summary report both checks, and
  the replay tool's `focus` command measures them for past recordings,
  with `--assume-complete` to treat every swipe pass as complete.
- Commit `c463cfa`. The model's question is now version 2 of
  `live-focus-order`, and its answer holds `departures`, `hidden` and
  `unreached`, each parsed strictly. Checked offline only: the test
  suite passed apart from 10 known browser failures outside this
  change, and the placement replay was unchanged. Check B is not yet
  checked on a phone.

### Exploration: whether each focus order failure harms meaning

- After a screen's input passes, the explorer asks the complex model
  once about every focus order departure on it, with a picture of the
  screen as testing began, each stop numbered in focus order and each
  departure marked, and the tree.
- For each departure the model answers harms meaning, meaning kept or
  unclear, with a confidence and its evidence (inference from the
  model). The answer is parsed strictly and never repaired, and every
  departure stays a failure of WCAG 2.4.3 whatever it says.
- The exploration report gains a Focus order section for each screen,
  listing each pass's failures with the model's judgement and the order
  focus took, and the run summary counts the failures and judgements.
- The replay tool's `focus` command can ask the same questions with
  `--shots` and `--model`.

### Exploration: focus order measured against the layout (WCAG 2.4.3)

- Each screen investigation records the order its swipe and Tab passes
  first reached each stop, and measures it against the screen's visual
  order: top to bottom and, within a row, in the reading direction,
  right to left for a screen mostly in a right-to-left script.
- Stops in a scrolled list are placed along the joined list, as the
  stitch places them. Stops that cannot be compared, such as content
  Android reported as not visible or a list reached after its own
  items, are listed with the reason.
- Each stop out of visual order is one failure of 2.4.3, with the stops
  it lies between on the screen (measurement from the trees).
- The replay tool's `focus` command estimates the same measurement for
  past recordings from their focus events and TalkBack's log.

### Player: the explorer on the timeline

- New phone recordings hold the explorer's work on a timeline lane of
  its own, Explorer, with its own filter: a step for each input it
  sends (tap, Explore by Touch, swipe, Tab, Shift+Tab, Back, drag,
  accessibility action, reopening the app, TalkBack on or off), a
  decision for each placement, and its notes. The Markers lane keeps
  the tester's own markers.
- Each step says in one sentence what the input was and what it was
  for, as "Tap "Search" (Button), to test it by direct touch, on
  Place 1, Home", with the reply, the node under the point, and
  whether it is test evidence or setup. The properties panel shows it
  in words.
- An input sent without an activity is written as "activity not known"
  and listed in the exploration report.
- In recordings made before this change, the explorer's notes stay on
  the Markers lane.

### Exploration: pickers as named overlays, and pickers inside the app's window

- A picker a tap opened is now kept as an overlay of the screen it
  opened over, named by the model as any place, as "Overlay 5, Date
  picker, over Screen 3", with the tap as an edge to it. It is
  marked not explored, and the summary counts pickers apart from
  screens and dialogs.
- A panel a tap opened inside the app's own window and taken as an
  overlay is checked for a picker too, by the nodes the tap added or
  by the model, and cancelled with Back the same way.
- The same picker opened again is cancelled without another question.
- A new window or panel as large as the display is no longer taken as
  a picker by its classes alone, as it may be a screen with a date
  field inline; the model decides it.
- When Back does not cancel a picker, the tester is asked.

### Exploration: switches put back and pickers cancelled

- After each direct tap, the values of the screen's controls are
  compared with the tree before the tap. A switch, check box, toggle
  or filter chip the tap changed is put back with a second tap, and a
  radio button or segment by tapping the option chosen before. The
  result is read from the tree and reported. Before, a switch a tap
  turned off was left off.
- A value left changed, because the restore failed or because it is a
  kind the recorder does not put back yet, is an item for review. The
  report says how many values taps changed and how many were put back.
- A window a tap opened is recognised as a picker by Android's and
  Material's picker classes, or by a dialog with a control whose range
  takes input. For any other new window of the app, the model is
  asked whether it is a picker, and its answer is recorded as a marker.
- A picker is cancelled with Back, without choosing a value, and is no
  longer recorded as a screen. Back is sent again only after a Back
  that closed another window, such as the keyboard. The tap reads
  "Opened a picker, cancelled".

### Exploration: moving content that is not a slide show

- Before a screen's slide shows have their slides investigated as child
  screens, the model is asked what each area that changed by itself
  is, from the screen when the area was first watched with the area
  outlined, the pictures of the area kept, the tree, and the place's
  and the project's descriptions. Only an area it judges a slide show
  is named one. The answer is read strictly in its schema and recorded
  as a marker, as an inference from the model.
- A picture of a followed area that settles while other content covers
  it by the tree, as a sheet that slid over a map does, is no longer
  taken as a slide. Before, the layout covering a map could be counted
  as a second slide and the map taken for a slide show.
- An area that is a small part of one view with no child nodes, such
  as content drawn on a map, is reported as a drawing inside one view.
  With no usable answer from the model, it is not named a slide show.
- An area not named a slide show is reported as moving content, with
  the model's judgement or the tree's reason, its pictures kept for
  review, and its review against WCAG 2.2.2 as moving content.

### Exploration: routes restore their state and ask the model

- Before a route step's control is counted as not found, the screen is
  brought back to the state it was first read in: content of a
  container that moved is moved back, or a list that scrolled away is
  scrolled back to its start. Each input is marked as setup. Before,
  this happened only when testing had moved the content or the tree no
  longer matched the screen, so a control under a sheet that had slid
  up could be missed twice and every route through it dropped.
- When the tree still does not hold the control and a model is wired,
  the model is asked where it is, from the screen now with its tree and
  the place's reference picture with the control outlined. A control it
  locates is tapped there; moved content or a scrolled list it reports
  is brought back. The answer is read strictly in its schema and
  recorded as a marker, as an inference from the model.
- A tap that opens a window of the app's own, which the model judged
  an overlay, now makes an overlay over the screen beneath in a window
  of its own, named and reported as such, not a screen.

### Exploration: tab states with a covered tab row

- A tab state is now found by its tab's label alone. Before, when
  content slid over the tab row or scrolled it off, the tab's words
  carried a "row not visible" note, so the phone was taken to be on
  the screen in its first tab's state. Routes then looked for controls
  that were covered, and every destination could be dropped.
- Content that moved while a tab state was tested is now moved back
  when the phone is placed on that state's screen or on any of its
  states, as it already was for the screen itself.

### Exploration: tab panels are states of their screen

- A tap that the placement host puts on a known screen with another tab
  selected now shows a tab state of that screen, not a screen of its
  own. The state takes the screen's number and is named by it and its
  tab, such as `Screen 3, tab "Second"`. Its panel is still
  investigated, as a state visit of the screen, and the report puts its
  section under the screen's. States are counted apart from screens in
  the navigation section and the exploration's end marker, and the model
  is not asked to name a state, because the place is its screen.
- A state is reached by its screen's route and the tab taps seen to
  reach it, and left by tapping the tab selected before, never by Back.
  A tab tap that the host places on a new place still opens a screen of
  its own.

### Placement: the explorer asks the host where the phone is

- Every check and arrival in app exploration now asks the placement
  host, so the explorer and the replay share one way of deciding where
  the phone is. The app asks the complex vision model at each decision,
  with the project description and every known place; with no model
  answer, the tree channel decides.
- A check the host leaves undecided answers with the tree channel's own
  choice, as a slide turned or a list scrolled scores between low and
  accept.
- Where the model gives no answer, what the trees before and after a
  tap show decides: a panel that opened over a screen is an overlay
  over it, and another tab selected is that screen in another state. A
  model answer always decides, and a new place the model calls a screen
  stays a screen where the trees showed a panel.
- A screen the host places the phone on, but in a state other than the
  one it was investigated in (its list scrolled past, or content a
  container moved), is put back before going on. A put back that
  changed nothing is not tried again from that content, and the same
  state with the screen's testing no further on is not put back again.

### Placement: one host for the replay and, next, the explorer

- A placement host places the phone, asks the model, decides and
  learns, with what it needs from the phone (the model, settling, a
  read again, a new place's understanding) passed in. The replay uses
  it, so the replay and the explorer will share one code path; its
  decisions and score are unchanged. The same question as the last
  has the last answer. When the model answers still loading or
  unclear, the host reads again and asks again, until the model
  repeats itself while the tree channel's verdict is unchanged; a cap
  is a setting, with none by default. Settling is judged only when a
  decision could keep something that depends on it.
- A still picture is added to a reference only once the decision is
  final.

### Placement: a tree the model overrules is not learnt as the model's place

- When the model names a known or new place and the tree channel had
  decided on a different one, the tree is not added to the model's
  place as a reference. The two channels stay independent, and a
  repeated disagreement stays visible. A new place the model makes
  over the tree's verdict holds its tree only as a provisional
  reference, which the first settled tree replaces. The replay now
  records what each decision kept. The replay of three recordings
  scores as before, as no decided tree was overruled in it.
- The plan doc adds part 4's build plan: one placement host for each
  run, used by every caller of the explorer, with tab panels as states
  of their screen.

### Replay: the model places the phone at every decision, by the places' descriptions

- The placement resolver now asks the model where the phone is at
  every decision in the app. The question gives the project
  description, every known screen and overlay with its name and its
  step 2 description, reference pictures of the places the tree ranks
  highest, and the app's part of the screen now, cut free of Android's
  status and navigation bars by the bounds of their windows. The
  model answers with a known place, a new screen, overlay or
  full-screen overlay, another app, still loading or unclear, and its
  usable answer decides. Android's evidence of another app in front
  decides over it, and with no usable answer the tree decides, with
  the reason recorded. Nothing in an answer is repaired.
- The picture's pixels no longer choose a place. They only say
  whether the screen stayed still, so that a tree read while the
  screen moved does not become a reference.
- The replay tool's shadow mode takes `--shots PNG_FOLDER --model
  ANSWER_FOLDER [--description JSON_FILE]`. It stores each answer
  under a hash of its question that does not depend on the model's
  provider, writes out each question it has no answer for, and waits
  for the answer, so a later replay repeats the same answers. Each new
  place is also understood and named, as step 2 does live. Without
  the options, the shadow mode is unchanged.
- With pictures, the shadow mode gives the model the screenshot taken
  nearest the moment the decision's tree was read, before or after
  it but before the next tree read, and records the gap, as the live
  explorer takes its picture at the decision.
- This is the third part of step 3 of the screens, states and
  overlays plan, which now holds the model channel that was its
  fourth part. Nothing acts on the resolver yet, and the explorer is
  unchanged.

### Replay: placement by the tree channel, in shadow

- A new placement resolver (`AndroidPlacement.cs`) decides where the
  phone is from the accessibility tree: a known screen or overlay, a
  new place, another app, or undecided when the tree alone cannot
  tell. Each place keeps references read only from settled trees, and
  each tree carries state facts: the tab shown, a text field's state,
  Android's keyboard and loading. The replay tool's new shadow mode,
  `ExploreReplay shadow RECORDING_FILE OUTPUT_FILE`, runs it at every
  recorded decision about where the phone was. It is the second part
  of step 3 of the screens, states and overlays plan. Nothing acts on
  it yet, and the explorer is unchanged.
- The replay tool also has a nodes mode, `ExploreReplay nodes
  RECORDING_FILE OUTPUT_FILE TREE...`, which writes a summary of each
  tree and the nodes of the trees asked for, to study a run outside
  the repository.

### Replay: a decision's screenshot shows the screen it was made on

- The decisions mode takes the last screenshot taken while the
  decision's screen was in front, not the first one after its tree,
  which could show the place the explorer had moved on to.

### Replay: the explorer's decisions about where the phone was

- The replay tool has a decisions mode, `ExploreReplay decisions
  RECORDING_FILE OUTPUT_FILE`. It writes one line per decision the
  explorer recorded about where the phone was, with the tree in front,
  the app's window and screen key, and the nearest screenshot, and one
  line per place with the name the model gave it. It is the first part
  of step 3 of the screens, states and overlays plan, for checking
  placement against past runs before any phone run. The recorder
  itself is unchanged.

### Exploration: a screen coming back is not taken for a panel

- Mapping no longer stops with "a step opened a panel" when a step
  brings back part of the screen that an earlier step had hidden, such
  as a layer over a map hidden while a sheet covered it. A panel found
  after a step is now also compared with the screen as first seen: if
  everything new in it was visible there, at the same place, mapping
  goes on. Anything the first screen did not show is still a panel.

### Exploration: each screen and overlay understood and named by the model

- On its first visit, each new screen, overlay and dialog is now
  shown to the complex vision model once, with the project's
  description, its screenshot, its whole stitched picture when it
  scrolls, and every visible node of its tree. The model says what the
  place is and does and gives it a short meaningful name.
- Places are now named by their number and the model's name, such as
  "Screen 12, name", in the report, the markers and the navigation
  graph. An overlay is named over its screen. With no name, the number
  alone, as before.
- A name already given to another place is asked for once more. If it
  still repeats, the number tells the two apart and the report says so.
- Each screen's section now opens with what the model judged it to be,
  its parts, what can change on it, what opens overlays, and the
  controls the model saw that the tree does not have, outlined on the
  picture. All of it is marked as inference.
- The test account's password is never sent to the model or written
  to the recording.
- Names do not yet change how screens are matched or returned to.

### Projects: the project's description

- Project settings now starts with the project's description: the app's
  purpose, the example content to type, and the instructions for the
  recorder, each in a wrapped box whose text can be selected and
  copied, and the test account's password.
- The password is protected for the Windows user before it is saved,
  and is never shown again.
- The settings are saved together, so either all of them are saved or
  none.
- No model or report uses the description yet.

### Exploration: the frame round a list, setups tried in turn, the edge that moved, segments past an empty first

- A screen with a list nearly as big as the screen is no longer taken
  for any other screen with the same window title. The frame round the
  list is now compared, with the list itself, not only the root that
  every screen has.
- Placing the phone on a screen not found before now tries both the
  scroll back of a list and the move back of content that a container
  moved, each once. Before, a scroll back that found nothing stopped
  the move back being tried, and the tester was asked.
- The status line for content that moved with no scroll event now
  names an edge that moved. For an item cut by the container's edge,
  where Android cuts its bounds, it names the other edge and says why.
  Before, it could give the same place before and after.
- When the model sees no targets on the first segment of a long
  screen, it now reads the segments further down, and those with
  targets are tested. Before, testing of the screen ended there.
- The report now says how many segments the model read when it saw no
  targets, and says that TalkBack swipes and Tab keys did not run when
  nothing was tested on the first segment.
- A segment of a long screen that the model could not read, because it
  could not be placed or had no picture, no longer stops the whole run
  at a recorder error. The segment says why it was not read.

### Exploration: layout changes on the way back, errors that end a run

- A return of a list to its start, before a later visit or to where
  testing began, now ends at a step that moved the content without a
  scroll, as a bottom sheet sliding down, and says why. Such a step
  ended the whole exploration before.
- An error the exploration does not expect now ends the run with its
  report, covering every screen tested until then, and a status naming
  the error. Before, no report was made.
- The error that ends an exploration, or that stops its report being
  made, is now named in the recording, with the recorder's methods it
  was raised in.

### Exploration: drags kept off cards, status bar windows, bare buttons, lost route controls

- A setup drag moved off a control no longer starts on a card, bar or
  panel that the app draws over the list's content, such as an alert
  card over the foot of a bottom sheet. Such a drag moved the card and
  not the list, and mapping ended early. Where every start is on a
  control or on such a card, no drag is sent there, and the map says so.
- A small system window coming or going inside the status bar, such as
  the chip saying the location is in use, no longer stops a screen's
  testing. A system window over the app's content, or reaching past the
  bar, still does.
- A route's control saved as a bare button that does not respond to a
  touch, inside a clickable area, is now saved as that area when the
  button cannot be told apart from others and the area can. Such a
  dialog's close button was not found again.
- A route's control not found again is counted on its screen, for every
  route that takes it, not for each screen it leads to. A way back off a
  screen not found twice makes the explorer ask the tester to return to
  home, from where the other screens are reached; the run no longer
  ends there. A way forward not found twice gives up every screen
  reached through it at once.

### Exploration: drags start off controls, panels that hide the page, taps-only visits

- A setup drag no longer starts on a control that responds to a touch,
  including one inside a larger control, wherever the list leaves room:
  it is moved along the list, keeping its length, so its start is clear
  of every control. A finger that goes down on a web page's dropdown
  and lifts off elsewhere can still open it. Where no start is clear,
  as on a list of tappable rows, the drag starts on a control but does
  not end on the same one, and the map says so.
- Mapping now finds a panel that hides the page from the tree when it
  opens, such as a web page's dropdown list. After a slow drag, how far
  the content can have moved is taken from the finger's travel and the
  scroll events even when no item is seen on both sides of the step.
- A visit that only sends a screen's remaining taps no longer leaves
  its touch pass as a method for a later visit when it stops early. A
  screen could go back and forth between taps-only visits and visits
  for the methods left, sending a tap that leaves it each time. Such a
  stop now finishes the screen partly, and says the taps left were not
  tried. The same applies to segments further down a scrolled screen.

### Investigation: focus moving between windows

- Android's report that a window became active or focused, or gained
  or lost accessibility focus, with no other change to the windows, no
  longer stops an investigation. Input moves focus, so these come with
  it. A window added, removed, moved, retitled or restacked still stops
  it, and focus that leaves the app is still found from the tree.

### Exploration: drags kept off one control, and panels mapping opened

- A setup drag that would go down and up on one control, such as a
  dropdown on a web page, is moved along the list off it, keeping its
  length, so the page does not take it for a tap. Where it cannot be
  moved, no drag is sent there and a scroll action is used. The map
  says each drag that was moved.
- Mapping now stops when a step opens a panel in the app's own window,
  such as a dropdown's list or a menu, including one that opens a
  moment after the step was read. The explorer closes the panel with
  a tap outside it, or Back off the app's first screen, checks the
  screen and its controls' values are as before, and finishes the
  screen partly.

### Exploration: controls that hold a value and setup windows

- Mapping a screen by scrolling no longer takes a control that holds a
  value, such as a dropdown, seek bar, number picker, rating bar or
  switch, for a list to scroll. When a scroll step changes a control's
  value with nothing moving, the value is put back by one opposite
  step, checked, and the screen is mapped again without that control.
  The map names every control it left out and why.
- Setup drags are timed and placed from the phone's own touch and
  hold delay and density, so a slow, short drag is no longer taken by
  Android for a touch and hold. Drags keep clear of the back gesture
  edges, and none is shorter than twice Android's touch slop. When
  Android still reports a touch and hold, mapping stops and names the
  control.
- Every mapping input is listed in the report, including the one sent
  just before mapping stopped.
- When mapping opens another window of the app, such as a dropdown's
  list, the explorer closes it, by Back off the app's first screen or
  by a tap outside it on that screen, and checks that the screen and
  its controls' values are as before. When it cannot, it tells the
  tester why before asking for help.

### Exploration: layout changes TalkBack asked for

- Testing now stops at the input after which a container's content
  moved with no scroll event, as when TalkBack brings a list on screen
  and the app slides a sheet open, instead of going on over the moved
  layout and stopping later on another input. The stop says what
  moved and how far, and quotes TalkBack's own action from its log,
  such as ACTION_SHOW_ON_SCREEN, when there is one.
- After such a stop, when the phone is in the same window with a shape
  not seen before, the explorer moves that content back once, as
  mapping does, and finds the screen again before asking the tester.
  This now works on overlays and on screens whose mapping found no
  container.

### Exploration: Stop heeded on screens of many alike nodes

- A screen with hundreds of nodes sharing one description in one item,
  such as the markers of a map, no longer holds the TalkBack swipe
  pass for many minutes; each stop key is worked out once per tree
  read. Stop is heeded while stop keys are worked out.
- Stopping a recording waits up to 10 seconds for a stopped
  exploration to end, then notes it and stops without it.

### Exploration: Back to a screen further down the way back

- A screen whose Back always went to a screen further down the way
  back, such as a page opened from a menu whose Back goes to the app's
  first screen, is now left by Back on routes, and the route goes on
  from there, instead of asking the tester. Back that went to more
  than one screen is still not used this way.

### Exploration: empty lists left out of a screen's shape

- An empty list, with no rows read and none reported by Android, and
  the nodes that hold only it, are no longer part of a screen's shape,
  so a screen that drops an empty area, such as one for notices when
  there are none, is still found as the same screen. Lists, frames
  with words or actions of their own, and a list at the top of the
  tree still count.

### Exploration: changed controls, closed panels, tab returns and alike rows

- A lone new node drawn over content that stayed, such as a button
  that took another's place, is no longer taken as a panel; a new
  branch must hold nodes of its own.
- A screen reached from an overlay whose panel the tap closed, as a
  menu item closes its menu, is now over or beside the screen the
  panel was over, not the panel.
- A tap from one tab to another is now returned from by tapping the
  tab selected before, whether that tab was found before or is the
  first tab, instead of by Back.
- Rows alike but for the words below them, such as list rows whose
  words are on a child, are now told apart by those words when a
  route finds a control again.

### Exploration: drawn content, checked tabs and the same panel again

- Nodes below a drawing surface, such as the markers an app describes
  on a map, are now left out of a screen's shape, so a pin dropped by
  a tap no longer makes the same screen a new one.
- A row of checkable items, such as radio buttons, whose check moves
  to the one tapped while the content beside it changes is now taken
  as a tab row, as a row whose selected state moves already was.
- An overlay whose panel's own part of the tree has the same shape as
  an overlay found before over another screen is now taken as that
  overlay: it keeps its number, is named for the screen it is over,
  is not counted again, and its controls are not tested again.

### Exploration: leaving a screen by a known tap further down

- When Back on a screen is known to stay on it or go elsewhere and no
  tap on it is known to reach the screen below, a route now takes a
  tap known to reach a screen further down the way it came, such as a
  close button that goes to the app's first screen, and goes on from
  there instead of asking the tester.

### Stage 3: swipe count and the segment a target was tested on

- The TalkBack swipe pass's total now counts the swipe right after the
  pass, so it matches the swipes sent.
- A target tested on another segment, as one seen more whole there,
  now names that segment in its details for each method, not "Not
  tested for this proposal".

### Stage 3: a swipe right from the first left stop

- When the TalkBack swipes end without coming back to where they
  started, the recorder puts TalkBack's focus by touch on the first
  stop the left swipes reached and swipes right once. The starting
  item counts as reached by swipe when that swipe goes to it;
  otherwise the summary says where it went. TalkBack's order going
  right is not always its order going left reversed.

### Stage 3: a move back that ends against the list's end

- Moving a list back now ends against its end as well as its start.
  When the place a list is brought back to had it at its end, as
  Android showed then (back offered but not forward, and its last item
  in view by the item positions), the drag is sent past it so the end
  stops it exactly there.

### Stage 3: a fresh tree read before a point is skipped

- Before Explore by Touch or direct touch skips a point because the
  tree read did not agree with the start, the recorder asks Android to
  read the app again and judges the point on the fresh read. The
  point's details say when the fresh read agreed, or that it did not.
  One bad read no longer skips every point after it.

### Stage 3: where Tab started in a list

- When the first Tab key lands partway into a list, the Tab summary
  says so: the item it reached, how many items shown before it it
  skipped, what had input focus before the key, and whether later keys
  reached the skipped items. Android's lists choose where the first key
  goes from their own earlier state, so the start can depend on how the
  app was used before testing.

### Stage 3: a move back that ends against the list's edge

- When the recorder brings a list back to where testing began, or to
  the screen as first seen, and that was at the list's top, the drag
  back is sent past it so the list's edge stops it exactly there. A
  list left a pixel short no longer counts as back, as direct touch
  needs the screen exactly as testing began.

### Stage 3: a held finger that stops the fling

- The phone app's slow drag holds the finger before lifting it, so the
  list follows the finger and is not flung. The finger held quite still
  sent Android no touch moves, so Android's ListView still flung at the
  drag's speed, about 146 pixels on the test phone. The held finger now
  moves a pixel across the drag and back, so the moves go on with no
  speed along the drag. Update the companion app on the phone.

### Stage 3: a drag the list's end cut short

- When the recorder drags a list back to where mapping read a segment,
  a drag further from the start that the list's end cuts short no
  longer undoes what earlier drags taught about how far the list goes
  past the finger. Such a drag teaches nothing when the list then shows
  it is at its end that way, so a segment just before the list's end
  can be placed again.

### Stage 3: swipe and Tab credit for later segments

- On a screen mapped in more than one segment, the TalkBack swipe and
  Tab passes, still run once from the start of the screen, now give
  their stops to the targets of later segments. A stop is a target's
  when its item has the same row in the list, where Android gave the
  row and mapping trusted it, or, without a row, when no other item of
  the mapped screen has the same words and kind. Otherwise the target
  is Unclear, with the reason.
- A later segment's table and counts now include swipe and Tab, and
  each line says how the stop was tied to the target.

### Stage 3: vision and touch testing per segment

- On a screen mapped in more than one segment, the model reads each
  later segment on the picture mapping took there, and a target seen on
  more than one segment is tested once, on the segment where it was
  seen largest.
- Explore by Touch and direct touch test each later segment once the
  list is dragged back to exactly where mapping read it, with TalkBack
  off for the drags, and checked there; the list is scrolled back to
  the start at the end.
- Each segment has its own section in the report. TalkBack swipe and
  Tab still run once for the whole screen from its start.

### Stage 3: another app's screen opened inside the app

- When a tap or route step in the app opens another app's screen inside
  the app's own task, as a sign-in page in a browser's Custom Tab,
  the recorder reads Android's task list and closes that screen with
  Back, one key per page while each changes what is shown. Another app
  in its own task, or a task list that cannot be read, still uses the
  app's launcher entry.
- The request to the tester says whether Android listed the app below
  the other app's screen, instead of saying the app may have closed.
- The navigation section no longer counts the recorder's launcher entry
  or the tester's return as an action that stayed on a screen.

### Stage 3: what the user can see, and going on from a known screen

- A screen whose tree arrives with nodes Android reports as not visible
  to the user, such as the page of a tab not selected that the app
  keeps in the tree, is found as the same screen when what is visible
  has the same shape. The report says so, as inference.
- When a route or return lands on a known screen that is not on the
  way there, and home leads to it along known steps, exploration goes
  on from it by those steps instead of asking the tester.

### Stage 3: a panel's own containers and Android's keyboard

- Mapping a panel, such as a drawer, looks for scrolling containers only
  in the panel's part of the Android tree, so the screen's own scroll
  view drawn behind it is no longer scrolled. The map says how many
  containers it left out as the screen's behind the panel.
- Android's on-screen keyboard is recognized by its input-method window
  and the soft input window class in its events. When testing raises
  it, the recorder notes what raised it and what the tree said it was
  for, closes it with Back, checks that it closed and goes on testing,
  instead of stopping for a window change. A keyboard already open when
  testing began is left alone.

### Stage 3: a drawer opened in the app's own window

- A new node that offers Android's dismiss action is a panel, as one
  with the dismissable flag is.
- When the app reports a window state change in its own window after a
  tap, a new branch drawn over content that stayed in the tree is a
  panel, as a navigation drawer is, whatever its width.
- A screen matched with its list or moving content left out is not
  matched when something new is drawn over that content, unless the
  screen or its mapping showed it there.
- A later visit adds its line to a method's summary only when it began
  that method, and the screen's note names every later visit and what
  it ran.

### Stage 3: the methods left after a stop

- When testing of a screen stops because the screen seemed to change,
  the methods that had not begun, such as keyboard Tab and direct
  touch, run on a later visit once the screen is found again, and their
  results are added to the first visit's. A stop from physical input or
  the phone's evidence feeds is not continued.
- A later visit that begins none of the methods left finishes the
  screen with them untried, so the visits end without a fixed limit.

### Stage 3: stopping as close as the drags land

- Putting content back after testing, or after a change of layout
  during mapping, stops once the items are no further off than the
  closest a drag the way back has landed them, rather than drag away
  and back again; the marker and summary say how many pixels off.
- What drags taught about each way is kept across the scroll actions
  of a return, so drags after a scroll action are corrected too.

### Stage 3: a correction for each way and drag points

- A measured drag is corrected by what earlier drags the same way
  taught, as content can carry on after a drag one way and not the
  other; before, one correction served both ways.
- Each drag step says where it began and ended in screen pixels, and
  the setups after and before testing list their steps on the line
  that says how they ended.

### Stage 3: a drag back down from a part-open panel

- A drag no longer starts on a view that changed size when the content
  moved, such as a map that shrinks as a panel rises over it: for where
  a drag starts, only items that moved whole with the content count as
  content.

### Stage 3: a screen with its panel left elsewhere

- After testing, when the app is on a screen with the shape of a known
  screen but for a container whose content mapping found changes the
  layout, such as a panel left closed, the content is moved back as
  mapping does and the screen found again without asking the tester.
  The tester is asked only when that does not find a known screen.

### Stage 3: a panel over a map: first step, drag starts and naming what moved

- Mapping's first step is judged for a change of layout when no event
  came before it, as long as no events were missed from the start of
  the phone app's connection.
- A drag that would start on something the content moves over, such as
  a map behind a sliding panel, starts on the content that moved
  instead.
- A drag that moved nothing is not repeated longer from the same place.
- When testing stops because the app's picture changed, the stop line
  says which container's content the Android tree shows moved, how far
  and where.
- When the tester is asked to return to the start screen from a screen
  not found before, the request says which content moved and where, so
  the tester knows what to move back.

### Stage 3: how the swipes ended, and focus event names

- When the right swipes end past the mapped part of a list before
  coming back to the starting focus, the swipe summary says so, rather
  than that they did not return to it, and no longer says that no
  swipe reached the starting focus.
- Focus events between Shift+Tab keys are named as the node in the
  tree read after them, so a repeated label is named with its item.
  A list is not named by its items' words.

### Stage 3: a swipe the app undid, stop names and summary wording

- A swipe that moved TalkBack's focus, after which the app's content
  changed and Android put the focus back where it was, now counts the
  stop it reached, and the swipes go on. When the same thing happens
  on a stop already reached, the swipes in that direction end there.
- The swipe summary names the starting TalkBack focus.
- A stop with no words of its own is named by the words inside it, and
  a repeated label, such as a button in each item of a list, is named
  with its item and Android's position for it.
- The summary sentences on targets after the list checked after a pass
  read plainly, with "was" or "were" agreeing with the count.

### Stage 3: Shift+Tab stops, held focus, segment count and the focus highlight

- The Shift+Tab check no longer states that the keys go round the Tab
  order: a view such as a list can keep the keys to itself, so going
  round is judged from the keys' stops, and the summary lists what each
  key did.
- When two keys in a row leave input focus where it was, the keys are
  held there, and a target they did not reach is not reached, with a
  note that it may not be reachable by keyboard.
- The report's summary counts the segments testing added, so it agrees
  with the stitched screen.
- The box of the node a screen reader's focus is on is left out of the
  picture comparison at a join, and drawn from its segment only where
  no other segment showed it, as Android draws the focus highlight
  there.

### Stage 3: the Tab order going round, and Explore by Touch wording

- On a list that scrolls, the Tab pass ends when a key goes round the
  Tab order and scrolls the list back to a stop already reached, rather
  than going round twice more.
- A target Explore by Touch did not sample reads "Skipped: reason.",
  the results table's word, and one with no line of its own reads "Not
  tested in this run.".

### Stage 3: cut items, scrolled places and touch wording

- A scroll is measured by an item whole in one tree and cut by the
  list's edge in the other, by the edge the list did not cut, so a step
  of nearly a whole page can be measured and placed.
- Once a scrolling container's content has moved, a stop in it is no
  longer tied to a target by its place, so an item that scrolled to a
  target's place is not credited to it.
- A target not tapped reads "Skipped: reason.", the results table's
  word.

### Stage 3: Shift+Tab after an endless list, and the report's format

- After the Tab keys end in a list judged to keep loading, focusable
  targets after the list that the keys did not reach are checked by
  Shift+Tab keys, which go round the Tab order from its start to its
  end. A target the keys go round without reaching is not reached. On
  Android before Android 13, which sends Shift+Tab with no Shift state,
  no key is sent and the target is not tested by Tab, with the reason.
- A view testing scrolled to that matched no view before it is placed
  against views read after it, once they are placed.
- The pass summaries say once that a pass ended in the list. A target
  with no line of its own reads with the results table's word, such as
  "Not reached: the Tab pass ended without reaching it."
- The exploration report's Word document has a table of contents and
  numbered headings, with the screen map's parts as headings and each
  vision target as "Vision target N: label".

### Stage 3: the last item seen whole, and targets after an endless list

- Mapping counts the last item a list had loaded at the judgment as
  seen only when Android showed it whole, neither cut by the list's
  edge nor under a node drawn over the list, or once a later step has
  passed it.
- After TalkBack swipes end in a list judged to keep loading, targets
  after the list that the swipes did not reach are checked by Explore
  by Touch, a swipe left and a swipe right back. Focusable targets
  after such a list that the Tab keys did not reach are reported as not
  tested by Tab, with the reason.
- The map note says which inputs tested past the first screen; items
  mapping never saw are "not mapped"; stitch lines use singular wording
  for one item.

### Stage 3: mapping past "loads more" and stitching what testing reached

- Mapping no longer stops at the first judgment that a list loads more.
  It goes on until every item the list had loaded then has been in
  view, by Android's item positions, item rows or scroll range where
  Android gives them, or else until the list grows again. Where Android
  gives no measure and the items have no words, it stops at the
  judgment, and says why.
- Every view of a mapped list that testing scrolled to, by Tab keys,
  TalkBack swipes or any other input, is placed against the view before
  it or the screen as testing began, and joined to the stitched screen
  when it reaches further along the list than every segment before it.
  The report says which input each added segment came from and what
  became of the other views.

### Stage 3: bars drawn over a list in its stitched picture

- Nodes drawn over a mapped list's box, as an app's bars over the top
  and bottom of a list are, are left out of every segment's picture,
  so they are neither repeated at each seam nor compared, and are drawn
  once: at their place near the list's start, after the content near
  its end. The stitched tree places them the same way. Android's own
  bars are not affected.

### Stage 3: mapping steps that overlap

- Mapping steps a list forward by measured slow drags, at most two
  thirds of its length, shortened so the last item in view whole stays
  in view whole. Each step then leaves an item to place the segments
  by; Android's own list view moves a whole page for the scroll action.
  A list that takes no drags is stepped by the action, as before.
- Once a slow drag is not sent, as with TalkBack's touch exploration
  on, no measured drag is tried again in that mapping.
- A loading row that the list's edge cut before a step is reported as
  giving way to new items when its words are gone after the step and a
  new item stands after the last whole one.

### Stage 3: joining a mapped screen's pictures

- The segments' recording frames of a mapped screen are joined into
  one picture, at the places the stitched tree gave them. Where a
  segment's picture overlaps those before it, the share of points that
  differ is reported as a check of its placing. The exploration report
  shows the stitched picture in parts one screen long, with the places
  where each segment begins marked.

### Stage 3: stitching a mapped screen's trees

- The segments of a mapped screen are placed against each other, by
  the shift of items matched across the steps, or by Android's scroll
  distance where no item matched, and their trees are joined into one
  screen. Bars that stay are kept once, sticky headers are found, and
  an item seen in more than one segment is kept once. The exploration
  report says how each segment was placed, with its evidence status.
- An item at a list's bottom edge before a step and its top edge after
  it is no longer taken as matched whole, as it may be two parts of one
  item.

### Stage 3: fix after run 172021

- A screen's summary line in the exploration report says its list
  comes round to items mapped already, by Android's row numbers, where
  mapping found it so, rather than that it comes round to its start.

### Stage 3: fixes after run 160402

- Drags that put a list back where testing began learn from going
  past, not only from falling short: a drag that went past takes that
  much off the next.
- When the tester stops the run while the recorder is scrolling the
  mapped list back to the start, the status says so, and before which
  pass.
- Where a step brings only words mapped already at Android row
  numbers not seen before, mapping says the list comes round, rather
  than that the step brought nothing new.

### Stage 3: fix after run 150017

- On the mapped list, a TalkBack or Tab stop is told apart by its
  item's Android row and column, where mapping saw and trusted that
  position, not only by its words: the left swipes no longer end at a
  card whose colour a card further along, reached earlier, also had.

### Stage 3: fix after run 140135

- Tab, swipe and Explore by Touch stops in a list's items are credited
  to the starting item at the same Android item position, where the
  positions can be trusted, rather than by bounds or words: items whose
  labels show twice on the first screen are credited, and an item not
  shown at the start is credited to none, though its words match one.

### Stage 3: fix after run 125910

- On a list whose mapping found its content repeating, the Tab pass
  and TalkBack's right swipes end at the first item, whole, at a
  position Android gives that mapping never saw, with the words of an
  item mapping saw, and the report says why. Positions that two items
  in one view share, or that come with other words at another time,
  are not used.

### Stage 3: fixes after run 100245

- Where Android's item positions can be trusted, the movement check
  never pairs items by their words: with no item in view whole on both
  sides of a step, the shift is not known, the items that came and went
  are counted by position, and the step's line says so. The return to
  where testing began also takes item positions not seen on the way as
  something new, so it goes on through a list whose labels come round.
- Measured slow drags end after two in a row that bring the items no
  closer than the closest they have been, rather than going on when
  drags go past one way and then the other.

### Stage 3: fix after run 221800

- The movement check pairs a scrolling container's own children by the
  row and column Android gives each of them, rather than by their
  words, so in a list whose labels come round again on one screen an
  item is not taken for another with the same words. Positions two
  children share, positions that have other words at the same place
  after a step, and positions on parts inside the children are not
  trusted, and words are used as before. A step's line in the mapping
  report says when its items were matched by Android's item positions.

### Stage 3: fix from a phone run on a real app

- A scrolling container that Android lists in another place among its
  parent's children after a mapping step is found again by its class
  and view id, when only one node in the window has them, or with no
  view id by its class, depth and bounds, and named by its new path,
  so mapping goes on rather than stopping with the container lost.
- A mapping step that moves the container's items in the tree while
  Android's events keep arriving, none missed, with no scroll event
  that could be the container's, is taken as a change of layout, such
  as a panel that slides, not a scroll. Mapping stops with the end
  "layout changed", and the screen is brought back to how it was first
  seen, by measured slow drags where its items are in view, or steps
  both ways, ending when a step brings no progress. The report says
  whether testing starts from the screen as first seen, and why not.

### Stage 3: toast fixes after run 182222

- Only notification events with the class name Android's own toasts
  give, `android.widget.Toast`, are waited for before a direct tap or
  judged as held back by an earlier toast. Other toast-named events
  are still reported, with their class, as the app's possible own
  message, to which Android's toast queue and times are not known to
  apply.
- The toast time is taken from the phone: the longer of 3.5 s and its
  Time to take action setting, and about 0.5 s. The wait and the
  held-back check use it, and the direct-touch line says which setting
  value was used, or that it was not read.
- A new project setting, the longest toast wait (default 121 seconds),
  caps the wait before a tap. Past it the tap is sent, and the report
  says so. Migration 0050 adds it to every project.

### Stage 3: fix from phone run 182222

- Each direct tap waits, with no input, until the app's last toast has
  had time to go, as Android shows an app's toasts one at a time, so a
  toast the tap brings is shown at once and tied to it. The waiting
  stops for the pass when the app shows more toasts than the taps
  sent, and the direct-touch line says before how many taps it waited.

### Stage 3: fixes from phone run 173541

- A scroll event from the mapped list with no scroll distance, when
  only a tree read before it is at hand, waits for a fresh tree asked
  for from Android before it counts as a scroll, so a list that sends
  such an event after a focus move, and nothing more, is not taken as
  scrolled.
- After the recorder scrolls the mapped list back to its start, the
  motion seen so far is cleared and short-term motion is judged only
  from the pictures since, so the scroll back and the list's scroll
  bar are not reported as video or animation.

### Stage 3: fixes from phone run 165657

- A scroll event from the mapped list counts as the list scrolling only
  when it moved. An event with no scroll distance, after which a tree
  shows the list's items where they were, is listed in the report, and
  the list stays in the screen-change check.
- The list question tells the model the limits its answer is held to,
  and an answer that is not used says why, such as words longer than
  the limit.

### Stage 3: fix from phone run 155832

- The picture check brings the reference of a moving area up to date
  only where it compared it. Areas left out of the check, such as a
  mapped list scrolled during testing or a band around the focus, keep
  their reference, so once the list is back at the start it is compared
  with how it looked then, not with a picture of the scrolled list.

### Stage 3: fixes from phone run 151419

- In the search for a list's start, a step back that leaves the list
  showing it is at its start is the start found, even when it brought
  no new words, not a list that comes round.
- Focus stops with the same words as another node, such as each item's
  "Read story" button, are told apart by their item of a scrolling
  list, from Android's row or the item's words, not by where they are
  on screen, so a list that reuses its rows does not make a new stop
  look like one already reached.
- The Tab recovery note says what was seen: a scroll of the mapped
  list, content that changes by itself seen by the quiet watch, or
  neither.

### Stage 3: fixes from phone run 134303

- No step is sent towards a list's start when its first item is in view
  and it offers to scroll forward but not back; the map says where that
  was seen.
- Once the start's items are in view, the rest of the way back is a
  slow drag by the distance measured from the tree, learning how far
  the finger moves before the list follows; scroll steps are used only
  while a whole step is left.
- The return before keyboard testing or direct taps comes after
  TalkBack is switched off; where no drag can be sent and less than a
  step is left, the return stops and says why.
- The run-on note says when a list thrown back after a step that
  reached its edge fits Android's list code, and that people who use
  scroll actions may meet the same.

### Stage 3: fixes from phone run 124537

- The mapped list's items seen whole during testing, in trees that
  passed every scope check, count with the items mapping saw when
  exploration recognises the screen.
- On a screen not found before that has the shape of a known screen
  with a mapped list, the recorder scrolls the list back to its start
  once before asking the tester.
- The request to the tester says such a screen has the shape of the
  known screen with its list scrolled to items not seen, and asks for
  the list to be scrolled back or for home.
- A scroll event up to half a second before a scrollbar strip's change
  counts for it, as the preview samples pictures at least 150 ms apart.
- The stop after a return whose way turned counts setup steps and says
  the steps went past where testing began.

### Stage 3: fixes from phone run 115300

- A picture region in a thin strip along a scrolling list's end edge,
  whose every change in the quiet watch came after Android reported the
  list scrolled, is taken as the list's scrollbar: it is not a moving
  item, and the strip is left out of the picture check.
- During testing, a change in a moving area that comes with a TalkBack
  focus move or a list scroll over it, just after the recorder's input,
  is not counted as the area's own change, and no slide is taken for it.
- The return to where testing began steps forward or back, by Android's
  first item in view, and stops when the way turns or there is no
  progress.
- A list that moves on by itself after the recorder's setup scroll back
  to the start, in mapping or a return, is listed for manual review
  with Android's events.

### Stage 3: fixes from phone run 111207

- A step counts as a pull past the edge only when the list's last
  scroll event before it was in range, so a list that rests past its
  range is judged from its trees. On a pull, the step is judged from
  the tree read once the motion settled, and that tree is the start.
- When the way back ends at the edge with the first segment's items
  shifted, the map says how far, not that they were where they were.
- A toast shown less than 4 seconds after another from the app is
  reported as shown after the tap, may have waited for the one before,
  and is not tied to the tap or counted as an app message.
- The reading of run 092252 is corrected: the list was not at its
  start at step 1, and its offered actions were right.

### Stage 3: fixes from phone run 092252

- A step whose Android scroll events show the list pulled past its edge
  is read again once the motion settles. A step back that pulls the
  list at its start counts as reaching the start, and the tree before
  it is kept as the start, not the stretched one.
- A step that Android's events show moving the list the other way
  stops the search for the start and the way back, and the map says
  what Android did.
- At the end of a list, and when a step brings nothing new, mapping
  watches with no input for up to the quiet-watch time, and goes on
  when items arrive past the last one in view.
- A tree read while the mapped list still scrolls is read again once
  its scroll events stop.
- An input after which the list moves on against it, or by more than a
  page, is listed for manual review as a list that moved on after
  input.
- When testing stops for a reason other than a touch on the phone or
  another window, a scrolled list is stepped back to its start, and the
  status says how.

### Stage 3 slice 4: testing a scrolled list and finding the screen again

- TalkBack swipes and Tabs that scroll the mapped list no longer stop
  testing. While it is scrolled, the list's area is left out of the
  picture and moved-controls checks, and text changes inside it are
  allowed; any other change still stops testing.
- Before each Explore by Touch point, the switch to TalkBack off,
  direct touch, each direct tap and the end of testing, a scrolled list
  is stepped back to its start and checked against the start tree.
  When it cannot be brought back, testing stops with a message.
- On a list judged to keep loading more, a right swipe or Tab that
  reaches an item mapping never saw ends that forward pass, and the
  report says items after the list were not reached by it.
- The report has a List scrolling part, one note each time the list
  was scrolled, with how it was brought back.
- A screen is found again with its mapped list scrolled when the list
  shows at least one item mapping saw there. On 872862d phone runs the
  feed screen was not found again once its list had moved, and testing
  of the long page stopped at swipe 28 on a scroll.

### Stage 3 slice 3: endless lists by content pattern

- While a screen is mapped, each step's items are compared with those
  mapped already by shape (class, view id and children) and words, and
  growth is read from Android's row count, its scroll events, an item
  at the end that gives way to more, and new items that arrive while
  the items before them stay put.
- A list whose items come again in the same order has come round; the
  map ends there and says where.
- When the tree shows more of the same kinds and growth, or the items
  have no words, the complex vision model is shown every segment
  picture so far in one sheet and asked whether the list keeps loading
  more, which kinds of item it holds, and what follows the list. It is
  asked again only once the map has doubled. When it says yes, mapping
  stops there; otherwise mapping goes on and both answers are reported.
  Content it sees after the list is listed for review by hand.
- Items cut by the container's edge, where it can still scroll that way,
  are no longer judged new, counted as a kind, or taken for an item that
  gave way. On the f5aac07 phone run a radio group cut by the bottom of
  the screen was reported as giving way once all of it came into view.
- Testing still covers the first segment only, and the tree's placement
  of content after the list is not checked yet. Not yet tested on a
  phone.

### Stage 3 slice 2: mapping the whole screen

- Explore app now maps each screen on its first visit, before any
  testing input. The main scrolling container is stepped back to its
  start, since a screen can be first seen part way down, then forward
  until a step does not move it or brings nothing new, then back to the
  start. Each step sends the container's scroll action and, when the
  trees and pictures do not show the content moving, a slow drag. There
  is no page limit; an endless list is mapped until Stop exploration.
- Mapping stops with no testing input when another window or app comes
  to the front, on physical phone input, or when the phone app does not
  answer. Markers and the report say mapping input is setup, not test
  evidence. The report gives a Screen map section for each mapped screen
  with every step and what the trees showed.
- The screen is then tested from its start. Only the first segment is
  tested so far, only the main container is mapped, and the slow drag
  runs only when TalkBack's touch exploration is off. The single-screen
  Investigate window does not map. Not yet tested on a phone; the phone
  app must be protocol 13, which the installer bundles.
- Each mapping step line says how far and which way the content moved,
  as "1793 pixels up" rather than a negative number "down", and counts
  one item in the singular.

### Stage 3 slice 1: scroll actions and the movement check

- Companion protocol 13. The phone app can send one accessibility
  scroll action, or Show on screen, to a node the recorder names by its
  child positions, class, view id and bounds, acting only when the node
  in a fresh read of the window still matches. It can also drag one
  finger slowly inside the app's window and hold it before lifting, so
  content follows without a fling, only when TalkBack's touch
  exploration is off. Older phone apps are refused; the installer
  bundles the new one.
- The recorder finds the containers on screen that scroll or offer
  scroll actions, with their axis, the main vertical container, nesting
  and collection size, and judges a scroll step by whether the trees
  show the content moved, not by Android's answer.
- No run uses these yet, so runs are unchanged. The phone app side is
  compiled but not yet tested on a phone.

### Long Screen Fixture

- A new fixture app for stage 3, scrolling, built before any stage 3
  recorder code: `android/long-screen-fixture`, built with
  `scripts/Build-CompanionApp.ps1 -App long-screen-fixture`. It
  contains synthetic data only, requests no permissions and is separate
  from the other fixture apps, so their expected results are unchanged.
- Its long page holds 34 controls of mixed kinds under fixed top and
  bottom bars that the content scrolls behind, so a focused item can be
  covered; a row of eight cards that scrolls sideways; and a slide show
  that moves by itself, sized and placed from the space between the bars
  so the first screen shows only the top of its card and none of its
  pause, previous and next controls, while the whole show fits once
  scrolled into view.
- Deliberate faults for the new checks: a drawn control reached only by
  touch, hidden from accessibility services and keyboard focus; a box
  that scrolls by touch with no scroll actions; and a list of plain rows
  with no collection information.
- Three more screens: a recycling list of 50 products; a feed of three
  item kinds in a repeating order that loads 10 more after a 1.5 second
  loading row, without end, ahead of a footer it keeps pushing away; and
  a list of seven colour cards that repeat without end. The lists are
  framework `ListView`s, because the fixture build has no androidx
  libraries.

### Stage 3 plan: scrolling limits and checks

- Stage 3 of the screen understanding plan, scrolling, no longer has a
  page limit for mapping a screen (10 pages before). As for the rest of
  a run since 2026-12-04, mapping stops only when it makes no progress:
  neither the scroll action nor the fallback swipe moved the content,
  or a step brought nothing new. A list that keeps loading more is
  mapped until Stop exploration is selected, and reported as partly
  mapped and stopped manually.
- The swipe and Tab step limits that were to scale with a screen's
  mapped item count are removed from the plan; the passes have had no
  step limits since 2026-12-04.
- Android's answer to a scroll action is no longer taken as proof: a
  step counts as a scroll only when the next tree and picture show the
  content moved, and segments are placed by the shift of matched items,
  with Android's reported scroll distance used only to check it or
  when no item matches. A collection's size does not end mapping on its
  own.
- An endless list is told apart by what keeps arriving, not by its
  length: each step brings items of shapes mapped already with new
  text, and the list grows as its end is reached. The model is asked
  about the segment pictures only when the tree shows that, or when the
  list's items are not in the tree. A list judged endless stops being
  mapped once a step brings no new kind of item, every kind mapped is
  tested, and content after it, such as a footer, is listed for review.
  A list that comes round to its start is mapped once.
- A slide show or other moving content on a long screen is found by
  watching each segment. When the screen's edge or a fixed bar cuts it
  off, the screen is scrolled so its whole area, and its controls where
  they fit, are on the screen, checked by the tree and the picture,
  before it is watched and its slides are tested. The scroll position
  becomes part of the route to each slide.

### Confirming slide show step controls

- Once all a slide show's slides are investigated, each control taken
  to step the show that no tap of the recorder's has yet been seen to
  step it with is tapped on its own, with the same rules as a tap to
  show a slide: it steps the show only when the area starts to change
  within 1 s of the tap, the show's own timing does not explain the
  change, and the area ends on a different kept slide. A held show is
  tapped before it is started again. A show free to move whose own
  timing is known is tapped just after its own move, so a change
  within 1 s of the tap comes too soon for its own timing. A control
  is tapped at most twice, the second time only when the first left it
  unclear. Before, a show free to move could come round by itself to
  each slide while the recorder got ready to look, so no slide needed
  a step tap and the report said only that the controls were not
  confirmed.

### Pause check wording

- A pause check's tap is checked against every moving item on the
  screen, as a label does not say which content a control pauses. When
  the tap stopped another item but not this one, the item's WCAG 2.2.2
  Pause, Stop, Hide review now says the tap stopped that other item,
  named as in the report, but not this one, and that no other control
  was seen to stop it. Before, it said only that the tap did not stop
  it, which read as if the control were this item's own.

### Slide show step controls

- A control now counts as stepping a slide show only when the recorder's
  own tap moves the show to a different slide. The show's area must start
  to change within 1 s of the tap, the same limit as on the parent screen.
  The show's own timing must not explain the change, and this must be
  known: if the show's last move has not been seen yet, the result is
  unclear and the control is tried again with no credit. A change that
  leaves the same slide shown, such as a press or a focus highlight, is
  not a step, and the control is not used again.
- A focus highlight or press drawn inside a show's area, and its clearing,
  is no longer taken as the show moving, so it does not make a tap look
  like a step or change the show's timing.
- The report's step controls line is written when the exploration ends,
  from what the recorder's own taps showed, including taps on later routes
  back to a slide. A control the parent screen suggested but the slide
  run dropped gets one line with both observations. In the 2026-12-05
  run the report said Show notice stepped the offer pager, then that it
  changed nothing.

### Free space before recording

- **Start** now reads the free space on the drive that holds the
  recordings folder and on the drive that holds the recorder's database.
  When either has less than 20 GB free, or its free space cannot be read,
  a warning names the drive, its free space and what it holds, and asks
  whether to record anyway. No is the default. A drive mounted in a folder
  and a network share are read as their own volumes.
- The capture host writes the same warning to its error output and
  records, as it cannot ask.
- Free space is not checked again while recording. In the 2026-12-05
  Android run the PC's drive filled ten minutes in, so frames, screenshots
  and sound stopped being saved and the live investigation stopped.

### Live Android preview

- During an Android recording, open **Live Android preview...** beside
  the recording controls or in the **Android** menu. The resizable,
  view-only window uses the existing video-derived frame pipeline.
  Close and reopen it without interrupting the recording. It follows
  rotation, clears on stream loss, and closes at Stop. There is no
  second stream or input from the preview picture itself.
- The preview’s **Accessibility tree...** button opens a read-only
  inspector for the existing live Android snapshots. Pick a phone
  window, browse its nodes and copy their reported fields. Pause
  updates to inspect a snapshot without stopping capture. The
  inspector shows when each window’s nodes were received and warns
  when snapshots or nodes are missing.
- The live tree marks Android’s **Accessibility focus** with a filled circle
  and **Input focus** with an outlined square. A row can show both labelled
  markers, independently of selection. The companion refreshes the affected
  window when Android sends focus events, including accessibility focus
  clearing, even if the layout has not changed.
- **Investigate this screen** asks the explicitly selected complex vision
  model for likely touch targets on one full recorded phone frame, then
  compares those proposals with the Android tree held at invocation.
  The copyable report keeps the exact submitted screenshot and the
  model's original labels, order, boxes, and duplicates. A clear match
  adds the Android node, declared actions and enabled state, and a dashed
  outline beside the solid model outline. Ambiguous, unmatched, and
  unavailable tree evidence remain distinct. The tree is not sent to the
  model and supplies no extra proposals or fallback. The model now keeps
  enclosed or overlapping regions separate only when each has its own
  visible interaction cue and touch location.
- The same **Investigate this screen** command now runs bounded input
  tests on an unchanged test viewport: TalkBack Explore by Touch,
  right/left swipes, keyboard Tab, and direct taps. Evidence is separate
  for each method and may be unverified, skipped or not tested. Direct
  taps can activate app controls; the recorder skips ambiguous or
  consequential points and stops rather than continuing on another
  screen. The report keeps the illustrated proposals even when no input
  can be sent and reports any TalkBack restoration warning.
- Model-led input tests no longer stop just because Android reordered the
  tree or refreshed unrelated nodes. A changed or obscured target can be
  skipped without blocking unchanged targets. The copyable report names
  the reason an input test stopped and why individual points were skipped.
- Screen investigation detects repeated motion in the existing phone
  preview, so video or animation does not by itself stop input testing.
  A moving point still needs a unique, fixed Android touch target, and
  motion is not reported as evidence of a response to a tap.
- Screen investigation no longer reports movement or stops all remaining
  tests just because starting Android node matches could not be reverified.
  To stop for control movement, Android bounds and local picture changes
  outside detected motion must agree. Uncertain points are skipped without
  blocking Tab or tests at stable points on the same screen.
- Screen investigation no longer stops before input because a video kept
  playing while the model was working. Video with scene cuts or slow
  movement is now recognized from the whole discovery period, not only from
  a brief flicker. A bounded area that kept changing is excluded from the
  screen-change check, while a one-time change elsewhere still stops input.
  The report gives the excluded share of the app window, and a stop reason
  now gives how much of the static picture changed and where.
- A screen-investigation stop now names the last action sent before it,
  such as a Tab key, an Explore by Touch point, a TalkBack swipe, a direct
  tap or a TalkBack mode switch. A scroll stop gives the event number,
  whether the scrolled view covers the whole app window, and the scroll
  direction when Android reports a range on one axis only. Android's
  scroll delta is often unknown, so it is not used.
- An Explore by Touch point that verifies no focus now says what Android
  reported. Either no TalkBack accessibility focus event followed, or the
  hover was reported only on a view covering the whole app window rather
  than on an item at the point. The summary counts the second case.
- The Explore by Touch summary is now recomputed after skipped points. It
  previously reported points skipped after the last sample as not yet
  sampled.

### Native Android accessibility preflight research

- Measured a standalone synthetic native screen on a physical Android
  phone without a model. Android reported live text size and unit on all
  six nodes and distinguished XML and code-created field labels from
  hints. Bundled or declared font information remains separate from
  what Android exposes through accessibility. No recorder feature or
  check was added. See `docs/architecture/android-framework-metadata.md`.
- Compared the same synthetic screen with the installed protocol 8
  companion at the same phone settings. Its normal tree export
  matched the two explicit label links and the hints, but exported no
  text size, unit or typeface for any of the six nodes.
- Protocol 9 adds a one-shot companion request for the selected
  active app's text sizes. It keeps pixel size, unit, Android's
  visibility flag and availability separate and does not return any
  text values. A physical-phone test of the request and collector
  matched all six synthetic results. A rebuilt recorder needs the
  matching protocol 9 companion.
- The Android recording dialog lists apps with visible activities on the
  connected phone and offers an unchecked option to collect text sizes
  before recording. It keeps one snapshot for the selected active app in
  the session manifest. **Checks > Findings** shows that recording's
  pre-start evidence at the top, with the reply time, coverage and
  expandable node details. It does not read the current phone or move
  the playhead. Normal recording does not request sizes with the option
  off. This adds evidence, not a check, and does not copy or inspect an APK.
- Checks distinguishes a saved snapshot with no available measurements from
  a recording without a snapshot. It explains if size data was not
  advertised or could not be read, and the Node details label uses the
  light text colour of the Checks panel.
- **Checks > Findings** now separates app-wide APK font evidence, live
  pre-start sizes, and form evidence from settled recorded trees. The
  opt-in checkbox inventories font files and Flutter font declarations
  in the selected app's installed APKs and deletes the temporary copies.
  The panel exposes published label links, hints and field states without
  repeating entered values. A dated, existing APK review can be attached
  locally to a recording that captured the same package and app version.
  No rule or model is added.
- The APK opt-in now saves structured evidence from the selected app's
  installed splits at the top of **Checks > Findings**. It keeps bundled
  fonts, Flutter font declarations, Android layout and style properties,
  direct resource targets, HTML and SVG accessibility markup, and
  allowlisted DEX symbols distinct. Mixed packages run every applicable
  reader. A component declaration is not linked to a screen visit
  without evidence, and missing compiled-code coverage is explicit.
  This does not add a check, model call or companion protocol change.
- Android recordings now show **Checks > App details**. The tab shows
  app versions alongside the framework metadata, bundled fonts and full
  saved APK inventory, pre-start text sizes, recorded forms, and attached
  reviews moved from Findings. The always-open sections wrap and support
  selection and Ctrl+C, with jump buttons and one vertical scroll area.
  Older recordings remain readable without conversion.
- Validated the reader against the built Views and WebView fixture,
  real Compose DEX symbols and a compiled React Native Hermes input.
  Added a regression test for split coverage and provenance. This validates
  APK evidence only, not runtime behaviour.
- Added a recorded-screen baseline for native Views and WebView
  headings from settled fixture trees, independent of the APK inventory.
  No recorder behaviour or check changed.
- Added a separate APK evidence fixture app for native Views and WebView
  fonts, text sizes, forms and timing. A generated split matrix tests
  preflight, evidence provenance, playback and temporary-file cleanup for
  native, WebView, Flutter, Compose and React Native package evidence.
  The existing fixture app and tour are unchanged. See
  `android/apk-fixtures/README.md` for build and coverage details.
- Screen investigation no longer stops when a video cuts only every
  few seconds and the model call ended before its pattern was learned.
  Ongoing motion keeps being learned during input testing, except where a
  focus outline or a tap has touched. The screen-change check now leaves
  out the status and navigation bar windows and the focus outline band
  around the focused node. On the motion fixture, a run stopped at 7%
  changed points: TalkBack's focus outline, TalkBack's on-screen speech
  caption over the navigation bar, and an unlearned strip of the video.
  A Python replay of the new rules over that recording's frames gave at
  most 1.3% changed points, against the 6% stop threshold. Validated on a
  phone: later motion fixture runs completed all four input passes with
  the video playing, with motion detected over about 49% of the app
  window.
- Screen investigation reporting fixes from a motion fixture phone run.
  A model box on a Switch's track now matches its Switch row, but only for
  a checkable node whose indicator sits at the start or end of its row, so
  swipe and Tab stops on that Switch are credited. A click from a button
  that relabelled itself (Pause motion to Resume motion) is now attributed
  to the starting node when window, class, identifiers and bounds all match
  exactly, and the report gives the old and new label. The direct-touch
  count now reads "picture-only responses (no Android click)" instead of
  "local visual changes". Validated on a phone with the f3ca934 build:
  all 5 proposals matched, including the Switch, which swipe, Explore by
  Touch and Tab each reached, and the PAUSE MOTION click was attributed
  with its label change to RESUME MOTION.
- Screen investigation no longer skips a tap or exploration point only
  because a focus highlight appeared or disappeared there. On the motion
  fixture, the title had TalkBack's outline in the starting picture but
  not at tap time, and the Tab pass left FIRST MOTION ACTION shaded with
  keyboard focus, so both taps were skipped. The point picture check now
  leaves out the band around a node Android reports as TalkBack-focused,
  and the whole area of a node with input focus, in the starting or
  current tree. The point still needs the same unique Android touch
  targets, and the finding says when focus highlighting was left out.
  Validated on a phone with the f3ca934 build: all 5 taps were made with 5
  clicks on the matched nodes, including FIRST MOTION ACTION while it
  still had keyboard focus from the Tab pass. The note also appears on
  some Explore by Touch points where only the focus band of the item
  explored before them reaches the edge of the checked area.
- The screen investigation report now opens with a summary for quick
  review. It counts how many vision targets TalkBack swipe, Explore by
  Touch and keyboard Tab each reached, and how many taps produced an
  Android click on the matched control. Under **Needs manual review** it
  lists, by method, each target that a method did not verify, in words
  such as not reached, unclear, skipped (with the reason), no tree match
  or not tested. A results table follows with one row per target and one
  column per method. The run details, model input screenshot and
  per-target evidence with outlined crops follow as before. The summary
  reads outcomes the run recorded for each target, not the report text,
  and a pass that stopped early reports its untested targets as not
  tested rather than not reached. Not yet validated on a phone.
- **Save report...** (Ctrl+S) in the screen investigation window saves
  the finished report as a Word document (.docx), with headings, the
  results table with a repeated header row, and the outlined screenshots
  embedded as pictures with text alternatives. The summary starts on page
  1, with no table of contents or heading numbers. It offers
  Documents\Windows A11y Recorder and a file name with the recording
  frame and time. Not yet validated on Windows.
- Added a separate failure fixture app, built with
  `scripts/Build-CompanionApp.ps1 -App failure-fixture`. Its still native
  screen has controls that each fail screen investigation in one known
  way: a custom view that handles raw touch only, an icon button the
  keyboard cannot focus, two buttons drawn on a canvas hidden from
  accessibility, a button under a transparent clickable layer, an icon
  whose only touch target is a 16 dp corner, and a pair whose look
  contradicts their enabled state. Below them are four look-alikes with no
  handler: text with a button background, blue underlined text with no
  link, an unlabelled icon in a round outline and a text row with a
  chevron, so the report shows proposals that look like controls but are
  not. The README lists the result each should produce in the report. The
  first phone run confirmed most rows; the README corrects Add item and
  Explore by Touch for Zoom in and Zoom out. A later run confirmed every
  row, including the four look-alikes, each of which the model proposed.
  See `android/failure-fixture/README.md`.
- The screen investigation summary has a new **Looks like a control,
  but isn't** group under Needs manual review, with a count line. It
  lists each vision target whose tap produced no response where the
  Android tree just before the tap showed no touch action at the tapped
  point. These targets stay in the method groups as well. A note says
  each may be a control that does not work or something that should not
  look like a control.
- A direct tap that takes the phone away from the screen under test no
  longer reads as no response. Its touch outcome is **Opened another
  screen or app**, with what came to the front, and it is never in the
  look-alike group. The recorder then opens the app again from its
  launcher entry, as the apps display does, so Android brings the app's
  existing task to the front. Back is never used, because Back can end an
  app, and the app is never force-stopped. Testing continues only when the
  same window, structure and picture are confirmed; otherwise the run
  stops and says why. A tap that opens another screen inside the app
  leaves that screen in front, so the run stops there. Each step is a
  recording marker and is noted in the report. A phone run on the
  navigation fixture returned twice and stopped after Open next screen,
  as expected.
- Added the model for exploring an app as a directed graph of screens
  and the actions between them, the first stage of app exploration. The
  starting screen is home. A screen is matched across visits by its
  window's kind, type and title and the shape of its Android tree, not by
  its words or Android's window number, so the item screens of a list
  are one node. Dialogs, menus and bottom sheets are nodes of their own,
  and another app is one node that is never explored. Routes to the next
  screen go back with Back, never from home, then forward along the
  actions that first reached it. A Back that arrives elsewhere is
  recorded as its own edge, and the plan is to ask the tester to return
  to home rather than restart the app, which might log them out. The
  graph records each input method separately and says per screen whether
  touch, TalkBack and keyboard reached it from home or were not tested.
  The exploration loop that uses it follows.
- Added **Explore app** to the live Android preview, the second stage of
  app exploration, for test apps only. The screen the app is on is home.
  The recorder investigates it as **Investigate this screen** does, then
  moves breadth first to the nearest screen not yet investigated and
  investigates that, with no further input from the tester. A tap that
  opens another screen of the app adds it to the graph, and the recorder
  goes back with Android Back, never on home, and checks where Back
  arrived. A tap that goes to a screen on the way there, such as home,
  leaves the remaining taps for a later visit, which taps only and does
  not ask the model again. Routes to the next screen turn TalkBack off and
  tap the one Android node that matches the control that first reached
  it; with no match or several, the recorder does not guess and tries
  another way. When a Back arrives elsewhere, or the recorder cannot
  tell how to return safely, a prompt in the window asks the tester to put
  the app back on home without restarting it and select **Continue**; the
  recorder checks home before going on and never sends that Back again.
  Exploration runs until every screen found is investigated, 3 tester
  requests for one return fail, or **Stop exploration** is selected; there
  is no limit on screens, visits or time. The report gives each
  screen's headline and review count, the app navigation as found, then a
  section per screen in the screen investigation layout, and saves as
  `app-exploration-<date>-<time>.docx`. Activation by TalkBack and keyboard
  as routes is not built yet. First run on a phone with the navigation
  fixture: the walk and the tester prompt worked, with the two early stops
  below.
- Fixed Tab stopping on a list that did not move. Android's list sends a
  scroll event when it lays out, such as when Tab gives it focus. A scroll
  event no longer stops input when both scroll distances are exactly 0,
  the list shows every item from the first to the last, and the tree shows
  the items inside it where they started. The picture and anchor checks
  keep running, and the report notes each event let through, as
  inference.
- Fixed Tab stopping when focus left the control that had it in the
  starting picture. Android shades a focused view, such as a dialog's
  button bar, and every later picture is compared with the starting one,
  so the shading going looked like a change of screen. The areas focused
  in the starting tree now stay out of the picture check, under the same
  half-window limit as other focus shading.
- Fixed the screen check failing on a still screen after a window
  moved into place. The phone sends a picture only when the screen
  changes, then repeats the last one; identical repeats are not written
  as frames. A window that slid in, as after Back, could report its last
  move just after the last new picture, so no picture was newer than the
  window and the starting screen was never confirmed. A later visit's
  taps also could not be planned. The live preview now keeps the latest
  time the phone repeated its current picture, observed evidence that
  the screen still looked like it then, and the screen checks use that
  time.
- Added a separate dynamic fixture app for the planned quiet watch,
  built with `scripts/Build-CompanionApp.ps1 -App dynamic-fixture`. Its
  still screen changes without input: a download progress line in a
  polite live region every 4 seconds, a new messages line with no live
  region every 3 seconds, and a carousel card that moves on every 4
  seconds, using Android's recommended accessibility timeout, with a
  Pause slides button. A Show notice button shows a toast. A Session
  ending dialog with Continue appears by itself 25 seconds after the
  screen opens, once per opening. The README gives the results stage 1
  should produce, and what the recorder as built is expected to do. See
  `android/dynamic-fixture/README.md`.
- Added stage 1 of the screen understanding plan: content that changes
  without input. Before the first input on each screen, the recorder
  watches it for 5 seconds, counting the time the model took. Nodes
  whose text Android reports changing, and picture regions that change
  with no such node, are kept for the rest of the screen's testing.
  Their changes are not credited to taps, their areas are left out of
  the picture check while they go on changing, and a node that relabels
  itself is still matched by its place. A tap with no click whose only
  change is a watched one is **No response**; a toast after a tap is
  added to its evidence. A window that comes to the front with no input
  in flight stops the pass, with its time since arrival and since the
  last input. In app exploration it becomes its own node, reached
  without input, and the screen it interrupted is investigated again
  from the start once, reusing the model's proposals. Each changing
  text states its live region declaration, whether TalkBack spoke it
  and whether an announcement event carried it. Text with none of these
  is listed under a new **Changes without input** review group. Moving
  content is reported with its period and any proposed pause control,
  as inference. The Word report adds a **Changes without input**
  section with a crop for each item. The Dynamic Fixture's first run
  stopped in discovery because each item changed only once in the
  4 seconds before testing, so neither motion rule fired.
- Fixed four faults the Dynamic Fixture's first stage 1 phone run
  showed. After the Session ending dialog interrupted the screen, the
  model's proposals were matched again by name, and the carousel's
  slide had changed its words, so it was ambiguous and swipe, Tab and
  touch could not be tied to it. A proposal with no clear match on a
  later visit now keeps the node it matched before when exactly one
  node of the same class is at that place, and the report says so as
  inference; the second investigation's table uses that matching.
  TalkBack reading a changing line because its focus or a touch reached
  it was counted as speaking the change, so the unannounced New
  messages line was not listed for review. Such reading is now reported
  separately, and text with no live region and no announcement event
  is listed for review whatever TalkBack said. Text matching is by
  whole words, so 10% is not found in 100%. The dialog that interrupted
  the screen is now listed under **Changes without input** on the
  screen's second investigation. A tap that went to a screen on the way
  and was the last planned tap now ends the screen's testing as
  finished, not stopped. Each changing text is named by the text it was
  last read as, and its crop caption no longer says the screenshot
  showed that text. The count line counts items, not changes. The
  Dynamic Fixture's Show message button is now Show notice, because
  "message" marks a consequential action and the recorder would not
  tap it.
- Added the stage 1 extension of the screen understanding plan: slide
  shows. Each moving item the quiet watch finds is followed in every
  picture for the rest of the screen's testing. A slide is taken once
  the item's area has stayed still for its settle time, at least
  1 second or twice the longest gap between changes during its
  transition, up to 3 seconds, so a slow fade is waited for. A slide
  that looks like an earlier one closes the cycle, and the report gives
  the number of slides, their order and the period. An item still
  changing after 10 seconds is reported as moving content, not slides.
  At the end of testing the recorder waits up to 30 seconds without
  input for the cycle to close, and reports a slide show that stopped
  by itself. After a tap on a matched pause control it waits twice the
  period plus 1 second, up to 12 seconds, reports whether the control
  stopped it, and taps it again to start it moving again. When Explore
  by Touch puts TalkBack's focus on a slide show, it waits for up to a
  period plus 1.5 seconds and reports whether the slide show moved on
  while focused. Slides with no text in the tree, or with the same text
  as a different slide, are listed for review, and a slide show that
  moved for more than 5 seconds with no control seen to stop it is
  listed for review against WCAG 2.2.2 Pause, Stop, Hide. The Word
  report shows a crop of each slide with its tree text. The Dynamic
  Fixture's carousel now has a fourth slide whose words are only drawn,
  and fades between slides over about 0.8 seconds.
- Added the Dynamic Fixture's screens for the planned slide child
  screens of stage 2. The carousel gains Previous slide and Next slide
  buttons beside Pause slides, a See events button on its second slide,
  and a Join now button drawn on its fourth slide, with no node, whose
  drawn area responds to a direct tap with a toast. A second carousel,
  of three offers, is built as a pager: the pages not shown are moved
  off to the side but kept in the tree with their buttons. It moves on
  by itself, cannot be paused, and is stepped with Previous offer and
  Next offer. The README gives the results expected from the recorder
  as built, including a slide count that a backward step can make too
  low, and from stage 2.
- Fixed Explore app taking its starting screen for a new screen when it
  came back to it showing a different slide. A screen is known by its
  window and the shape of its tree, and a control shown on only one
  slide, such as the fixture's See events button, changed that shape.
  After the Session ending dialog's Continue tap, the starting screen
  was therefore named Screen 2, and the recorder asked the tester to
  return the app to the dialog. The areas the quiet
  watch finds moving by themselves are now kept with each screen, and a
  screen that does not match exactly is matched again with the nodes
  inside those areas left out, in the same window. The navigation
  section says when a screen was found this way, as inference. A screen
  reached on different slides before its own quiet watch can still be
  taken for two screens.
- Fixed three slide show faults seen in the Dynamic Fixture's phone run
  at 4e1a4eb. The carousel showed 4 slides but was reported as 3, and
  the pager was reported as 5 when it has 3 pages. After the tap on
  Pause slides, the carousel was reported as not stopped, although its
  label changed to Play slides. So WCAG 2.2.2 was wrongly listed, and
  no restarting tap was sent. The inference is that the area's edge
  tiles took in the buttons beside it, and TalkBack's outline and the
  press ripple on them were taken as slide changes. Picture points on
  or near a visible node beside an item are now left out when its
  slides are compared. While a slide is settled, a change in at most a
  tenth of the area is taken as an outline or ripple, not a new slide.
  Two pictures are now the same slide when at most half the area
  differs, not a tenth. A slide first seen after the cycle closed is
  counted and the report says so. The pause check counts only a
  transition that started more than 0.3 seconds after the tap. A
  reproduction of the run's layout in the unit tests gave "Only one
  slide was taken" and "the tap did not stop it" before the fix, and
  "a slide show of 3 slides", stopped by the control and moving again
  after the second tap, after it.
- Fixed four faults seen in the Dynamic Fixture's phone run at
  aca4aa9. Each was reproduced in the unit tests with the run's layout,
  and each reproduction failed before its fix and passes after it.
  - Slide text: the carousel's words are in the tree, but Android sent
    no change event for them, so every slide was given the words read
    at the end of the watch and reported as having the same text. Each
    slide's words are now taken from the last tree read while it was
    shown. A slide with no such read says its text is unavailable and
    should be checked by hand.
  - A strip 2 px wide at the pager's edge was followed as a slide show
    of one slide and reported as stopped by Pause slides. An item is
    now followed only when at least 4 picture tiles inside its bounds
    can be compared. Otherwise the report says why it was not followed.
  - The dialog's transparent top edge, where the carousel below showed
    through, was reported as a moving region of the dialog. Picture
    changes inside a window behind it and outside every node of the
    dialog are now taken as the screen below showing through, and are
    left out of the dialog's moving items and picture checks. The
    summary says so.
  - Slides were taken from the screen that Continue opened. A tap that
    leaves the screen now pauses the slide show, drops slides taken
    after the tap, and resumes it on return.
  - Swipe and Tab stops on pager pages that Android reported as not
    visible on screen ended the passes early. Such a stop now counts
    as a stop, is listed under "Reached but not shown on screen", and
    the pass goes on. After 6 such stops in a row the pass ends and
    says why.
- Fixed exploration that starts on a dialog. In a Dynamic Fixture
  phone run at 48e0382, Session ending was in front when **Explore
  app** started, so the dialog was taken as home. Its Continue tap
  closed it onto the fixture's screen, and the recorder then asked
  the tester three times to return the app to the dialog, which
  cannot be brought back. Now, when exploration starts on a dialog
  and the dialog closes onto a screen of the app, that screen is taken
  as home. Back is not sent there and the dialog's untested taps are
  not sent. While home is still the dialog, the tester is asked for
  any screen of the app, never for the dialog, and that screen is taken
  as home. The report says the exploration started on a dialog and
  which screen became home. Each case was reproduced in the unit tests,
  and each reproduction failed before the fix and passes after it.
- Fixed exploration sending Back after a dialog that appeared by
  itself had closed. In a Dynamic Fixture phone run at 3a8445f,
  Session ending appeared over the fixture's screen. Its Continue tap
  closed it onto the fixture's screen, which was not matched to
  Screen 1 and became a new node, Screen 3. Back was sent there and
  closed the app. Now, once Android no longer lists the window of a
  dialog that appeared without input, Back is not sent: nothing can
  bring the dialog back, so Back has nothing to return to. Screens
  reached only through that dialog are marked not explored. The report
  says what the dialog closed onto. When that is not the screen it
  appeared over, the report says how the two trees differed: the
  Android window each was read from, the window's kind, type and
  title, an incomplete tree, and the kinds of node only one of them
  has outside the moving areas.
- Fixed the launcher reopen after Back left the app. App exploration
  holds its own phone controls, separate from each screen
  investigation's. In that run they had not yet verified the active
  Android user when Back left the app, so the reopen was refused, and
  the tester was asked instead (inference from the code). Back, Tab and
  reopening now verify the active user themselves. When the launcher
  entry cannot open the app, the report now gives Android's reason;
  before, it was only in the recording markers. Both faults were
  reproduced in the unit tests, and each reproduction failed before
  the fix and passes after it.
- Fixed a modal window's transparent edge being reported as its own
  moving content when Android lists no window behind it. Under a modal
  window Android lists only the windows above it, so the rule that
  takes such an edge as the screen below showing through never
  applied. In the 3a8445f run's recording, Session ending's window was
  39 px larger than its content all round, with the carousel changing
  in that edge. Now a window that, with the windows above it, does not
  cover the display is taken to show what is beneath it wherever it
  has no node, whether or not a window for that is listed.
- Fixed a screen with a pager not being found again on another page.
  The quiet watch can report a pager's visible page text as one item
  and the picture round it as another. Each area was used on its own
  for matching, and neither held the pager, so its pages off the
  screen, which differ from page to page, still made the screen look
  different. Now items whose changed picture tiles touch and that
  changed at the same moments are one moving thing, and the screen is
  matched again with one area holding all of it. The report still
  lists each item. In the 3a8445f run this left the fixture's screen
  unmatched after Session ending closed, so it became Screen 3.
- Fixed swipes and Tab ending on a control that moves while focus is
  on it. Android's focus event names the control where it was, and the
  next tree has it a little further on, so the stop was not verified
  and the swipe pass ended at 2 of 8 in the 3a8445f run, on a pager
  button. Now the stop is the same control when it is the only node
  with the event's window, package, class, resource name and text, and
  the evidence says it was matched that way, not by position. Stops are
  told apart by the same identity, so a control on moving content is
  not counted again as a new stop.
  Each of these three was reproduced as a general case in the unit
  tests. The modal window and moving focus reproductions fail before
  the fix and pass after it; the pager's matching is checked against
  the navigation graph with the separate and the joined areas.
- Fixed tree snapshots keeping content that moved without telling
  Android where it was before. The companion read each snapshot through
  Android's cache of the nodes it had read, which only the app's events
  update, and a view animation sends none. In the ff7d842 run's
  recording, the picture showed the pager's See delivery page from
  about 3.5 s before a tree did, and the trees in between still had See
  discount on the screen. The companion now clears that cache before
  each snapshot, or on Android 12 and earlier refreshes each node as it
  is read. Update the companion app when the recorder offers it.
- Fixed a proposal being matched by its place to a node with other
  words when the tree gives the proposal's words only to a node off the
  screen. The tree and the picture disagree there, as when content moves
  without telling Android or between the picture and the tree read.
  Such a proposal is now ambiguous, with a note saying why, and is not
  credited or tapped as either node. In the ff7d842 run, See delivery
  was matched to See discount, so Tab was credited for the wrong button.
- Fixed swipes and Tab ending on a control whose words change by
  themselves while focus is on it. In the ff7d842 run, the carousel's
  slide changed from slide 1 to slide 2 between TalkBack's focus event
  and the tree read 0.6 s later, so the stop was not verified and the
  swipe pass ended at 5 of 8, before Show notice and See events. Now the
  stop is the same node when it is the only node with the event's
  window, package, class, resource name and place, and the evidence
  says its words changed.
  The second and third were reproduced as general cases in unit tests
  that fail before the fix and pass after it.
- Fixed a focus outline being counted as a new slide. In the c5381e0
  run, the pager was reported with 4 slides when it has 3: TalkBack's
  outline round a page's words ran along two rows of the points sampled
  in each tile, so half of the pager's tiles differed. A tile now counts
  as repainted only when at least 2 of its 16 points changed and they
  span more than one row and more than one column of points, so a line
  1 or 2 pixels thick no longer changes a tile on its own.
- Explore by Touch and the direct tap no longer skip a target on one
  slide or page because another one is shown when they come to it. In
  the c5381e0 run, See events (on one carousel slide) and See discount
  (on one pager page) were skipped as not uniquely reverified. When the
  target is under a followed slide show that is still moving, the
  recorder now waits with no input, for one cycle of the slides it has
  seen or up to 30 seconds, for the slide to be shown again, then tests
  it. The result says how long it waited, or that the slide was not
  shown again. The swipe and Tab passes still reach such a target only
  if its slide is shown at that moment; slides as child screens (stage
  2 of the screen understanding plan) cover them.
  Both were reproduced as general cases in unit tests that fail before
  the fix and pass after it.
- Swipes now go on when moving content takes TalkBack's focus off the
  screen. In the second c5381e0 run, a left swipe reached the pager's
  Offer 3 of 3, the pager then turned its page, and Android reported
  the focused text as not visible. The next swipe moved focus nowhere,
  with no focus event, so the pass ended at 2 of 7. Now, when a swipe
  finds no stop and TalkBack's focus is on an item not shown or on
  none, the recorder uses Explore by Touch to put the focus back on the
  latest stop of that direction still shown, preferring one outside
  content that changes by itself. It checks that the focus landed there
  and goes on swiping in the same direction, past the stops already
  reached. This happens at most twice in a pass. The pass summary says
  what happened, and the touch is not counted as reaching any item.
- A screen investigated again from the start now waits for proposals
  that are on a slide or page not shown. In the same run, Screen 1 was
  matched again after the Session ending dialog while the pager showed
  another page, so See discount had no match in any method. Matching by
  place no longer takes another item of the same kind at the place
  when the earlier item's words are now only on an item off the screen.
  When such proposals remain, the recorder waits, with no input, for up
  to 30 seconds for a tree in which they match again, and starts from
  that tree. The match's summary says how long it waited and whether
  they were shown.
- Fixed a dialog's thin transparent edge stopping input testing. In the
  same run, the Session ending dialog's window was 39 px wider than its
  content on the right, and the pager behind it showed through there.
  The picture tiles covering that strip are centred outside the window,
  so the quiet watch never counted them as the screen beneath, and
  testing stopped with 6% of the window's points changed. Now, for a
  window that does not cover the display or has a window behind it, the
  strips round its content, where it has no node but its root, are left
  out of the picture checks whether or not they changed during the
  watch, and the watch's summary says so.
  All three were reproduced as general cases in unit tests that fail
  before the fix and pass after it.
- Tab now goes on when a slide takes the focused button away. In the
  rerun at 04e99dc, Tab reached Show notice and then See events on
  carousel slide 2. The slide moved on, See events went, and Android
  put input focus back on Show notice, so the pass ended as if the
  traversal had come round again, at 1 of 8. Now, when Tab returns to
  a stop already reached while the stop the key before reached is no
  longer shown, the keys go on from there, at most twice a pass, and
  the pass summary says what happened.
- Fixed a pager being counted with too many slides. In the same run,
  the offer pager, which has 3 pages, was reported with 8, and slides 4
  to 8 all looked like one page. A page that slides in a column of
  tiles at a time changes little from frame to frame, so each frame was
  taken into the slide being shown. Now a frame is taken in only while
  it stays close to the slide as first taken, and each slide's stored
  picture is a copy.
- A button only drawn on one slide, with no Android node, is now
  tested when its slide is shown. In the same run, Join now on carousel
  slide 4 was tapped while another slide was shown, with no response,
  and Explore by Touch skipped it. The model's screenshot is now kept
  with the screen, also for a screen investigated again after an
  interruption. Before Explore by Touch or a tap on such a target
  inside a followed slide show, when the picture there no longer looks
  as the model saw it, the recorder waits, with no input, for its slide
  to be shown again, as for a button in the tree.
- Targets on a slide or page the swipes went by are swiped to again
  once shown. In the same run, See delivery was not reached by swipe
  because its pager page was not shown when the swipes passed. After a
  swipe pass that ran to its end, up to 3 matched targets inside a
  followed slide show or pager that were not reached are checked
  again. The recorder waits for each one's slide or page, puts
  TalkBack's focus on it by Explore by Touch, then swipes left once and
  right once. The target counts as reached only when the right swipe
  brings the focus back to it from the item before it. The touch and
  the left swipe are not counted, and the target's result says how it
  was reached.
  All four were reproduced as general cases in unit tests that fail
  before the fix and pass after it.
- Tab now goes on when a slide takes the focused button away before
  the tree is read. In the rerun at 3fc99ab, Tab 2 moved input focus
  to See events on carousel slide 2, but the slide moved on and the
  button was gone from the tree read after it, so the stop could not
  be verified, the stop before stayed the latest, and Tab 3 coming back
  to Show notice ended the pass at 1 of 7. Now, when a key's only input
  focus event in the app's window names a node the tree read after it
  no longer shows, that node is taken as the latest stop, not counted
  as verified, and the pass summary says so.
- A target on a pager page is now found again when a tree read caught
  its page still sliding in. In the same run, See discount was matched
  in a tree read while its page slid, a little way from where it
  settles. Its identity included its exact place, so it never matched
  again: Explore by Touch and the tap waited for its page and skipped
  it, and the swipe recheck said it was not shown again. Inside an
  area the quiet watch saw changing by itself, a target that is not at
  its matched place is now taken to be the only node with the same
  identity apart from position. It must still cover the point tested,
  and the other point checks are unchanged.
  Both were reproduced as general cases in unit tests that fail before
  the fix and pass after it.
- Testing no longer stops when the picture round a pager's page text
  changes. In the run at 49d9bf5, testing stopped after the first
  input, Explore by Touch on Show notice, because about 7% of the app
  picture changed outside the areas left out. The page text changed
  during the quiet watch, so the watch gave it the picture tiles it
  overlaps, but only the text's own box was left out of the picture
  check, not the page colour round it in those tiles. Now each item
  the watch found is left out with the tiles it changed in, as well
  as its box.
  This was reproduced as a general case in a unit test that fails
  before the fix and passes after it.
- A window of the app that comes without input is now its own node
  whichever scope check sees it first. While a window opens, Android
  can list no app window as active for a moment, or two at once, and
  each of those stopped a different check before the one that looks
  for a new window ran. In the run at e37fbe7 the Session ending
  dialog came during Explore by Touch, the tree listed the app's
  window as inactive and the dialog's window not yet, and testing
  stopped with "No active app window" and asked the tester. Now any
  scope check that stops for a cause inside the app, with no tap,
  return or route in flight, looks for a window of the app that came
  by itself: Android's window event from the app for another window,
  or a window of the app in the tree that was not listed when the
  screen was read. With none yet, it reads the tree again for about
  2 s, with no input. Stops for the evidence feeds, the tester's own
  touch, the video stream and the display stand as they were.
- A dialog that closes onto the Android window the screen below it was
  last read from is now taken as closing onto that screen, even when
  the screen's tree has changed, as a slide show's does. Android's
  window is the evidence; the trees are not compared, and the report
  gives their difference as inference. In the run at ccdc63b the
  dialog closed onto Screen 1 showing another slide, which was taken
  for a new screen, and the tester was asked to return. A dialog that
  closes onto another window is a new screen, as before. A change
  inside the same window just as a dialog closes, such as a fragment
  replacing the screen, is now also taken as the screen below.
- Removed the change of e37fbe7, which kept what the quiet watch saw
  when a window came before its first check. A matrix test with the
  dialog arriving in each phase (the model call, the quiet watch, the
  switch to TalkBack, Explore by Touch, swipes, Tab and direct touch),
  each way Android lists it while it opens, and closing onto the same
  or other content, failed in the same 30 of 42 cases at 3fc99ab,
  49d9bf5, ccdc63b and e37fbe7. Both weaknesses were older than the
  last four changes; the earlier phone runs passed because of when the
  dialog came. e37fbe7 changed no case. With the two rules above all
  42 pass, and e37fbe7's change is not needed.
- The swipe pass now covers the part of a screen that content moving by
  itself kept it from. In the run at d8beb2a a pager turned its page
  each time the left swipes reached its text, so TalkBack's focus went
  off the screen. Putting it back by touch twice chose the app bar's
  title both times, where that run began, and the heading, status
  lines, notice button and carousel above the pager were never swiped
  to. Three general changes:
  - When putting the focus back would only start the swipes again from
    where their run began, or from where an earlier touch put it, they
    end there. Then, and whenever moving content stopped them, the
    recorder puts TalkBack's focus by Explore by Touch on the first
    item of the tree the pass did not reach outside the moving content
    (the last, for the other direction), swipes away from the moving
    content to the end of TalkBack's order, and swipes back toward it
    until it reaches a stop the pass already reached. That touch
    credits nothing. When the right swipes are the ones stopped, the
    left swipes still run, from the starting focus put back by touch.
  - An item counts as inside a moving area only when at least half of
    it is. The page buttons the watched area overlapped by 5 px are
    now used to put the focus back.
  - When the swipes still did not cover the screen, a target they did
    not reach is listed as not tested by swipe, with the reason, not
    as not reached, and the pass summary says so.
  These were reproduced as general cases in unit tests.
- The sweep from the other end no longer goes round the whole screen
  when TalkBack wraps. In the run at 0d34ea0 every matched target was
  reached by swipe, but TalkBack's log showed that a swipe past an end
  it has just reported goes on to the other end. A page that turned
  under the focus had made TalkBack report an end, so the sweep's
  first swipe away from the moving content went from the heading to
  the app bar's title, and on round through the pager. Three general
  changes:
  - A swipe away from the moving content that reaches a stop already
    reached ends that leg. The recorder puts the focus back on the
    item it touched and swipes toward the moving content from there.
    The stop reached that way is not credited to the sweep.
  - The touched item is counted as reached by swipe when a swipe went
    to it. The extra swipe back to it is sent only when none did.
  - When a target from the first visit was off the screen and the
    recorder waited for it to be shown again, it now also waits until
    the target is at the same place in two tree reads in a row. The
    run's read caught See discount still sliding in, 80 px from its
    place, so it had no clear match and was not tested.
  These were reproduced as general cases in unit tests, with a test
  pager that wraps as TalkBack does.
- The swipe and Tab results for a target on a page that moves by
  itself now say what the check saw. In the run at aa515b3 See
  discount was the only target that failed, and both failures were the
  recorder's own:
  - The check by swipe after the pass touched the button, and the
    left swipe moved TalkBack's focus to the page's text. The page
    turned before the tree was read, the text was then reported as not
    visible, and the report said the swipe moved the focus to no other
    item. Each input of the check is now read as soon as its focus
    event arrives. The check starts when the page has stopped moving,
    waits for the page to come round when too little of its time is
    left, and is tried once more when the page moves on during it.
    When it moves on again, or when the page is never shown for as
    long as the check takes, the target is listed as not tested by
    swipe, with the reason, not as not reached.
  - Tab reached the button while its page was not shown. That was
    listed among the items reached but not shown, but the target's
    own row said not reached. A target that swipe or Tab reaches only
    while Android reports it as not visible on screen now has the new
    result "Reached only while not shown", with the key or swipe, the
    focus event and the tree read. It still counts as a failure,
    since a user can reach it there but not see it.
  These were reproduced as general cases in unit tests.
- Three wording changes in the investigation and app exploration
  reports, from the run at e51b415:
  - A target reached by the check by swipe after the pass now has
    the check told first, then the check's swipe right that reached
    it. The line no longer reads as if the pass reached it.
  - A screen with one vision target now reads "The 1 vision target
    was reached ... and its tap produced", not "All 1 vision target
    were reached ... and each tap produced".
  - A stop on a node off the screen gives its bounds as Android
    reported them. When their right edge is left of their left edge,
    or their bottom above their top, the report says they have no
    area, so they mark no place on the screen.
- The navigation fixture has the four cases stage 2 of the
  screen-understanding plan needs. Next screen gains Open overlays
  screen and Open tabs screen:
  - **Overlays** has three panels drawn inside its own window, each
    over a layer that darkens the whole window. Show reachable panel
    is the fault: the screen behind stays in the tree and the keyboard
    order, and taps go through the layer to it. Show modal panel is
    done correctly: the screen behind is hidden from accessibility
    services and the keyboard, the panel has a pane title and takes
    the focus, and a tap outside closes it. Show bottom sheet is a
    sheet along the bottom, done the same way, whose node can be
    dismissed. Count taps shows when a tap reaches the screen behind.
  - **Tabs** has a bar of two tabs that stays in place, each reporting
    a tab class name, its place in a one-row collection and its
    selected state, with content of a different shape on each.
  The README gives the graph expected today, with each panel and tab
  a screen of its own, and what changes with stage 2.
- Screens drawn inside the app's own window, as in-window panels,
  bottom sheets and tabs are, are now found and tested. The run on the
  fixture's Overlays and Tabs screens showed that the recorder checked
  only the window and the app to decide whether a tap had left the
  screen, so these changes were recorded as staying on it. Testing of
  the reachable panel stopped at the picture check, and after the
  Details tab the tester was asked for home. The README's earlier
  expectation that each panel and tab would be a screen of its own was
  wrong for the same reason.
  - After a tap that keeps the same window, the tree's shape is
    compared with the one before, leaving out areas that move by
    themselves and controls that only expand or collapse. Content that
    only grew in place stays on the screen.
  - A panel is found by a new pane title, a new node that can be
    dismissed, a new layer over the screen holding a smaller container,
    or new nodes covering a small part of it. The picture outside the
    panel is measured against the one before to say whether it was
    evenly darkened. Class names such as dialog are declarations only.
  - A panel is an overlay, "Overlay N", under the screen it opened
    over. Its targets outside the panel are not tapped. Every pass
    runs, and a swipe, Explore by Touch or Tab stop on the screen
    behind is reported as "Reached behind the panel"; a darkened
    background that was reached is listed for review. One tap is then
    tried outside the panel, and the report says whether it closed it.
  - A tapped item that becomes selected while the one selected before
    it, in the same parent, stops being selected makes a tab beside
    the screen it came from. The walk goes back by tapping the tab
    selected before, because Back would leave the screen the tabs are
    on.
  - The report's navigation section has a "Screen hierarchy" list:
    each screen's path from home, with panels, tabs, children
    confirmed by Back, item screens of a list and dialogs, marked as
    inference.
- Exploration and screen investigation have no limits on content or
  time. The run on the fixture's Overlays screen ended after 12
  investigations, which counted return visits, so the tabs and the
  bottom sheet were never investigated. Screens such as a cart, search
  results or a catalogue may need many visits and many inputs, so no
  count can be right for every app.
  - Removed: the 12 investigations, 6 return visits per screen and 60
    minutes of an exploration; the 3 minutes of an investigation and
    its slide show waits; the 44 Explore by Touch points, 40 Tabs, 24
    swipes, 3 extra sweeps and 36 taps of the passes; and the 500
    report lines.
  - Kept, because they end a run that is making no progress rather
    than one with a lot of content: 6 hidden stops in a row, 2 focus
    recoveries, 2 failed routes, 3 tester requests for one return and
    the one restart of an interrupted screen.
  - A screen's return visits end when a visit sends none of the taps
    left for it; the screen is then finished with a note that those
    taps were not tried. The Tab pass also ends when input focus goes
    back to an item not shown on screen with no new stop since.
- **Stop exploration** now ends the run with a report of what was
  tested. Its run status says the exploration was stopped manually, and
  the screen being tested is noted "testing was stopped manually"; the
  status says so even when the stop came during a request to the
  tester. Closing the window still discards the run.
- Fixed three findings from the run on the fixture's Overlays screen.
  - The modal panel was matched to the reachable panel's overlay,
    because their layouts are the same. With the modal open Android
    reports every node of the screen behind as not important for
    accessibility. A screen's shape now marks such nodes, so the two
    are different screens.
  - The reachable panel's background was not called darkened: 79.3% of
    points were darker against the 80% needed. The points not darker
    were under the status bar and navigation bar, which are windows
    above the app's and are not darkened by a layer in it. Points under
    windows above the app's are now left out of the measurement; with
    them left out, 91.7% were darker.
  - The panel's Close panel tap was listed for review as opening
    another screen. Android sent no click event for it; the trees show
    the panel gone and focus back on the button that opened it. When
    none of the panel's items are in the tree after a tap, the result
    is "Closed its panel", which is not listed for review. That Android
    sends the click after the control's action, so a control its tap
    removes sends none, is stated as inference.
- The two caps on the model's read of a live screen are now project
  settings: the target cap, the most targets the model is asked for
  (default 40), and the answer cap, the longest answer used in
  characters (default 12,000). They are set in Project settings, beside
  the project's models, and are used by Investigate this screen and
  Explore app. Migration 0049 adds them to every project with the
  defaults, the values used before. An answer listing more targets than
  the cap, or longer than the answer cap, is not used. When the model
  returns exactly the target cap, the status says so and that the
  screen may have more targets than were tested; when the answer is
  stopped at the answer cap, the status names that cap. With no project,
  the defaults are used.
- The run on the navigation fixture after the caps became settings
  showed three faults in Explore app, now fixed:
  - The Tab pass on the modal panel and the bottom sheet stopped at
    Tab 2 with "Android reported a window change". Android sends any
    state change of a view with a pane title, such as the panel's card
    losing input focus, as a window state change from that view. Such
    an event from the screen's own window, which does not say a pane
    opened, closed or was renamed, and whose source is a pane of the
    starting and current trees by class, bounds and pane title, is no
    longer taken as a window change.
  - Explore by Touch skipped every point on those panels, so the swipe
    pass had no starting focus. The darkening layer under each panel is
    unnamed and covers the window, so it looked the same as the
    window's own containers and could not be matched again. A node that
    looks the same as another is now matched by its place in the tree:
    the class and position among its siblings of it and each ancestor.
  - Back on a screen that asks before leaving opened a dialog that was
    then never investigated, and the tester was asked to return the
    app. A Back on an app screen other than home that opens a screen or
    dialog other than the one expected is now a way to reach it, so
    routes take the same Back again. When the phone lands on an app
    screen or dialog not yet investigated that has a route from home,
    it is investigated there before the tester is asked. A return where
    Back has gone somewhere else taps a control known to reach the
    screen below, when there is one, instead of asking the tester.
- The next run walked the whole fixture without asking the tester and
  showed two faults, now fixed:
  - Date and time on the first screen was skipped as covered by
    motion. The screen had slid back into place after Settings, and
    the phone then only sent its still picture again. Motion is now
    judged up to the latest time the phone showed the picture, so
    movement that ended in a still picture is not taken for ongoing
    motion, and pictures from before a confirmed return to the screen
    are not used for it.
  - Close panel on the reachable and modal panels was not credited as
    closing its panel. Text of the screen behind, whose middle lies
    under the panel, stayed after the panel closed and was taken for
    one of the panel's items. When the tree holds a node with the
    panel's bounds, the panel's items are now the nodes below it.
- The run after that credited every panel's Close control and Date and
  time, and showed two faults with panels, now fixed:
  - The tap outside the bottom sheet landed on the app bar, which is
    drawn above the darkening layer, so the sheet stayed open. The
    point for that tap is no longer on anything drawn above the
    branch of the tree that holds the panel.
  - A vision target on the darkening layer, such as a dimmed
    background that closes the sheet, was listed as on the screen
    behind, where its taps were tested, and not tapped. A target whose
    node holds the panel in the tree is now the panel's own and is
    tapped.
- The run after that held both panel fixes and listed a button on the
  screen after the first as reached by swipe only while not shown on
  screen. Its focus event had the button on screen, but the one tree
  read after it reported every node of the window but its root as not
  visible, placed below the screen. Such a read contradicts the focus
  event, so the stop is now the event's, shown, at the event's place,
  and is not listed as reached while not shown.
- Picture changes from TalkBack's speech output shown on screen are no
  longer reported as repeated visual motion such as video. The box,
  drawn over the bottom of the screen with no window or event of its
  own, changes within about 0.3 s after each line TalkBack begins to
  speak. Motion whose every change came within 0.6 s after TalkBack
  began speaking is reported apart, as in step with TalkBack's speech,
  and is still left out of the screen-change check. Other motion keeps
  the motion notice.
- Picture changes in response to the recorder's own input are no
  longer reported as repeated visual motion such as video. The next
  run still had the motion notice on 10 of 13 screens: the speech
  output box mostly sits over the navigation bar, which the check
  already leaves out, so it was a small part of the notices, not most
  of them. The rest were press feedback, list and tab selection
  highlights, a darkening layer fading as its panel closed, and
  screens changing after a tap. The recorder now notes the phone time
  of each input it sends: taps, Explore by Touch points, swipes, Tab,
  TalkBack mode changes, returns and reopening the app. Motion whose
  every change came within 1 s after one, and which never kept
  changing for longer than 1 s without a pause, is reported apart, as
  a response to the recorder's input, and is still left out of the
  screen-change check. Video or an animation that runs by itself keeps
  changing through input and keeps the motion notice. Motion in step
  with TalkBack's speech is still reported as such first.
- Explore app now investigates every slide of a slide show as a
  child screen of the screen it is shown on, named "Screen 1, slide
  show 1, slide 2" and so on. Slides are not counted as screens.
  After the screen itself, the recorder stops the show with its pause
  control when it has one, shows each slide and investigates only the
  model's targets inside the show's area; the rest belong to the
  screen. A slide is shown with a control the screen's own tap was
  seen to step the slides with, or by waiting for it to come round,
  and told by its picture. A screen a slide's button opens is that
  slide's child, and the route back to it shows the slide first. The
  show is started again at the end and checked to move. The report
  gives each slide its own section under its screen, with its picture,
  and lists the slides in the hierarchy. Stepping back to a slide
  already seen, as Previous does, no longer ends the slide count
  early. Swiping across slides is not tried, as the recorder has no
  swipe input.
- Six fixes from a run on the Dynamic Fixture, each a general rule.
  A slide show's pause and step taps now count only when Android's
  click is on that control: a click on another control, as when the
  tree changed between finding the control and tapping it, is
  reported and the tap is not taken as a pause or step. A direct tap
  answered only by the app's toast is now "App message only", kept
  for review, and no longer "No response". A slide no longer runs its
  own quiet watch or pause check: it inherits its screen's, and the
  report says what changes by itself once, on the screen. When
  TalkBack has no single focus before the swipe pass, as after moving
  content took the focused node away, the recorder now puts it on up
  to 3 targets by Explore by Touch, still ones first, before giving
  the swipes up. Tab now retries a slide's target it did not reach,
  by tabbing to the stop before it, waiting for its slide to show and
  sending one more Tab; only focus landing on the target counts. A
  tap after which the screen under test is found again by its
  signature, as when a show moved on during the tap, is no longer
  counted as opening another screen.
- Two fixes from the next Dynamic Fixture run, each a general rule.
  A tap on a screen with a pager that keeps its hidden pages in the
  tree was taken as leaving the screen, as Show notice and Join now
  were, when the pager turned during the tap. The quiet watch had
  found the pager's page text and the picture round its button as two
  moving areas, and the shape was compared with only the nodes inside
  them left out. The hidden pages, which Android reports as not
  visible and gives bounds of no width at the pager's edges, lay
  outside both, and which one sat at which edge changed as the pager
  turned. Of the run's 943 trees of that window, 213 matched the
  starting shape that way. Now a container is left out whole, with
  everything below it, when it holds a node inside a moving area and
  a node Android reports as not visible, and nothing below it that
  Android reports as visible is outside the areas. All 943 trees then
  match, and a visible item outside the moving areas, even inside the
  pager, is still a change. This applies to every comparison with
  moving areas left out: the in-window change check after a tap, the
  check that the starting screen is back, and matching a known screen
  in the navigation graph. The navigation graph test that a pager's
  separate text and picture areas do not find the screen on another
  page now asserts that they do.
  After a tap taken as leaving the screen whose return was not
  confirmed, watching stays paused to the end, and the report said
  the carousel "stopped changing after the direct tap" when it went on
  changing every 4 s. Now time when the screen was away from the front
  is not counted as quiet, and when watching did not start again
  before testing ended, the report says the content's changes were
  not watched after that tap, so whether it stopped is unknown.
- Seven fixes from the next Dynamic Fixture run, each a general rule.
  A pause control whose words changed when it was tapped was not
  taken as the show's control when Android reported the click with its
  new words, or on a view whose bounds hold the control. Now the
  click's source counts when its bounds, clipped to the window, hold
  the control and the class matches where both are known, or when its
  words match. When Android ties the click to another view but the
  picture shows the show held still, the show is taken as paused and
  is started again once its slides are done. The control is found
  again by the innermost node of its class and view id whose bounds
  hold it, not only by bounds equal to the model's box.
  A step control was credited with a move the show made by its own
  timing. The recorder now records each start of motion in a show's
  area after a still spell of at least 0.3 s, even when two starts
  come close together, and learns the show's own rhythm from the gaps
  between starts with no input of the recorder's near them. A change
  after a tap counts as the tap's only when it came soon after the
  tap and sooner after the show's last move than its rhythm allows.
  When showing a slide, a change due by the show's own timing is
  neither credited to the tap nor counted against the control.
  After the show was started again, the report said it moved again
  when a later tap stepped it. Now it says so by the show's own first
  move, and leaves out a change that followed a later input sooner
  than the show's timing allows.
  A pager's turn sent one content change as it started and none when
  it ended, so the companion's tree kept the page before. The model's
  screenshot of a slide was then matched to the old page's tree, and
  touches inside the area hit the old page's buttons. Now, before a
  slide is investigated and before input on a target inside an area
  that moves by itself, the recorder asks the companion to read every
  window again and uses the read only when it started after the
  picture and the area stayed still until a picture after it. When no
  such read comes, the slide is not investigated and the report says
  why, and an input that goes ahead says its tree may be older than
  the picture.
- Four fixes from the run after that, each a general rule.
  When the swipe pass had no starting TalkBack focus and every target
  was on a slide or page that had moved on, the pass was given up with
  no reason. Now the recorder waits with no input for the first such
  target's slide or page, touches the target to put the focus on it
  and swipes from there. When the slide or page is not shown again,
  the report says so and how long it waited.
  A slide's quiet watch, taken from its parent screen's, counted the
  show as still since the parent's last look, which could be well
  before the slide's investigation started, as while the model looked
  at the slide. A show that had only moved on was then taken as
  stopped, and its target was not waited for. Each moving item's quiet
  is now counted from the slide's start, except for a show the
  recorder's tap holds still. Its last change is still the one seen,
  so the slide tracker's settle time does not grow. While waiting for a slide or page,
  content seen still for as long as a stopped show is is no longer
  waited for.
  Inside an area that moves by itself, Explore by Touch's result is
  now read as soon as a tree shows it, not after the usual settle
  time, so a slide that starts to move soon after the touch does not
  carry the focused item off the point before it is read.
  The Tab check after the pass sent a fixed number of keys, counted
  from the order the pass found, to reach the stop before a target.
  Content that changes by itself can add a stop to that order, and
  move input focus with no key. The check now sends one key at a time
  and reads focus after each, goes on past stops the pass had not
  found and from wherever focus lands, sends at most two full rounds
  of the order, and says how many keys reached stops the pass had not
  found.
- On a panel, targets on the screen behind it are listed under
  "Reached behind the panel" with what each pass did while the panel
  was open, and are no longer counted as needing review. A stop behind
  the panel names the item's class once, not twice.
- Fixed a dialog button's tap being reported as no Android click when
  the click closed the dialog. Android sent the click event after the
  dialog's window had gone, so the event had no source node. A click
  with no source is now tied to a node when its window, class and text
  match exactly one visible node of the starting screen and that node
  covers the tapped point. The report says the match is by those fields,
  not by the node itself. A click seen but not tied to the target keeps
  its evidence when the tap then leaves the screen. The same match now
  also covers a click whose source Android read while its screen was
  sliding away, so the source's bounds no longer covered the point. The
  source must then have the node's window, class, text, description and
  view ID, and the report says its bounds had moved.
- The Tab pass now counts a list item that a Tab key selects. Android's
  lists keep input focus themselves and move their selection with Tab,
  so the items never get input focus, and the pass stopped after two
  keys with no new stop. An item is credited only when the list has input
  focus, Android reports that one item inside it was selected after the
  key, and the item is one visible node of the tree. The report says
  "selected in the list that had input focus", not input focus. The
  companion reads a new tree for focus events, not selection events, so
  the tree after a key can come before the selection event; the item
  then still counts if that tree already shows it selected.
- Fixed the TalkBack swipe pass never reaching the control it started
  on when that control was the last stop, as when Explore by Touch
  had left TalkBack focus on a dialog's OK. The pass swipes right until
  no new stop, then left; from the last stop the right swipes cannot
  move, and the left swipes go away from it. If the left swipes end
  without having reached the starting focus, the pass now swipes right
  again until it does, or until a swipe gives no new stop, within the
  same swipe limit.
- When Back on a screen closes the app, as Back does on the first
  screen of an app's task, exploration opens the app again once from its
  launcher entry, as from its icon, and records where it opened. It
  continues if that is home and otherwise asks the tester. The app is
  never force-stopped and its task is never cleared.
- The request to return to home now names home by its title and number
  as the screen exploration started on, says where the phone is now,
  and says that the app may be opened from its icon if it has closed,
  without force-stopping it or clearing its data. A repeated request
  says where the phone was when **Continue** was selected, and the stop
  after 3 requests says the same. Explore app's description says to
  start on the app's first screen to explore all of it, and the window
  names the screen taken as home.
- The exploration report's summary now says how many vision targets on
  each screen need manual review without repeating the per-screen
  pointer, the App navigation section says when the tester was asked for
  home and that a screen reached with Back counts for each method that
  reached the screen Back was sent from, a screen first reached with Back
  says so, and a Back that lands on another screen or dialog says that
  rather than describing a launcher reopen. Markers say "1 step".
- The navigation fixture's Next screen now leads on: Open list opens a
  list whose three items open one item screen, Show dialog shows a
  dialog, Open caught Back screen opens a screen whose Back asks Leave
  this screen?, and each item screen has Open next screen again, a cycle.
  Its first screen is unchanged. The README gives the graph exploration
  should find.
- Fixed the report reading as if every return was confirmed when the last
  one was not. The direct-touch line now counts the tap whose return
  failed, says after how many taps the starting screen was confirmed, and
  says testing stopped; that target's touch details say the starting
  screen was not confirmed after the tap.
- Added a separate navigation fixture app, built with
  `scripts/Build-CompanionApp.ps1 -App navigation-fixture`. Its still
  screen has a button that opens Android Settings in its own task, a
  raw-touch view that opens Android's date and time settings with no
  Android click, a Count taps button that stays on the screen, and an
  Open next screen button that opens a second screen of the app in its own
  task. The README gives the expected row for each control: the run should
  return to the fixture twice and continue, report Opened another screen
  or app for the raw-touch view, and stop after Open next screen. See
  `android/navigation-fixture/README.md`.
- Fixed screen investigation stopping when keyboard Tab reached a
  transparent clickable layer. Android shades such a view grey across its
  whole area, which the screen-change check counted as an app change. A
  node with input focus that covers at most half the app window is now
  left out of that check whole; larger focused nodes keep only the focus
  band.
  This fix and the look-alike group above were confirmed on a phone with
  the 260aeef build and the earlier fixture without look-alikes: the run
  finished, Tab reached CARD DETAILS and Continue past the card layer, and
  the group listed only the plus icon (Add item), whose centre tap found
  no Android touch action. With the fixture build with the look-alikes,
  the group listed Add item and all four look-alikes, and nothing else.
- Added a separate motion fixture app, built with
  `scripts/Build-CompanionApp.ps1 -App motion-fixture`. Its fixed native
  screen keeps labelled controls still while a decorative arc spins and
  a muted, looping synthetic video plays by itself in the bottom 35%, with
  a button over the video. It tests that screen investigation continues
  through ongoing motion and does not report the controls as moved. Other
  fixtures and their test inputs are unchanged. See
  `android/motion-fixture/README.md`.
- The existing Android recording opt-in now saves bounded DEX call sites
  alongside APK declarations and symbols. **Checks > App details**
  distinguishes method-level code evidence from observed visits. Where
  resolvable, it shows native sizing, typeface and label arguments,
  semantics flags, countdown arguments and exact packaged WebView targets.
  Supported Dart AOT export layouts are shown as bundled evidence, not
  decoded widgets. The temporary APKs are still deleted. No model,
  automatic check or companion update is required.

### Links in an item's text

- The companion app, now protocol 8, records the links in each item's
  text: where each is in the text, its kind, a web link's address, and,
  in the tree, its box on the screen for each line, asked of the app.
  Each says whether its place was found, and if not, why. The recorder
  keeps them and checks them; it accepts only a companion app of
  protocol 8, so the companion app is to be installed again. See
  `docs/architecture/android-checks.md`, step 29.
- Each item the checks read has its links: their words, kind, address,
  whether their places were found, and their boxes on the screen. An
  item from a recording made before protocol 8 says its links were not
  recorded, rather than that it has none.

### Use of colour

- Two new checks of WCAG 1.4.1, measured on the phone's screenshot with
  no model, so each finding is an error (owner, 2026-11-19): "Link told
  apart only by colour", a link in an item's text of another colour
  with no underline, no bold, under 3:1 against the text around it and
  no background 3:1 from the text's; and "Selected state shown only by
  colour", an item marked selected that differs from the items beside
  it only in colour, with no underline or bar they lack and no bold.
  Bold is strokes 1.3 times as wide, chosen for now. Italics and marks
  such as dots or ticks are not detected. A link or item under the
  focus outline or another window, or shown only on a video frame, is
  not measured. They are in the Checks tab, the summary and the report,
  with guidance. See `docs/architecture/android-checks.md`, step 29.

### Non-text contrast of a selected state

- The non-text contrast check (WCAG 1.4.11) no longer gives an error on
  an item the tree marks selected or checked when its fill is the same
  as the others' in its row: with one colour there is nothing to
  compare, and how the item is told apart is for the use of colour
  check (owner, 2026-11-19). Such an item is judged as any control is.
  See `docs/architecture/android-checks.md`, step 29.

### Charts that rely on colour

- The fixture app has twelve new screens for a chart that relies on
  colour (WCAG 1.4.1), each one kind of chart with one that fails and
  one near miss: grouped bars, bars of close lightness, outlined bars,
  lines, lines with a legend in the lines' colours, a pie, stacked
  bars, bars highlighted by colour, a scatter plot, a heat map, a chart
  in an image, and SVG charts on a web page. Their first recording was
  measured with no model before rules were proposed.
- A new check of WCAG 1.4.1, "Chart that relies on colour", built as a
  model check (owner, 2026-11-20), as only a model can tell whether an
  item is a chart, what its colours stand for and whether that can be
  told without colour. Each item with no text of its own, nothing inside
  it and 48 dp each way, whose box on the phone's screenshot holds two
  or more fills of 1% or more, not all grey, is measured with no model:
  its fills, their pieces and how much of their boxes they fill, and the
  ratios between them. The project's model for vision-based checks is
  then asked once for each screen, with the whole screen, the item with
  the screen above and below it, its description and the text near it,
  and agreed answers that it relies on colour alone are confirmed by
  the model for complex questions where there is one. Each finding is a
  warning for a person to verify. It is in the Checks tab, the summary
  and the report, with guidance; the chart screens' expectations are
  now by model. See `docs/architecture/android-checks.md`, step 32.
- Seen on the chart screens' recording (owner, 2026-11-20): on the
  WebView chart screen, the chart told apart only by hue was warned and
  the one with a striped series was not. The other chart screens are
  not yet confirmed.

### Sensory instructions

- The fixture app has a new screen, "Shopping list", for instructions
  that rely on sensory characteristics (WCAG 1.3.3): one instruction
  each that names a button only by its place, its shape or its colour,
  and one each that names a button by its text as well. Its first
  recording is to be measured, with no model, before the check's rules
  are proposed. See `docs/architecture/android-checks.md`, step 31.
- Three new checks of WCAG 1.3.3 on the instructions in an item's text,
  from the words alone, with no model, each an error:
  - "Instruction relies on place (WCAG 1.3.3)";
  - "Instruction relies on shape (WCAG 1.3.3)";
  - "Instruction relies on colour (WCAG 1.3.3, 1.4.1)".

  An instruction is a verb such as "tap" or "press" and the words after
  it; it is a finding when they hold a word from a fixed English list
  of places, shapes or colours and none of the window's controls'
  names. Size, sound and orientation are not looked for. The Summary
  has a section for them, and the Shopping list screen's expectations
  are now these checks. See `docs/architecture/android-checks.md`,
  step 31.

### Link purpose

- Five new checks of WCAG 2.4.4 and 2.4.9 on the links in an item's
  text, from the words alone, with no model:
  - "Link with no words (WCAG 2.4.4)", an error;
  - "Non-specific link with no context (WCAG 2.4.4)", a phrase such as
    "read more" that is all of its item's text, an error;
  - "Link text not specific on its own (WCAG 2.4.9, AAA)", such a
    phrase in a sentence;
  - "Same link text for different addresses (WCAG 2.4.9, AAA)", as a
    screen reader's list of links gives the same words for both, a
    check of its own (owner, 2026-11-19);
  - "Same link text and context for different addresses (WCAG 2.4.4)",
    an error.
- The two 2.4.9 checks are errors at AAA and, at AA, warnings that
  2.4.9 would fail, referring to WCAG 5.2.4 (owner, 2026-11-19). The
  phrase list is English. Each finding says a person can set it aside if
  the purpose would be ambiguous to users in general. They are in the
  Checks tab, the summary and the report, with guidance. See
  `docs/architecture/android-checks.md`, step 30.
- The fixture app has a new screen, "Kitchen help", with faults and
  near misses for these checks.

### Fixture app

- A plan for testing the Android checks with screens of known faults
  and near misses, `docs/architecture/android-fixtures.md`, with the
  owner's decisions: the expected answers in the app's source, a
  scripted tour of the screens, rule tests on compact fixtures in the
  repository, a model evaluation run only on request, and the checks
  not yet built first once the framework is proven.
- The first fixture app, `android/fixtures/`, Views and WebView, with
  five screens for checks already built: touch targets, text contrast,
  control names, headings not shown as headings, and a WebView page.
  Every word on them is made up.
- `scripts/Build-FixtureApp.ps1` builds it with the companion app's
  pinned tools; `scripts/Build-CompanionApp.ps1` takes `-App fixtures`
  for this, and builds the companion app as before by default.
- `scripts/Run-FixtureTour.ps1` installs the app with the recorder's own
  adb and opens each screen in turn while the recorder records.
- `android/fixtures/expected.json` lists what each check should find on
  each element, and a test keeps it in step with the app and the
  recorder's check names.
- The extractor, `tests/FixtureExtract`, run on the PC by
  `scripts/Extract-FixtureRecording.ps1`, trims a recording of the tour
  to the fixture app's visits, with no sound, video, notification
  events or TalkBack log lines, runs the rules on it with Windows OCR and no model, and keeps
  the pictures they read, OCR's readings and the findings. It lists
  every text kept that is not the fixture app's, to read before
  committing.
- The extractor replaces the phone's serial number with a stand-in, and
  any phone setting naming another app with a "left out" marker, as the
  repository is public; it lists every serial and setting kept, and a
  rule test fails on any fixture that still holds them.
- The extractor's list of text to read before committing now reads an
  item's hint, tooltip, supplementary description, action labels, row
  and column titles and link addresses; it had looked for the hint and
  tooltip by names the companion app does not write, and left out the
  others.
- The first fixture recording, `tests/fixtures/android/tour/`, from the
  owner's fifth recording of the tour: the rule tests now run on it in
  every build, and it gives every expected answer.
- Rule tests run the rules on each extracted recording under
  `tests/fixtures/android/`, with OCR's kept readings, and compare the
  findings with those made on the PC and with `expected.json`. They are
  skipped until a recording is committed.
- Each model check can now be marked not asked without a model run, and
  `AndroidModelChecks.Unasked` marks them all, as the rule tests do.
- The tour now checks that TalkBack is on, starts in the fixture app's
  index, and puts the status bar in demo mode while it runs, so the
  recording holds none of the phone's notifications or its home screen.
- The WebView screen reads its page from the app's assets and gives it
  to WebView itself, as WebView did not load it from
  `file:///android_asset/` on the owner's phone.
- `scripts/Build-CompanionApp.ps1` gives forward slashes to any name in
  the app with a backslash, and stops if one is left: the fixture app
  built on Windows held `assets/web\basics.html`, which Android does
  not find, so its WebView screen had no page.
- The text and non-text contrast checks do not measure text or a
  control that the focus outline a screen reader draws round the item
  with accessibility focus, or another window, such as the
  accessibility button, covers. Each is a check not run, saying why,
  and is not counted as measured.
- The rule tests fail on any error or warning on the fixture app that
  `expected.json` does not list, and only report information notes.
  `expected.json` has an `app` list for app-level findings, with the
  fixture app's `no-live-region` warning.
- The fixture app's Delivery, Points and WebView screens have a line
  not tested after the heading and a gap before the tested lines, so
  TalkBack's focus outline and the accessibility button cover none of
  them.
- The fixture app's WebView is held in a frame that keeps it clear of
  the system bars, as the WebView given that padding itself drew its
  page under the app bar.
- The fixture app's index is in `expected.json` as the `start` screen,
  with the app bar title's `text-shown-as-heading` warning expected and
  the index's "Screens" heading as its near miss.
- `scripts/Run-FixtureTour.ps1` lists other apps' notifications on the
  phone before Record and asks for them to be cleared, as demo mode did
  not hide their icons.
- The fixture extractor keeps only the fixture app's entry in the
  record of the apps seen in the recording.
- The fixture extractor copies the video frames the rules read in place
  of a screenshot, so the fixture gives the full recording's answers.
- `scripts/Run-FixtureTour.ps1` opens the index again after Record and
  holds it, and puts the accessibility button in the navigation bar for
  the tour, putting it back afterwards.
- The fixture app's first screen for checks not yet built, "Recipes"
  (`colour-only`), opened by the tour: a row of tabs whose selected tab
  differs only in hue, and a row whose selected tab is also bold and
  underlined, for a selected state shown only by colour; a paragraph
  whose link is shown only by colour, and one whose link is also
  underlined, for links shown only by colour (WCAG 1.4.1). Its first
  recording is to be measured, with no model, before rules are proposed.

### Control names

- A new check, "Control name that does not say what the control does
  (WCAG 1.1.1, 2.4.6)", for each named control a screen reader stops
  on, once a visit. WCAG 1.1.1 applies where the control shows no text,
  and 2.4.6 where it does; each finding says which.
- A name that is a generic word, a resource name, a numbered name or
  the control's class name is a warning with no model.
- Every other name is asked once for each screen of the project's model
  for vision-based checks, with the whole screen and a close-up, the
  name, class and state, the text OCR read inside the control and what
  a screen reader says on the screen. The answer is given to every
  visit with the name.
- Where the answers agree that the name does not say what the control
  does, the project's model for complex questions is asked to confirm,
  and its answers decide. Agreed does-not-describe is a warning for a
  person to verify, medium impact (an assumption); cannot tell, or two
  answers, a warning to check manually; agreed describes, no finding.
- The check is in the Android report, the project report, the model
  checks, the Checks tab and its Summary tab, and the toasts' count of
  questions not judged. The model's answers were not measured before
  building.

### Headings not shown as headings

- A new check, "Marked as a heading but not shown as one" (WCAG 1.3.1,
  failure F43), for each item marked as a heading, or text inside one,
  that OCR placed on the screen's picture, once a visit. It is its own
  issue, apart from text shown as a heading but not marked.
- A heading is left out, and counted, where OCR's text differs from the
  app's, another line covers at least half of it, or another line in
  the same row sits within half its height, as OCR's line goes on past
  it. A heading OCR never placed is counted, not judged.
- Every other heading is asked of the project's model for vision-based
  checks, with the pictures and answers of the check of text shown as a
  heading, the question saying the text is marked as a heading. Where
  the answers agree that it is not a heading, the project's model for
  complex questions is asked to confirm, and its answers decide.
- Agreed not a heading is a warning for a person to verify, medium
  impact (an assumption, as for text shown as a heading); cannot tell,
  or two answers, a warning to check manually; agreed a heading, no
  finding. With no model, nothing is judged.
- The check is in the Android report, the project report, the model
  checks, the Checks tab and its Summary tab, and the toasts' count of
  questions not judged.

### Toasts for the model checks

- "Ask the project's model" in the Checks window is followed by toasts
  at the foot of the window: when the model checks are queued and
  waiting, when they start, and when they are complete, failed or
  cancelled. "Complete" is shown once the answers are in the findings,
  and says how many questions are still not judged.
- A toast stays until Close is pressed or the next replaces it, does not
  cover the tabs or take focus, and is spoken by screen readers. The
  Analysis window's line for the model checks is no longer spoken as
  well.

### The Checks window's Summary tab

- The Checks window has two tabs, Findings and Summary. The paragraph of
  counts above the list is gone: the Findings tab keeps the list and a
  short line about the playhead, and the Summary tab gives each check's
  results and counts in sections with headings, one count to a line.
- The Summary tab starts with the findings by check, then the audit
  level and the project's models for checks, one to a line.

### Inspection windows opened by buttons

- The tabs under the timeline are replaced by toggle buttons, one for
  each of Browser navigation correlation, Reading position steps, NVDA
  had to announce, Accessibility tree, Checks and Analysis. A button
  opens its panel in a window of its own, and closes it when pressed
  again; closing the window from the window releases the button.
- A pressed button shows a check mark and a bar under its name, as well
  as its colour and bold text, so its state is not shown by colour
  alone.
- The buttons wrap when the region is narrow. A window first opens over
  the player and keeps its place and size for the session.
- Dragging a tab out, and the tab strip, are removed.

### Web images in the images-of-text check

- The images-of-text check now looks at web images, the images on a web
  page shown in an app, as it does at ImageViews, for 1.4.5 and, at
  AAA, 1.4.9.
- A web image's alt text is read from its text as well as its
  description, and the finding says whether its alt text holds the
  words OCR read.
- The model is told the image is on a web page, and can answer that it
  had not loaded, with the browser's stand-in drawn in its place; two
  such answers make the finding not run. An ImageView's question is
  unchanged, so its kept answers still hold.
- A finding on a web image, or on an image inside a WebView, gives the
  remediation for web content in place of Android's, with WCAG
  techniques C22 and H37 as its sources. The guidance file is version
  4.

### Text not in the tree

- A new check, "Text on screen not in the accessibility tree" (WCAG
  1.1.1, 4.1.2), for lines OCR read on the screen's picture that no
  item's text holds, each once a visit.
- A picture is out of step with the tree, and not judged, where the
  tree has at least 3 text items and OCR found fewer than half of them
  where the tree places them, so an app that draws most of its text is
  still checked. A line an item in another snapshot of the same visit
  holds is set aside, as the tree was not yet complete.
- TalkBack's caption, lines inside images (left to the image of text
  check), lines of fewer than 3 letters or digits, lines a visible item
  elsewhere holds, and a small item's own text misread (left to the
  label in name check) are counted, not asked.
- The rest are asked of the project's model for vision-based checks,
  with the screen, a close-up, the item the line is drawn in, whether
  an item not shown holds it, and what a screen reader says on the
  screen. Drawn text is a warning for a person to verify, high impact;
  cannot tell, or two answers, a warning to check manually; covered and
  not text are counted. With no model, no finding is made.
- Answers are kept against the line's pixels and texts, and asked again
  of the model for complex questions where the first do not settle them.

### Headings and sections

- A new check, "Heading does not describe its section" (WCAG 2.4.6),
  for headings marked as headings and for text shown as a heading that
  the project's model judged one. Both this and "Text shown as a
  heading, not marked as one" are made where both apply.
- A heading that is the screen's title is left to the screen title
  check, and one with nothing under it is counted, not judged.
- A section is what follows its heading up to the next heading, within
  the heading's scrolling area: what a screen reader says on screen,
  the items the tree holds that are not on screen, and the text OCR
  read, each marked with where it came from. A finding says where a
  section was judged partly from the tree only, and the question says
  where a section may continue below the screen.
- Asked of the project's model for text-based checks, or of its model
  for vision-based checks with the screen's picture where images cover
  at least half of the section. Does not describe is a warning for a
  person to verify, medium impact; cannot tell, or two answers, a
  warning to check manually. With no model, no finding is made.
- Answers are kept against the heading, the section's texts and any
  picture, and asked again of the model for complex questions where
  the first do not settle them.

### Decorative images

- A new check, "Decorative image announced by a screen reader" (WCAG
  1.1.1), from the images with a description of their own that a
  screen reader says.
- An image that is a control, or whose description is all that the
  item holding it says, names that control or item, so is not asked
  about.
- Any other is asked of the project's model for vision-based checks,
  with the whole screen, a close-up and what a screen reader says on
  the screen, the image's own description marked as the image's,
  whether it is informative or decorative.
- Decorative is a warning for a person to verify, low impact; cannot
  tell, or two answers, a warning to check manually. With no model, no
  finding is made, and the counts say how many were not judged.
- Answers are kept against the image's pixels, its description and
  what a screen reader says, and asked again of the model for complex
  questions where the first do not settle them.

### Screen titles

- A new check, "Screen title does not describe its screen" (WCAG2ICT
  2.4.2), beside "No screen title" and "Screen title shared with other
  screens"; a screen can have both a shared title and this one.
- Each titled screen is checked once. A title that is exactly a
  heading on the screen, a line of the text OCR read or an item a
  screen reader says passes with no model.
- Any other title is asked of the project's model for text-based
  checks, with what a screen reader says and the OCR text, or of its
  model for vision-based checks with the screen's picture too, where
  images cover at least half the screen. In Chrome, the web page's
  title is judged.
- A title judged not to describe its screen is a warning for a person
  to verify, medium impact; cannot tell, or two answers, a warning to
  check manually. With no model, no finding is made, and the counts
  say how many were not judged.
- Answers are kept against the title, what a screen reader says, the
  OCR text and, where given, the picture, and asked again of the model
  for complex questions where the first do not settle them.

### Icons and descriptions

- Two new checks, "Icon that contradicts its control's name" and
  "Description that does not match its image" (both WCAG 1.1.1), for
  an image with a description or text of its own: a control's icon is
  judged against its name, and another image against its description,
  by the project's model for vision-based checks only.
- A control's image is first asked what kind of image it is; a logo,
  an illustration or another image that is not an icon is not judged
  against its name.
- A contradiction or a mismatch is a warning for a person to verify;
  cannot tell, or two answers, a warning to check manually; an icon
  that fits or a description that matches is no finding, counted.
  With no model, no finding is made, and the counts say how many were
  not judged.
- The answers are kept against the image's pixels, its name or
  description and what a screen reader says on the screen, and asked
  again of the model for complex questions where the first do not
  settle them.

### Images with no text alternative

- A new check, "Image with no text alternative" (WCAG 1.1.1), finds an
  image that is not a control, with no description, text or label,
  that no control with a name holds, so a screen reader says nothing
  for it. An image at least half under or over controls with a name
  is not checked; one under 2 dp on its shorter side, or on a picture
  out of step with the tree, is not asked about.
- Each finding is a warning; where the project chooses a model for
  vision-based checks, it is asked whether the image gives
  information: informative makes the finding an error, decorative
  information, marked as the model's inference.
- The answer is kept against the image's own pixels and the text beside
  it (a new column, `analysis_attempts.input_signature`), so the same
  image is given the first answer again across visits and recordings in
  the project.
- The model is given what a screen reader says on the whole screen,
  with the image's place marked, and judges whether the image gives
  information that this does not; text that can be seen but is not
  said does not count (question version 2). The answer is given again
  only where a screen reader also says the same on the screen.

### Simple and complex questions

- Each kind of check, text-based and vision-based, has a model for its
  simple questions, the one chosen before, and a model for its complex
  questions, "The same model as simple questions" unless another, or no
  model, is chosen in the project's settings.
- A simple question that the first model answers two ways, or cannot
  tell, is asked again of the model for complex questions where that is
  another model, and its answer decides the finding, which says why it
  was asked. A settled question is not asked again.
- The three questions asked now are simple; no complex question is
  built yet. The new choices are kept in two new columns of `projects`.
- The Checks tab's "Ask the project's model" is available only where the
  model for complex questions can be used too, when another is chosen;
  where it cannot, the tab's line of models says why.

### The reason before the answer

- Every check that asks a model one closed question (images of text,
  text shown as a heading, images with no text alternative) now asks
  for the one-sentence reason first and the answer after it, so the
  answer is given after what shows it. Measured on 51 images: asked
  answer first, some answers were contradicted by their own reasons;
  asked reason first, none of the answers read were. Each question's
  template version was raised, so earlier answers are not reused.

### Text shown as a heading

- A new check, "Text shown as a heading, not marked as one" (WCAG
  1.3.1), finds an item's text, confirmed by OCR, that is not marked as
  a heading and whose letters are at least 1.35 times as tall as the
  screen's body text, or that is one short line in capitals. Text in a
  control or a field, and a field's label in capitals, are left out and
  counted.
- Each finding is a warning; where the project chooses a model for
  vision-based checks, it is asked whether the text is shown as a
  heading, and its answer makes the finding an error or information,
  marked as the model's inference.
- The report's guidance is version 3: the new check's text, and the
  bases of the images-of-text checks brought up to their rules.

### Boundaries without a model

- A text field's border, bottom line or background below 3:1 is an
  error under the non-text contrast check (WCAG 1.4.11), whatever text
  it shows; before, a field with text was information.
- Text OCR read inside a control counts as its own only when a word of
  it is in the item's text in the tree; otherwise the finding is a
  warning, as the picture may not show the item.
- A new check, "Text field shown only by a bottom line", is a warning
  related to WCAG 2.2's conformance requirement 5.2.4, as with
  magnification the line can be outside the part of the screen shown.
- No model is used for boundaries, as measured with Claude Haiku 5.5.

### Target-size exceptions without a model

- The WCAG target-size checks (2.5.8, and 2.5.5 at AAA) judge two
  exceptions from the tree: a target on a line of text, beside a text
  item of the same height that is not a target, passes as one in a
  sentence; a target with another of the size and the same name passes
  as an equivalent, inferred from the name. Each is information for a
  person to judge.
- A target inside a larger tappable item (2.5.5), or whose 24 dp circle
  meets only the tappable item it is in (2.5.8), is a warning, as WCAG
  counts them as one target only when they do the same thing. At 2.5.8
  these were passed before.
- A target not run against the edge of a list that scrolls is dropped
  when another snapshot of the same visit shows it whole, as it is
  judged there; the Checks tab says how many.

### Images of text with the project's model

- The images-of-text check (WCAG 1.4.5, and 1.4.9 at AAA) applies four
  rules without a model first: TalkBack's caption is left out, a picture
  out of step with the tree is not judged, lines past the image's edge
  or held by an item beside it are left out, and in an app detected as
  drawn with Flutter an image whose description holds every word is a
  manual check.
- Each image the rules leave is a question for the project's model for
  vision-based checks: the screen with the image outlined and the image
  itself, and one of five fixed answers with a reason, asked twice (once
  for a local model at temperature 0). Agreed exceptions are
  information, agreed "could be text" an error for a person to confirm,
  and anything else a warning to check manually; each says it is the
  model's inference and names the model, cloud or local.
- Answers are kept by their request and reused by any task, so the same
  image is not asked about again. The Android reports ask automatically;
  "Model checks" asks alone and writes `android-model-checks.md`; the
  Checks tab shows the kept answers and has "Ask the project's model".
  Reports with an inferred finding say AI was used, and the kind of
  model. See
  [Android checks with a vision model](docs/architecture/android-vision-checks.md),
  "Images of text, as built".

### Claude models in the project's settings

- Each project's model lists offer Claude Opus 5.5, Claude Sonnet 5.5
  and Claude Haiku 5.5 with default settings (the model's own effort,
  32,000 output tokens, Anthropic's prices), then the models set up on
  this PC. Choosing one needs only the project's Anthropic API key,
  pasted once into the project's settings and kept protected for the
  Windows user (migration 0046).
- The Model profiles window, "Add a Claude profile..." and "Check the
  profile" are removed. Claude profiles in the analysis settings file
  are no longer read. See
  [cloud models](docs/architecture/cloud-models.md), "As built: Claude
  models in the project's settings".

### The project's models

- Each project's settings choose the model, or no model, for report
  analysis (the summaries), for text-based checks and for vision-based
  checks, which must take images. "Project settings..." is in the
  Project menu, in the Analysis tab and in "Projects and recordings...".
  Every project starts with no model, so nothing is sent to a model until
  a model is chosen; existing projects need setting too.
- This replaces "Use AI in analysis", "Use AI in checks", "Use AI in
  this report", the Analysis tab's "Profile:" list and the model
  profiles window's defaults, all removed. The analysis settings file's
  `"defaults"` and `"aiAnalysis"` are no longer read, and are dropped
  when the file is next written.
- The Analysis tab and the Checks tab show the project's models. Each
  task row says which models it was queued with, or "No model."; Run
  again uses the project's current models.
- The worker asks no model and reuses no earlier answer for a use the
  project has no model for, read again before each step, so choosing no
  model also stops tasks already queued. See
  [projects](docs/architecture/projects.md), "The project's models".

### Evidence numbers, chapters, touches and title in MP4s

- "Save as MP4..." can show a report's evidence numbers, such as E12, at
  the bottom left of the picture for 4 seconds from each one's time, and
  adds a chapter for each, named by number and kind, such as "E12,
  finding 3", that VLC lists in Playback, Chapter. "Evidence numbers
  from" chooses the report, or None; the newest with an evidence list is
  chosen. Entries with no time are left out. See
  [the MP4 export design](docs/architecture/mp4-export.md).
- Every report now writes `evidence.json` beside it, listing the
  evidence its table lists, with each entry's recording, time and kind.
  Reports written before this have none and need running again.
- A phone recording's export draws the touches as the player draws them.
- An MP4's title is its recording's name and session key, and its
  comment names the recording, its session key and the report its
  evidence numbers came from, as VLC shows in Tools, Media Information.

### Recording names

- A recording can have a readable name. Start recording asks for one
  each time, and it can be left empty; "Rename recording..." in
  Projects and recordings, and "Rename the open recording..." in the
  Project menu, rename it later or remove the name. No two recordings in
  a project have the same name; moving a recording to a project that
  has its name is refused, with the reason given. A named recording is
  shown as its name and then its session key, in Projects and
  recordings, the window's title, and reports; its folder and session
  key do not change. See
  [recording names](docs/architecture/recording-names.md).
- Database migration 0043 adds the recording's name.
- Fixed: after a move, Projects and recordings could list a project's
  recordings twice, because selecting the project and refreshing the
  window both filled the list. Only the latest request fills it now.

### Projects

- Projects of several recordings. A new recording goes into the project
  chosen in the side panel's Project group, remembered between runs;
  "Projects and recordings..." lists each project's recordings, makes
  and renames projects, and moves recordings, with their analysis, to
  another project. Recordings made before this change are in "Default
  project". See [projects](docs/architecture/projects.md).
- "Android report for the project, with no model": one report of every
  recording in the open recording's project. A screen with the same
  app, title and activity in more than one recording is one screen,
  its visits named by recording, as "Recording 2, visit 3"; a finding
  with the same check, level and item on several of its visits is given
  once, listing each recording's visits with the app's version in each.
  Recordings that cannot be read are left out, each with the reason.
  The report of one recording is unchanged.
- Database migration 0042 lets an analysis task be of a project rather
  than one recording.
- The Word document's table columns are now never narrower than their
  longest word, so headers such as "Number" and times are not split
  across lines.

### Android app metadata

- Record Flutter and React Native bundled-library markers for apps seen
  during a phone recording, including installed split APKs, and show
  the result under each app in the Checks list. Keep unknown,
  unavailable and incomplete reads explicit; old recordings say
  "Framework not recorded." Detection uses on-phone file listings
  without AI, APK copies, extraction or decompilation. See
  [framework metadata](docs/architecture/android-framework-metadata.md).

### Android report and summary

- Two analysis tasks for a phone recording, each written as a Word
  document and Markdown, arranged by screen: the Android report, with
  no model, and the Android summary, which adds a model's summary of
  each screen with findings and of the whole app, labelled as
  inferred. Each finding has its title, level, impact (high, medium
  or low, as in the project's other tools), WCAG success criteria,
  what the issue is, why it matters, who it affects,
  remediation for Android and, when found in the app, Flutter or React
  Native, and its sources, from a guidance file embedded in the
  program. Each visit's picture has its findings' items outlined in
  cyan between black bands and numbered, and small items are also
  shown zoomed. A finished task has an "Open in Word" button. See
  [the Android report](docs/architecture/android-report.md).
- The Word document is written for the client's team: the title in
  Word's Title style, a table of contents of three heading levels, such
  as 1.5.2, whose entries link to their
  sections and have their page numbers at the right margin, headings numbered by Word's
  heading styles, the title in each page's header and "Page 1 of 7" in
  its footer, table captions, and links reading as their sources'
  titles. It says once that AI is used in generating the report, for
  the summary, with a cloud or a local model, and that the final report
  is manually inspected, and does not otherwise mention models. A
  summary with nothing written, as for a recording with no findings,
  says nothing of AI. The Markdown in the player's
  reading view stays the auditor's, with the models' provenance.
- A finding seen on more than one visit to the same screen, the same
  check at the same level on the same item, is given once, under
  "Findings on more than one visit" before the screen's visits, with
  each visit's times and reference and a zoomed picture of its item
  from each visit, as the owner decided; the checks and the player's
  Checks tab stay per visit.
- Every fact the Android summary's model is given has an evidence
  reference, the screen, its app and the counts by success criterion
  included, so that a claim about any of them can cite it.

### Analysis

- The analysis runner: tasks queued from the player's Analysis menu run in
  a separate worker against a local llama.cpp server, paused while a
  recording is in progress, with each accepted step stored and reused when
  its request is unchanged; see
  [the analysis runner](docs/architecture/analysis-runner.md).
- The recording summary, with and without vision, written as a numbered
  Markdown report citing the recorded evidence; see
  [the recording summary](docs/architecture/recording-summary.md).
- The model trials on the development PC with Qwen3.6 and Gemma 4; see
  [the trials of 2026-10-20](docs/architecture/model-trials-2026-10-20.md).
- Database migrations 0034 to 0037 add the analysis tasks, their steps and
  their claims to the catalog.
- Claude profiles in the analysis settings file (`"provider":
  "anthropic"`): requests in the form of Anthropic's Messages API, sent
  only to `https://api.anthropic.com`, streamed and watched for loops,
  waited out and tried again when the service is busy, and recorded with
  Anthropic's request ID and model; see
  [cloud models](docs/architecture/cloud-models.md).
- In the player: "Add a Claude profile..." and "Check the profile" in the
  Model profiles window, with the key in a password box, the effort and
  the prices; "(sends to Anthropic)" after such a profile's name wherever
  a profile is chosen; and each task's tokens and estimated cost on the
  Analysis tab. Not yet run with Anthropic; see
  [its validation plan](docs/validation/cloud-models-plan.md).
- Database migration 0041 adds the `service` basis and the request ID and
  model columns to the analysis attempts.

### Installer and model setup

- A Windows installer built with Inno Setup (6.3 or later) by
  `scripts\Build-Installer.ps1` on the development PC. It installs per user
  the player and the analysis worker with the .NET run time, PostgreSQL, the instrumented
  Chromium, and llama.cpp b11607 with the CUDA 12.4 run time, and runs
  Microsoft's Visual C++ run-time installer when it is missing.
- The installer lets the browser's sandbox read and run the installed
  browser's files. Without it, the installed browser stopped as it
  started, so "Inspect page at this frame" said the instrumented Chromium
  closed before it opened its DevTools port (development PC, 2026-11-07).
- At start, the app points the model server setting at the installed
  llama.cpp server when none is set or the one set is not there.
- Model setup: shows the PC's graphics card and memory, offers a list of
  Qwen3.6 and Gemma 4 files pinned to Hugging Face commits, compares each
  with the PC's memory, and downloads the chosen ones, resuming after a
  stop and checking each file's SHA-256. Models can also be added from a
  Hugging Face address or a file on the PC. Each becomes a text profile
  and, with its image add-on, an image profile.
- The model profiles window edits each profile's server arguments, output
  limit, temperature, seed and thinking, and the default profiles.
- See [the installer decisions](docs/architecture/windows-installer.md) and
  [its validation plan](docs/validation/windows-installer-plan.md). Not yet
  run on Windows.

### MP4 export

- "Save as MP4..." in the player saves the whole open recording as an MP4
  file, with Windows' own H.264 and AAC encoders. The picture follows the
  Whole screen setting. The chosen sounds (microphone, system sound and
  screen reader) are mixed at the player's levels into the first sound
  track, and each also has a track of its own; the own tracks are marked
  as alternatives of the first. Sound is placed where its buffer records
  put it, with silence where nothing was recorded. The video has a
  constant frame rate, 20 a second for recordings at 5.
- With NVDA running on Windows build 20348 or later, a recording with
  system sound records NVDA's sound on its own as
  `audio/screen-reader.wav` (channel `audio.screen-reader`), and the system
  sound leaves it out. On earlier builds the system sound includes NVDA as
  before, and the audio collector reports the limitation.
- The player has a third volume slider, "Screen reader", and a channel
  filter for the screen reader's sound.
- See [the MP4 export design](docs/architecture/mp4-export.md) and
  [its validation plan](docs/validation/mp4-export-plan.md). Not yet run
  in the app on Windows.

### Colours and contrast in the player

- Text in the player's white lists, tree and properties grid is in
  Windows' dark text colour again, not the dark panels' light grey,
  which had been 1.6 to 1 on white since 2026-10-14.
- Panel edges and splitters are #75736F, 3.6 to 1 against the panels,
  and the splitter beside Selected event values is drawn.
- The menu bar is lighter than the window, with an edge under it, and
  each menu's title is semibold in a box with an edge.
- The timeline's TalkBack, reading position and NVDA window spans reach
  3 to 1 against the timeline. See
  [colours and contrast](docs/architecture/player-contrast.md).

### Android recording, part 0: the tools

- The player's new Android menu opens "Set up Android recording...",
  which downloads Google's Android SDK Platform-Tools 37.0.1 (adb) after
  the Android SDK licence is accepted, checks its size and SHA-256, and
  unpacks it into `%LOCALAPPDATA%\Windows A11y Recorder\android`. The
  window also shows whether the scrcpy server and the companion app are in
  place.
- The installer includes the scrcpy 5.0.1 server and the companion app in
  `android\`. The companion app, so far a skeleton with its accessibility
  service declared, is built from Google's SDK tools by
  `scripts\Build-CompanionApp.ps1`, which `Build-Installer.ps1` runs.
  The installer's "Ready to Install" page lists them as a fifth included
  part, "The scrcpy server and the companion app, for recording an Android
  phone".
- See [the Android implementation plan](docs/architecture/android-implementation-plan.md)
  and [its validation plan](docs/validation/android-recording-plan.md).
  Tests 1 to 4 passed on the development PC and the Pixel 10 Pro XL on
  2026-11-08.

### Android recording, part 1: the phone, found and checked

- The side panel's "Recording target" group chooses between this PC's
  desktop and an Android device. The Android device shows "Android
  device checks" in place of the capture channels: adb and its version,
  the adb server, the phone's model, Android version, build, security
  patch and screen size, whether TalkBack is on, and, while it is, a
  reminder to turn on its "Display speech output". TalkBack off is not
  treated as a problem. They are read again every 2
  seconds, and a phone that is not found comes with the steps to connect
  it.
- An adb server already run by another program is used only if its
  version matches the recorder's adb; otherwise the panel says which
  program runs it and leaves it alone.
- "Desktop frames" moves to Alt+T, so Alt+D opens the Android menu.
- Recording the phone is not built yet. Tests 5 to 9 passed on the
  development PC and the Pixel 10 Pro XL on 2026-11-08.

### Android recording, part 2: the companion app and the phone clock

- The companion app's accessibility service opens a local socket on the
  phone, `a11yrecorder_companion`, reached through `adb forward`, and
  keeps only connections from adb's shell user. It greets the recorder
  with its version and protocol, answers clock requests with the phone's
  CLOCK_MONOTONIC, and reports the display's rotation and size when they
  change. It performs no actions and has no internet permission.
- The checks panel shows whether the companion app is installed, on and
  answering, and offers "Install companion app" or "Turn on companion
  app". Installing keeps every accessibility service already on, such
  as TalkBack.
- "Start recording" with the Android device chosen records the
  companion's connection, a clock sample every 250 milliseconds and the
  display's changes, placed on the session clock by a weighted line fit
  per segment, with a new segment when the phone's clock stops, as it
  does while the phone sleeps. A companion that cannot be reached, or a
  connection lost part way, is recorded and marks the collector
  Degraded; the recording goes on.
- Database migration 0038 adds the tables of the companion's records.
- The collector status in "Current session" is wrapping text that can
  be selected and copied, not a separate list with a horizontal scroll
  bar.
- Tests 10 to 14 passed on the development PC and the Pixel 10 Pro XL on
  2026-11-08.

### Android recording, part 3a: the phone's screen stored

- "Start recording" with the Android device chosen also records the
  phone's screen: the recorder pushes the bundled scrcpy 5.0.1 server,
  reaches it through `adb reverse`, and stores the H.264 stream as
  received in `android/screen.h264`, with the server's output in
  `android/scrcpy-server.log`. The server is started with control,
  sound and clean-up off, and nothing that changes the phone.
- Each packet is recorded on `graphics.android.video` with its byte
  offset, size, flags and capture session, placed on the session clock
  through the companion's clock fit, or by the time it arrived when there
  is no phone clock. A new capture session is recorded on each rotation.
- The "android.screen" collector status shows the packets, megabytes,
  size, capture sessions and the median delay from phone to recorder. A
  server that cannot start, or a stream that ends part way, is recorded
  and marks the collector Degraded; the recording goes on.
- Database migration 0039 adds the tables of the screen's records.
- The player does not show the phone's screen yet (part 3c).

### Android recording, part 3b: the phone's screen as pictures

- While the phone's stream is recorded, Windows' Media Foundation H.264
  decoder decodes it, and each picture that differs from the one before
  in any byte is written as a PNG file in `frames/android`, cut to the
  capture session's size and converted with the matrix and range the
  stream gives. Each is recorded as `device-frame` on
  `graphics.android.frames` at its packet's time.
- The packets are read back from `android/screen.h264`, so decoding that
  falls behind costs no memory for the packets, and the frames still to
  be made are made at Stop, before the recording is completed.
- The "android.screen" status adds the number of frames, and the packets
  waiting to be decoded while decoding is behind. If frames cannot be
  made, the reason is recorded and the collector is Degraded; the stream
  is still recorded.
- Database migration 0040 adds the tables of the frame records.
- The player does not show the phone's frames yet (part 3c).

### Android recording, part 3c: the phone's screen in the player and MP4 export

- A recording of the phone shows its frames in the player, in the
  desktop's place, as large as fits with their shape kept. The Frames
  filter and the timeline's frame lane include them.
- The MP4 export saves the phone's frames: as wide as the widest picture
  and as tall as the tallest, within 4096 by 2304, each picture as large
  as fits, at 60 frames a second. The export window says that of
  pictures less than a sixtieth of a second apart only the last before
  each video frame is shown.
- The playback index is version 20 and keeps the phone's frame records,
  so recordings made before are indexed again when opened.

### Android recording, part 4a: the phone's sound

- A recording of the phone records the phone's whole sound through
  scrcpy's server (`audio_source=output`, raw, 48 kHz, two channels,
  16 bits) as `audio/device.wav`, with an `audio-buffer` record per packet
  on `audio.device`, placed by the companion's clock fit.
- While recording, the "android.sound" status line shows the loudest
  level in the last 10 seconds, and below 10% of full scale says "The
  phone's sound is very quiet. Raise the phone's Accessibility volume
  now."
- The phone's sound is played on the PC's default playback device as it
  arrives, as the phone does not play it while it is captured.
- A recording of the phone also records the PC's microphone.
- If the phone's sound cannot be recorded, or stops, the collector says
  why and the recording goes on without it.
- The player and the MP4 export do not treat the phone's sound as its
  own track yet (part 4b).

### Android recording, part 4c: the Accessibility volume

- When the first sound packet arrives, the companion app raises the
  phone's Accessibility volume to at least 80% if TalkBack, or another
  service that uses it, is on. It never lowers it, and leaves it there
  when the recording ends. With no such service on, it changes nothing,
  as the Accessibility volume is then the media volume.
- If TalkBack is turned on or off during a recording, on Android 13 and
  later, the app does the same again.
- Each answer is an `accessibility-volume` record on `android.companion`,
  and the companion's status line ends with it.
- The companion app's protocol is 2. A companion app of protocol 1 is
  refused, and the checks panel offers to install the recorder's own.

### Android recording, part 4b: the phone's sound in the player and MP4

- In a recording of a phone, the phone's sound takes the system sound's
  place: it is drawn on the system sound's lane, and the system sound's
  slider and filter are labelled "Phone sound" while it is open. Its
  records are no longer counted under the "Other" filter.
- The MP4 export offers "Phone sound" where it offers the system sound,
  mixed at the slider's level, with a track of its own after the
  microphone's.

### Android recording, part 5a: the phone's touches and hardware keys

- A recording of the phone runs `getevent -lt` on the phone through adb
  for the whole recording, after listing its input devices with
  `getevent -lp` and choosing the touch screen.
- Every line is kept on `input.android.raw`, each report of the touch
  screen on `input.android.touch` with each finger's position in screen
  pixels, turned by the display's rotation, and each hardware key press,
  release or repeat on `input.android.key`. Each record is placed by the
  phone's clock through the companion app's clock fit.
- While recording, the status line counts the touches and key presses
  and gives the last touch's place and the touch screen's ranges.
- If the touches cannot be recorded, or stop, the collector says why and
  the recording goes on without them.
- The player does not draw the touches yet (part 5b).

### Android recording, part 5b: the phone's touches in the player

- The player draws each finger on the phone's picture while it is down:
  a yellow circle over a black one, numbered in the order the fingers
  went down when there is more than one, with its path over the last
  second. The picture's help text gives the fingers' places in words.
  The frames are not changed, and an MP4 export does not draw them.
- In a recording of a phone, the touches take the mouse's lane and
  filter, and the hardware keys the keyboard's, labelled "Touches" and
  "Phone keys" while it is open. Their records are no longer counted
  under the "Other" filter.
- The playback index, version 21, keeps each touch report in compact
  form; an older index is derived again when a recording opens.
- A circle is no smaller than 24 device-independent pixels across on
  the PC's screen, with its rings and paths at least 2 thick, however
  small the phone's picture is shown.

### Android recording, part 6a: what TalkBack said, stored

- A recording of the phone runs `logcat` on the phone through adb for
  the whole recording, keeping only lines with TalkBack's tag. The
  recorder matches the tag itself, as logcat's own tag filter printed
  none of TalkBack's lines on the Pixel with Android 17.
- Every line is kept on `screen-reader.talkback.log`, and what TalkBack
  said is read from them onto `screen-reader.talkback.speech`: each
  utterance started, with its text and the event that caused it, each
  later fragment, each word the speech engine reached, and each
  utterance cut off. Each record is placed by the phone's clock through
  the companion app's clock fit.
- While recording, the status line counts the utterances, the cut-off
  utterances, the words, TalkBack's lines and all the lines read, and
  gives the latest utterance;
  until the first utterance it says to set TalkBack's log output level
  to Verbose. At Stop, the status reminds the tester that the level is
  still Verbose.
- If the lines cannot be read, or stop, the collector says why and the
  recording goes on without them.
- The player shows the records only in the inspector and on the "Other"
  lane; part 6b shows them.

### Android recording, part 6b: what TalkBack said, shown

- In a recording of the phone, the Screen reader lane shows TalkBack's
  speech records, and its filter reads "TalkBack said".
- A strip under the lane shows each utterance from its start to the
  next, or to its interruption, with its text where it fits. An
  interrupted one is striped and marked ", interrupted". Clicking one
  selects it.
- The properties panel's Screen reader group gives "TalkBack said", the
  latest utterance's text and when it was cut off, and "Words reached",
  the words the speech engine reached in it.
- The playback index is version 22, and recordings made with part 6a
  are indexed again so that they show what TalkBack said.
- adb's output is read as UTF-8, so text from the phone such as "12°C"
  is no longer stored as "12Â°C".

### Android recording, part 7a: the phone's accessibility events

- The companion app speaks protocol 3: a connection that asks is sent
  every accessibility event the app's service receives, with an index
  counting from 1, every field of the event and its extra records, and
  the item it came from, with that item's texts, states, bounds, actions
  and collection and range information. The recorder's checks do not
  ask, and are sent none. The companion app has to be installed again.
- The recorder stores the events on `accessibility.android.events`, placed
  on the session clock through the companion app's clock fit by the time
  Android gave each event, with a millisecond more uncertainty. An
  event from before the recording is not kept, and one the recorder
  cannot read is recorded as such without ending the connection.
- The android.accessibility status line counts the events, content
  changes, accessibility focus events and window changes, and gives the
  most content changes in one second, the item last given accessibility
  focus, the time the app took to read each event, and the delay from
  phone to recorder.
- The player shows the events only in the inspector and on the timeline's
  "Other" lane; the tree and the player's view of the events come in
  parts 7b and 7c.

### Android recording, part 7b: the phone's accessibility tree

- The companion app speaks protocol 4: a connection that asks is sent a
  snapshot of every window's accessibility tree at once and on each
  window change, and a snapshot of a window's tree when its content
  changes. Each snapshot lists every window, and each item with its
  place in the tree, its fields as in part 7a, and its labels and
  traversal links. The companion app has to be installed again.
- Snapshots are taken one at a time, off the service's thread; changes
  that arrive while one is taken are covered by the next, which says how
  many it covers. No limit on the rate is set.
- The recorder stores the snapshots on `accessibility.android.tree`,
  placed halfway through their taking through the companion app's clock
  fit, with half the time taken as more uncertainty. One the recorder
  cannot read is recorded as such without ending the connection.
- A new android.accessibility-tree status line gives the number of
  snapshots and the most in one second, how many were of every window,
  the latest and largest in windows, items and kilobytes, the time the
  app took to take them, and the delay from phone to recorder.
- The player shows the snapshots only in the inspector and on the
  timeline's "Other" lane; the tree view comes in part 7c.

### Android recording, part 7c: the phone's accessibility tree in the player

- The phone's accessibility events and tree snapshots are shown on the
  UI Automation lane, named "Accessibility", with the filter
  "Accessibility events". The event list names each event's type and the
  item it came from, and each snapshot's windows and items.
- The Accessibility tree tab shows the phone's tree at the playhead: each
  window, with its items as the latest snapshot that took them gave
  them. The item with accessibility focus, from the latest accessibility
  focus event, is marked "accessibility focus", and "Show accessibility
  focus" scrolls to it. Clicking an item shows its fields in Selected
  event values.
- The player draws a yellow outline around the item with accessibility
  focus on the phone's picture, at its bounds in the latest snapshot
  after the focus was given, as after a scroll.
- The playback index is version 23 and keeps the snapshots without their
  items, which the tree view reads from the recording. Recordings made
  before are indexed again when opened.

### Android recording, part 8a: the phone's settings

- The recording holds 34 of the phone's accessibility settings, such as
  the accessibility services on, explore by touch, magnification, color
  inversion, color correction, font size, display size, animation
  scales, captions and text-to-speech, read over adb as the recording
  starts and stops, and again each time the companion app says one was
  written.
- The companion app speaks protocol 5: it watches each setting the
  recorder asks for and tells the recorder when one is written. It has
  to be installed again.
- A new android.settings status line gives the number of settings read
  at the start, the number of changes and the latest, and any notices
  with no change, reads that failed and changes found at the stop.
- The properties panel shows the phone's settings at the playhead, in
  groups whose names start "Phone", in place of the Magnifier and
  Windows groups, with previous and next change buttons. The filter that
  reads "Windows settings" for a desktop recording reads "Phone
  settings".
- The playback index is version 24. Recordings made before are indexed
  again when opened.

## 1.1.0 - 2026-10-13

The recording work planned after 1.0.0 is complete. The recorder now
records the accessibility settings of Windows and the browser, Windows
Magnifier's view, NVDA and what it was asked to do, and every key and
pointer move. The player shows what these records mean: what happened to
each key, NVDA's mode, NVDA's own windows, where NVDA was reading, and what
NVDA had to announce at each step. Analysis and reporting are the next
phase.

This is a source release. It does not include packaged application or
Chromium binaries. The changes to Chromium are in `chromium/`, prepared and
installed as in 1.0.0. The browser evidence protocol is version 0.60 (0.55
in 1.0.0), and database migrations 0019 to 0033 add the new records to the
catalog.

### Included

- Accessibility preferences: the Windows accessibility settings in force,
  the browser's preferences as the page received them (protocol 0.56), and
  the recorded values used in the page recreation (0.57), with each layout
  change's viewport and device pixel ratio (0.58) and the browser theme
  (0.59); see
  [accessibility preferences](docs/architecture/accessibility-preferences.md).
- Magnified view playback: Windows Magnifier's full screen transform and
  color effect recorded with each desktop frame, and the participant's view
  played back as they saw it; see
  [magnified view playback](docs/architecture/magnified-view-playback.md).
- The player layout: collapsible settings and details panels, a frame-only
  view, a remembered layout, previous and next change buttons with a change
  count on each Properties row, and tabs under the timeline that open in
  windows of their own, all usable with the mouse alone; see
  [player layout](docs/architecture/player-layout.md).
- NVDA tracking: its processes, its module in the browser, and its periods
  of sound; see
  [assistive technology detection](docs/architecture/assistive-technology-detection.md).
- Input: every key from the recorder's own low-level keyboard hook and
  every mouse event from a low-level mouse hook, with marks where input
  could not be recorded, and NVDA's keyboard and mouse settings.
- Screen reader activity in the player: what happened to each key, NVDA's
  commands named, NVDA's browse or focus mode, NVDA's own windows with their
  whole UI Automation tree, and NVDA's mouse outcomes; see
  [screen reader activity](docs/architecture/screen-reader-activity.md).
- Chromium's accessibility requests: the requests made of a page and
  Chromium's answers (protocol 0.60), linked with the keys and clicks that
  caused them, and the object under the pointer; see
  [accessibility requests](docs/architecture/accessibility-requests.md).
- The reading position: where NVDA was reading at each step, as a
  Properties row, a timeline strip, a list of steps, and the recorded
  accessibility tree at the playhead.
- What NVDA had to announce: at each step, the words NVDA's own rules give
  for what it read, from NVDA 2026.2's speech rules and 36 of its recorded
  reporting settings, including long lines read in parts and Page Down and
  Page Up by its lines per page. This is inferred from NVDA's source, not a
  transcript of its speech, and each step says how sure it is.

### Validation

- Each part was run on the target Windows machine with NVDA 2026.2, with
  the results recorded in its design document, and in
  [screen reader keys](docs/validation/screen-reader-keys-2026-10-07.md),
  [keyboard hook](docs/validation/keyboard-hook-2026-10-10.md),
  [NVDA tracking](docs/validation/nvda-tracking-2026-10-10.md),
  [Magnifier capture](docs/validation/magnifier-capture-2026-10-07.md), and
  [magnified playback](docs/validation/magnified-playback-2026-10-07.md).
- What NVDA had to announce was compared with NVDA's Speech Viewer on
  cnib.ca/en on 2026-10-13, for headings, Tab, Down Arrow, Page Down, and
  Page Up.
- The repository's Windows CI workflow builds the solution and runs the
  managed tests and the Chromium integration script's tests.

### Known limitations

- What NVDA had to announce is inferred, never a transcript. Formatting
  reporting, focus mode, page loads, and many roles and commands are not
  modelled, and are shown as unknown. Over one part of cnib.ca/en the model
  counts one line more than NVDA when moving by page, for a reason not
  known; the step falls back to the request's object and is marked
  uncertain.
- The secure desktop of a permission prompt is not yet checked; input to
  an elevated window or the secure desktop reaches neither hook.
- NVDA crashed once on exit (0xC0000409 in UIAutomationCore.dll) and the
  recorder crashed in the same place after its collectors had stopped; it
  did not recur, and is open.
- No head pointer or eye tracking software was tested.
- Heat maps of pointer movement and the whole screen's accessibility tree
  are deferred; see
  [analysis outstanding work](docs/architecture/analysis-outstanding-work.md).
- The recreation limits in
  [recreation outstanding work](docs/architecture/recreation-outstanding-work.md)
  stand, and the system test of a recording of about an hour still waits.

## 1.0.0 - 2026-10-07

The first complete version of the Windows Accessibility Session Recorder. It
records a Windows accessibility test session as synchronized evidence, plays
it back, and opens any captured frame of a browser page as a frozen,
inspectable recreation of the whole page in the instrumented Chromium, with
DevTools and an evidence panel.

This is a source release. It does not include packaged application or
Chromium binaries. The changes to Chromium are in `chromium/`:
`integrate.py` installs the recorder bridge in `chromium/recorder_bridge/`
and its hooks into a Chromium checkout, and `chromium/setup-windows.ps1`
prepares the Windows build tools and checkout. The browser
evidence protocol is version 0.55.

### Included

- Recording of desktop frames, raw keyboard and mouse input, foreground
  windows, microphone and system audio, and Windows UI Automation events,
  the last through the native UI Automation client; see
  [UI Automation native client](docs/architecture/uia-native-client.md).
- An instrumented Chromium that records listeners, dispatch, timers and
  their origins, scheduling, navigation, DOM, style, layout, interaction
  state, accessibility, cookies, network, compositor values, animations,
  page popups, style sheets, and script source, recorded as Blink changes
  them rather than as repeated full walks; see
  [change-driven recording](docs/architecture/change-driven-recording.md).
- Each recording's events stored in an MCAP recording file of its own,
  with an app-owned PostgreSQL catalog of projects, recordings, and file
  chunks; see [session database](docs/architecture/session-database.md).
- An accessible WPF recorder and synchronized player.
- Page recreation: the recorded state of each document at any captured
  frame, rendered from its recorded styles, box fragments, line items, and
  glyphs, with its recorded fonts, images, style sheets, compositor values,
  animated image frames, paint worklet output, scroll offsets, open select
  lists, and the documents of its `iframe`, `frame`, and `frameset`
  elements, held at the frame and read-only; see
  [page recreation](docs/architecture/page-recreation.md).
- An evidence panel in DevTools that lists, for the document chosen, its
  timers and who scheduled them, listeners, style sheets, running
  animations, script source in a read-only viewer, frames, and notes, and
  selects recorded nodes in the Elements panel, through shadow roots and
  into frames.

### Validation

- The page recreation slices were system tested on the target Windows
  machine, with the results recorded in
  [page recreation](docs/architecture/page-recreation.md); slice 5, the
  documents of frames, passed on 2026-10-07.
- The repository's Windows CI workflow builds the solution and runs the
  managed tests, with the PostgreSQL server binaries the session store
  tests need, and the Chromium integration script's tests.

### Known limitations

- The work found after slice 5 is listed in
  [outstanding work](docs/architecture/recreation-outstanding-work.md):
  among it, the background check of a recreation against the recording is
  not built, some kinds of frames are not built, and several SVG cases are
  not covered.
- The system test of a recording of about an hour, with the app's memory
  bounded and a frame's documents read in under 1 s, waits for further
  work; see "Revision after the hour recording" in
  [page recreation](docs/architecture/page-recreation.md).
- Recording text by content hash is agreed and deferred.
- No validation record with NVDA, JAWS, or Narrator is in
  `docs/validation`.

### Changes recorded during development

- Restore instrumented Chromium capture to the WPF application as a
  proof-of-concept. The recorder can select a Chromium executable and starting
  website, launch it through the authenticated evidence receiver, record its
  output with the other session channels, and filter browser evidence during
  playback.
- Keep the Chromium executable, Browse button, and starting website operable
  while recording configuration is editable. The capture checkbox controls
  whether the configured browser is launched, not whether its fields can be
  edited.

#### Added

- Start the PostgreSQL session store, on the `postgres-session-store` branch
  and not yet used by the app. `Recorder.Database` starts and owns a
  PostgreSQL 18 server for the current Windows user, listening only on the
  loopback interface with a password protected by Windows data protection;
  applies versioned migrations; creates projects and recordings with one
  partition of each event table per recording; and writes events with binary
  `COPY` through `PostgresEventWriter`, which makes the archive validator's
  per-record checks, buffers in memory and then in a bounded spill file while
  the database is unavailable, and records refused and omitted events.
  `scripts/Get-PostgresBinaries.ps1` fetches the server binaries the tests
  and app use. Event payloads are held in a transitional `jsonb` table until
  each channel has typed evidence tables; that table is removed before the
  branch is merged.
- Write recordings to the PostgreSQL session store as well as the session
  files, on the `postgres-session-store` branch. The app starts the database
  when its window loads and stops it on close; each recording is created with
  its capture settings and collectors, its events and markers are written,
  and its final status and counts are stored. Recordings left open by an
  earlier run are marked interrupted. The app shows the database's written
  and unwritten counts, and records to session files only, saying so, if the
  database cannot start.
- Open recordings for playback from the PostgreSQL session store, on the
  `postgres-session-store` branch. A recording the database holds as
  completed is loaded from the database, with the payload properties the
  player uses projected in the database and each event's complete record read
  when it is selected in the inspector. Other recordings, and all recordings
  when the database cannot be read, are opened from their session files, and
  the app says which source it read and why. Frames, audio, and
  `manifest.json` are still read from the session folder.
- Page the playback timeline for recordings opened from the PostgreSQL session
  store, on the `postgres-session-store` branch. The player no longer holds
  every event in memory: it draws the timeline from per-channel counts over
  262,144 time buckets, read in one grouped query when the recording opens,
  and the event at the playhead, the event under a click, and keyboard
  stepping are each read by an indexed query. Migration 0002 replaces the
  channel and time index with one that also orders by event key. Recordings
  opened from session files use the same timeline interface over their
  events in memory, and events with the same time are now ordered by line.
- Store event payloads in typed evidence tables, on the
  `postgres-session-store` branch. Migration 0003, generated from an evidence
  catalog, adds a table per event type for collector lifecycle, session
  markers, raw keyboard and mouse input, the foreground window, UI
  Automation events, desktop frames, microphone and system audio, browser
  lifecycle, and those channels' collector omissions, with shared
  vocabularies in `names`, recurring objects such as windows, monitors, UI
  Automation elements, and browser contexts stored once per recording, and
  arrays and maps in child tables. The writer refuses a payload member the
  catalog does not hold. The player rebuilds payloads from these tables.
  Other event types are still held in the transitional `jsonb` table.
- Store browser listener, dispatch, timer, scheduler, and navigation
  payloads in typed evidence tables, on the `postgres-session-store` branch.
  Migration 0004, generated from the same catalog, adds tables for those
  event types and for the collector omissions of every browser channel, with
  event targets, script locations, execution worlds and scopes, and
  navigation URLs stored once per recording, and a dispatch's composed path
  and path scopes in child tables. Each evidence migration now adds only the
  tables it introduces, so a database that applied 0003 is upgraded in place.
- Store browser accessibility, DOM, and interaction payloads in typed
  evidence tables, on the `postgres-session-store` branch. Migration 0005
  adds a table for each of their event types, covering checkpoints and their
  nodes, attributes, shadow roots, slot assignments, and text controls, DOM
  attribute and character data changes, and focus, selection, text control
  value, and active descendant changes.
- Store browser layout and presentation payloads in typed evidence tables,
  on the `postgres-session-store` branch. Migration 0006 adds a table for
  each of their event types, covering layout checkpoints and their nodes,
  computed styles, and pseudo-elements, and presentation requests,
  not-swapped outcomes, swaps, and feedback.
- Store browser cookie and network payloads in typed evidence tables, on
  the `postgres-session-store` branch. Migration 0007 adds a table for each
  of their event types, covering document and Cookie Store cookie access,
  cookie accesses, network requests, responses, completions, failures,
  memory cache hits, wire headers, navigation responses, and WebSocket,
  EventSource, and WebTransport records.
- Keep `jsonb` payloads only for channels the recorder does not define, on
  the `postgres-session-store` branch. Migration 0008 renames the
  transitional `event_payloads_unmapped` table to
  `event_payloads_other_channels` and removes each recording that still held
  a built-in payload in it. The writer refuses an event of a built-in
  channel whose type has no evidence tables.
- Retire `events.ndjson`, on the `postgres-session-store` branch. Events are
  written only to the PostgreSQL session store, and the session folder holds
  `manifest.json`, which still inventories and hashes the media files, the
  frames and audio, and the diagnostic logs. `NdjsonEventWriter`,
  `SessionArchiveReader`, `NdjsonLineReader`, and the finalization archive
  check (`SessionArchiveValidator`) and its report are removed. The writer
  now checks each record's envelope with `EventRecordValidator` and its
  payload with `EventPayloadValidator` before storing it; a record that fails
  is not stored, and a recording with any rejected or unwritten event is
  stored as failed. Whether a cited event exists, and whether media files
  match the manifest, are no longer checked. The app and the capture host
  both require the database, use the same data directory, and cannot run at
  the same time; the database takes a lock file to enforce this. Failed and
  interrupted recordings open from the database with their status shown.
  The session database record, privacy policy, threat model, architecture,
  collector contract, and evidence-model documents are updated. The Windows
  validation scripts still read `events.ndjson` and do not yet run against
  these recordings.
- Keep timeline keyboard stepping within a lane. Left, Right, Home, and End
  move among the events of the selected event's lane, or the lane last
  clicked, and Up and Down select the nearest event in the next lane above
  or below that has shown events.
- Record worker and non-Node dispatch evidence. Protocol 0.31 records
  listener and dispatch evidence in dedicated, shared, and service worker
  global scopes, for dispatches to EventTargets that are not Nodes, for a
  window's load and pageshow dispatches with the document as target, and for
  IndexedDB's request, transaction, and database propagation. Every listener
  and dispatch record carries a `scope` naming its execution context kind,
  worker token, and global object URL, in the shape network records use, and
  a record in a worker or worklet scope names no document. The session
  validator rejects a record whose scope and document identities disagree,
  and the Blink validation adds a fixture page that exercises each path and
  joins a dedicated worker's listener records to its network records by
  token. Web Serial's dispatch path is not recorded, and worklet records are
  not validated. See
  [the worker and non-Node dispatch evidence model](docs/architecture/worker-and-non-node-dispatch-evidence-model.md).
  The Blink validation passed on Windows on September 25, 2026, at commit
  `5f1d72f`, with 29,083 validated events, 235 validated artifacts, and no
  omitted browser records. The worker fixture page recorded 38 listener
  registrations, and the verifier checked 20 of them from registration through
  invocation to dispatch completion. The load dispatch's original target was
  the document, the IndexedDB put travelled `IDBRequest`, `IDBTransaction`,
  `IDBDatabase` in one dispatch, the three workers carried distinct tokens,
  and the dedicated worker's fetch carried its listener records' token.
- Record rendered-frame correlation evidence. Protocol 0.30 follows every
  layout checkpoint with a presentation request on the compositor of the
  frame's local-root widget, and records on the `browser.presentation`
  channel whether a compositor frame carried the following commit, its frame
  sink and frame token, and the presentation time and flags viz reported for
  it, or that no frame was produced and why. Queuing the request never asks
  for a commit or a frame. WGC desktop frames now record, per monitor, the
  time the Windows compositor rendered the copied image and the time the
  recorder dequeued it, on the session clock. The Blink verifier checks the
  joins, outcomes, and frame-token order, and requires the interaction
  fixture's held-focus layout checkpoint to be presented; the app-session
  verifier checks composition times against dequeue times, requires a
  candidate captured frame for at least one presented checkpoint, and reports
  the measured distributions. See
  [the rendered-frame correlation evidence model](docs/architecture/rendered-frame-correlation-evidence-model.md).
  The Blink validation passed on Windows on September 25, 2026, at commit
  `712f4c4`, with 67,527 validated events, 186 validated artifacts, no omitted
  browser records, and 37 presentation requests, all queued: 35 presented,
  none with the failure flag, 2 broken, none unresolved, across 6 frame sinks.
  The fixture's held-focus checkpoint was presented 17.8 ms after its swap,
  flagged `vsync`. The application-launched session run passed the same day
  at the same commit, with 30,544 validated events and 46 validated
  artifacts. Of its 12 presented checkpoints, 11 had a candidate captured
  frame, 83 to 183 ms after presentation (median 167 ms). The 44 captured
  images, on one monitor, were composed 350 to 768 ms before the capture
  poll (median 370 ms), and none needed more than one dequeue attempt.
- Record interaction state at each checkpoint. Protocol 0.29 follows every DOM
  checkpoint and every layout checkpoint with a snapshot on the
  `browser.interaction` channel of whether the document has focus, the element
  Blink holds as focused, whether it matches `:focus-visible`, its active
  descendant, how focus last moved, the frame selection, and the value and
  selection of each text control, including controls in shadow trees. Values
  are bounded to 4096 UTF-16 code units and the traversal to 512 controls. The
  snapshot never forces style or layout. The Blink validation fixture holds
  focus on a listbox across a rendering update, and the verifier checks the
  snapshots of its parsed and final states and the completeness and source
  correlation of every snapshot in the capture. The Blink validation passed on
  Windows on September 25, 2026, at commit `1ca3cd0`, with 67,720 validated
  events, 186 validated artifacts, no omitted browser records, and 134
  interaction snapshots, 15 of them for the interaction fixture document.
- Validate a session started from the recorder application.
  `scripts/Run-AppSessionValidation.ps1` starts the application, records a
  fixture page with the application's own Chromium launch, injects marked
  Windows mouse and keyboard input, and stops and reloads the session through
  the application. `scripts/Verify-AppSessionEvidence.ps1` checks that the
  raw input, browser dispatch, focus, text edit, UI Automation,
  foreground-window, and desktop-frame records of that input agree, and
  reports the measured delays between them.
  The run passed on Windows on September 25, 2026, at commit `afaf0c9`, with
  31,010 validated events, no refused events, and no omitted browser records.
  It passed again at commit `0d55eee` with a protocol 0.29 browser build, with
  31,693 validated events, no refused events, and no omitted browser records.
  The session held 56 interaction snapshots, one for each of its 41 DOM
  checkpoints and 15 layout checkpoints.
- Record shadow DOM and pseudo-element content. Protocol 0.28 extends DOM
  checkpoints to the composed tree: every open, closed, and user-agent shadow
  root is recorded as a node under its host, with its mode, focus delegation,
  slot assignment mode, and other options, and every slot is recorded with its
  assigned nodes as Blink currently holds them and whether that assignment is
  current. Layout checkpoints record elements and laid-out text inside shadow
  trees with the host and mode of their tree, and every pseudo-element Blink
  has created, such as `::before`, `::after`, and `::marker`, with its
  geometry, computed styles, and generated text up to 4096 characters. Each
  dispatch path entry records its tree scope, retargeted target and related
  target, and the path indexes `composedPath()` returns to a listener there.
  Nothing is recalculated or created for recording. The validation run adds a
  shadow DOM fixture page, and the verifier requires the shadow roots, slot
  assignments, pseudo-elements, shadow-tree layout nodes, and per-scope path
  views it holds. The default capture duration is 35 seconds, up from 25, to
  cover the added page.
- Record WebSocket, EventSource, and WebTransport channels on the
  `browser.network` channel. Protocol 0.27 records each WebSocket's creation,
  handshake request and response, messages sent and received, close request,
  failure, and closure; each EventSource event; and each WebTransport session's
  creation, establishment, close request, and closure. Handshake cookies are
  listed by name. Message text, event data, and close reasons are kept up to
  4096 UTF-16 code units, with JSON Web Tokens, HTTP authentication credentials,
  and the values of credential-named fields replaced at source by a
  `[withheld]` marker whose offset and reason are recorded. Binary message
  content is not recorded. In a recording browser, the network service reports
  WebSocket handshake cookie headers to the renderer with every value replaced,
  so the names are available and no value leaves the network service. The
  validation run extends the network fixture page with a WebSocket exchange,
  an event stream, and a WebTransport session closed while connecting, and the
  verifier requires linked records for each and no generated credential value
  anywhere in the session.
- Record network metadata on a new `browser.network` channel. Protocol 0.26
  records each renderer request and redirect, response, finish, failure, and
  memory cache use, with the initiating document or worker and script; the
  request and response headers the network service reports on the wire, with
  the cookies attached or set listed by name; and each finished navigation's
  redirect chain, headers, response head, and timing. No body is recorded.
  Header values are kept except those of cookie and authorization headers and
  of headers whose name or value marks them as a credential, which are
  withheld at source with the reason recorded. While the recorder is connected,
  requests without a DevTools request identifier are given one so that wire
  headers are reported. The validation run serves a fixture page that makes
  credential-bearing, redirected, failing, cached, and worker requests, and the
  verifier requires linked records for each and no credential value anywhere
  in the session.
- Record layout geometry and computed styles on a new `browser.layout`
  channel. Protocol 0.25 records a checkpoint after every rendering update in
  which Blink resolved element style or performed layout for a document, with
  the viewport size, scroll offset, device pixel ratio, and zoom, and, for each
  element and laid-out text node up to 100000 nodes, whether it has a layout
  object, whether a display lock prevents its layout, its viewport-relative
  bounding rectangle, and, for elements, the resolved values of 283 defined
  computed-style properties. The hook reads only what Blink has already
  computed. The validation run serves a fixture page that widens a box and
  changes its color in a foreground tab, and the verifier requires complete,
  linked checkpoints whose values agree with what the page reported.
- Record focus, selection, active descendant, and text-editing changes on a new
  `browser.interaction` channel. Protocol 0.24 records each focus change with
  the previous, requested, and resulting focused nodes, an outcome derived from
  them, the focus type and trigger, and the active descendant the focused
  element resolved to; each selection a frame commits, with the control's own
  offsets when the selection is in a text control; text-control values after a
  value set or a user edit, bounded to 4096 UTF-16 code units; and elements
  assigned as an active descendant through element reflection. Changes made by
  script report the script's source location and JavaScript world. The
  validation run serves a fixture page that makes each of these changes by
  script and by DevTools input, and the verifier requires a record for each.
- Record cookie operations on a new `browser.cookie` channel. Protocol 0.23
  records `document.cookie` reads and writes with their outcome and the names
  read or the name and attributes written, Cookie Store API requests paired
  with their results by request identifier, Cookie Store change deliveries,
  and the cookie accesses the browser process observes for frames and
  navigations, including Set-Cookie response headers, with each cookie's
  attributes and Chromium's inclusion reasons. Script calls report the source
  location and JavaScript world of the call. Cookie values are never recorded.
  The validation run serves a loopback HTTP fixture page that uses each of
  these paths, and the verifier requires a record for each and requires that no
  record contains the fixture's cookie value.
- Report browser evidence that was lost instead of leaving a gap in the archive.
  Protocol 0.22 carries a `collector-omission` record on any browser channel,
  with the reason records were lost, how many were lost, and the browser process
  context when the reporter knows which process lost them. A renderer whose own
  pipe write failed holds the count per channel and states it on that channel as
  soon as a write succeeds again, where before the loss appeared only as a line
  in the bridge log. A record the recorder's event sink refused is stated the
  same way once the sink accepts records again, where before it was visible only
  as degraded collector health, which the archive does not carry. A loss a
  process never gets to report, because it is shutting down or its pipe never
  recovers, still goes unstated in the archive, which no reporter inside that
  process can fix.
- Measure the recorder's database writer, on the `postgres-session-store`
  branch. `WriterTimings` totals the time and items of each step: checking and
  buffering events, spilling, preparing a batch (reading and mapping payloads,
  resolving names and identities), opening the transaction, each table's
  binary `COPY`, waiting for identities another batch writes, and committing.
  Once a second it samples the accepted and written counts, the events in
  memory and in the spill file, the batches in flight, and the processor time
  of the app and of the `postgres` processes. The coordinator writes the
  result to `database-writer-timings.json` in the session folder when
  writing finishes. The file describes the recorder, not the recording, and is
  not stored in the database.

#### Changed

- Check the references between a recording's stored rows once, when the
  recording is completed, on the `postgres-session-store` branch. Migration
  0011 lists in `recording_references` each foreign key from a per-recording
  table to another per-recording table or to `names`, and drops it;
  `RecordingStore.CheckReferencesAsync` checks each listed reference with one
  query, and a recording with rows that refer to missing rows is stored as
  failed, with each reference and count in the reason. The time taken is
  written to `database-writer-timings.json` as `complete.check-references`.
- Store each dispatch path scope's visible path indexes as one `integer[]`
  column, on the `postgres-session-store` branch. Migration 0011 moves the
  indexes already stored and drops the table that held one row per index.
- Use .NET server garbage collection in the app, on the
  `postgres-session-store` branch.
- Take each browser evidence record's timestamp inside the evidence queue,
  with its lock held, so records enter the queue, and reach the recorder, in
  timestamp order. Before, two threads of one renderer could queue the later
  time first, and the recorder refused the second record for a time earlier
  than the record before it. Requires rebuilding Chromium.
- Skip, in the reference check, the tables with no rows in the recording,
  run more of its queries at once, and write each query's time to
  `database-writer-timings.json`.
- Gather planner statistics, with `ANALYZE`, for the tables the reference
  check reads before it runs its queries. Right after writing, the
  statistics describe none of the new recording's rows. The planner then
  chose nested loops that compared every row with every row, or, with
  nested loops disabled as an earlier revision on this branch did, merge
  joins that read every event of the recording to check a few rows.
- Start the database server with shared buffers of one eighth of the
  machine's memory, from 128 MB to 4 GB, instead of the 128 MB `initdb`
  chooses.
- Note, in `database-writer-timings.json`, what the database server was doing
  when the reference check started, the planner statistics of the tables it
  reads, and the plan of each check query that took 250 ms or more, with the
  actual rows and buffers of each step.
- Write each Chromium process's measured cost of each kind of browser
  evidence to the diagnostic log every five seconds: calls, total time, and
  longest call of each bridge entry point, the Blink work between the start
  and completion of a dispatch path or checkpoint, queue pushes that waited,
  and the writer thread's writes. The log is a diagnostic, not evidence, and
  no evidence changes. Requires rebuilding Chromium.
- Measure, in each layout checkpoint, the time spent on node fields,
  rectangles, computed-style values, values that depend on layout, generated
  text, finding pseudo-elements, and handing nodes to the bridge, with counts
  of styled elements, distinct style objects, and values, and write them with
  the other cost totals. No evidence changes. Requires rebuilding Chromium.
- Split the browser evidence writer thread's cost into building the payload,
  serializing it as JSON, and writing it to the pipe, and count the bytes
  written. No evidence changes. Requires rebuilding Chromium.
- Reuse, in each layout checkpoint, an element's computed-style values from
  its document's previous checkpoint when the element still has the same
  style object, reading again only the values Blink reports as depending on
  layout. Every tenth checkpoint of a document reads every value and writes
  the name of any property whose value differs from the reused one to the
  diagnostic log. The records are meant to be identical to reading every
  value; one Windows recording found no value that differed. Requires
  rebuilding Chromium.
- Write browser evidence from a writer thread in each Chromium process instead
  of from the thread that observed it, on the `postgres-session-store` branch.
  A synchronous write to the recorder's unbuffered pipe waits until the
  recorder reads it, which held each renderer's rendering update for the length
  of its layout checkpoint. Records go through a bounded `EvidenceQueue` that
  applies backpressure rather than dropping records, and layout checkpoint
  node payloads are built on the writer thread. Records still queued when a
  renderer is ended without shutdown are lost without an omission record. In
  one 94 s Windows recording, the median time from a layout checkpoint's start
  to its completion fell from 250 ms to 55 ms against an earlier recording of
  the same kind; the recorder's database writer then fell behind the higher
  event rate.
- Hash the event log and desktop frames while they are written instead of
  rereading them when recording stops. `NdjsonEventWriter` updates a SHA-256
  hash with each line it writes, and the desktop frame collector encodes each
  PNG in memory, hashes it, and writes those bytes. Each reports the hash to
  an `ArtifactHashRegistry` that the coordinator creates for the session and
  passes to collectors in `CollectorInitializationContext.ArtifactHashes`.
  The manifest uses a reported hash only while the file keeps the reported
  size and last-write time; other files, such as Chromium's log, WAV audio
  whose header is rewritten at close, and copied crash reports, are still
  hashed from disk at stop. Opening a recording with hash verification still
  rereads every artifact. On a 1.35 GB recording, hashing at stop took about
  1.1 s, most of it the event log.
- Stop holding every event record's text in memory during playback. Each
  timeline event now keeps the byte offset and length of its line in
  `events.ndjson`, and the event inspector reads the record from the file
  when an event is selected. Previously the complete text of every record was
  kept as a string for the whole playback session; for a recording with an
  event log of 487.8 MB, that is roughly twice the log's size in memory.
  Reading a record checks that the bytes at its location are still the same
  event, and the inspector says so if the event log changed after the
  recording was opened.
- Read `events.ndjson` as UTF-8 bytes when validating or loading a
  recording, instead of decoding each line to a string first. Two behaviours
  change. A line that is not valid UTF-8 is now reported as
  `event-json-invalid`; previously the invalid bytes were silently replaced
  and the line could pass. Lines end only at a line feed, with an optional
  carriage return before it; a carriage return on its own no longer ends a
  line. The recorder writes each record as one UTF-8 line ending in a line
  feed, so recordings it produced are not affected.
- Make moving to a new point in the playback timeline fast. The timeline used
  to redraw one rectangle for every recorded event each time the playhead
  moved, which took about 2 seconds for a recording with a few hundred
  thousand events. Events are now drawn on a layer that is rebuilt only when
  the recording, filters, zoom, pan, or control size change, as at most one
  rectangle per pixel column per channel group. Moving the playhead redraws
  only the playhead and the selection highlight. Clicking an event and
  stepping with the arrow keys use binary searches instead of scanning every
  event. Where session markers and other channels share a pixel column in
  the last lane, the marker colour is drawn on top.
- Record when the instrumented browser exits. A `browser-exited` lifecycle
  record states the exit code, the exit time Windows reports, and whether the
  recorder asked the browser to stop. An exit the recorder did not ask for
  marks the browser collector `Degraded` with a reason, shown in the collector
  list and announced to screen readers once, because the recording continues
  without browser evidence. Previously such an exit left no record, and the
  browser evidence simply stopped.
- Keep evidence of a browser that closes during a recording. Chromium's log is
  now written to `diagnostics\chromium.log` for every session, and crash
  reports in the per-session browser profile are copied to
  `diagnostics\browser-crash-reports` before the profile is deleted. The
  privacy and data-handling policy is amended: the Chromium log is on by
  default, and crash reports are an exception to the rules on cookie values and
  secrets, because they are raw process memory.
- Show when the app is busy. Starting a recording, stopping and verifying it,
  and loading or validating a recording for playback now set the wait cursor,
  show a working indicator with text in the player status bar, and raise UI
  Automation notification events, so a screen reader announces that the task
  has started and asks the user to wait, then announces the outcome. The
  indicator animates only when Windows animations are on. Error dialogs appear
  after the wait cursor clears. Seeking is not covered, because its delay is a
  blocking timeline redraw that needs to be made fast instead.
- Read the event log once when a recording stops and once when a recording is
  opened. Stopping previously parsed every record to validate the archive and
  then parsed every record again to load the player, and opening a recording
  with validation did the same. A `SessionPlaybackArchiveBuilder` now receives
  each record the validator parses, and the player uses the archive it builds.
  The app asks the coordinator to prepare playback when it stops a recording;
  the capture host does not, so headless runs do not hold the playback
  archive in memory. A record the validator cannot parse makes the prepared
  archive fail to build, as the reader fails on that record, and the app then
  loads the archive itself and reports the failure. Validation outcomes,
  reports, and the loaded archive are unchanged. On the 46 MB protocol 0.31
  validation event log, the two reads took 1.65 s and the single read 1.07 s
  on a warm Linux run.
- Hash each session artifact once at finalization. The recorder previously
  hashed every artifact when writing the terminal manifest, then reread and
  hashed every artifact again when validating it, and hashed every artifact
  twice more when validation failed and the manifest was rewritten and
  validated again. Finalization now builds the artifact inventory once, reuses
  it for any rewrite, and validates with hash verification skipped, because
  the manifest hashes were computed from the same files moments earlier.
  Skipped verification still checks each artifact's path, presence, size, and
  hash format. Opening a recording in the player still rereads every artifact
  and verifies its hash. Validator 1.3 reports `artifactHashesVerified` in
  `diagnostics/archive-validation.json`, and a report written at finalization
  states `false`. A recording with a 920 MB event log and 273 MB of frames
  previously read about 1.2 GB twice for hashing when stopped.
- State UI Automation queue loss per episode, protect focus changes and
  automation events from floods, and read element properties with each
  event. A protocol 0.30 run with Microsoft Solitaire open received up to
  1,588 UI Automation observations per second, mostly name changes on its
  text elements. The 4,096-slot queue refused 3,226 observations, including
  a focus change the application session verifier requires, and the archive
  stated the loss only as one total at stop. The collector now writes one
  `collector-omission` record for each run of refused observations, timed at
  the last refusal, with `firstDroppedAtNanoseconds`,
  `lastDroppedAtNanoseconds`, and `droppedByObservationType`. It keeps 512
  slots that only focus changes and automation events may use. It subscribes
  with a cache request, so UI Automation supplies the thirteen recorded
  element properties with each event instead of the processor reading them
  one call at a time, and each element snapshot states `propertySource` as
  `event-cache` or `current-read`. The validator accepts the earlier total
  form and checks the new fields for consistency. The application session
  validation now starts a UI Automation load source that raises 2,000 name
  changes per second on text elements while the recording runs, and fails if
  its mean rate is below 1,500 per second, since an application on the
  desktop floods UI Automation only in some states. The first run under that
  load raised 18,049 name changes at a mean of 2,003.7 per second; the
  recorder received every one raised while its collector ran, with no drop
  episode and every observation read from the event cache. See
  `docs/architecture/uia-overload-evidence.md`.
- Copy the newest arrived Windows Graphics Capture frame instead of the
  oldest queued one. The protocol 0.30 application-launched session run
  measured every copied image as 350 to 768 ms old at the poll (median
  370 ms, at 5 frames per second), consistent with a two-buffer pool that
  stays full between polls. The recorder now takes each frame as it arrives,
  keeps only the newest, and releases the rest, on a pool of three buffers.
  When no frame arrived since the previous poll it copies the previous image
  again with its original timing. Desktop frame records state
  `frameSelection` as `newest-arrived`, and each monitor image states how
  many arrived frames were released before it and whether it was reused. The
  archive validator accepts earlier archives without these fields. The
  application-launched session verifier checks per-monitor image order and
  reuse, and reports image age separately for new and reused images. See
  [the WGC newest-frame selection note](docs/architecture/wgc-newest-frame-selection.md).
  Stop rejecting a monitor image whose composition time is later than its
  dequeue time. The first Windows run failed on that protocol 0.30 rule: every
  image's `SystemRelativeTime` was 12.2 to 15.5 ms after the recorder took the
  frame, on a 60 Hz grid, with an exact clock conversion. The
  `desktop-monitor-frame-composed-after-dequeue` error code is retired; both
  times are still recorded. Validated on Windows at `9ab8c5f`: all 43 images
  were new, `capturedAt` minus composition time fell from a median of 370 ms
  to -7 ms (range -17.7 to 4.2 ms), 14 of 14 presented checkpoints had a
  candidate image, and the median candidate lag after presentation fell from
  167 ms to 117 ms.
- Schedule the validation fixture's page-lifecycle timers from the harness
  instead of at page load. A page's visibility while it loads depends on when
  Chromium shows its window, so the fixture used to record its lifecycle
  schedule in whichever visibility state the desktop happened to be in, and a
  run whose window was occluded during load failed in the verifier with a
  message about a timeout that was not scheduled while the fixture was visible.
  The fixture now exposes a scheduling function, and the validation script
  activates the fixture target, raises it, requires the page's own reported
  visibility, schedules the timers, and only then hides the page. The schedule
  is recorded while visible and the callbacks enter while hidden by
  construction. A page that cannot be made visible now fails immediately with a
  message naming the window state as the cause. The default capture duration is
  25 seconds so a slow launch still leaves room for the lifecycle phase.
- Validate the payloads on the `browser.lifecycle` and `browser.accessibility`
  channels. Both channels carried records the archive validator did not check,
  so a malformed payload on either one passed validation silently. The two
  lifecycle payloads and the three accessibility checkpoint payloads are now
  closed shapes, an accessibility checkpoint must name a renderer process and
  the Chromium document token it serialized, and a `collector-omission` record
  on either channel is checked like the omissions on the other browser channels.
  The validator states only what the bridge and the receiver already guarantee,
  because a validator stricter than its emitters would fail whole runs.
- Correct the documented account of a rejected browser connection. A failed
  authentication or handshake writes no lifecycle record. The receiver states
  the rejection as a `collector-omission` record with the reason
  `browser-connection-rejected` on the `browser.listener` channel, which is what
  the code does and what the archive contains.
- Fail a reference validation run that lost evidence. The run reports
  `OMITTED_EVIDENCE_RECORDS`, `SINK_REFUSED_EVENTS`, and
  `OTHER_OMISSION_RECORDS`, and a lost record in either of the first two fails
  the run, because a reference run must be lossless. An omission that does not
  report a lost record, such as a rejected connection, is reported without
  failing the run. The verifier reports `EvidenceOmissionRecords`,
  `OmittedEvidenceRecords`, and `EvidenceOmissionReasons` without failing,
  because a stated omission is a true account of what happened.
- Stop printing a capture-job error record that reports nothing, including the
  one that carries its own category line as its message. A blank line the
  browser writes to standard error becomes a native-command error record, and
  because an error record cannot carry an empty message the remoting wrapper
  substitutes the record's category line, so the record arrives with the message
  `NotSpecified: (:String) [], RemoteException`. The earlier suppression tested
  for a blank message and therefore printed this record, which reads like a
  failure in a run that passed. A record whose message is blank, or is its own
  category line, is now counted and the count is reported.
- Stop printing a capture-job error record that carries no message. Such a
  record renders as a bare category line, which reads like a failure in a run
  that passed and made a real failure harder to see. A record with no message is
  counted and the count is reported, so nothing is dropped without being stated.
- Account for every recorded DOM transition in the reference verifier instead of
  reporting a bare uncovered count. Each uncovered transition is classified as
  one in a document that completed no delivery pass, or one recorded after the
  last transition its own document's passes claimed, and the two classes are
  required to sum to the reported total. A transition inside the span its
  document already claimed is a hole in the coverage, and two passes claiming
  one transition are an overlap, and both now fail a run. A run reports
  `CoveredTransitions`, `UncoveredTransitionsWithoutPass`,
  `UncoveredTransitionsAfterLastPass`, and `UncoveredTransitionDocuments`. A
  reference run measured 448 recorded transitions with 248 covered and all 200
  uncovered transitions in the three documents that completed no pass, which
  confirms by measurement the explanation previously given in prose.
- Read the background DevTools target the same way as the target list. Windows
  PowerShell 5.1 does not enumerate a JSON array from `Invoke-RestMethod`, and
  the created target identifier is now required to be a scalar string, so a
  response shape other than a single target fails where it happens instead of
  activating a target that does not exist.

#### Fixed

- Hide browser events from the playback timeline when the Browser filter is
  cleared. The timeline treated every channel without its own lane colour as
  another channel, so browser events stayed drawn while Other was selected,
  although the filter summary no longer counted them. The window now gives
  the timeline the exact set of channels it shows.
- Keep the UI Automation collector running when an event's element is gone
  before its cached properties are read. The cached read did not catch
  `ElementNotAvailableException`, so one such event ended the record stream
  and failed the session; a Blink validation run on September 25, 2026 at
  commit `dabe8ff` recorded no UI Automation events after 5.75 seconds of a
  48.8 second session. The element is now read again, and the record states
  `element-not-available` when that read also fails.
- Include `browser.accessibility` records in the playback Browser filter.
  They were shown only under Other.

- Wait for a free recorder pipe instance instead of failing a process that found
  the pipe busy. The recorder keeps one pending pipe instance at a time, so a
  process that opened the pipe while another process was being accepted was told
  the pipe was busy, and a single open attempt gave up: the bridge hook fails a
  process whose initialization failed, so that renderer exited, its evidence was
  absent from the archive, and nothing else in the session recorded that it had
  existed. A reference run recorded exactly this, with one renderer reporting
  that it could not connect while every sibling connected. A process now waits
  for a free instance until a 15 second deadline expires, retrying after both a
  busy pipe and a pipe that is momentarily absent, and reports the Windows error
  and the time waited when it gives up, because the previous message could not
  distinguish contention from a pipe the caller may never open. A connection
  that had to wait is recorded in the bridge startup log, and validation now
  fails when any process reports a bridge initialization or connection failure,
  which the archive validator and the deterministic verifier cannot detect
  because a process that never connected leaves no record to check.
- Stamp a collector's closing records with the session clock read when they are
  emitted rather than with the stop boundary captured before the collector's
  queued evidence was drained. A validation run whose UI Automation observation
  queue overflowed dropped 1,062 observations and reported the omission at
  23,439,242,300 ns, 0.74 ms before the last drained observation it was written
  after, so archive validation rejected the session with `event-time-regressed`,
  the session status became `failed`, and the capture host exited with code 3
  after a complete capture of 42,949 records. The stop boundary is retained as a
  floor, so a closing record can never precede the boundary or the evidence that
  preceded it, and the rule is shared by the UI Automation, foreground-window,
  desktop-frame, and audio collectors instead of restated at each call site. The
  audio collector already read the clock at emission time and now uses the
  shared rule.

#### Added

- Recorded the JavaScript world each listener callback belongs to, as protocol
  0.21. Each `browser.listener` record carries a `world` with the world kind,
  Blink's numeric world identifier, and the human readable name and stable
  identifier Blink holds for a world other than the main world, and repeats the
  world as `executionWorldId` on the record's context. The archive previously
  reported no world on any record, so a listener an extension or the inspector
  registered from an isolated world could not be told apart from one the page
  registered itself. The world is read from the callback object rather than from
  the world current at the hook, so it is the world the registration was made
  from. A listener Blink installed itself is not script based and belongs to no
  world, which is reported as a null world rather than as the main world. Blink
  holds a name and a stable identifier only for a world other than the main
  world, so both are null for a main-world registration. A world type the
  recorder does not name is reported as `other`, and a record whose world and
  context disagree fails archive validation. A page's own script always runs in
  the main world, so validation now creates a world over the DevTools endpoint
  and registers a listener in it, and the evidence verifier requires that
  registration to report an inspector isolated world whose identity its context
  repeats. Validation recorded that world with the identifier 536870914, far
  above the main world's 0 and above the range Blink uses for embedder isolated
  worlds, so a consumer must treat a world identifier as an opaque number for
  grouping rather than as a small index.
- Recorded how each listener entered Blink's listener map, as protocol 0.19.
- Recorded where every listener registration, removal, and callback
  replacement came from, as protocol 0.20. Each `browser.listener` record
  carries the script URL, script identifier, line, column, and function name
  Blink reports at the hook, with null for any fact Blink did not observe.
  Blink accepts an `addEventListener` call, an inline `on*` content attribute,
  and an `on*` property assignment through one internal registration path, so
  every registration was previously reported as `add-event-listener` and the
  archive could not distinguish a handler written in markup from one added by
  script. The form is now read from the listener object Blink created rather
  than from the call site, and a registration reports `add-event-listener`,
  `inline-attribute`, or `event-handler-property`. A form outside the schema is
  normalized to `add-event-listener`, because an out-of-schema value would fail
  archive validation for the whole session rather than for one record.
- Recorded a replaced listener callback as `listener-callback-replaced`.
  Assigning an `on*` property over a registration an inline attribute or an
  earlier assignment established makes Blink swap that registration's callback
  and return, so neither the add hook nor the remove hook runs and the archive
  would keep reporting the form of a callback Blink no longer holds. The record
  carries the unchanged listener identity together with the form of the callback
  Blink now holds. The deterministic Blink fixture exercises an inline `on*`
  content attribute, an `on*` property assignment, and a reassignment over an
  existing attribute registration.
- Recorded listener and dispatch evidence for EventTargets that are not Nodes,
  beginning with the window, as protocol 0.18. The Blink listener hooks
  previously recorded a registration, removal, or invocation only when the
  EventTarget was a Node, so a `window.addEventListener` call produced no
  evidence at all and a composed path stopped one entry short of where Blink's
  own path ends. Every listener and dispatch target reference now reports a
  `kind` of `node`, `window`, or `other`, the Blink interface name the target
  reports for itself, recorded as observed rather than as a cross-version
  identity because that token has changed between Chromium revisions, and a
  process-local `targetId` for a target that is not a Node, and reports a null `nodeId` where no DOM node exists. The window entry
  in a composed path is taken from Blink's own `WindowEventContext`, which is
  present exactly when Blink will run window listeners for that event, so the
  recorded path ends where Blink's does rather than where the recorder guesses.
  A target identifier is minted from the address Blink uses for that target in
  that renderer process; it is valid for the lifetime of that process and must
  never be compared across processes. The archive validator enforces the
  identity rule for each kind instead of inferring it, and the deterministic
  fixture now registers a window `click` listener plus a window `resize`
  listener it then removes. Worker global scopes, inline attributes,
  event-handler properties, isolated-world identity, source location, and
  dispatches whose original target is never a Node, such as `XMLHttpRequest`
  progress events, remain outstanding.
- Made the bridge's protocol rejection name both versions. A mismatch was
  reported as "Recorder protocol version is not supported.", which does not say
  which version the application sent or which one the browser requires, so an
  operator could not tell which half of the pair was stale. The rejection now
  names the received version and the required version and states that the two
  were built from different revisions. The received value arrives from outside
  the process, so it is bounded to 32 characters and reduced to printable ASCII,
  and the data-handling policy records it as the single bootstrap field the
  bridge diagnostic log may contain.
- Made the browser report the evidence protocol version it was built with, and
  made the recorder refuse a mismatched pair before launching it. Started with
  `--a11y-recorder-print-protocol-version`, the browser writes
  `a11y-recorder-protocol-version=<version>` to standard output and exits with
  `0xA11C` before any window or profile work, and the recorder rejects the
  session with `instrumented-browser-protocol-mismatch` when that version
  differs from the one it speaks, naming both versions and the executable. The
  binary is asked rather than a file placed beside it, because a manifest can be
  separated from the executable it claims to describe. A browser built before
  the query existed ignores an unknown switch and would start normally, so the
  query passes `--no-startup-window`, uses a throwaway profile, is bounded by a
  timeout, and terminates the process tree on expiry; its version is then
  unknown, which is not read as agreement and does not block a session, since
  the bridge still rejects a mismatched bootstrap and names both versions.
  `integrate.py` fails the build if the patched hook does not answer the query,
  and `scripts/Test-BrowserProtocolQuery.ps1` drives a real browser to check
  that the answer, the exit code, and the absence of a started browser all hold.
- Added `scripts/Test-BridgeFailureReporting.ps1`, which provokes a bridge
  initialization failure in the instrumented browser instead of waiting for one.
  A successful recording proves nothing about failure reporting, so the check
  starts the browser twice with no pipe server: once with an unsupported
  bootstrap protocol version, which is the shape of a published application that
  is older than the browser it starts, and once with the supported version, which
  reaches the connection attempt. Both must exit with the bridge initialization
  failure code and record a reason behind the marker the recorder searches for,
  and the two reasons must differ, so a reason that identifies nothing fails the
  check. The expected exit code, marker text, and supported protocol version are
  read from the native and managed sources, so the check also fails if the two
  sides of that contract ever disagree.

#### Changed

- Upgraded a listener hook in an existing Chromium checkout by rewriting the
  region the hook introduced instead of matching a remembered copy of its text.
  The integration script located the innermost block enclosing the single bridge
  call and replaced it, so a checkout holding a body no revision of the script
  records is still upgraded and the script no longer has to carry a copy of
  every body it has ever written. A block containing another bridge call, or one
  that opens on an upstream Chromium function signature, is refused rather than
  replaced.

#### Fixed

- Made a failed browser bridge report itself. A recorder-launched browser whose
  bridge could not initialize returned `content::RESULT_CODE_NORMAL_EXIT`, so the
  recorder saw exit code 0 inside its startup window and could report only
  "exited during startup with exit code 0". A failed bridge was therefore
  indistinguishable from a browser that started and closed, and the reason was
  reachable only by preparing `A11Y_RECORDER_BRIDGE_LOG_FILE` before the run,
  which the application never did. The instrumented browser now exits with
  `kBridgeInitializationFailureExitCode`, the recorder sets a per-session bridge
  log under `diagnostics\browser-bridge.log` for every browser it launches while
  preserving a value set by a validation harness, and the launch failure names
  the bridge failure and quotes the recorded reason. When no reason was recorded,
  the message says so and gives the path rather than implying one. `integrate.py`
  migrates an already-patched checkout onto the current hook body by replacing
  the whole region the hook introduces, because matching an earlier body
  verbatim requires anticipating every shape ever written: the first attempt at
  this change carried a verbatim copy of the previous body and failed on a
  checkout patched two revisions earlier, whose body predated the bridge
  diagnostic as well as the exit code. Integration still fails if the resulting
  hook would not return the failure code.
- Recorded Chromium's role name on every protocol 0.17 accessibility node and
  moved role verification onto that field. The first reference run of the
  accessibility slice failed because the verifier searched the readable
  serialized properties for `role=button`, which Chromium never emits: its
  `AXNodeData` debug string writes the role as a bare token, as in
  `id=32 button COLLAPSED FOCUSABLE`. The assertion could not have passed on any
  build, while the underlying capture was correct. Node records now carry
  `roleName` from `ui::ToString`, the managed payload contract carries the field
  in the same change so ingest does not reject the payload, and the verifier
  requires a role name on every node. The numeric role is retained as observed
  renderer state but is not a cross-version identity, and no consumer parses a
  role out of the debug string.
- Updated the recorder's managed browser payload contracts to the protocol 0.16
  fields. Evidence ingest rejects unmapped members and the receive loop closes
  the pipe of a process whose payload is rejected, so the stale contracts cost
  the rest of each renderer's evidence: the first 0.16 capture recorded 203
  events where the comparable 0.15 capture recorded 18,097, with four rejected
  connections and 221 failed evidence writes. Ingest of every DOM payload shape
  is now covered by a platform-neutral test, since the receiver test that
  exercises a live pipe does not run on every platform.
- Made the deterministic verifier's checkpoint-to-document correlation
  independent of record arrival order. A renderer finishes parsing before the
  browser process records the commit, and the merged archive can carry either
  order, so the previous single pass failed a correct archive whenever the
  renderer won that race. Correlation now resolves against every committed
  document identity, which keeps the process-mismatch and ambiguity checks
  without depending on a timing artifact.

#### Changed

- Reversed the join between an attribute or character-data transition and the
  DOM checkpoint around it, as protocol 0.16. A transition now carries its own
  `transitionId`, and a completed checkpoint reports the count and the first and
  last identity of the transitions it covers for that document. Protocol 0.15
  had the transition name the checkpoint its delivery pass was expected to
  produce; reference-platform validation recorded 200 of 452 transitions naming
  a checkpoint that was never produced, because a document can be created,
  mutated, and discarded before any delivery pass runs. A checkpoint can only
  name transitions that already happened, so no record references absent
  evidence, and a transition that no checkpoint covers is stated by omission.
  The archive validator rejects a half-stated coverage range, and the reference
  verifier reports how many recorded transitions no checkpoint covered.

#### Added

- Added protocol 0.15 bounded attribute and character-data evidence. Renderer
  DOM checkpoints now emit the attribute state of every element they record,
  and the recorder bridge accepts attribute and character-data transitions that
  name the specific attribute or text a coalesced checkpoint cannot recover.
  Values are recorded verbatim up to a reported length limit, and every record
  states whether it was truncated so a partial observation is never mistaken
  for a complete one.
- Added strict validation of attribute and character-data evidence, including
  the change-type invariant that an added attribute has no previous value and a
  removed attribute has no current value, and the truncation invariant that a
  reported length exceeds the recorded string only when truncation is declared.
- Added protocol 0.14 deterministic browser-renderer document correlation.
  Committed navigation evidence and renderer DOM checkpoints now carry
  Chromium's shared document token, and committed navigation records identify
  the hosting renderer process.
- Added strict validation for committed-navigation correlation fields and DOM
  checkpoint document tokens.
- Added deterministic validation of same-document identity stability,
  main-frame and subframe token separation, and rejection of stale or
  process-mismatched DOM checkpoint mappings.
- Added protocol 0.13 coalesced post-mutation DOM checkpoints. Structural
  child-list changes queue affected documents through Blink's mutation
  delivery microtask machinery without requiring page-created observers.
- Added deterministic verification of one later checkpoint for the same
  renderer document, distinct checkpoint identity, chronological ordering,
  and the expected element-plus-text structural difference.
- Serialized browser evidence sequence allocation with event-sink submission
  across concurrent browser and renderer connections, preventing later
  sequence numbers from overtaking earlier records under checkpoint load.
- Declared the existing `browser.navigation` and new `browser.dom` channels in
  the instrumented-browser collector descriptor and session manifest.
- Updated the
  [DOM checkpoint evidence model](docs/architecture/dom-checkpoint-evidence-model.md)
  with the post-mutation trigger, coalescing semantics, and explicit limits.
- Added protocol 0.12 `browser.dom` evidence for a bounded structural
  checkpoint at Blink's parser-complete boundary.
- Added streamed checkpoint start, preorder node, and completion records with
  stable node and parent identities, explicit node limits, and truncation
  state. Text content and attributes remain excluded.
- Added strict archive validation, idempotent Chromium integration coverage,
  deterministic fixture verification, and a
  [DOM checkpoint evidence model](docs/architecture/dom-checkpoint-evidence-model.md).
- Validated protocol 0.12 end to end on the reference Windows platform across
  2,236 events and 81 artifacts with no dropped records or network-service
  crashes. The selected fixture checkpoint contained 36 nodes and was not
  truncated.
- Added protocol 0.11 frame and page identity for all navigation boundaries,
  including explicit Chromium frame type, primary-page membership, root page
  identity, direct parent identity, and parent-or-outer-document identity.
- Added a deterministic same-origin child-frame fixture, strict relationship
  validation, integration coverage, and an explicit
  [frame and page identity evidence model](docs/architecture/frame-and-page-identity-evidence-model.md).
- Added protocol 0.10 `browser.navigation` evidence for primary-main-frame
  navigation starts and completions at Chromium's browser-process
  `WebContentsImpl` boundaries.
- Added stable page, frame, navigation, and committed-document correlation,
  including explicit cross-document and same-document classification.
- Added a deterministic same-document fixture, strict archive validation,
  idempotent Chromium integration coverage, and an explicit
  [navigation and document identity evidence model](docs/architecture/navigation-document-identity-evidence-model.md).
- Validated protocol 0.10 end to end on the reference Windows platform across
  1,860 events and 81 artifacts with no network-service crashes. The run
  preserved page, frame, and committed-document identity while assigning
  distinct navigation identities to cross-document and same-document commits.
- Added protocol 0.9 `browser.scheduler` evidence for authoritative
  task-queue wake-up deferral decisions at Blink's task-queue throttler
  boundary.
- Added a deterministic hidden-page scheduler fixture, archive contract
  coverage, idempotent Chromium integration tests, and an explicit
  [scheduler decision evidence model](docs/architecture/scheduler-decision-evidence-model.md).
- Preserved timer `throttled` values as null because protocol 0.9 does not
  claim task-to-timer causality.
- Validated protocol 0.9 scheduler-decision evidence end to end on the
  reference Windows platform. The validated archive accepted 658 events and
  81 artifacts, recorded a `frame-throttleable` queue decision with
  `background-intensive` throttling at the `task-queue-throttler` boundary,
  dropped no records, and reported no network-service crashes.
- Added protocol 0.7 evidence for accepted web-exposed
  `requestIdleCallback` schedules, callback entry with the observed
  `IdleDeadline.didTimeout` value, and explicit `cancelIdleCallback`
  cancellation.
- Added deterministic idle-callback fixture coverage, archive contract
  coverage, idempotent Chromium integration tests, and end-to-end verification
  assertions for one timed-out callback and one explicitly cancelled callback.
- Added protocol 0.6 evidence for accepted web-exposed
  `requestAnimationFrame` schedules, callback entry, and explicit
  `cancelAnimationFrame` cancellation.
- Added deterministic animation-frame fixture coverage, archive contract
  coverage, idempotent Chromium integration tests, and end-to-end verification
  assertions for one fired and one cancelled callback.

- Browser-to-child recorder capability propagation for renderer processes
  using inherited read-only shared memory.
- Independent child-process authentication and clock synchronization.
- Browser parent process and Chromium child process identifiers in lifecycle
  evidence.
- Initial Blink Node listener-registration evidence with resolved capture,
  passive, and once options.
- Initial Blink dispatch-start evidence with stable document and node
  references.
- Correlated listener-removal, listener-invocation, and dispatch-completion
  evidence with stable listener and dispatch identifiers.
- Ordered Blink Node propagation paths, listener current targets and phases,
  and cumulative propagation-stop state.
- Correlated Blink Node default-event-handler evidence that distinguishes
  handler invocation from event-handler suppression, prior handling, and
  ineligible untrusted events without claiming a visible browser effect.
- Correlated Blink window timeout and interval evidence for accepted
  scheduling, callback entry, and explicit cancellation, with stable timer
  identifiers and conservative unknown values for unobserved throttling,
  lifecycle state, and callback location.
- A deterministic listener and dispatch fixture plus an archive evidence
  verifier for Windows validation.

#### Fixed

- Fixed deterministic Blink validation aborting when a native tool wrote
  progress output to stderr. Python's unittest runner reports progress and its
  summary on stderr even when every test passes, which PowerShell converted
  into a terminating error under a redirected or transcribed run. Step success
  is now decided only by the process exit code.
- Fixed protocol 0.14 integration of Chromium checkouts already patched at
  protocol 0.13. Committed-navigation, parser-complete DOM checkpoint, and
  post-mutation DOM checkpoint hook bodies are now replaced in place instead
  of being treated as already integrated, which previously left stale call
  shapes against the updated bridge header and failed the instrumented
  Chromium build with argument-count errors.
- Added integration coverage that patches fixtures carrying the protocol 0.13
  hook bodies and asserts both the upgrade to document-identity hook bodies
  and unchanged output on a second run.
- Fixed native progress output appearing as a PowerShell error block in
  otherwise passing validation transcripts. Step output now merges stderr into
  the success stream and renders each record as text, so unittest progress dots
  and build-tool notices read as plain lines. A nonzero exit code still fails
  the step.
- Added a proposed
  [DOM attribute and text evidence model](docs/architecture/dom-attribute-and-text-evidence-model.md)
  for protocol 0.15. Attribute values and character data are recorded verbatim,
  bounded only by a per-record length limit that reports truncation, so observed
  DOM state can be compared against what assistive technology exposed. The
  document also specifies attribute-transition records, which survive checkpoint
  coalescing, and the deterministic validation that must assert exact string
  equality with known fixture values. Nothing is implemented, and one decision
  is recorded as open.
- Added recorder bridge signature verification to Chromium integration.
  Integration now parses the declared parameter count of every exported bridge
  entry point and fails when a hook template or an already-patched Chromium
  source calls one with a different number of arguments. Presence guards keyed
  on a symbol name cannot distinguish a superseded hook body from a current
  one, so this reports the mismatch at integration time with the file, line,
  and expected argument count instead of surfacing it as a Chromium build
  failure. Integration also fails when a superseded hook template is declared
  but never wired into an in-place upgrade.

#### Changed

- Validated recorder bridge signature verification end to end on the reference
  Windows platform at revision `b7fd67b`. Integration reported no disagreement
  between any call site in the already-patched checkout and the bridge header,
  and the run verified 9,007 events and 81 artifacts, a valid session archive,
  and zero network-service crashes.
- Validated protocol 0.14 browser-renderer document correlation end to end on
  the reference Windows platform at revision `4b3d436`, with committed
  navigation document identity, parser-complete DOM checkpoints, and coalesced
  post-mutation DOM checkpoints verified across 9,006 events and 81 artifacts,
  a valid session archive, and zero network-service crashes.
- Made deterministic lifecycle validation wait for an explicit fixture-ready
  signal before moving the page into the background, preventing the hidden
  transition from racing listener registration.
- Unified protocol 0.11 page and frame identity in the canonical `frame-N`
  namespace. Main-frame records now carry equal `pageId` and `frameId`
  values, while subframe records reuse their root main frame's identity as
  `pageId`.
- Made timer delay values nullable in the native bridge so animation-frame
  evidence does not claim a requested or effective delay.
- Restricted inherited Chromium recorder bootstrap distribution to renderer
  processes. GPU and utility processes are excluded until dedicated evidence
  hooks require them, preventing the recorder from destabilizing Chromium's
  network-service utility process.
- Made deterministic Blink validation fail explicitly if Chromium reports a
  network-service crash, and allowed 15 seconds by default for clean browser
  startup and fixture dispatch.
- Validated renderer bootstrap, listener registration, dispatch start, and
  archive integrity end to end on the reference Windows platform with 371
  events, 81 artifacts, and zero network-service crashes.
- Browser launch now rejects an elevated recorder process with an actionable
  diagnostic. This preserves Chromium's least-privilege boundary and avoids
  losing the inherited standard-input bootstrap during Chromium's Windows
  de-elevation relaunch.
- Browser launch now fails with Chromium's exit code when the process
  terminates during the startup-stability window instead of leaving the
  browser collector incorrectly marked healthy.
- Advanced the browser evidence protocol to version 0.2.
- Restricted accepted browser evidence connections to browser and renderer
  process types with required process correlation metadata.
- Replaced the child-launch handoff's module-local static dependency with a
  browser-process metadata marker so `chrome.dll` and `content/browser` share
  the same read-only shared-memory capability. The marker contains no
  authentication token and is removed from child environments.
- Added opt-in Chromium file logging through
  `A11Y_RECORDER_CHROMIUM_LOG_FILE` for diagnosing early browser and child
  process startup failures.
- Added opt-in native bridge tracing through
  `A11Y_RECORDER_BRIDGE_LOG_FILE` for failures that occur before Chromium's
  normal logging system is initialized, including child-launch hook entry and
  early-return diagnostics.
- Moved Windows child bootstrap attachment to Chromium's shared child-launch
  sequence and made integration remove both historical forms of the obsolete
  platform-local hook.
- Converted the native recorder bridge to an exported Chromium component so
  renderer startup and Blink core share one process-local client.
- Serialized evidence-pipe writes within each Chromium process.
- Advanced the browser evidence protocol to version 0.3 for `currentTarget`
  and populated `composedPath` evidence.
- Advanced the browser evidence protocol to version 0.4 for strict
  default-event-handler decision evidence.
- Advanced the browser evidence protocol to version 0.5 for correlated window
  DOM timer lifecycle evidence and nullable throttling state.
- Advanced the browser evidence protocol to version 0.7 for correlated
  web-exposed idle-callback lifecycle evidence and nullable `didTimeout`.
- Advanced the browser evidence protocol to version 0.9 for queue-level
  scheduler wake-up deferral evidence.
- Advanced the browser evidence protocol to version 0.10 for browser-process
  navigation and committed-document identity evidence.
- Advanced the browser evidence protocol to version 0.11 for subframe and
  non-primary page identity.
- Preserved propagation flags observed during listener execution because Blink
  may clear them before the dispatch-completion hook runs.
- Validated the propagation slice end to end on the reference Windows platform
  with 476 events, 81 artifacts, zero dropped records, and zero network-service
  crashes.
- Validated protocol 0.4 default-event-handler evidence end to end on the
  reference Windows platform with 597 events, 81 artifacts, zero dropped
  records, and zero network-service crashes.
- Validated protocol 0.5 window timeout and interval evidence end to end on the
  reference Windows platform with 632 events, 81 artifacts, zero dropped
  records, and zero network-service crashes.
- Validated protocol 0.6 web-exposed animation-frame evidence end to end on the
  reference Windows platform with 1,594 events, 81 artifacts, one fired
  callback, one explicitly cancelled callback, and zero network-service
  crashes.
- Validated protocol 0.7 web-exposed idle-callback evidence end to end on the
  reference Windows platform with 629 events, 81 artifacts, one timed-out
  callback entry, one explicitly cancelled callback, and zero network-service
  crashes.
- Replaced the animation-frame callback hook's formatting-sensitive DevTools
  trace anchor with a callback-invocation anchor and regression coverage for
  current and older Chromium source shapes.

## 0.1.0 - 2026-09-18

The first development baseline of the Windows Accessibility Session Recorder.
This source release establishes the tested recorder, session, playback, and
instrumented Chromium connection foundation for subsequent evidence
instrumentation.

### Included

- A shared monotonic session clock, append-only event storage, manifest
  finalization, and archive validation.
- Raw keyboard and mouse input capture.
- Foreground-window and process observation.
- Desktop frame capture using Windows Graphics Capture with a GDI fallback.
- Microphone and system-audio capture.
- Windows UI Automation event capture.
- An accessible WPF recording and synchronized playback interface.
- An authenticated local Chromium bridge with bootstrap, protocol framing,
  browser-process connection, clock synchronization, and lifecycle evidence.
- Versioned event, manifest, and browser evidence contracts.
- Automated Windows build and test coverage in GitHub Actions.

### Validation baseline

- Windows 10 22H2, build 19045, x64.
- .NET SDK 10.0.401 and runtime 10.0.12.
- Chromium 156.0.8065.0 built with the Chromium Clang toolchain.
- Instrumented Chromium connection recording completed with 92 accepted
  records and no dropped records.
- The resulting session completed archive validation with 77 artifacts and no
  validation issues.
- The focused browser receiver tests passed, 2 of 2.
- The release commit passed the repository's Windows CI workflow.

See the
[Chromium connection validation record](docs/validation/chromium-connection-2026-09-18.md)
for the detailed environment, procedure, evidence, and scope boundary.

### Known limitations

- This is a source baseline and does not include packaged application or
  Chromium binaries.
- Child-process capability distribution is not implemented.
- Renderer and Blink evidence hooks are not implemented.
- Listener registration, dispatch, browser default-action, timer, cookie,
  DOM, accessibility, network, and compositor evidence are not yet recorded.
- Representative NVDA, JAWS, and Narrator validation remains outstanding.
- Touch and gesture coverage remains under investigation.
