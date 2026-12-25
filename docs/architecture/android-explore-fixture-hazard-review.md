# Explore fixture hazard review

This review goes through each part of the Explore Fixture app, asks how the exploration could fail on it, and checks whether the recorder has a rule or code for that case. It was written before the sixth fixture round, from the fixture's source, the recorder's source and the F5 recording. It does not wait for a phone run to show each failure.

Each entry gives:

- what the fixture does (checked in the fixture's source unless stated);
- how the exploration may fail there;
- what the recorder has now, with its evidence status;
- the gap and what to add.

Evidence status terms: observed (seen in a recording or report), checked in code, checked by test, inferred, not checked. Ledger issues are named L1 to L60, cause groups G1 to G9 and corpus checks K1 to K8, as in the issue ledger. Additions to build are HR1 to HR23 (HR for hazard review, so they are not confused with the sub-rules A1 to A3 of the F5 review).

## The principle

The accessibility tree cannot be trusted on its own. Badly written and buggy apps have content that is not in the tree, or is described wrongly in it: views that take touches with no click flag, containers that refuse touches, wrong bounds, missing nodes. The tree may only be used together with the model's interpretation of the screen picture.

So, for every input:

1. What is at the point, and what is on top, comes from the model's reading of the picture. The tree adds precise bounds, names and actions where it agrees with the picture.
2. When the model's reading is reused (a route step, a later visit, a put-back), the picture at that place must still match what the model saw. If it does not, the model is asked again. This keeps model calls to the places where the screen changed.
3. Every input is judged by its outcome against what was planned (Rule B).
4. Where the tree and the picture disagree, the picture reading is used, and the disagreement is reported as a finding: it is what a screen reader user meets.

## The general finding

Most entries below share one cause: the recorder still decides what an input reaches from the tree alone in several places. Fixing the tree rules would not help, because a real app can break any tree rule.

- The test for the item on top at a point (TopAt in AndroidExplorerSteps) uses only the tree's drawing order and flags. It counts only visible nodes that have words or are clickable, long-clickable, focusable, screen-reader focusable, checkable or editable (checked in code).
- So a view with no words and no click flag counts as see-through. In the fixture that is the layers card, the drawer panel and the sheet's panel. On the phone each of them takes the touch (checked in the fixture's source).
- A view can also refuse a touch the tree says it should take. The sheet's container does that above its panel (checked in the fixture's source).

Places that decide from the tree alone (checked in code):

- the item on top, and so the step's target and its name (TopAt, MayReachAt, DrawnUnderAt);
- the route follower's check before a route tap, which looks only for drawn content (AndroidAppExploration, around line 2147);
- the point for a tap outside a panel (AndroidInWindowArrival.OutsidePoint);
- drag starts, chosen inside the scroll container's tree bounds;
- the put-back's start and end tests, which compare trees.

Where the investigation taps directly, it already starts from the model's targets and checks the picture at the point against the start (InvestigationViewport.PointProblem, checked in code). That is the shape every other input needs. Entries below name which input each gap is in.

The rule register's earlier decision to name a step's target as the item on top by the tree's drawing order is one of these tree-only rules. It needs the same change.

## Home: the map

What the fixture does:

- It is a clickable TextureView labelled "Map" that covers the whole window.
- A tap closes the layers card. A tap on a marker opens a place page.
- A drag does nothing.

How it may fail:

1. A tap that misses an item lands on the map and closes the card, so the card visit ends early.
2. Taps on markers would open place pages the exploration was told to leave alone.
3. A real map pans under a drag. The tree does not change, but the picture does. The fixture's map never pans, so the fixture cannot show this.

What we have:

- Taps on drawn content are refused at the point, for direct touch, route steps and the tap outside (L27; checked in code, observed in F4 and F5).
- Markers are never tapped (observed in F5).

Gaps and what to add:

Decision (25 Dec): a drawing area and a map drawn on a drawing area are different things.

