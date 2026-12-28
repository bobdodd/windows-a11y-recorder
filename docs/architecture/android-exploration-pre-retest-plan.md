# Android exploration: plan before the next phone test

This plan lists the outstanding work and how it is tested on the phone: three paid rounds on the explore fixture, F6 to F8, each after its own phases, then the real app. It brings together:

- the 36 open issues in the [issue ledger](android-exploration-issue-ledger.md);
- Rules A to D and the build order of the [F5 failure review](android-exploration-failure-review-f5.md);
- the cause groups G1 to G9 and corpus checks K1 to K8 in [issues grouped by cause](android-exploration-issue-groups.md);
- the additions HR1 to HR23 of the [fixture hazard review](android-explore-fixture-hazard-review.md);
- the order of work in the [rule register](android-exploration-rules.md).

Nothing here is built yet. Each phase lists its ledger issues, so every open issue has a place. The phases are built in the order of the rounds: 0, P, 1 and 2 before F6; 2b, 3 and 4 before F7, starting with 2b; 5 and 6 before F8. Phase 7 is split between the rounds.

## Ground rules for all phases

1. The tree is never used alone. Every input is placed from the model's reading of the screen picture, matched to the tree where they agree, and judged by its outcome. Where they disagree, the picture reading is used and the disagreement is reported.
2. No tap or drag lands on a map for now. The model's reading decides whether a drawing area shows a map. Map handling is later work.
3. Every fix is a general rule for any app. None names the fixture or the real app.
4. Tests come first, and each fails on the current main before the fix.
5. Each phase ends with the full test suite showing no new failures (the Linux baseline is 173), and a replay difference report on F1 to F5 and the real-app recordings in which every difference is explained.
6. One local commit per phase, after your review. Pushes only on your approval, after a fetch check.

## Changes to earlier plans

Three earlier plans need changing to fit ground rule 1. These are corrections, not new work.

- **F5 Rule A2 (the point is on top).** It checks the tree's touch routing, then the picture for panels and dimming. Under the ground rule, what is on top comes from the model's reading. The tree check stays only as a veto that can refuse a tap, never allow one.
- **F5 Rule C1 (one measure for put-backs).** It measures items with nodes by the tree alone. Under the ground rule, the picture must agree, so a moved part with no node, such as a sheet's handle, is also seen.
- **The register's step-naming rule.** It names a step's target as the item on top by the tree's drawing order. It becomes the model's reading at the point, with the tree's words where they agree (HR2).

One error of mine was corrected in the hazard review: HR8 had the wrong reference for a put-back. It now matches F5 Rule C0, the layout the investigation started from (L60). The hazard review's additions were also renamed from A1 to A23 to HR1 to HR23, so they are not confused with Rule A's sub-rules A1 to A3. Both changes are uncommitted.

## Phase 0: records and predicted issues

Before any code, so each later fix has an issue to close.

- Add a ledger status "Predicted, not seen on the phone" (decided 25 Dec), so the exploration's failures are predicted, not only reacted to. A predicted issue counts as open. It keeps its number when a round shows it, and its status then says which round. The ledger's counts give predicted issues separately.
- Add the new hazard-review findings to the ledger with that status, except where a recording already shows them:
  - a route tap through the raised sheet onto a covered button (HR3; inferred);
  - a menu or row tap sent within the drawer's closing animation (HR15; inferred);
  - steps naming a holder "Unlabelled" though it shows words (HR2; observed in F5, so an ordinary issue);
  - a map drawn with no surface node, which today's L27 rule cannot see (HR22; checked in code);
  - a close control the tree does not show as one, such as an X with no node, is not found as a way off (HR18; checked in code).
- Record in the ledger that the cause of L28 and L29 is now checked in code: the tap-outside rule counts the drawer's backdrop as a control behind the drawer, and the map under it as drawn content.
- Add the two decisions of 25 Dec to the register: the drawing area and map distinction, and where a tap outside a panel may land.
- Correct the fixture's README and code comment: the drawer's backdrop has a node (HR16).

## Phase P: prompt caching (first, decided 25 Dec)

Every model question in the Explore app goes to the complex vision model. Before Phase P the model client sent no caching instruction, so every call paid the full input price (checked in code before the first part was built: the client read the cache token counts from the answer, but never asked for caching). Caching comes before the other phases, to lower the cost of the phone rounds and of re-asking the replay corpus.

- Use the question order chosen on 19 Dec: fixed system text, then the project description and a cache point, then the known places (without the per-place picture notes that change at almost every decision) and a cache point, then the current screen, then this question's pictures, with the question last.
- Add a third cache point after the screen only when more than one question will be asked about that screen.
- All questions about one screen share one answer schema, because the schema is cached ahead of the rest.
- Report the cache reads and writes per question and per run, from the counts the client already reads, so the saving is measured, not estimated.
- Tests, with a stub server: the order, the cache points, a question that changes only after the last cache point, and the counts in the report.
- The offline estimate on the 18 Dec real-app run was about 21% less for placement questions (inferred from measured cache reads on another route to the model). The recorder's own client must confirm it.

Status on 25 Dec: all five parts are built and pushed to `main`, each as a commit of its own (see [cloud models](cloud-models.md), "As built: prompt caching in the request"):

1. **The request and the answer** (`25f9243`). A request may be sent in parts in a set order with up to 4 cache points; a request not in parts is sent byte for byte as before; the answer's cache reads and writes are read apart. Checked by unit tests against a stand-in for Anthropic.
2. **Placement** (`ff0f010`). Asked in the 19 Dec order, with cache points after the description and after the known places in words, and the reference pictures with their state notes after both. Checked by unit tests.
3. **Model use per question and per run** (`066c537`). Recorded in each question's note "ended" in the recording, and per run, overall and by kind of question, in a last note and the exploration report's summary: input tokens with the cache reads and writes within them, and output tokens, as the service counted them. The tally checked by unit tests; the app's wiring checked by building it.
4. **The cost estimate** (`8219c98`). Each question's note and the run's totals give an estimated cost at the profile's prices, with the cache reads and writes at the cache prices of 25 Dec, beside what the same answers would have cost with no prompt cache. Checked by unit tests; the app's wiring checked by building it.
5. **The other Explore questions** (`44766f7`). Screen understanding, route control, moving content, picker and focus order have a cache point after the project description; discovery and the list question, which have no description, have one after their instructions. What changed from one ask to the next moved out of their instructions into the input after the cache point. Checked by unit tests, which fail with the order forced off; the app's wiring checked by building it.

