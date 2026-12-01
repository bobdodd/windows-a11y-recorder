# Live Android investigation: complete screens and screen understanding

Written 2026-11-30, after the Explore app run at 8524a53 gave every node
of the Navigation Fixture its expected result. It plans the next work on
live screen investigation and app exploration. Nothing in it is built.

Each statement about today's recorder is marked as one of:

- **Checked**: read in the source named.
- **Inference**: expected from Android's documented behaviour or from
  what was checked, and settled by the fixture named with it.
- **Not checked**: an open point, with the stage that settles it.

The rules that already govern investigation still hold:

- The vision model runs first, then its proposals are matched to the
  Android tree. A model proposal is never activation evidence.
- AI is used only when a non-AI test cannot answer the question.
- Back is sent only on app screens other than home, and every Back is
  checked. The app is never restarted with a clear-task flag, because
  that can log the tester out; the tester is asked for help instead.
- The report stays one clear, simple document, with screenshots of the
  relevant parts of the screen.

## Order of work

| Stage | Area | Why in this place |
|---|---|---|
| 1 | Content that changes without input | A change from a timer that lands after a tap is credited to the tap today, so every later result depends on this. |
| 2 | Modal dialogs and the screen hierarchy | Modals drawn inside the app's window are recorded as new screens today. |
| 3 | Complete screens: scrolling | Only the visible part of a screen is tested today. Stages 1 and 2 tell scrolling apart from changes without input and set the container to scroll. |
| 4 | Project description and screen understanding | The description field is small and can land at any point; screen purposes and predictions use the stitched screens of stage 3. |
| 5 | Form fields | Depends on the open decisions on typing and on closing the keyboard. |

Each stage adds a fixture screen or app, unit tests on recorded fixture
data, a phone run chosen by the owner, and entries in CHANGELOG.md, the
Android implementation plan and the project wiki.

## Stage 1: content that changes without input

### Today

- **Checked** (`AndroidPreviewMotion.cs`, `AndroidScreenInvestigation.cs`):
  a direct tap is skipped when moving pixels cover its point, and the
  pass stops when the active app or window changes.
- **Checked** (`AndroidDexAccessibilityCalls.cs`): the APK check finds
  calls to Android's recommended accessibility timeout.
- **Inference**: a dialog, toast or text change caused by a timer that
  arrives within a tap's wait is attributed to that tap.

### Changes

1. **Quiet watch.** On arriving at a screen, before any input, the
   recorder watches for a fixed time (5 seconds unless the owner
   decides otherwise). It records tree changes, window changes,
   announcement events, toast notifications, moving picture regions and
   what TalkBack said. The result is a list of nodes and regions that
   change by themselves, kept on the screen's node.
2. **Attribution.** During testing, a change that matches the quiet
   watch (same node or region, same kind of change) is not credited to
   an input. The report says the item changed by itself during the
   watch.
3. **Windows that appear without input.** A window that arrives with no
   input in flight becomes its own graph node, "appeared without input",
   with the seconds since arrival and since the last input. The current
   pass ends cleanly and says it was interrupted. The new window is
   investigated where it is, because a timer cannot be routed to. If
   the app has left the screen under test, for example to a sign-in
   screen, the tester is asked to return it, as after a caught Back.
4. **Announcements.** For text that changed without input, the report
   states, as separate items:
   - whether the node declared a live region (declaration);
   - whether TalkBack spoke the new text (observation from its log);
   - whether an announcement event was sent (observation).
5. **Timeouts and moving content.** A window that appears without input
   is reported with its time. The APK's timeout call sites are shown
   beside it as an APK-wide declaration, not as proof for that screen.
   Content that changes on a period, such as a carousel, is reported
   with its period. Whether a pause control exists is a model proposal
   matched to the tree, marked as inference.

### Fixture

A Dynamic Fixture screen with:

- a status line that changes every few seconds in a live region;
- one that changes without a live region;
- a button that shows a toast;
- an auto-advancing carousel with a pause button;
- a "session ending" dialog that appears after a delay, with a Continue
  button.

### Done when

The fixture run reports each self-changing item once. No tap is
credited with a change from the timers, and the delayed dialog is its
own node.

## Stage 2: modal dialogs and the screen hierarchy

### Today

- **Checked** (`AndroidScreenSignature.cs`): a window is a dialog when a
  window of the same app is below it, or when it is narrower than the
  widest app window. Screens are identified by window and the shape of
  the tree.
- **Inference**: a modal drawn inside the app's own window, as Compose
  and Flutter dialogs and many bottom sheets are, changes the shape of
  the tree and is recorded as a new screen.
- **Not checked**: whether content behind a modal can be reached by
  TalkBack or Tab. This is tested in this stage.