- A drawing area is any surface the app draws on, such as a canvas or a TextureView.
- A map is content drawn on one. Maps from the common map providers are likely to respond at least to a direct tap, so the exploration does not tap or drag on a map for now, including for a tap outside a panel. Map handling is planned for later work.
- The model's reading of the picture decides whether a drawing area shows a map. The tree's surface type is only a hint, because a map can also be drawn in a web view or by ordinary views, and a surface can show something that is not a map.

- HR1. Add a fixture switch that makes the map pan under a drag. Then test that no drag starts on the map, that a drag that reaches it by accident (as in L40) is never counted as moving the sheet or a list, and that the picture change is put down to the drag, not to the app changing by itself. (Not checked.)
- HR22. The model's reading of a place says, for each drawing area it sees, whether it shows a map. The point checks for every input use that: no input lands on a map. The current rule refuses taps on any tree surface (L27), which misses a map with no surface node and refuses every surface the same way. (Checked in code.)
- HR23. Add a fixture drawing area that is not a map, such as a chart, with a switch, so the map and non-map cases are both tested.

## Home: the top bar

What the fixture does:

- The search bar is a clickable holder with a text child "Search places" (the L43 shape).
- The menu button is an ImageButton labelled "Main menu".

How it may fail:

1. Steps and intents name the holder "Unlabelled LinearLayout (search_bar)", though a person sees "Search places". F5 named route taps this way (observed in F5, steps 184 and 463). The focus results already say "Unlabelled LinearLayout holding "Search places"", so the two naming rules differ.

What we have:

- The tap reaches the holder, which is correct (observed in F5).

Gaps and what to add:

- HR2. Name a step's target from what the model sees at the point, using the tree's words where they agree: a holder is named by the words it shows. Where the model reads words the tree does not give, use the model's words and report the missing label. This replaces the earlier rule that names the item on top by the tree's drawing order. It is also a report wording fix (group G7) and a new candidate issue. (Inferred cause, observed effect.)

## Home: the round buttons (layers and location)

What the fixture does:

- Two ImageButtons at the right with no label.
- The layers button opens the layers card. The location button shows a toast.
- When the sheet is raised it covers both buttons.

How it may fail:

1. When the sheet is raised, a route step to the layers card finds the layers button in the tree. The route follower checks only for drawn content at the point (checked in code, AndroidAppExploration around line 2147). TopAt gives the sheet row on top, which is not drawn content, so the tap is sent and opens a stop page (inferred).
2. A later visit's pending tap does the same (L54, observed in F5).
3. The location button's toast is in a system window. A toast that stays up can be read as a new window, or hide the next tap's toast.

What we have:

- Toasts are recognised and the recorder waits for the last one to go (observed in F5: "Showing your place Explore Fixture").
- Hidden focus on the buttons is reported correctly (observed in F5, stop 14 judged entirely hidden).
- Rule C (never choose a hidden item) is written in the cause groups but not built.

Gaps and what to add:

- HR3. Route follower: a route step taps where the model located the control when the route was learnt. Before the tap, the picture there must still match what the model saw. If it does not, ask the model where the control is now. If the model sees it covered or cannot find it, do not tap: put the screen back (HR9), try again, and do not count it as the route failing. The tree refines the point only where it agrees with the model. (Not built.)
- HR4. The same for pending taps on later visits (the L54 fix): the stored point is used only if the picture still matches the model's reading there.
- HR5. Record the planned target in every explorer step, beside the item on top (the gap from the F5 review). Then the corpus checks can see a tap that reached something else.

## Home: the bottom sheet

What the fixture does:

- The container is scrollable and not clickable. It covers the map from the top of the panel's highest position down.
- Above the panel, the container refuses a touch that starts there, so a drag there reaches the map (L40).
- The panel is drawn with no node of its own for its padding and handle (L46).
- SCROLL_FORWARD moves the panel fully up. SCROLL_BACKWARD moves it to the nearest 7 px step, never exactly down (L57).
- Focus on a row below the visible part moves the panel fully up.
- A drag loses 20 px, and a fling travels a further 10 px.
- No scroll events are sent.