- **The old forms, for replay.** Each question without the caching order is byte for byte as before, pinned by hashes taken on the code before each change, so the stored answers of past recordings are still found. The replay tool asks in the old forms unless given `--cached-order`, which covers placement and screen understanding in the shadow replay and focus order in the focus replay; the other questions are not kept in recordings and are not replayed. The live Explore app always asks in the new order.
- **Not built.** The third cache point after the screen: placement asks one question per screen. One shared answer schema: each kind of question has its own instructions and schema, so questions of different kinds share no cached start.
- **Measured on 25 Dec**, on one exploration of the Explore Fixture of about 5.5 minutes, stopped by hand, with the build of `63e1b8a` (observed from the recording's notes; the costs are the recorder's estimate from the service's counts at list prices, not the bill, and the arithmetic was checked by hand). 20 questions: 125,535 input tokens, of which 39,117 read from the cache and 14,483 written to it, and 10,911 output tokens; US$0.5862 against US$0.7204 with no prompt cache, about 19% less in all and about 27% less on the input. The output, about 30% of the cost with no prompt cache, is not cached. Placement was about 26% less (US$0.2996 against US$0.4041), above the 21% estimated offline on 18 Dec: every ask after the first read the 2,481 tokens up to the description, and the known places too when they had not changed since the last ask; after a place was added or described, only the known places were written again. Screen understanding (a 2,198-token start), picker (1,044) and discovery (958) wrote once and read at every later ask, about 16%, 12% and 9% less. Focus order, asked once, only wrote, and cost about 3.5% more. See [cloud models](cloud-models.md), "Measured on 25 December".
- **Not settled.** The list, route control and moving content questions were not asked in that run, so their caching is not measured. The cached starts estimated from length before any was sent were low by about half: the measured starts were about 1.6 to 2.3 times the estimates, so picker and discovery, estimated at about 490 to 600 tokens, are well over Anthropic's 512-token minimum, not near it. Route control and moving content, estimated at up to 600, are likely over it, and the list question, estimated at 240, may be either side of it (inferred, not measured). The focus question's cache is read only when the same passes ran as at the last ask (checked in code). A question asked less often than every five minutes pays the write price with no read, as focus order did in that run.

The new order changes every question's hash, so the replay corpus's stored answers must be asked again, and the replay must score as before. Phase 1 may also change what the model is asked. So the corpus is re-asked once, after Phase 1's question changes, not after each phase. This is the plan's one paid step before the phone. Its cost is stated before it runs.

## Phase 1: the shared means

Everything later uses these three things, so they come first and are tested on their own.

1. **The model's reading of a place.** It is laid out in the Phase P question order. At each investigation, the model already judges overlays, whether they are modal, and what hides each focus stop (observed in the F5 report). This step makes that reading a stored record for input: the panels, cards, sheets and backdrops it sees, the controls they cover, and each drawing area marked map or not (HR12, HR22). Tests use stub model answers. No new model question is added if the existing answers can carry it. If they cannot, the extra question and its cost are stated before it is built.
2. **Picture relocation** (F5 build step 1). One function finds a box from an earlier picture in the current one, by its look and the words the model read in it (HR10). It answers "found here", "not unique" or "not found". This is how a stored model reading is checked before reuse, with no model call when the screen has not changed. Synthetic-picture tests: a control moved in a sheet, one of several look-alike rows, a control covered by a panel, and a control no longer shown.
3. **A decision record for every input** (Rule D, HR5). The activity becomes a required argument of every send, so a send with none fails to build. Each step records:
   - its purpose (the activity);
   - the rule that placed it, and whether the old or the new rule was used (see "Debugging and round size");
   - the evidence used: the model reading it relied on, the picture match and its score, and any refusal by the tree;
   - the planned target, beside what was on top at the point;
   - for a put-back, its reference layout and its closest layout;
   - the outcome.

   Issues: L59, and the records whose lack left the causes of L55 and L60 unchecked.

Status of step 1 on 25 Dec: built, not yet checked on the phone. A replay of the 25 Dec fixture recording with the model asked (9 placement and 4 naming questions to Claude Opus 5.5, about US$0.84 to 0.91 at list prices, computed from the tokens) found the places, verdicts, maps, drawer and backdrop right, but the bottom sheet over the map in only 2 of 9 readings and the floating search bar in none (observed; ledger L69). The words were changed to ask for every layer drawn over other content, always there or opened (prompt version 4, checked by unit tests). A second replay with version 4, the same 13 questions at about US$0.86 to 0.93, listed the sheet and the search bar in all 9 readings where they show, with the same places and verdicts (observed). The existing answers could not carry the reading, so the placement answer was extended rather than a new question added (the choice made on 25 Dec, at an estimated US$0.002 to 0.005 more per placement answer, inferred). See [cloud models](cloud-models.md), "As built: the model's reading of a place".

- **What the model is asked.** In the caching order only, the placement question asks for the layers drawn over other content or over a drawing area, whether always there or opened, top first, each with its kind, name, box and whether it is modal, and the drawing areas, each with its name, box, the layer it is drawn on and whether it is a map. The words say that a layer may have no node and a node may be drawn under another layer, so picture 0 decides. Checked by unit tests.
- **What is kept.** A reading record with the boxes in phone pixels, what is on top at a point and the layers over a box; the controls a layer covers are worked out from the boxes. Every placement line ends with the reading in words, and each visit keeps the reading from the placement it began from, when that put the phone on the same screen. Checked by unit tests and a scripted exploration.
- **Not done.** Nothing decides from the reading: Phase 2 does. A reading from a later check during a visit is only in that check's placement line. The corpus re-ask for Gate F6 now asks this version.

Status of step 2 on 25 Dec: built, not yet used by the explorer. `AndroidPictureRelocation.Find` answers found here, not unique or not found for a box of an earlier picture, with the place, score, best two places and reason. It searches the app's part of the screen, leaves out the areas it is given, uses no tree and asks no model.

- **How it decides.** Places that may match are found by correlation over brightness, coarse first, then refined to the phone's own size. Correlation hardly notices one changed character and ignores a dimming backdrop, so each such place is also compared tile by tile and by the box's mean brightness. The box's own tiles decide; the margin only tells apart places whose boxes all match, so a neighbour's live time changing does not lose the box. Its values are settings: tile 16 pixels, at most 20 levels for a tile and 8 for the box's shade. Checked by 15 synthetic-picture tests, including the plan's four cases.
- **On real pictures.** A check with no model asked over the 25 Dec fixture recording's 45 changed picture pairs, 1,224 grid boxes: unchanged parts identical to the pixel, no wrong place among the found boxes looked at, look-alikes answered not unique, and 41 ms per search at the median (observed). The sheet header moving over the map differed by 17.7 levels at its see-through corners, under the tile setting of 20, and a light backdrop on the same recording by about 21 levels on plain areas, so the tile setting alone has little room; the shade setting separates them (checked by test).
- **Not done.** HR10's question to the model for a box that is not unique is not built: it is a model question and belongs to the Phase 2 sites that use relocation. The design's first look at the offset the tree suggests is not built, as the whole search takes tens of milliseconds. Predicted limits: L70 (a control whose own words change is not found) and L71 (see-through parts over changed content can lose a box).

Status of step 3 on 25 Dec: built, not yet checked on the phone. Every send takes an `AndroidInputDecision`: the activity, the purpose, the rule and the planned target. A send with none does not build, and the activity held for the code a piece of work calls is removed (checked by test).

- **What each step records.** The rule by its register id, as "H5: ...", with the form "only" until Phase 2 gives a rule an old and a new form; the planned target in words, with its box, its node and where it came from (the model's proposal matched in the tree, the tree's candidate, a saved route control, or a point the explorer chose); what the latest model reading shows on top at the step's point, and none once a placement has no reading; and for a put-back, the layout it puts back to and the closest layout so far. Checked by unit tests and a whole exploration of the test-side twin.
- **Outcomes.** A separate outcome record, with the step's number, follows a step where the explorer judges what came of it: direct-touch taps, mapping and put-back drags, route steps, taps outside a panel, closing a window mapping opened, value and picker undo, ways off, the leave from a new place and the reopen after Back. The timeline shows it as "Outcome: ...". Checked by test.
- **Returns.** Back, Back again, the tab tap back, the leave from another app and the launcher reopen state Returning themselves, so none is recorded as test evidence (L59; checked by test, including the twin's whole exploration).
- **Fields the plan lists that are not filled yet.** The picture match and its score, and the tree's refusal, have fields but no step fills them: picture relocation is not used by the explorer until Phase 2 (checked in code).
- **Gaps.** Slide-show control taps and the mapping screen's value undo have no outcome record of their own, other than through the mapping steps. Explore by Touch focus placed inside the swipe pass is recorded as activity testing-swipe, as before. A mapping drag's outcome is written when the step is first listed; a later revision of that step is not recorded again (checked in code).
- **Rules given ids.** Fourteen rules the code already followed had no id. They now have ids in the register: E10 (the swipe on after a list), F6 (the Tab pass), F7 (Tab to slides not reached), G5 (the Explore by Touch pass), H12 (the direct-touch pass), H13 (the tester's own probe), J19 (the launcher return outside an exploration), J20 (the launcher leave from another app), O4 to O7 (a slide shown, the show paused, the show restarted, the slide-control check) and a new group Q for the accessibility modes (Q1 for a pass, Q2 restored at the end). A test checks that every rule a step records names an id the register holds (checked by test; it fails on a rule with no id and on an id the register lacks). The slide-show rules are exercised by the Dynamic Fixture, not the Explore Fixture, so the test-side twin's exploration records none of them (checked in the fixtures' sources).
- **Replay on past recordings.** The replay tool reads recorded trees and steps and sends no input, so it cannot write the new records; it was run to show that step 3 changes nothing else. On the seven recordings of the corpus (fixture rounds F1 to F5, the real-app recording of the replay corpus and the 25 Dec fixture recording), the tree, decisions, shadow, focus and corpus-check modes gave byte-identical output from the builds before (dac95a2) and after (1dfd286), 35 outputs in all, every run ending without error. The shadow replay of the 25 Dec recording with the model asked, using the stored answers of prompt version 4, was identical too, and identical to its 25 Dec output: 13 answers reused, no question new, no model call (observed). The corpus checks still read the old step records, and still find the returns recorded as tests that the old code wrote (L59: 1 in F1, 2 in F4, 1 in F5 and 1 in the 25 Dec recording; observed). Only a phone round can show the new records.

## Phase 2: every input placed from the current screen (Rule A)

Every send site in the F5 review's audit (19 call sites in 11 files, plus 5 drags) is changed to use Phase 1. Each site is listed with its answer in the audit table, including sites that need no change.

### What the model's reading gives this phase

Built in Phase 1, step 1 (`caea9e0`). Nothing decides from it yet.

- **The reading.** Each placement answer in the caching order carries the model's reading of picture 0: the layers drawn over other content, the place's own parts as well as what was opened, top first, each with its kind, name, box and whether it is modal; and the areas the app draws itself, each with the layer it is drawn on and whether it is a map. Checked by unit tests.
- **Where it is kept.** The latest placement decision holds its reading. Each visit also keeps the reading of the placement it began from, taken before any setup input, when that placement put the phone on the same screen; it is saved with the exploration. Checked by unit tests and a scripted exploration.
- **What it answers.** Boxes in phone pixels over the app's rows; what is on top at a point (the top layer there, then what is drawn on it, then the content under every layer, with whether the point is on a map or outside the app's rows); and the layers over a box, top first. Checked by unit tests.
- **In the recording.** Every placement line ends with the reading in words, so a decision record can name the reading it used.

How the items below use it:

- Tap outside a panel: the point from the panel's layer and its backdrop, with map areas ruled out.
- Covered controls: a control's box against the layers over it, so a covered control is never chosen.
- Drag starts: refused over a drawer, or over a map showing through a sheet.
- A panel the model sees counts as on top: the reading's layers are the model's view, whatever the tree's flags.

Still to settle in this phase:

- **A control's own layer** (inferred). The layers over a box include the layer the control is on: a control on a sheet overlaps the sheet without being covered by it. A rule is needed for which layer a control belongs to, such as the layer holding its node, checked against the picture.
- **A reading goes stale** (checked in code). It is of the picture at its placement. After an input that moves content, such as a sheet that moved, it is used only once the next placement or picture relocation (Phase 1, step 2) confirms it.
- **Latest or arrival.** Decisions use the latest placement's reading for the screen. The visit's arrival reading is the record of how the visit began; later checks do not refresh it.
- **No reading.** A reading is absent when the model gave no usable answer, answered the old question, or placed the phone on another screen. Ground rule 1 rules out the tree alone, so each site must say whether it asks again, holds the input or reports it.
- **Visible parts only.** Boxes are the part shown in picture 0; content scrolled out of view is not read.

- Direct touch, pending taps and remaining-methods visits: the stored point is used only if the picture still matches the model's reading (L54, HR4).
- Route steps and the tab tap of L14: the model's location of the control, checked by relocation. A control the model sees covered is not tapped, and this is not counted as the route failing (HR3).
- Tap outside a panel: the point comes from the model's reading of the panel and its backdrop. It may land on the backdrop, on plain screen, or on a drawing area that is not a map, and never on a map. The tap is judged by its outcome (HR13, HR14; L28, L29).
- Drags in mapping, return to start, approach and put-back: a drag starts only where the model sees the content that should move, and is judged by the picture (HR6; L40, L46, L56).
- Explore by Touch points, Tab starts, slide taps, ways off and value put-backs: the same check, with the site's own answer recorded.
- A panel or card the model sees counts as on top, whatever the tree's flags (HR12; L53's covered-node rule is then the tree veto only).

Fixture tests that must fail first: the held tap after the sheet moved, for a target with a node and one without; a target under a backdrop with a node and one without; a drag start over the drawer and over the map showing through the sheet's container.

Status of the tests on 26 Dec: written, 16 cases in 7 tests, each failing on the code before Phase 2 for the reason it tests (checked by test). The full suite otherwise gives the same results as before them (checked by test).

- **The test-side twin's new parts.** The twin can now publish a picture for each place and answer as the model would, with its reading of the layers and of the map drawn under every layer. Its hazards are switches: the sheet raised when the tester is asked, a share control drawn with no node, the drawer's backdrop as a node, the model naming home's controls it sees dimmed beside the drawer, and the drawer's panel left out of the tree. A check that the twin with pictures and readings is still explored whole passes (checked by test).
- **Held taps after the sheet moved.** With no node, the held tap was sent at its old point and reached the row now there (L54). With a node, the tester allowed the tap and it was never sent, with no record of why (L73). Its cause is now found: the tree's check at the stored point refused the tap, as the node had moved, and the report did not say so. The report and the exploration's records now give the refusal's reason (checked by test). With A1, the control is found again where the picture shows it, and the tap is sent there (checked by test on the twin).
- **Controls under the drawer's backdrop.** With the drawer's panel in the tree, the dimmed controls are kept out only by the tree's panel bounds; their skip reason does not name the backdrop, and the backdrop's own proposal is dropped for overlapping them (L72). With the panel left out of the tree, the dimmed controls are chosen and tapped through the backdrop, and the graph credits an edge to each (L74).
- **The tap outside the drawer.** It is not tried, with the backdrop as a node and with none: "No point outside the panel was clear of the controls behind it" (L28).
- **Drag starts.** One drag started on the map showing through the sheet's container, above its panel (L40), and 6 on the open drawer or its backdrop (L56).

Build order: A2, the covered-control check at planning time (the test plan and the route planner), then A1, held taps found again (a node's identity checked against the picture, or picture relocation where there is no node; nothing sent when they disagree or the control is not found, with the reason recorded), then A3, drag starts only where the reading has the content's layer on top. Each is its own commit, with the full suite and a replay of the seven past recordings after it. L73's cause was found and reported first, in its own commit.

Status of A2 on 26 Dec: built.

- **The test plan.** With the model's reading of the place from the latest placement that put the phone on it, each target is checked at its tap point, the centre of its box, before the overlap ranking. On a backdrop, the target is the backdrop itself only if its box covers at least a quarter of the backdrop's visible part (the part no layer above it covers); otherwise it is skipped as under the backdrop. On any other layer, the target is that layer's own only if at least 85% of its box lies in the layer's box; otherwise it is skipped as under that layer. Both shares are named settings in the code. A covered target is never chosen, so it no longer counts as a rival in the overlap ranking (L72). The panel scope after it keeps the backdrop's own target, as it is the panel's (checked by test). Without a reading the plan is made from the model's proposals and the tree as before. The reading cannot tell a control on a layer from one wholly under its box; the tree's check of what a tap reaches still decides that case (inferred).
- **Route steps.** A route step whose control's point the latest reading shows covered is not tapped, and every route through it stops, as for drawn content (checked in code; no twin test reaches this case yet). The tap outside a panel is exempt, as its target is the backdrop by design.
- **The tap outside a panel.** With a backdrop in the reading, the point is placed on it (see Decision 4 in the rules register).
- **Results.** The four drawer tests and the tap-outside test pass, 10 cases, and 5 new unit tests of the two checks pass (checked by test). The unit tests were written with the code, as they test new functions; the fixture tests failed on the code before A2 (checked by test). The full suite has no new failure: one test's made-up reading had put a banner over the control it taps, and A2 then refused that tap correctly, so its banner was moved clear of the control (checked by test). The replay of the seven past recordings is byte-identical, but the replay does not run the input planner, so it shows only that nothing else changed (checked in code).
- **Not done.** The slide child taps and the segment runs still plan without a reading, as no placement reads those places; Explore by Touch points and Tab starts are not checked against the reading.

Status of A1 on 26 Dec: built.

- **Held taps found again.** On the visit that sends only the taps still pending, each pending control's box from the picture the model read is first compared with the same place in the current picture. Where it looks the same, the control has not moved and its box is kept. Otherwise picture relocation looks for it in the current picture, and its box is moved to where it is found. A control not found, or not found uniquely, is not tapped, and its skip reason gives the relocation's reason. A control that moved loses its match by place, so the tree is matched only where the picture shows it now (checked by test).
- **The tree and the picture must agree.** Where the control matched a node when the model read it, its tap is sent only if the tree now matches it, where the picture shows it, to a node with the same words and role. Otherwise nothing is sent, and the skip reason says the tree and the picture disagree (checked in code; no twin test reaches this case yet). A control with no node is placed from the picture alone, as the tree cannot help there (L54).
- **Only the pending taps are planned.** The other proposals of that visit keep their old boxes, so they no longer take part in the overlap ranking of the taps being sent (checked in code).
- **Drawn content under a layer.** Once the sheet is raised, the held control lies on the sheet, but the tree's drawing surface of the map still reaches under it, so the tree alone refused the tap as on drawn content (observed on the twin). The drawn-content check for a target's tap, a route step and the tap outside a panel now also uses the latest reading: the tap is not refused for drawn content where the model reads a layer on top at the point, at least 12 pixels inside the layer's box, with no drawing area on that layer there, and where the model also read a drawing area under that layer at the point. So the tree's drawing surface and the model's agree that the drawing is under the layer. Where the model read no drawing area there, the reading may have left it out, as readings do (L69), and the tree's refusal stands (checked in code). A refusal where the model reads a map that the tree does not show is not added here, as readings may leave out layers; it is left to Decision 3's build.
- **The twin's pictures.** The twin drew each control's words as stripes that gave "I accept the terms" and "Continue" the same brightness pattern, and relocation compares brightness, so neither could be found uniquely (observed). The words are now drawn as one column of its own brightness per letter. The twin's home background repeats every 32 pixels, so a control there with no words, such as the place marker, is not found uniquely; it is never tapped.
- **Results.** Both held-tap tests pass, 4 cases, with and without a node: the tap is sent where the control is now, after the sheet moved (checked by test). 2 new unit tests of the unchanged-place check pass. Before that check was added, 9 older tests failed, as their made-up pictures are flat or repeated and nothing in them can be found uniquely; with it, they pass. The full suite has no new failure, and the replay of the seven past recordings is byte-identical, though the replay does not run the input planner, so it shows only that nothing else changed (checked in code).
- **Not done.** No twin test yet covers a pending control that is not found again, or one where the tree and the picture disagree.

Status of A3 on 26 Dec: built.

- **The reading followed to now.** A drag is placed after the content may have moved since the model read the place, as a sheet raised or lowered by the drag before it. Before each drag, each layer of the latest reading is followed to where it is now. A layer whose top edge, 64 pixels deep, looks as it did has not moved, whatever its content did, as rows scrolled inside a sheet that stayed. Otherwise its top edge is looked for in the current picture by picture relocation. Where the picture cannot tell, the tree's control with words nearest the layer's top edge when it was read, found again by its class, id and words, gives the move. An edge of a layer at the edge of the app's part of the screen stays there, as a sheet's bottom does. A layer that moved and is not found again is left out, and the drags' notes say so; its place is then judged by what the model read under it, which refuses more starts, not fewer (checked by test).
- **Where a drag may start.** Not within 12 pixels of a layer's edge, where the touch may reach either side; not on a drawing area, map or not, where a drag acts on what is drawn; not on a backdrop, which takes the touch; and not on a modal layer that at least 85% of what the drag moves does not lie on, as a drawer over a sheet. A drawer's own list lies on the drawer, so it may be dragged (checked by test). A non-modal layer over the content, such as a floating bar over a list, is not refused by the reading, as the reading cannot tell it from a sheet within its container; the tree's check of what is drawn over the line still applies (checked in code).
- **A refused start.** The drag is moved whole along its line, keeping its length and way, by the least distance to a start the reading allows, first on no control that responds to a touch, as before. Where no start along any of the five lines across the container is allowed, no drag is sent, and the notes give the first reason (checked in code). Without a reading, drags are placed as before.
- **Results.** Both drag tests pass: with the map showing through the sheet's container no drag starts on the map, and with the drawer open no drag is sent (checked by test). 6 new unit tests of the start check and of following a layer pass; they were written before the code and could not compile on the code before it, as they test new functions. The full suite has no new failure, and every Android test passes. The replay of the seven past recordings is byte-identical, but the replay does not compute drags, so it shows only that nothing else changed (checked in code).
- **Predicted.** A reading that leaves out a sheet over a map refuses every drag on the sheet (L75). L69's prompt version 4 listed the sheet in all 9 readings of its replay, but the phone has not checked it.
- **Not done.** Explore by Touch points and Tab starts are not checked against the reading. Swipes sent as scroll actions, not drags, do not touch the screen and are not checked.

## Phase 2b: the positive drag-start rule (L77, L78), first for F7

Added on 26 Dec after F6. F7's work starts here, before Phase 3, because L40 reproduced under Rule A part A3 in F6 and Phase 4's put-backs send the drags this rule places. The A3 check refuses a start only for a reason it can name, so a point it has no reason for is allowed: an area a moved sheet uncovered, which the model never read (L77), and a layer that is neither modal nor the content's, such as the Layers card, read as of unclear modality (L78). Both causes were checked by test on the recorded screenshots and in code (see the [F6 review](android-exploration-failure-review-f6.md)).

The rule is the one this plan gave A3, stated the other way round: a drag starts only where the followed reading shows the dragged content's own layer on top, inside that layer's edges by at least 12 pixels, and not on a drawing area. Every other point is refused, with its reason. Where the dragged content lies on no layer, its layer is the screen itself, and a start must be off every layer and drawing area the reading lists, on a part the reading accounts for.

The dragged content's layer is found from what the drag is meant to move, the rows or panel that move, by the picture and the tree's words where they agree, not from the tree's container box. In F6 the sheet's container in the tree spanned the strip above its panel (observed in the trees), so a layer found from the container would have been the screen, and the start at (540, 563) would have been allowed again (inferred from the code's share rule).

Tests first, each a fixture test on the test-side twin or a unit test of the start check, written before the code. Each test marked "fails" must fail on the code before the rule and pass after; each marked "guard" passes on both, and is kept so the new rule does not refuse what it should allow.

The tests are written (26 Dec): the unit tests in `tests/Recorder.Tests/AndroidDragStartContentTests.cs` and the exploration tests in `tests/Recorder.Tests/AndroidInteractionExplorationTests.PositiveDrag.cs`. The rule is given what the drag moves as well as its container's box, through a new signature, `AndroidDragStarts.Refused(reading, AndroidDragContent content, x, y)`, where the content is the container's box and the boxes of what moves. So that the tests build and run against the rule as it is, that signature is committed with them as a pass-through to the A3 rule on the container's box alone; it changes no behaviour, and the rule replaces it. Run on the code at c660acb with that pass-through: every test marked "fails" fails, each at the assertion for its own case, and both guards pass (checked by test). The results are under each test.

1. **The uncovered strip (L77), fails.** The reading has the sheet fully raised with the map as the strip above it; the sheet is followed down, and the strip it uncovered has no layer and no drawing area in the reading. A start there is refused, with a reason that names the sheet that holds what the drag moves. Before the rule the start was allowed (checked by test).
2. **A card of unclear modality over the sheet (L78), fails.** A card the model read with modality unclear lies over the sheet's container on the drag's line. A start inside the card is refused, as the card, not the sheet, is on top. Before the rule the start was allowed (checked by test).
3. **A non-modal layer over the content, fails.** A floating bar read as not modal lies over a list the drag moves. A start on the bar is refused. This replaces A3's exception for non-modal layers, whose reason was that the reading cannot tell a bar from a sheet in its container; finding the content's layer from what moves answers that. Before the rule the start was allowed (checked by test).
4. **The content's layer found from what moves, fails.** With the sheet's container in the tree spanning the whole app, the content's layer is the one that holds what moves. Rows on the sheet: a start on the sheet is allowed and a start on the bare screen above it is refused. Rows on the screen, under a sheet that covers part of the list: a start on the sheet is refused. Before the rule the start on the bare screen was allowed (checked by test).
5. **The content's own layer, guard.** A start on the sheet, inside its edges by 12 pixels or more, is allowed. Passes before the rule (checked by test).
6. **Content on the screen itself, guard.** A list with no layer over the drag's line may be dragged from any point on it off the reading's drawing areas. Passes before the rule (checked by test).
7. **A refused start moved along its line, fails.** In the case of test 1, the drag moved along its line lands inside the sheet, at least 12 pixels from its edge; where no start along any of the five lines is allowed, no drag is sent, and the notes give the first reason. Written together with test 9 on the sliding panel rig, below: every drag sent starts at least 12 pixels inside the panel's top edge. The case with no allowed start is test 8's exploration test.
8. **The content's layer not found, fails.** Where the reading has no layer that holds what the drag moves, as when a reading leaves out a sheet over a map (L75), no drag is sent, and the notes say the reading has no layer for what the drag moves. Correction: this plan said before that the drag was placed as if no layer was there. It was not. Each start was refused as on the map, with a reason that did not say the reading had left the content's layer out (checked by test, as a unit test and on the sliding panel rig: no drag was sent, and no note gave that reason).
9. **The twin as the phone was, fails.** The reading lists the map only where it shows, above the panel's top edge as it was when the model was asked, as the model's reading was in F6, so the part a lowered panel uncovers is left unread. No drag starts on the map, or within 12 pixels of the panel's top edge. Why the A3 twin test passed while the phone failed is now checked in code: the twin's stub reading listed the map under every layer, from y 120 to 880 in thousandths, so every start above the panel was refused as on the map, which the phone's reading did not allow. Written on the sliding panel rig, the twin of the home screen's sheet, not on the whole twin's put-back from the second tab, which does not move a sheet. On the code before the rule, 1 of 4 drags started 12 pixels above the panel's top edge, at y 388 with the top at 400 (checked by test). The card is not on this rig; the card case is covered by test 2 at the unit level, unless a card is added to the rig.
10. **A drag's record states its reading (L79), fails.** Every drag step on the sliding panel rig states, in its `reading` field, the followed reading its start was placed with, and its `onTopByReading` comes from that followed reading: a drag that started on the panel says the sheet. Before the fix no drag record had a reading (checked by test; the field is set nowhere, checked in code), and `onTopByReading` read the placement's reading as it was, before the panel moved (checked in code). Fixed (26 Dec): the drag-start check keeps the followed reading it used, and the drag sent next states it and reads what is on top at its start from it. The test passes (checked by test).
11. **Steps after a confirmed return name the screen under test (L80), fails.** On the whole twin with pictures and readings, where a direct tap opened another screen that was placed, and the way back was confirmed from the tree with no new placement, the next test step names the place of the test step that left, and its `onTopByReading` names that place. Before the fix, every such return (4 of 4 in each of the two timing cases) recorded the next test on the screen left, Place 3, and read it against Place 3's reading (checked by test). Fixed (26 Dec): each place keeps, for each of its screen nodes, its last placement's words, reading and the tree and picture the reading was read on, and the investigation's confirmed return restores them for the screen under test, or, with none recorded on that node, its name and no reading. The test passes in both timing cases, and no other Android test changed (checked by test).

Also, before the phone and not committed, as recording data stays out of the repository: the offline test file `tests/Recorder.Tests/ZzF6DragStartProbe.cs`, an xunit test that reads the F6 screenshots and trees from the recording outside the repository, is created for this check and deleted before the commit, as the probe for L77 and L78 was. In it, the new check run on the F6 recorded screenshots refuses the four starts of L40 in F6 (steps 152, 437, 440 and 442), and allows the F6 drags after which the content moved.

Run on 27 Dec on 42bf52a, with the F6 trees and placement answers from the recording and 42 of its 415 screenshots, those at each of the 20 drags and at the placements their readings came from (each checked against the recording's SHA-256). For each drag the probe takes the reading of the latest placement on the drag's place, follows it from that placement's tree and screenshot to the drag's own, finds what moves as the explorer does (the items the previous drag on the same container moved, else the container's shown items with words), and checks the recorded start. Whether the content moved is the step's recorded outcome, which the tree comparison agrees with for all 20 (checked by replay on recorded data). Results:

- The four starts of L40 in F6, steps 152, 437, 440 and 442, are refused (checked by replay on recorded data): 152 as on the Layers card and not the sheet, the other three as on a part the reading has no layer for, not the sheet. For each, a start on the sheet exists along the drag's line, so the live search would move the drag onto the sheet (inferred from the code; the probe checks single points and not the whole line search).
- Of the 16 drags after which the content moved, 14 are allowed at their recorded starts and 2 are refused (checked by replay on recorded data): steps 65 and 150, the put-backs that lower the fully raised Nearby sheet. Both are refused as having no layer for what the drag moves, and no start along any of the five lines is allowed, so no drag would be sent and the put-back would fail (checked by replay for single points along each line; the failed put-back inferred). This is a regression on recorded data: in F6 both drags moved the content (observed).
- The cause, L82, is checked by replay and in the screenshots: the sheet was read partly raised, from y 1462 to 2151 above the tab bar, and was then raised to fill y 337 to 2150 (observed in screenshots 7, 32, 55 and 78). The following moves a layer whole unless an edge lies at the edge of the app's part of the screen, and the sheet's bottom edge lies on the tab bar, 136 pixels above that edge, so its bottom was moved up with its top, to y 1031 (checked in code, `AndroidDragStarts.Followed`). Most of the 19 rows then lay below the followed sheet, on the map the reading lists under every layer.
- The same cause shows in the fallback used where no step has moved the rows. Had the drags before steps 3, 5 and 67 moved nothing, the container's rows with words reach the bottom of the container while the followed sheet ends 205 pixels above it, and the start would be refused (checked by replay on recorded data). In F6 those drags had moved rows to go by, and were allowed.
- With the placement screenshots missing, the following fell back to the tree's words, and the results were the same (checked by replay on recorded data).

So the rule meets its first criterion and fails its second on 2 of 16 drags. Per this plan, a refused valid drag is a predicted risk shown on real data and is fixed before F7, tests first. The fix is not built. The likely form, not decided: follow a layer's bottom edge on its own, as the top edge is followed, by the picture of a band at that edge, and the tree's words nearest it where the picture cannot tell, so a sheet raised over a tab bar grows rather than moves (inferred). The probe is deleted.

### The L82 fix: tests written first

The fix's form, chosen on 27 Dec for the tests and not built: a layer is still followed by its top edge, and its bottom edge is followed on its own. The bottom edge stays where it was when the layer rests on something that stayed. That holds when the strip just below the edge, off every drawing area and on no layer the model read, is shown as it was in the picture, or, where the picture cannot tell, when a tree control with words lying in that strip is found again at the same place. Otherwise the layer moves whole, as now. The picture check must be confined to the strip below the edge, as the comparison pads the box it compares and would otherwise take in the layer's own rows just above the edge, which move when the layer is raised (checked in code, `AndroidPictureRelocation.Unchanged`). The edge's rest must be judged before anything inside the layer, as a raised sheet's bottom rows move with its top. The left and right edges are not changed.

The tests, in `AndroidDragStartEdgeTests.cs` on a synthetic 300 by 500 phone with a tab bar of the screen itself from y 440 to 500 that the model did not read as a layer, and one on the sliding panel rig. Each was run on the code before the fix, 0b03955 (checked by test):

1. **A sheet raised over a tab bar that looks as it was keeps its bottom edge and grows, fails.** The sheet's top moves from y 250 to 100 in the picture; the followed sheet should be y 100 to 440, and a start at y 400 on its rows from y 140 to 440 allowed. Before the fix the followed sheet is y 100 to 290, so the first assertion fails; the start's assertion is not reached on that code.
2. **A sheet lowered over the same tab bar keeps its bottom edge and shrinks, fails.** The top moves from y 250 to 350; the followed sheet should be y 350 to 440, a start on the tab bar at y 470 refused, and one on the sheet at y 410 allowed. Before the fix the followed sheet is y 350 to 500, its bottom moved down and cut at the app's edge, so it takes in the tab bar.
3. **Where the picture cannot tell, tabs found again at the same place keep the bottom edge, fails.** With no pictures, the sheet's heading moves from y 250 to 100 in the tree, and the tabs' words "Nearby" and "Lines", just below the sheet's bottom edge, are at the same place in both trees. The followed sheet should be y 100 to 440; before the fix it is y 100 to 290.
4. **A card over the map moves whole, passes (a guard).** A card from y 300 to 380 over the map, which the reading lists under every layer, is raised to y 200 to 280 in the picture. The map just below it is drawn the same in both pictures, but it is a drawing area, which says nothing of whether the card rests on it, so the card moves whole.
5. **A card over the map followed by its words moves whole, passes (a guard).** The same by the tree: a label on the map just below the card and the tabs further below are at the same place in both trees; the label lies on a drawing area and the tabs are not just below the edge, so the card moves whole.
6. **A sheet raised over a tab bar that looks different now moves whole, passes (a guard).** Another tab was chosen as the sheet rose, so the strip below the edge is not shown as it was; with nothing else to go by, the sheet moves whole, as now, to y 100 to 290.
7. **On the sliding panel rig, the panel keeps its bottom edge in every drag's reading, fails.** The panel starts closed, with its top at y 400 and its bottom at 440 over a blank band of the screen to the window's bottom at 500, and the reading lists the map under every layer, as F6's did. Mapping drags the panel up to y 147 and puts it back. Every sent drag's recorded reading should have the panel's bottom at 440. Before the fix, step 3, the put-back from y 159, records the sheet as y 147 to 187. Its start was allowed only because it lay in the 40 pixels the followed sheet kept, near its heading (checked by test).

Predicted, from the form chosen (inferred, not checked by test):

- A card resting on a bar that moves whole with it, such as a floating card over a tab bar that slides up as one, is taken to have grown. Its followed box then reaches down to the bar, and a start between the card and the bar could be allowed though it is on neither.
- A strip below the edge that stayed by chance, such as a plain background under a sheet that moved whole, makes the sheet grow. A start in the gap would be allowed as on the sheet.
- A tab bar the model read as a layer is on a layer, so the strip below a sheet over it says nothing and the sheet moves whole, as now.

The fix is built (27 Dec) in `AndroidDragStarts.Followed`, in the form above. The strip is 24 pixels high (twice the 12 pixel edge), across the layer, cut to the app's part of the screen, and is used only when at least 12 pixels of it are left. A drawing area or another layer covers it when it overlaps more than half of it. With pictures, the strip alone is compared, with the comparison held to the strip, and the picture decides; the tree's words are used only where there are no pictures. A control's words count when its top lies in the strip and it is across the layer, and when each tree holds it once at the same bounds. The bottom edge is kept only when the followed top stays more than 12 pixels above it; a top that came down to the bottom moves the layer whole (checked in code).

Results with the fix: the four tests that failed now pass and the three guards still pass, as do the 13 earlier drag-start tests and the sliding panel rig test (20 of 20, checked by test). All 1951 Android tests pass but one skipped, the Windows-only test skipped before too (checked by test). No earlier test changed. The fix is not yet run on the F6 screenshots, so whether it allows steps 65 and 150 is not checked; the sheet's bottom there lies on the tab bar, below the map's box and on no layer the model read in reading 2 (the map's box checked by replay on recorded data; the layers below the sheet not checked).

The offline F6 check of the fix was run on 27 Dec on 02f83fe, with the same 42 screenshots and the trees and placement answers from the recording. The probe from the first check had been deleted, and its source was not kept, so it was written again (the probe file is again deleted before the commit). The new probe pairs each drag with the same placement reading, placement screenshot and drag screenshot as the first one did, for all 20 drags (checked by replay on recorded data). What it takes as moving is rebuilt from the first probe's description and differs on some steps, such as 13 items in place of 19 on step 65. So each drag was also checked with the container's rows with words as what moves. Results:

- With the pictures, all 16 drags after which the content moved are allowed at their recorded starts, under both ways of taking what moves, and the four starts of L40 (steps 152, 437, 440 and 442) are still refused, each with an allowed start along its line (checked by replay on recorded data). Steps 65 and 150 now follow the Nearby sheet to y 335 to 2151 and y 337 to 2153, its bottom edge kept on the tab bar, where the first check had y 335 to 1031 and y 337 to 1033. The fallback from rows with words no longer refuses steps 3, 5 and 67.
- With no pictures, from the tree's words alone, the fix does not keep the bottom edge: steps 65 and 150 are still refused, with no allowed start on any line, and the fallback still refuses steps 3, 5 and 67, as in the first check (checked by replay on recorded data). The cause is checked in the trees: the tabs "Nearby" and "Lines" lie from y 2150 to 2287, so their top is 1 pixel above the sheet's bottom edge as the model read it, at 2151, and the fix counts words only when their top lies at or below that edge. A model box, read in thousandths, can fall a pixel or two either side of the tree's edge, so the words check misses a bar that starts at the edge. This is a fault in the fix, not a new issue: it stays under L82. The picture check is not affected.

So with pictures the fix meets both criteria on recorded data; without them it fails the second on the same 2 of 16 drags. The explorer has a picture at each placement and drag start when screenshots are taken (inferred from the code; not checked for every step of a live run). The likely correction, not built and to be written test first: a control with words counts when its top lies within 12 pixels of the edge, above or below, and most of it lies below the edge, so a sheet's own row clipped at the edge does not count.

The correction for the words path was then written test first. A control with words now counts as lying just below the layer's edge when its top lies within the layer edge tolerance (12 pixels) above the edge or in the strip below it, and more of it lies below the edge than above, by at least that tolerance. Four tests were added, with no pictures: a sheet raised over tabs that start 2 pixels above its edge as read, and a sheet lowered over tabs 1 pixel above it, keep the bottom edge; a sheet's own rows clipped 2 pixels past its edge as read, at the same place in both trees, do not; and tabs that start 13 pixels above the edge do not. The first three failed on the code before the correction, the third because a 2 pixel sliver at the edge counted, and the fourth is a guard that passes on both (checked by test). On the F6 numbers, the tabs from y 2150 to 2287 under an edge read at 2151 now count, and the sheet's clipped row "Stop 4" from y 2149 to 2150 does not (checked in code against the recorded bounds).

The offline F6 check was then run again on the correction, on 0f056f4, in both modes. The probe was written a third time, as the second one's source was not kept; this time its source is kept outside the repository for the next run. It pairs every one of the 20 drags with the same placement, trees and screenshots as the second probe did (checked by replay on recorded data). What it takes as moving differs again on some steps, as it is rebuilt from a description, so each verdict was also checked with the container's rows with words, and every verdict is the same both ways. Results:

- From the tree's words alone, all 16 drags after which the content moved are now allowed at their recorded starts, steps 65 and 150 among them, and the fallback from rows with words now allows steps 3, 5 and 67 (checked by replay on recorded data). The Nearby sheet keeps its bottom edge at y 2151 (y 2153 under the Layers card) on every drag, where before the correction it moved with its top, to y 1031 and 1033 on steps 65 and 150. The lowered Lines sheet now ends at y 2151, where before it was cut at 2287 with its top, as it is with the pictures.
- The four starts of L40 are still refused in both modes, with the same reasons as with the pictures, and each has an allowed start along its line: 540,1509 for step 152, 540,1253 for 437, 540,1269 for 440 and 540,1065 for 442 (checked by replay on recorded data).
- With the pictures, every verdict and every followed layer is the same as before the correction (checked by replay on recorded data), as the correction touches only the words check.
- The number of drags on which a layer could not be followed is unchanged in both modes, 1 with the pictures and 10 with the words alone.

So on recorded F6 data the L82 fix now meets both criteria with or without pictures. It is not yet shown on a phone, so L82 stays a fix built, not shown.

### L40: the live search tested on the twin

The offline runs check the rule's verdicts at the F6 starts, not the live search that picks a start in a whole exploration. Seven tests in `AndroidInteractionExplorationTests.SheetStarts.cs` run that search on the sliding panel rig, 300 by 500, with the map drawn under the see-through container. Each checks that a drag was sent, that no drag starts on a card or less than 12 pixels inside the panel's top, and that the panel ends where it was first seen. The rig now has an optional card of its own over the map and the panel, which moves nothing under a drag that starts on it and is in the tree only when asked (test side only).

- A card over the sheet, F6 step 152, in three rows: the card from y 140 to 400 out of the tree, the same in the tree, and the card from y 140 to 440, which covers the panel's whole height on the middle lines. On the F6 build, 7ad1d22, every row fails, with starts on the card and above the panel; on the current code every row passes (checked by test).
- A drag after mapping moved the sheet, F6 steps 437, 440 and 442, in four rows by where the panel was first read. Read fully open with the map read under the whole container, mapping lowers the panel to closed and the next drag, the mapping's measured drag up, starts at y 393 with the panel's top at 400, on the map. It fails on the F6 build and on the current code alike (checked by test). The other three rows, read half open or closed, pass on both builds, as mapping raises the panel first, so they are guards that do not reproduce the F6 starts (checked by test).

The cause of the failing row is a new issue, L83, found by this test and checked with the following's values printed during the run, then removed: the picture cannot find the sheet's 64 pixel top band in the new picture, as only its 40 pixel heading shows once it is closed, so the following falls back to the tree's words; the control with words nearest the sheet's top edge ties at y 60 between the sheet's heading and the map view under it, whose description is "Map" and whose box fills the sheet's; the map view comes first, did not move, and so the sheet is taken as not moved (checked in code and by test). No fix is built.

The fault is the tree overriding the picture and the model's reading. The picture had already shown that the sheet's top band no longer looks as it did, and the model had read a map drawing area over the very box the map view fills; the words fallback still took the map view's place as the sheet's.

The L83 fix is built (27 Dec), under the ground rule that the tree is never used alone, only as evidence beside the model's reading of the picture:

- The picture leads. It looks for the layer's top band, 64 pixels, then bands shorter by 12 pixels each time down to 24, so a sheet lowered until only its 40 pixel heading shows is still found by its heading. Each band is compared without the margin of neighbours the relocation search grows a box by, as a moved layer's neighbours change by design.
- The picture looks only at the widest span of the band that no layer the model read above it covers: a card read over a sheet's top band hides that part of it and stays where it is when the sheet moves. With no span at least 24 pixels wide, the layer is left out.
- A band shown as it was where it was gives no move; a band shown at one place gives the move to it.
- Where the picture shows the band at more than one place, the tree may only propose. A move the tree gives, from a control with words that each tree holds once and that lay on the layer's box, counts only where the picture confirms it: as one of the places it showed, within 12 pixels of the move, or as the band shown as it was at the place the move gives, as for a plain heading that looks the same all along itself. Exactly one confirmed move is taken.
- Otherwise the layer is left out of the reading the drag is placed from. This was meant to refuse more starts, not fewer; the offline F6 check shows it can allow a start where the model read nothing under the layer (L84, below). The following needs both pictures; the path with no pictures was removed (below). The model is not asked to read the screen again; that paid call is not built.
- The words fallback, which placed a layer from the tree alone, is removed, and so is the L82 bottom-edge check from the tree's words below the edge, with its 12 pixel tolerance: a layer's bottom edge rests only where the picture shows the strip below it as it was.

The earlier direction also counted a control lying where the model read a drawing area as part of that drawing area. It was dropped, not built: the tree only proposes moves now, and the picture must confirm each, so a control under a layer cannot place it.

Results (checked by test): the 7 tests written first for the fix, in `AndroidDragStartFollowTests.cs`, 6 of which failed on the code before it while the lookalike guard passed, pass with it. The guard and its pair go through the lookalike path at every band height (checked by test, with the outcomes printed during a run, then removed). The twin row read fully open and lowered by mapping now passes. The card row with the card in the tree first failed with the fix, as the plain heading matched at many places along its line and the two places the search returns did not agree with the tree's move; it passes with the confirmation of the tree's move by the picture. The words-only tests of the drag-start check were replaced by one theory: with no pictures, a layer that moved is left out whatever the trees' words show; that theory was removed later with the path it tested (below). All 1968 Android tests pass, with one skipped, the Windows-only test skipped before too.

Predicted, not checked by test:

- The relocation search returns only two of the places it shows. With three or more lookalikes, the tree's move may match neither and the band may not be shown as it was at the move's place within the tolerances; the layer is then left out, which is safe but refuses more starts.
- Each drag check makes up to four band searches per moved layer, each with a same-place comparison and a whole-picture search, a cost in time on the phone.
- The offline F6 check from the tree's words alone will now leave out every moved layer, so its words mode no longer allows steps 65 and 150; the mode with pictures is the one that matters.

The offline F6 check on the L83 fix (27 Dec), the same 20 drags of the F6 recording as before, the check run on its screenshots and trees (checked by replay on recorded data):

- With the pictures, every verdict is as it was on the L82 tolerance build: all 16 drags that moved the content are allowed, steps 65 and 150 among them, and the four L40 starts, steps 152, 437, 440 and 442, are refused, step 152 as on the Layers card and the other three as on a part the reading has no layer for. One following changed: at steps 150 to 152, the reading's "Map layers and my-location buttons" layer, which the model read wholly under the Layers card, is now left out, as no part of its top band is uncovered; before, it was found not moved. It lies under the card, so no verdict changes.
- From the tree's words alone, every moved layer is left out, as built: 7 of the 16 drags that moved the content are allowed and 9 refused, steps 3, 5, 65 to 67, 150 and 151 among them; before, all 16 were allowed. And three L40 starts, steps 437, 440 and 442, are now allowed at (540, 563) on the map, where before they were refused. With both layers of the Lines reading left out, the reading has no layer for the sheet's rows, so the content's layer is the screen, and a start off every layer and drawing area the reading lists is allowed; that reading lists no drawing area at that point. This is L84: leaving out a layer that could not be followed does not always refuse more starts. With pictures the same can happen to a layer the picture cannot place (inferred from the code, not seen).

The live explorer never meets the case with no pictures (checked in code). Every drag is placed by `DragPoints` or `MeasuredDragPoints`, and both place nothing without the current picture, the same snapshot the drag-start check follows the reading to. The reading's own picture is always there too: the model is asked only with a picture, and the picture it read is kept with the reading. So the words mode of the offline check tests a path the live explorer does not take, and it is dropped from later offline checks. What L84 still covers is a layer the picture cannot place while both pictures are there.

The path with no pictures is removed (27 Dec). `AndroidDragStarts.Followed` now takes both pictures and refuses a missing one; pictures of different sizes, as after a turn of the phone, find nothing in each other, so every layer not at all four edges is left out, as before. Its two tests are removed with it: the theory of six cases in `AndroidDragStartEdgeTests.cs` that a moved layer is left out whatever the trees' words show, and the same case in `AndroidDragStartFollowTests.cs`, with two helpers only they used. The drag-start check in the explorer, should a picture ever be missing with a reading, which the code never does, allows no start and says why, rather than judge one without the pictures (checked in code, not by test). The tree's words still propose a move where the picture shows lookalike places, as before. The full suite passes after the removal: 1961 passed, 1 skipped (checked by test).

Pushed to `origin/main` on 27 Dec, after a fetch showed no new commits there: the six commits from the L40 sheet tests (`75fbb78`) to the removal of the path with no pictures (`402011e`), the L83 tests (`6dec6e1`), the L83 fix (`cf5985c`), the offline F6 check with L84 (`0a4b496`) and the L84 correction (`55c4a27`) between them. CI was not waited on.


Predicted from the code, not checked by test: a put-back whose drag is longer than the room left on a lowered sheet keeps its length when moved along its line, so no start is allowed and no drag is sent; how a put-back should then shorten or split its drag is not decided.


Build order: the tests in one commit (with the pass-through signature); then the L80 fix (built), which keeps each place's last placement label, reading and what it was read on, and restores them when a return to the place is confirmed; then the L79 fix (built), which records each drag's followed reading; then the rule (built) in its own commit, with the full suite, the replay of the past recordings F1 to F6, and the replay difference report after it. The replay does not compute drags (checked in code), so the offline run on the F6 screenshots is the check on recorded data.

The rule is built (26 Dec). `AndroidDragStarts.Refused(reading, content, x, y)` replaces the A3 check, and the old signature on the container's box alone is removed. A start is allowed only where the followed reading has the content's own layer on top, at least 12 pixels inside every layer edge near the point and off every drawing area; where the content is on the screen itself, only off every layer and drawing area. The content's layer is the topmost layer, other than a backdrop, that holds at least 85% (the share Rule A uses for a node on a layer) of the area of what the drag moves. What moves is the items the last step saw move with the content, where known, or else the container's shown items with words, leaving out drawn surfaces; each is cut to the container's box, and the box stands in where neither is known. Where no layer holds that share, the layer is the screen, unless that share lies on drawing areas under every layer, and then the reading has no layer for what the drag moves and no start is allowed (checked in code). What moves comes from the tree alone; the agreement with the picture this section asks for is not built, and the layer it is judged against is the model's reading.

Results with the rule: all eleven Phase 2b tests pass, and all 1944 Android tests pass but one skipped, a Windows-only test skipped before too (checked by test). Two tests were changed with the rule, each said here. Test 8's exploration test looked for the reason in the run's progress markers, where a drag's notes never go; the notes are in the screen's mapping summary in the report, and the test now reads both. The corrected test still fails on the code before the rule and passes with it (checked by test). The A3 tests in `AndroidDragStartTests.cs` gave the container's box alone; they now give the sheet's rows as what moves, from y 290 to 440, and y 400 to 440 once the sheet is followed down, and their expectations are unchanged. The drawer test among them now fails on the code before the rule, whose pass-through ignored what moves (checked by test). On the commit, 42bf52a, all Android tests were run again with the same result (checked by test). The replay was run on 42bf52a and on 283bad2, the commit before the rule, over F1 to F6 and the two real-app recordings, in its five modes (trees, decisions, shadow placement with stored answers and no model calls, corpus checks, focus order): all 80 runs ended without error and all 120 output files are byte-identical, so the difference report has no difference to explain (checked by replay). That is expected, as the replay calls none of the drag code (checked in code), so it says nothing about the rule. The whole suite, with the environment failures of this machine, is not run yet. The offline run on the F6 screenshots is above: it refuses the four L40 starts and 2 of the 16 drags that moved the content (L82).

Predicted, from the rule's code (inferred, not checked by test):

- A layer that wholly holds the content's rows over another that also does, such as a dialog drawn in the app's own window over a list whose rows stay in the tree, is taken as the content's layer, as the topmost wins. A drag there would start on the dialog. The bottom-most was not chosen, as a reading that lists the app's whole content as one layer under a sheet would then refuse every start on the sheet.
- A model box drawn short of the content's layer, holding less than 85% of what moves, makes the content's layer the screen, so every start on that layer is refused and the drag is moved or not sent.
- A list whose rows have no words in the tree and that has not moved yet is judged by its container's box. Where that box spans a map, as in F6, no drag is sent for it unless a scroll action has first moved its rows.
- Starts on a card or bar over the content are now refused where A3 allowed them, so a drag is moved along its line more often, and more often no start is found (below).

Predicted: the positive rule refuses more starts than A3 did, so a put-back may find no start on any line more often, and the explorer's handling of a failed put-back then applies (L75). Phase 4 judges where such a put-back ends.

### The R10 real-app run and L85 (27 Dec)

R10 was a 5 minute real-app run on cab29ae, started on screen 1, to check earlier fixture results; it ended by itself after 846 s (observed). Every placement named the home screen correctly (checked in the recording). Its main issue is L85. The home screen's page grows past the screen when it scrolls, and Android sends no scroll event, so the no-scroll-event rule (b5683db, A16) ended mapping at step 1 as a change of layout. Testing then raised the page and stopped, first on a picture change and then on another view's scroll event, and later visits ran the methods and taps left from the raised page with the boxes read on the first picture (observed). Nothing put the page back: a later visit scrolls back only a mapped list, and placing puts content back only when the tree has lost the screen's shape (checked in code).

The first tests (d52b3b9) were wrong in one place: the tap test's Tab key moved the page without moving focus. With focus moved as on the phone, it passed on cab29ae, as the investigation follows the page (checked by test). Mapping the page as one long screen was dropped by decision, since once the panel fills the screen only the tree tells a scrolled page from a slid panel. The fix built instead: before a later visit to a screen whose mapping found its layout changes, content away from where it was when the model read the screen, by the picture and the tree together, is moved back once as mapping does; content a move back left is not moved back again. The new test follows the phone path and fails on cab29ae; it passes with the fix, as do the Android tests (checked by test). Not checked on the phone.

Pushed to `origin/main` on 27 Dec, after a fetch showed no new commits there: the L85 ledger entry and first tests (`d52b3b9`) and the later-visit put-back fix (`f52222d`). CI was not waited on.

Not recorded, from R10: a mapping drag was allowed at (540, 2035), 12 pixels above the followed sheet top, where tree 40 shows the map. What moves was not known, so the container's whole box stood in and the content's layer was the screen (checked in code); the screenshot is not checked.

### R11 and the fixture's home screen rebuilt (28 Dec)

R11, on f52222d, ended as R10 did: mapping's first scroll action collapsed the home screen's sheet, nothing brought back the first layout, and the L85 put-back failed (observed; ledger L85 to L88). Rather than fix from the phone, the fixture's home screen is rebuilt first to the real app's layout as its recorded trees show it, so these failures can be met and predicted offline. The page filling the window is the scrollable node; the map runs from the top to the sheet's divider and is redrawn as the divider moves; the grip, the round buttons and the top bar follow the divider; the tabs sit in the sheet's header; scroll forward expands and backward collapses, so neither returns to the first layout; and the drawer slides in over 250 ms. The numbers are in a plain Java class checked by a check of its own (checked by the check). The app is compiled and not run on a phone, and the twin is not updated.

Predicted on the rebuilt fixture with today's recorder, from the code and R11 (inferred, not run): mapping's first scroll action backward collapses the sheet and mapping ends as a change of layout (L85, L88); a put-back drag can start on the stretched map and move nothing (L86, L40); Explore by Touch may touch the map (L87); and the L85 put-back has few paired items to go by.

Pushed to `origin/main` on 28 Dec as `16bcce8`, after a fetch showed no new commits there. CI was not waited on.

## Phase 3: results credited from what happened (Rule B)

- A tap that reached another control is filed as that, naming what was on top, and no graph edge is credited (L55).
- A target with no node is credited only from a change at the target or a new place, always as inferred.
- The unlabelled-row and holder cases are rechecked under this rule: L5, L6, L38, L43 (each "not tried" on the phone).
- Names: steps and the tester's permission question name targets from the model's reading, with the tree's words where they agree (HR2, L51).

## Phase 4: put-backs judged by where the content ends (Rule C)

- The reference is the layout the investigation started from; a layout already back sends nothing (C0, HR8; L60).
- One measure over tree and picture, and one settable tolerance at every comparison: the start test, the near test and the put-back's own end test (C1, C2, HR7; L57).
- The closest layout is kept and returned to when a put-back fails (C3; L58).
- After each pass that may move content, the layout is compared with the reference and put back before the next pass (HR9; L58).
- A layout that cannot be restored is marked as changed for later visits (C4).
- Also in this phase: the small gap no drag can close (L41), the number of setup inputs per put-back (L24), and the earlier put-back fixes not yet tried on the phone (L22).

## Phase 5: returns and ways off

- Wait for the tree and the picture to settle after Back and taps; never send Back again before the first is judged (HR15; L59's Back-again shape).
- Use the place's close control in the normal return when Back did not leave it, before the launcher entry or a restart (HR17; L11, L48).
- Find a close control from the model's reading as well as the tree: an X the model sees near the top right corner of a panel, top left for right-to-left languages, is used even with no node, and is judged by its outcome (HR18).
- After a restart or the launcher entry, place the phone by its tab state as the model sees it, checked against the tree (HR11; L39).
- The tab that Back changed is tapped back, with the J11 fallback when it cannot be, and the moved-tab check at the other places Back is sent (L14, and the F5 review's "still open" items).
- The unsafe "Open" panel-closed check from the F5 review's "still open" list.
- Return counting by its actual way, not "from the launcher entry" (L35).
- Each drawer item needing its own visit (L15). This is efficiency, and it may be left open if the rest of the phase is done.
- TalkBack turned off with its own activity before a way off (L52).
- A model-named close control tapped before the place's other controls (L49, not tried).

## Phase 6: other open issues

- **TalkBack's speech box (L45).** In F5 the box kept changing 3 s after speech began, outside the F4 rule's 600 ms. The frames must be checked in the F5 recording first, to find the cause before any change.
- **Swipe on a sheet with no scroll event (L23).** Recheck after Phases 2 and 4, as the targets it skips may then be placed correctly.
- **Explore by Touch reaching only a whole-app view (L30, L31).** Causes not checked. Investigate in replay first, then decide.
- **A model answer refused for its form (L50).** The F4 fix is not checked on the phone. Add a replay test from F5's model answers.
- **Risky words (L44)** stay as decided: held until the end and asked once. The held tap's placement is fixed in Phase 2.
- **A switch put back after its tap (L42, not tried)** and **a full-window page as screen or overlay (L47, not tried):** no new work. They are checked on the next round.
- **Results that depend on other state (HR19):** record the state with the result, such as a checkbox before Continue.

## Phase 7: fixture, test copy and corpus checks

- **Fixture switches:**
  - a map that pans under a drag (HR1);
  - a drawing area that is not a map, such as a chart (HR23);
  - a backdrop with no node at all;
  - a control drawn with no node in the sheet;
  - an X close control drawn with no node in the top right corner (HR18).
- **The stub-model test copy:** touch-taking views with no click flag, a container that refuses touches above its content, the 250 ms close animation, and a scroll action that stops short (HR21). It runs each place in each state: sheet down and raised, either tab, drawer open and closed, and a layout changed between visits.
- **A plain-setting baseline:** every hazard switch off, run in the test copy (HR20). On the phone it is part of the round.
- **Corpus checks from the picture.** K1, K2 and K4 use the tree's touch routing, so by ground rule 1 they can miss what the tree hides. Add picture-based checks:
  - K9: a drag after which the picture of the content did not move;
  - K10: a tap where the planned target was not seen at the point in the picture.

## Debugging and round size

Decided on 25 Dec: three paid phone rounds, each testing one family of rules, rather than one round after all phases. The aim is that every issue a round finds has its cause found from the recording. A round that finds an issue whose cause cannot be found has not made progress.

The record so far supports this:

- F5's new issues came from old code reaching a new state, not from new code. The code at fault in L54 to L58 and L60 dates from 30 November to 15 December (checked with git blame). The L14 fix changed the order of testing, so the drawer was first tested over the Lines tab, and that state showed them (observed in the F5 review).
- Where a cause stayed unknown, a record was missing. L55's cause is not checked because steps do not record the planned target. L60's is only inferred because the put-back's reference layout is not recorded. L30, L31 and L46 are "cause not checked" for the same kind of reason.

So each round has these rules:

1. **Decision records first.** Every input carries the decision record of Phase 1, so a new issue names its rule from the recording.
2. **Old and new rules behind a temporary setting.** Each rule family changed in a round can be switched back to its old form for replay, so the same recording can be replayed both ways and the difference read step by step. The old form is removed once the new one is confirmed on the phone. This is a setting for debugging, not a fixture switch.
3. **A replay difference report after each phase.** Replays of F1 to F5 and the real-app recordings list which steps changed and why. The report is reviewed before the next phase builds on it.
4. **New states found offline.** The test copy runs every state the fixture can reach (Phase 7), so a state a fix newly reaches shows up before the phone.
5. **A stop rule.** When a round finds an issue whose cause cannot be found from its recording, the next work is the missing record, not a fix.

## The three rounds

| Round | Phases | What changes on the phone | Gate |
|-------|--------|---------------------------|------|
| F6 | 0, P, 1, 2, with their parts of 7 | Placement of every input (Rule A), and the cached question order | Gate F6 below |
| F7 | 2b, 3 and 4, with their parts of 7 | Drag starts by the positive rule (Rule A part A3, L77, L78), crediting of results (Rule B) and put-backs (Rule C) | Gate F7 below |
| F8 | 5 and 6, with their parts of 7 | Returns, ways off and the other open issues | Gate F8 below |

Why this order:

- Prompt caching is proved offline before F6: the corpus re-ask must score as before. So a difference on the phone in F6 comes from Rule A, and each one has its decision record.
- Rule A makes failures safe before put-backs are fixed: a target that is covered because a put-back failed is refused with a reason, not tapped in the wrong place. So F6 is readable even while L56 to L60 are open.
- Rule B depends on the planned target being recorded (Phase 1), and Rule C's measure depends on the model reading and picture relocation (Phases 1 and 2).
- Returns (Phase 5) depend on the settled-state wait and the close control found by the model, which use all of the above.

Each round is short recordings forming one exploration of the fixture, from home with the app restarted, as in earlier rounds. The real app is tested after F8 has been reviewed, unless a round's review says otherwise.

## The gates

Every round's gate:

1. The full suite shows no new failures against the baseline, and every new test failed on the old code.
2. The test copy runs a whole exploration of the fixture in every state, with each hazard on and with all off, and meets the answer key with no unexplained difference.
3. Replays of F1 to F5 and the real-app recordings show no difference that the difference report does not explain.
4. The corpus checks, old and new, find none of the shapes the round's phases fixed. Any that remain are listed with a reason.
5. The ledger, register, CHANGELOG and wiki are updated, with predicted issues counted separately.

Gate F6 also needs:

- the replay corpus re-asked once in the cached question order, scoring as before, with the share of input read from the cache in its report;
- on the F5 replay: the held tap placed on "Add favourite place", the drawer's put-back drags not sent, and a tap outside the drawer tried on the backdrop.

Status of Gate F6 on 26 Dec (see [the Gate F6 re-ask](android-exploration-gate-f6-reask.md)):

- The corpus re-ask is met. The 25 Dec fixture recording, F1 to F5 and R9 were asked again in the cached order: 356 questions to Claude Opus 5.5 for 513 decisions, 36.1% of input read from the cache, about US$16.42 at list prices against US$23.12 with no cache, computed from the tokens (observed). The 25 Dec recording gives the same 11 verdicts and places as its earlier model replay (checked). The others had no earlier model replay; their places meet the answer key and the screenshots, apart from L47's page kinds in F3 and F5 and L50's unnamed About page, both from the replay asking without the live explorer's later fixes (observed; L76). R9's decision 13, the Train page after the Bus page, is not decided. The labelled 16 Dec real-app corpus is not in the workspace and was not scored again (not checked).
- The F5 decisions are not met as written: the replay tool does not decide inputs again, so it cannot show them (checked in code). They are checked by test on the test-side twin only.
- The common items were last run at `7ad1d22`; no code changed since.

Status of Gate F6 after the phone round on 26 Dec (see [the F6 review](android-exploration-failure-review-f6.md)):

- The three F5 checks are met on the phone: the held tap on "Add favourite place" was placed where the raised sheet had moved it, no drag was sent on the drawer, and the tap outside the drawer closed it (observed).
- Rule A part A3 did not keep drags off the map or the Layers card: L40 reproduced at the same points as in F5. The code refuses only the cases it names, not every start off the dragged content's layer (L77, L78, checked by test on the recorded screenshots).
- Two record faults: a drag's record gives the reading unfollowed (L79), and steps after a return confirmed by the tree carry the other screen's place and reading (L80).
- 5 new issues, each with its cause found from the recording. US$4.08 of model use, 51% of input read from the cache.

Gate F7 also needs, from Phase 2b: in the offline test file `tests/Recorder.Tests/ZzF6DragStartProbe.cs` (not committed; see Phase 2b), on the F6 recorded screenshots, the four starts of L40 refused and the drags that moved content allowed; and on the phone, no drag that starts on the map, on a card or on any layer but the dragged content's own (L40, L77, L78), with each refused start's reason in its decision record. Gate F7 also needs, on the F5 replay: the mis-tap of L54 not credited to its planned target (L55), and no put-back that passes within the tolerance and goes on, or ends further than its closest layout (K8 finds none).

Gate F8 also needs, on the F4 and F5 replays: the prompt left by its close control in the normal return (L11, L48), and no Back sent again before the first was judged.

After each round, its review states for each new issue whether its cause was found from the recording. That count is the round's measure of progress, beside the open count.

## Decisions

Made on 25 Dec:

- Prompt caching is built first (Phase P), to lower the cost of testing.
- The ledger takes the status "Predicted, not seen on the phone" (Phase 0).
- Three paid phone rounds, F6 to F8, each testing one family of rules, as set out above. All phases are built, in the order of the rounds.