### Changes

1. **Signals for a modal, without AI.**
   - A separate window (today's rule).
   - Inside one window: a new layer on top in drawing order that covers
     the window, holding a smaller container.
   - In the picture: the area outside the container is uniformly
     darker than in the frame before the opening input. This is a
     measurement on the two frames.
   - A pane title, or a node marked dismissable.
   - Class names such as dialog or bottom sheet, as declarations only.

   The vision model is asked where the modal's boundary is only when
   these signals disagree, and its answer is marked as inference.
2. **Overlay nodes.** A modal becomes an overlay node under the screen
   it opened over, keyed by that screen and the overlay's own shape, so
   it is never a new screen.
3. **Background reachability.** On every overlay, the report states
   whether:
   - TalkBack swipe focus landed on a node outside the overlay;
   - Explore by Touch at sample points outside the container gave
     focus to a background node;
   - Tab reached a background node;
   - a tap outside the container closed it.

   A darkened background that can still be reached is reported as an
   item for review.
4. **Hierarchy, marked as inference.**
   - Overlays sit under the screen they opened over.
   - A Back that arrives where expected gives a child to parent link.
   - A list that opens screens of one shape is a list to item link.
   - Screens chosen by a selected item in a bar that stays in place are
     siblings (tabs).

   The navigation section shows the hierarchy as an indented list
   beside the existing graph.

### Fixture

Add to the Navigation Fixture:

- an in-window modal with a darkened layer whose background stays
  reachable (the fault);
- one that hides its background correctly;
- a bottom sheet;
- two tabs.

### Done when

Both in-window modals are overlay nodes, only the first is reported as
reachable behind, and the tabs and the list are shown in the hierarchy.

## Stage 3: complete screens: scrolling

### Today

- **Checked** (`AndroidScreenInvestigation.cs`): investigation runs on
  the visible viewport only. A scroll event with movement stops the
  pass; a scroll with no distance while the list's items have not moved
  is let through.
- **Checked** (`AndroidScreenInvestigation.cs`): the bounded passes are
  44 Explore by Touch samples, 40 Tab keys and 36 taps.
- **Checked** (`AndroidScreenSignature.cs`): runs of list items with the
  same shape count once, so a longer list is the same screen.
- **Checked** (phone app): the tree records each node's scroll
  position and range, scroll actions, collection and item positions,
  and scroll events with their distances and item ranges.
- **Inference**, settled by the Long Screen Fixture: which content is in
  the tree depends on the container.
  - A recycling list or a lazy Compose list has nodes only for items
    laid out on screen, plus a few nearby.
  - A plain scroll view keeps every child, with off-screen children
    marked not visible.
  - Web content and Flutter vary.

### Changes

1. **Find the containers.** From the tree, a container is a node that
   scrolls or offers scroll actions, with its collection size where
   Android gives one. The main vertical container is mapped first.
   Sideways carousels and nested containers are separate and bounded.
2. **Map the whole screen before testing.**
   - The recorder steps through the container one page at a time with
     the accessibility scroll action, sent by the phone app. It does
     not fling, and Android reports whether it worked. A slow swipe
     inside the container, away from proposed targets, is the
     fallback.
   - After each step, the tree and a picture are taken once scrolling
     has settled. Each step is a segment.
   - Mapping stops when the action is refused, nothing new appears,
     the collection's last item is shown, or the page limit is reached
     (10 pages by default). A screen stopped by the limit, such as an
     endless feed, is reported as partly mapped.
   - Mapping inputs are setup, not test evidence.
3. **Stitch.**
   - Items are matched across segments by window, class, resource name,
     text, description and order in the container.
   - The offset comes from the reported scroll distance or, when
     Android gives none, from the shift of matched items.
   - Pictures are joined at the same offset for a full-screen image.
     The image is labelled as stitched, and each target's crop comes
     from the segment it was seen in.
   - Nodes that do not move across segments, such as a top bar or a
     bottom bar, are kept once and marked fixed.
4. **Vision.** The model runs once per segment, because each is a
   phone-sized picture. Proposals are then matched to the stitched tree
   and duplicates in overlaps are merged.
5. **Testing the complete screen.**
   - **TalkBack swipe and Tab:** these move into content that is off
     screen, and the app scrolls. The stop guard allows scrolling in
     the mapped container, and the step limits scale with the mapped
     item count. A target reached after scrolling is reported as such.
   - **Explore by Touch and direct touch:** these reach only what is on
     screen. The recorder scrolls each segment into view, checks it
     against the map, and then tests that segment's targets; targets in
     an overlap are tested once.
   - **Returning to the start:** before each method and at the end, the
     recorder scrolls back to the start and checks the first segment
     against the map. Back is never used for this.
6. **New checks, from bounds and the tree:**
   - TalkBack or Tab focus on an item mostly covered by a fixed bar
     (focus hidden behind a fixed bar);
   - content reached by scrolling and touch but never by swipe or Tab;
   - a scrolling container with no scroll actions;
   - a list with no collection information, so TalkBack cannot say an
     item's position in the list.
7. **Screen identity.** Mapping never makes new screen nodes. The
   stitched tree's shape becomes the screen's shape.

### Fixture

A Long Screen Fixture with:

- a plain scroll view of about 30 mixed controls;
- a recycling list of 50 items;
- a top bar and a bottom bar that can cover focused items;
- a sideways carousel;
- a list that loads more items at its end.

### Done when

Every target on the fixture is found. Each method's result is given
for every target, focus hidden behind a bar is reported where the
fixture has it, and every method ends back at the start.

## Stage 4: project description and screen understanding

### Today

- **Checked** (`0001_core.sql` and later migrations): a project has a
  name and model settings, and no description.

### Changes

1. **Description field.**
   - A nullable description column on projects.
   - A wrapped, copyable text box in Project settings, for the purpose
     of the app or website.
   - The text is passed to every model prompt for that project. Each
     report and marker states the text used, so a run can be repeated.
2. **Screen titles, without AI first.** Pane title, then window title,
   then the first heading. Only a screen with none of these gets a
   model title, marked as such.
3. **Screen purpose, by the model, once per screen node.** It uses:
   - the project description;
   - the stitched screenshot;
   - a summary of the tree's roles and names;
   - how the screen was reached and where it leads.

   The model runs with a fixed seed, and the first valid answer is
   used. The purpose is marked as inference.
4. **Predicted outcomes.**
   - Before testing, the model predicts what each target will do: open
     a named screen, close an overlay, change a state, or nothing. The
     report compares each prediction with what was seen.
   - A mismatch is listed for review. A prediction never counts as
     evidence of activation.
   - Simple cases may be inferred, and are marked as inference. For
     example, when several list items open screens of one shape, the
     others are predicted to do the same.
5. **Risky controls.** The same prediction flags targets likely to sign
   out, delete, buy, send or call. What the recorder does with them
   depends on decision 3.

### Done when

On the fixtures, the description is shown in the report, every screen
has a title and a purpose, and every target has a prediction that
matches or is listed.

## Stage 5: form fields

### Today

- **Checked** (phone app): each node records editable, password, hint,
  showing hint, error, invalid content, required, input type, maximum
  length, multi-line, text selection and its label.
- **Checked** (`AndroidScreenInvestigation.cs`): an editable node counts
  as declaring a touch action, and direct touch looks for a click.
- **Inference**: a working field takes input focus and brings up the
  keyboard without a click, so it is reported as giving no response.

### Changes

1. **Activation evidence for fields.** Input focus on the field, and the
   keyboard window appearing, give the outcome "took text input focus".
2. **The keyboard window.** It is an overlay, not a screen or another
   app. Targets it covers are planned again after it closes, and it is
   closed as decision 2 says.
3. **Labels, as separate items:**
   - the name comes only from a hint, which goes when text is typed;
   - a visible label is not linked to its field;
   - the field is marked required on screen but not in the tree;
   - error text is shown but not linked to the field.

   What the screen shows comes from model proposals matched to the
   tree, and is marked as inference.
4. **Typing**, only as decision 1 allows. Fixed test text is chosen by
   input type (text, email, number, phone, password), followed by
   text-change, error and invalid-content checks, then the field is
   cleared.
5. **Other inputs.**
   - Switches and checkboxes: a change of state is the evidence, and a
     second tap restores it.
   - Sliders: range changes through actions or swipes.
   - Spinners and pickers: these open a list, which is closed again.
   - Tab order through the fields, and the keyboard's Next and Done
     keys.

### Fixture

A Form Fixture screen with:

- a field named only by its hint;
- a field with a linked label;
- a field with an unlinked label;
- a required field;
- a field that shows an error;
- a password field;
- a switch, a checkbox, a slider and a spinner.

### Done when

Every field and input has its expected outcome, and each label item is
reported once.

## Open decisions for the owner

1. **Typing:** never type, type fixed test text only, or ask the tester
   first.
2. **Closing the keyboard:** Back while the keyboard is showing, which
   normally closes only the keyboard, or Escape or a tap elsewhere.
3. **Risky controls:** skip them, ask the tester, or tap them because
   the data is test data.
4. **Quiet watch length:** 5 seconds is proposed.

The page limit for mapping (10 pages) and the use of the accessibility
scroll action for mapping are set in this plan and can be changed by
the owner.