How it may fail:

1. A drag started in the container above the panel moves nothing (L40, observed in F2 to F5: 8 drags per round that moved nothing, K2).
2. A drag started on the handle or the padding is judged as starting on whatever TopAt finds there, because those areas count as see-through (inferred).
3. A put-back by scroll action stops 4 px short of down. An exact comparison fails and the next put-back drags again (L57, observed in F5).
4. The Tab pass or a TalkBack swipe raises the panel. A later visit, or the drawer's visit, then starts with the panel up and the reference for putting it back is the wrong one (L56, L58 and L60, observed in F5).
5. With no scroll events, a move is seen only by comparing trees or pictures.

What we have:

- Drag starts are chosen from the tree, inside the scroll container (checked in code). That is the L40 shape.
- The put-back learns drag loss and fling (checked by test, H1 to H4).
- A small tolerance is used for some put-back comparisons, but not at the start check (L57, checked in code).

Gaps and what to add:

- HR6. Start a drag only where the model sees the content that should move. The tree's scroll container is used only where it agrees. Judge the drag by the picture: the content moved by about the drag's length (Rules A and B). A start that moved nothing is not used again on that screen (K2 becomes a guard, not only a check).
- HR7. Use one tolerance for "back where it was", settable, at every comparison that decides a put-back: AtStart, NearAsync and the put-back's own end test (L57). Each comparison uses the picture as well as the tree, so content with no node, such as a sheet's handle, is also compared.
- HR8. The reference for a put-back after an investigation is the layout that investigation started from, measured before its first step, as Rule C0 of the F5 review sets out. It is not the place's first-seen layout. A layout already back sends nothing (L60).
- HR9. After every pass that may move content (Tab, swipe, scroll actions), compare the tree and the picture with the place's reference before the next pass. If it moved, put it back then, not at the end (L58).

## Home: the tabs

What the fixture does:

- Two tabs, Nearby and Lines, in a tab bar drawn over the sheet.
- Lines shows rows "Line 1" to "Line 8", each with the same detail "To Fixture Terminal".
- A restart of the app loses the Lines state.

How it may fail:

1. Rows of one design with the same detail are look-alikes. A picture search for "Line 3" may find another row (inferred).
2. After a restart, the app is on Nearby. If the recorder still thinks it is on Lines, the next route skips the Lines tab step (L39, observed in F4).
3. A tab tap while the card or drawer is open changes the tab behind the panel (L13, L14, met).

What we have:

- Tab states are separate places with their own tab step (checked in code).
- After a restart the phone is placed again from what is on screen (checked in code, AndroidWaysOff). Whether the tab state is read again, not assumed, is not checked.

Gaps and what to add:

- HR10. When a control is found again in the picture, match by the words the model read in it, not only by look. If more than one place matches, ask the model. If it is still not unique, do not tap (Rule A).
- HR11. After a restart or the launcher entry, place the phone by its tab state as well as its screen, from the tab the model sees selected, checked against the tree's selected tab. Add a test where the tab state is lost (not checked).

## The layers card

What the fixture does:

- A LinearLayout that takes every touch on it (an onTouch listener that returns true) and is not clickable.
- No pane title and no window change.
- Only a tap on the map closes it. Back does not.
- Four switches; switch 1 starts on.
- It covers the layers button wholly and the location button partly. Its right padding lies over the round buttons (about x 1017 to 1038).

How it may fail:

1. TopAt at a point in the card's padding gives the round button under it. A tap planned there would hit the card and do nothing (inferred).
2. Back does nothing, so the way off must be found: map tap, launcher entry or restart (L39, observed in F4).
3. A tap on the map to close it must not land on a marker or on the sheet (inferred).
4. Taps on its switches change state that must be put back (H4, met).

What we have:

- The card is recognised as an overlay drawn in the window (observed in F5).
- The tap outside was not tried: "No point outside the panel was clear of the controls behind it" (observed in F5). The map counts as drawn content everywhere, so no point is allowed (checked in code, OutsidePoint).
- Ways off: the place's close control, then the launcher entry, then a restart (checked in code).

Gaps and what to add:

- HR12. The item on top at any point comes from the model's reading of the picture, not from TopAt. The model's reading of a place names the panels, cards and sheets it sees and the controls they cover, and the tree's nodes are matched to it. A node under a panel the model sees is covered, whatever the tree's flags say. Where TopAt and the model disagree, the model is used and the disagreement is reported. Every input in this list uses this reading.
- HR13. Tap outside a panel with no backdrop. Decision (25 Dec): never onto a map, so the layers card keeps its present ways off (the launcher entry, then a restart). Onto a drawing area the model judges is not a map, or onto plain screen behind, the model chooses a point far from anything it sees as a control, and the tap is judged by its outcome (the panel closed, nothing else opened). If something else opened, record it and put it back. Taps onto plain screen or a non-map drawing area were confirmed on 25 Dec.

## The drawer

What the fixture does:

- A full-window container holding a clickable backdrop (scrim, not important for accessibility) and a 300 dp panel. The panel takes every touch and is not clickable.
- Six rows, each a clickable holder with text children. Some row text moves on a timer (L5).
- Back closes it with a 250 ms animation. Back during the animation is used up and does nothing. A row tap during the animation does nothing. A menu tap during it does nothing.
- A tap on the backdrop closes it.

How it may fail:

1. The tap outside the drawer is never tried. OutsidePoint lets through only the panel and its ancestors. The backdrop is the panel's sibling, so it counts as a control behind, and it covers the whole window. The map under it counts as drawn content (checked in code, AndroidInWindowArrival.OutsidePoint). This is the cause of L28 and L29.
2. On the panel's empty area below the rows, TopAt gives the backdrop, which is clickable and closes the drawer. A tap planned there closes the drawer instead (inferred).
3. A Back sent again because the drawer had not yet gone leaves the app from home (L59 shape, observed in F1 and F4).
4. A menu tap sent within 250 ms of a Back does nothing. The route then counts a failure that is only timing (inferred; the wait after Back is not checked).
5. The fixture's README says the backdrop has no node. The recorder's tree holds it (observed in F5: "Unlabelled View at [0,0,1080,2404]").

What we have:

- The drawer is recognised as a modal panel in the window with a darkened screen behind (observed in F5).
- Focus behind it is reported as a 2.4.3 failure (observed in F5).

Gaps and what to add:

- HR14. The tap-outside point is chosen from the model's reading: the model marks the panel and any backdrop it sees, such as a dimmed area, and the point is on the backdrop, far from anything the model sees as a control. The tree is used only to refuse a point where it shows a control that the model also sees there. The outcome is checked: the panel closed and nothing else opened. Test with the drawer from F5, where the tree alone refused every point (fails on the old code). This fixes L28 and L29.
- HR15. After Back, a menu tap or a row tap, wait until both the tree and the picture stop changing before judging the result or sending the next input. Never send a second Back until the first is judged (L59).
- HR16. Correct the fixture README and the code comment: the backdrop has a node in the recorder's tree.

## The account prompt

What the fixture does:

- A full-screen Dialog that ignores Back by default.
- An ImageButton labelled "Close" in the top left corner.
- Holder controls of the L6 shape, a checkbox and Continue.
- Continue shows "Accept the terms first" or "Account step done", depending on the checkbox.
- Two ways in: the drawer's row and "Add favourite place".

How it may fail:

1. Back does nothing, so the return from the prompt must use Close. If the return path uses only Back, the prompt is left by a restart (L11, observed in F4).
2. The close rule J17 finds a close control from the tree only: a node named close or cancel, or an X, or a node of an image class with no words in the top right quarter of the place. A part the model names as closing is used only when it is in the tree (checked in code, AndroidCloseControl; corrected on 25 Dec, as this review first said an unlabelled X was not found). So a close control with no node, or one drawn by a view whose class is not an image class, is not found, and the top left corner is not tried for right-to-left layouts. The fixture's Close is in the top left and labelled, so it tests only the easy case.
3. Continue's toast differs with the checkbox state, so the same tap gives different results on two visits (group G5, inferred).
4. Reached by two ways, it may be found as two places (L11, met in F4).

What we have:

- The prompt's Close is used as a way off when stuck (observed in F5, step 546).
- Toasts after the tap are recorded (observed in F5).

Gaps and what to add:

- HR17. Use the place's close control in the normal return, before the launcher entry or a restart, when Back did not leave the place (Decision 1 from L39). Whether ReturnAsync tries it is not checked.
- HR18. Find a close control from the model's reading as well as the tree: a part the model sees as a close control, such as an X with no words near the top right corner of a panel (top left for right-to-left layouts), is used even with no node or with a class that is not an image class, and is judged by its outcome. Add a fixture switch for an X drawn with no node in the top right corner.
- HR19. When a control's result depends on other state, record that state with the result, and do not judge two visits against each other without it. (Inferred.)

## The pages

What the fixture does:

- Notifications, Settings, Help, About, Saved places, the stop pages and the search page share one layout. The window title is the heading.
- About has long text, so TalkBack's speech box applies (L45).

How it may fail:

1. Pages with one layout can be taken for one place (inferred; met in F5).
2. A long text read in one speech box can be cut off, or taken to have stopped early (L45).

What we have:

- Pages are told apart by their words and window title (observed in F5).

Gaps and what to add:

- None new.

## The fixture itself

How it may fail:

1. Each hazard has a switch with a plain setting. The plain settings have not been run on the phone, so we have not shown that each rule does no harm on a well-built screen (not checked).
2. The test copy of the fixture with a stub model does not model the sheet's movement, the drawer's animation, the holders, touch listeners or the speech box (checked in code).

Gaps and what to add:

- HR20. Run the plain settings once in the test copy, then once on the phone, and record the results as a baseline.
- HR21. Add to the test copy: touch-taking views with no click flag (the card and the panels), a container that refuses touches above its content, the 250 ms close animation, and a scroll action that stops short. Each one fails on the old code.

## The list to add

In the order I would build them. All are general rules; none names the fixture. The first item is the base for the rest: no input is decided from the tree alone.

1. HR12: the item on top comes from the model's reading of the picture, matched to the tree, with disagreements reported.
2. HR3 and HR4: route taps and pending taps use the model's location, checked against the picture before the tap (L54, Rule C).
3. HR14: the tap-outside point is chosen from the model's reading of the panel and backdrop (fixes L28 and L29).
4. HR5: record the planned target in each explorer step.
5. HR15: wait for the tree and picture to settle after Back and taps; never repeat Back before judging (L59).
6. HR7, HR8 and HR9: one settable tolerance over tree and picture, the investigation's own start layout as the reference, and a put-back after each pass that moves content (L56 to L58, L60).
7. HR6: drag starts placed by the model and judged by the picture (L40, Rules A and B).
8. HR10: find a control again by the words the model read, and refuse look-alikes.
9. HR11: place the phone by the tab state the model sees after a restart (L39).
10. HR17 and HR18: the close control in the normal return, and a close control found by the model from its place.
11. HR2: steps named from what the model sees, with the tree's words where they agree.
12. HR19: record the state a result depends on.
13. HR22 and HR13: the model marks which drawing areas show maps, and no input lands on a map; a tap outside a panel with no backdrop only onto plain screen or a non-map drawing area.
14. HR1, HR16, HR20, HR21 and HR23: fixture and test-copy work: a panning map switch, the README fix, the plain-setting baseline, the new test-copy hazards and a non-map drawing area.
15. Later work, not now: map handling.

## Model cost

Items 1 to 3 add model questions only where the picture no longer matches what the model last saw at that place. A route over unchanged screens reuses the model's earlier reading and adds a picture comparison, with no model call. (Inferred; the number of extra calls is not measured.)
