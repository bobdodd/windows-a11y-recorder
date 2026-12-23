# Live Android investigation: complete screens and screen understanding

Written 2026-11-30, after the Explore app run at 8524a53 gave every node
of the Navigation Fixture its expected result. It plans the next work on
live screen investigation and app exploration. Stage 1 and its
fixture are built. Its first phone run, on 2026-12-01, found four
faults, now fixed; a second phone run is still to come. The stage 1
extension for slide shows was added on 2026-12-01.

On 2026-12-23 new situational rules were paused. The rules in force
and their conflicts are listed in
[android-exploration-rules.md](android-exploration-rules.md), which
also gives the order in which they are to be merged, each change driven
by a fixture screen. The issues found in the real-app rounds, and which
are still open, are kept in
[android-exploration-issue-ledger.md](android-exploration-issue-ledger.md).
The ledger's first five fixture screens are built in the explore fixture
app, [android/explore-fixture](../../android/explore-fixture/README.md),
with a switch for each hazard and an answer key.

Each statement about today's recorder is marked as one of:

- **Checked**: read in the source named.
- **Inference**: expected from Android's documented behaviour or from
  what was checked, and settled by the fixture named with it.
- **Not checked**: an open point, with the stage that settles it.

The rules that already govern investigation still hold:

- The vision model runs first, then its proposals are matched to the
  Android tree. A model proposal is never activation evidence.
- How many targets the model is asked for, and how long an answer is
  used, are project settings, the target cap and the answer cap
  (defaults 40 and 12,000 characters). A screen with more apparent
  targets, such as search results or a catalogue, needs a larger target
  cap; a read that returns exactly the cap says the screen may have more.
- AI is used only when a non-AI test cannot answer the question.
- Back is sent only on app screens other than home, and every Back is
  checked. The app is never restarted with a clear-task flag, because
  that can log the tester out; the tester is asked for help instead.
- The report stays one clear, simple document, with screenshots of the
  relevant parts of the screen.

The owner's decisions on the open points are recorded in
[Decisions of 2026-11-30](#decisions-of-2026-11-30).

## Asking the tester

Several stages need the tester's say before an input is sent: typing,
submitting a form, signing in and tapping a risky control. All of them
use one kind of question, built on the existing request that asks the
tester to return the app to home.

- **One question per screen.** The recorder collects every item that
  needs a choice on the screen and asks once, with a crop of each item
  highlighted. Each item has its own choice, such as Do it or Skip,
  and there is a Skip all.
- **No input while waiting.** The recorder sends nothing to the phone
  until the tester answers, and checks that the screen is still the
  one asked about before acting.
- **In the report.** Each choice is reported with the item, for example
  "skipped at the tester's choice" or "tapped at the tester's choice",
  so a skipped item is never mistaken for a missed one.
- **Project instructions.** A question is not asked when the project
  description's instructions explicitly cover the item (stage 4). The
  report then quotes the instruction that was followed. When it is not
  clear that an instruction covers the item, the tester is asked.

## Order of work

| Stage | Area | Why in this place |
|---|---|---|
| 1 | Content that changes without input | A change from a timer that lands after a tap is credited to the tap today, so every later result depends on this. |
| 1a | Slide shows | Extends stage 1: a carousel is recognised, its slides counted and compared, and its pause control checked. |
| 2 | Modal dialogs and the screen hierarchy | Modals drawn inside the app's window are recorded as new screens today. Slides become child screens here because they need the parent and child links this stage builds. |
| 3 | Complete screens: scrolling | Only the visible part of a screen is tested today. Stages 1 and 2 tell scrolling apart from changes without input and set the container to scroll. |
| 3a | Android widgets and selectors | Mapping and direct touch already send input to controls that hold a value or open a selector, as run 170011 on a real app showed. They can change an app's settings and leave a popup open. Stage 5's forms use these rules. |
| 3b | Screens, states, overlays and recovery | Every real-app run has ended on a screen the explorer could not place or leave. It uses stage 4's project description and brings its screen understanding forward, with names for every screen and overlay. |
| 4 | Project description and screen understanding | The description field is small and can land at any point; screen purposes and predictions use the stitched screens of stage 3. |
| 5 | Form fields and sign-in | Uses the example content and instructions of stage 4, and the questions to the tester. |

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
   recorder watches for 5 seconds (owner, 2026-11-30: "let's try 5
   seconds"). It records tree changes, window changes,
   announcement events, toast notifications, moving picture regions and
   what TalkBack said. The result is a list of nodes and regions that
   change by themselves, kept on the screen's node.
2. **Attribution.** During testing, a change that matches the quiet
   watch (same node or region, same kind of change) is not credited to
   an input. The report says the item changed by itself during the
   watch.
3. **The picture check.** The regions the watch finds are left out of
   the picture check, as ongoing motion is today. **Checked** on the
   Dynamic Fixture's first phone run at 1401696: without this,
   discovery stopped before any input. The cause is **inference**:
   today's motion check counts a point as moving only when it changed
   within the last 2.2 seconds (`AndroidPreviewMotion.cs`), and the
   fixture's status lines and card change every 3 or 4 seconds. The
   ongoing rule, which needs 3 changes over at least 1 second, did not
   fire either: discovery took about 2.9 seconds and testing 1.1
   seconds, so each item changed only once. A region keeps its
   exclusion while it goes on changing at the period the watch saw.
4. **Windows that appear without input.** A window that arrives with no
   input in flight becomes its own graph node, "appeared without input",
   with the seconds since arrival and since the last input. The current
   pass ends cleanly and says it was interrupted. The new window is
   investigated where it is, because a timer cannot be routed to. If
   the app has left the screen under test, the tester is asked to
   return it, as after a caught Back. If it has gone to a sign-in
   screen, the session is taken to have ended and sign-in is handled as
   in stage 5.
5. **Announcements.** For text that changed without input, the report
   states, as separate items:
   - whether the node declared a live region (declaration);
   - whether TalkBack spoke the new text (observation from its log);
   - whether an announcement event was sent (observation).
6. **Timeouts and moving content.** A window that appears without input
   is reported with its time. The APK's timeout call sites are shown
   beside it as an APK-wide declaration, not as proof for that screen.
   Content that changes on a period, such as a carousel, is reported
   with its period. Whether a pause control exists is a model proposal
   matched to the tree, marked as inference.

### As built

Built after the first phone run, before the second. Each point is
**Checked** in the source named and by the unit tests in
`AndroidInteractionExplorationTests.cs`, not yet on a phone.

- **Quiet watch** (`AndroidQuietWatch.cs`). It runs after the model's
  proposals are matched and before the first input. It counts 5 seconds
  from the starting picture, so the time the model took counts too, and
  it checks the scope as it goes. A node is watched when Android sent a
  text, description or state description change for it in the app's
  window, or when its text differs between the starting tree and the
  tree at the end of the watch. A picture region is watched when its
  tiles changed with no watched node there. A watched node is known by
  its place, its class, view id and bounds, without its text, so a
  target there can still be matched after it relabels itself.
- **Attribution.** A watched node's text change is not a scope change.
  A tap with no Android click whose response area is a watched area is
  **No response**, with the sentence "the picture here changes by
  itself, as the quiet watch saw, so a change after the tap was not
  counted as a response". A toast from the app within 4 seconds of a tap
  is added to the tap's evidence.
- **Picture check.** Watched areas are left out of every picture
  comparison and of the tap point check, while they go on changing: an
  area keeps its place out of the check for twice its period, or the
  watch's length, after its last change. No new motion is learned there.
- **Windows that appear without input.** A new window of the app, or
  another app's, that comes to the front with no tap, return or route in
  flight stops the pass with "Testing was interrupted by a window that
  appeared without input". The report gives the seconds since arrival
  and since the last input, and the pass it came during. In app
  exploration, an app window becomes its own node, reached by an edge
  "Appeared without input" that is not an input method, and is
  investigated next where it is. The screen it interrupted is
  investigated again from the start, once, with the model's first
  proposals matched again and no new model call. A window of another
  package within 1 second before to 6 seconds after a toast from the app
  is taken as the toast's window (**inference** from timing) and does
  not stop testing. A sign-in screen is not told apart yet; that is
  stage 5.
- **Announcements.** Each watched text item states its live region
  declaration, whether TalkBack spoke the new text (from the speech
  lines the TalkBack log gives, matched by the cause event's time or by
  text within 8 seconds), and whether an announcement event carried it.
  Text with no live region and no speech or announcement is listed for
  review, unless most of its area moved at once, as a carousel's slide.
- **Timeouts and moving content.** A region that changes on a period is
  reported with its period. A matched proposal whose label has pause,
  stop, play, resume or freeze is named as a possible pause control
  (**inference** from the label). When it stopped changing after a tap,
  the report says so as timing, not proof. The APK's timeout call sites
  are not read during live investigation; the report says the APK check
  lists them as an APK-wide declaration. This differs from change 6,
  which put them beside the window.
- **Report.** A **Changes without input** section follows **How the test
  ran**, with a crop of the model input screenshot for each item. The
  summary adds a **Changes without input** review group and count line.
  The exploration report says when a screen was investigated again
  after an interruption.

### First phone run

Explore app on the Dynamic Fixture, 2026-12-01, with the 0c11c54
build. **Observed** in the saved report: the quiet watch found the two
status lines and the carousel slide, and testing went on past them.
The Session ending dialog appeared about 16 seconds after arrival,
during the swipe pass, became its own node, and was investigated; the
screen was then investigated again from the start. Faults, each fixed
and **Checked** by unit tests, not yet on a phone:

- On the second investigation the proposals were matched again by
  name, and the slide's words had changed, so it was ambiguous. A
  proposal with no clear match on a later visit now keeps the node it
  matched before when exactly one node of the same class is at that
  place (`AndroidProposalTreeMatching.KeepPlaces`), as inference.
- TalkBack reading the New messages line when its focus reached it was
  counted as speaking the change, so the line was not listed for
  review. Speech caused by focus, a touch, a click or a selection is now
  reported apart, and text with no live region and no announcement
  event is listed for review whatever TalkBack said.
- The interrupting dialog was not listed under **Changes without
  input** on the second investigation. It now is.
- The dialog's Continue tap went back to the screen and was its last
  planned tap, but its run status read as a stop. It now finishes.

Show message was not tapped, because "message" is one of the words that
mark a consequential action (`SensitiveAction`, **Checked**). The
button is now labelled Show notice, so its tap and toast are tested.
Pause slides was tapped at the end of testing, so
too little time was left to see the carousel stop.

### Fixture

Built as the separate Dynamic Fixture app
(`android/dynamic-fixture/README.md`), with:

- a download progress line in a polite live region, every 4 seconds;
- a new messages line with no live region, every 3 seconds;
- a Show notice button that shows a toast;
- a carousel card that moves on every 4 seconds, by Android's
  recommended accessibility timeout, with a Pause slides button;
- a Session ending dialog with Continue, which appears by itself 25
  seconds after the screen opens, once per opening.

Every period is shorter than the 5 second quiet watch. The README gives
the expected results for stage 1.

### Done when

The fixture run reports each self-changing item once. No tap is
credited with a change from the timers, and the delayed dialog is its
own node.

## Stage 1 extension: slide shows

Added 2026-12-01 at the owner's request: "Ideally, I would like to
recognize the slide show. When content changes on us, maybe we should
question if that is a slide change, wait for stability and compare. If
it is, maybe we should then wait and see if there are more slides, with
a timeout in case it stops?"

### Today

- **Checked** (`AndroidQuietWatch.cs`): an item whose area mostly
  changes at once is marked as moving, with its change count and
  period. Nothing says whether it is a slide show, how many slides it
  has, or whether it stops by itself.
- **Observed** in the Explore app report of 2026-12-01: the 5 second
  watch saw the Dynamic Fixture's carousel change once, and testing saw
  7 more changes. A watch that short never sees a whole cycle of slides
  that change every 4 seconds.

### Changes

1. **Is it a slide change?** Each moving item from the quiet watch is
   followed in every picture the phone sends, for as long as the screen
   is tested. A change starts a transition. The slide is taken once the
   item's area has stayed still for its settle time. The settle time is
   at least 1 second, or twice the longest gap between changes during
   that transition, whichever is longer, up to 3 seconds, so a slow
   fade or slide is waited for (owner, 2026-12-01: "that may be too
   fast for some slide transitions, we may need a longer timeout"). An
   item that is still changing 10 seconds after a transition started
   is reported as changing all the time, not as slides.
2. **What is kept for a slide.** A small picture signature of the
   item's area, the item's text in the Android tree at that time, and a
   crop of the picture for the report. Up to 12 different slides are
   kept.
3. **Is it a slide show?** Each slide is compared with the slides seen
   before it, by picture. A slide that looks like an earlier one closes
   the cycle: the report gives the number of slides, their order and
   how long each was shown. A slide that looks the same as the one
   before it is not a slide change.
4. **Waiting for more slides.** When testing ends with a slide show
   whose cycle is not complete, the recorder waits without input, still
   checking the scope. It stops when the cycle closes, when nothing has
   changed for twice the period plus 1 second (at least 5 seconds), or
   after 30 seconds of waiting, and never follows an item for more than
   60 seconds in all. No change for that long is reported as "stopped by
   itself".
5. **Pause, Stop, Hide.** A slide show that moved by itself for more
   than 5 seconds is listed for review against WCAG 2.2.2 Pause, Stop,
   Hide, unless a control was seen to stop it. The review is for the
   tester: whether the slide show is presented in parallel with other
   content, and whether its movement is essential, is a judgement the
   recorder does not make.
6. **The pause control.** After a direct tap on a matched control whose
   label suggests it pauses or stops moving content, the recorder waits
   twice the period plus 1 second, up to 12 seconds, with no input. No
   slide change in that time is reported as the control stopping it
   (**observation**). The recorder then taps the same point again to
   start it moving again, and says whether it moved again. A label does
   not say which content a control pauses, so the check covers every
   moving item on the screen. When the tap stopped another item but not
   this one, the item's Pause, Stop, Hide review says so and names the
   other item, and adds that no other control was seen to stop this one,
   so the tap is not read as this item's own control.
7. **Content not in the tree.** A slide with no text in the tree, or two
   slides that look different but have the same text in the tree, are
   listed for review: what the slide shows is not in the tree for
   TalkBack. For a picture region with no node whose text changed, the
   report says no node's text changed with its slides.
8. **TalkBack focus.** When Explore by Touch puts TalkBack's focus on a
   slide show, the recorder waits up to the period plus 1.5 seconds,
   at most 8 seconds, before the next point, with no input. From
   Android's focus events and the slides' times, the report says
   whether the slide show moved on while TalkBack's focus was on it. A
   slide show that does is listed for review.
9. **Announcements.** The quiet watch's speech and announcement lines
   stay as they are for a slide show whose text changes.
10. **Report.** Each slide show gets a slide show part under its item in
    **Changes without input**, with one crop for each slide. Its review
    reasons join the item's line in the **Changes without input** review
    group.

### As built

Built on 2026-12-01 and checked by unit tests (**Checked**); not yet
run on a phone.

- `AndroidSlideTracker.cs` follows each moving item in every picture the
  live preview publishes. The quiet watch hands it the items when the
  watch ends, and it stops when the next screen investigation starts or
  the stream or picture size changes. An item is compared over its core
  tiles only, the picture tiles whose centre lies inside its bounds, so
  a neighbouring status line that shares an edge tile does not start a
  transition. A slide is compared with the slides kept so far by its
  picture signature; a slide that matches one already kept closes the
  cycle.
- `AndroidSlideShow.cs` turns a followed item into the report's lines
  and review reasons, and `AndroidSlideShowInvestigation.cs` holds the
  investigation's waits: the Explore by Touch focus hold, the pause check
  and the end wait. Each wait sends no input and checks the scope as the
  quiet watch does. It is capped by phone picture time and also by a
  number of rounds, so a still screen whose picture time does not move
  on cannot hold it longer.
- **TalkBack focus** is read from a separate queue of Android's
  accessibility focus events in the TalkBack signals, so focus events
  are not counted as changes of the screen. The focus hold happens once
  per item in an investigation.
- **The pause check** happens once per item in an investigation, after
  the tap on the first matched control whose label holds pause, stop,
  play, resume or freeze. The item counts as moving again only if it
  changed more than 0.3 seconds after the tap. The second tap is checked
  like any other: its Android click, whether it left the screen, and
  the scope after it.
- **The end wait** is skipped when the last tap left the screen. It is
  kept at 20 seconds. The investigation has no time limit. An item's
  quiet time counts from the later of its last change and the last
  input, so the tap that starts it moving again does not end the wait
  at once.
- **Report.** The summary's counts line names each recognised slide
  show and its number of slides. Each slide show's lines join its item
  in **Changes without input**, with one crop per slide, captioned with
  its time since arrival, its recording frame and its tree text.
- **Screen identity across slides.** The first phone run of the
  fixture at d1c7fd1 (**observed**) showed the starting screen taken for
  a new Screen 2 after the dialog's Continue tap, because the See events
  button is in the tree only on slide 2 and so the tree's shape was
  different. Each screen now keeps the areas its quiet watch found
  moving (`AndroidNavigationGraph.Moving`). When a screen's signature
  matches no screen exactly, it is compared, in the same window, with
  each screen's shape with the nodes inside those areas left out
  (`AndroidScreenSignature.ShapeWithout`), so a screen is found again
  on any slide (**Checked** by unit tests). A screen reached on
  different slides before its own quiet watch has run has no areas yet
  and can still be taken for two screens.
- **Slide count and pause check.** The phone run of the fixture at
  4e1a4eb (**observed**) showed the carousel's 4 slides in its pictures
  but reported 3 slides, and reported the pager as 5 slides: one of
  them was a page with TalkBack's green outline, and one was a page
  with a darker See delivery button. After the tap on Pause slides,
  whose label became Play slides, the carousel was reported as changing
  0.8 seconds later, so as not stopped, and WCAG 2.2.2 was listed. The
  **inference** is that the carousel's bottom row of tiles took in the
  top of the Previous slide, Pause slides and Next slide row, and that
  TalkBack's outlines and the press ripple there were taken as changes.
  Changes as built (**Checked** by unit tests):
  - picture points on or near a visible node beside an item are left
    out of its comparison. A node is beside the item when its centre is
    outside the item's bounds and it does not hold the item's centre;
  - while a slide is settled, a change in at most a tenth of the tiles
    that are compared is absorbed into the slide, as an outline or
    ripple would be, and does not start a transition;
  - two pictures are the same slide when at most half the tiles differ;
  - the settle time is the shortest one when the area still looks like
    the last slide taken;
  - a slide first seen after the cycle closed is counted, and the
    report says the first cycle missed it;
  - the pause check counts only a transition that started more than 0.3
    seconds after the tap, not a change that was settling at the tap.
  A reproduction of the run's layout in the unit tests reported one
  slide and a pause that did not stop before the change, and 3 slides,
  stopped by the control and moving again 2.0 seconds after the second
  tap, after it. Limits: slides that differ in less than half their
  area are taken as one slide; a transition under way at the tap that
  runs into the next one can be missed; and changes inside the area
  during a transition still delay settling. Not yet changed: the swipe
  and Tab stops on the pager's hidden pages, the swipe pass ending at
  swipe 10 with no new verified stop, and the slide card's Explore by
  Touch and direct tap skipped because its starting match could not be
  uniquely found again.
- **Phone run at aca4aa9.** The run (**observed**) counted the
  carousel as 4 slides, found Pause slides stopping it and the second
  tap starting it again, and counted the pager as 3 pages with WCAG
  2.2.2 listed. It also showed four faults, now fixed (**Checked** by
  unit tests that reproduce the run's layout and fail without the
  fixes):
  - the carousel's text was the same for every slide, because Android
    sent no change event and the words read at the end of the watch
    were used. Each slide now takes the last tree read while it was
    shown (`AndroidQuietWatch.NoteTree`, `AndroidSlideShow.TreeTextFor`).
    A slide with no read says its text is unavailable;
  - a strip 2 px wide at the pager's edge was followed and reported as
    stopped by Pause slides. An item needs at least 4 comparable tiles
    inside its bounds to be followed (`MinimumSlideTiles`), and the
    report says when it was not followed;
  - the dialog's transparent top edge showed the carousel below and
    was reported as a moving region of the dialog. Changed tiles inside
    a window behind it and outside every node of the dialog are now
    taken as the screen below showing through (`BehindTiles`), left out
    of its moving items and picture checks, and said so in the summary;
  - slides were taken from the screen Continue opened. A tap that
    leaves the screen pauses the slide show and drops slides taken
    after the tap, and the show resumes on return
    (`AndroidSlideTracker.Pause`, `Resume`);
  - swipe and Tab stops on the pager's pages that Android reported as
    not visible on screen ended the passes early (**inference** from
    the run's stops). Such a stop now counts, is listed under
    "Reached but not shown on screen", and the pass goes on. After 6
    such stops in a row it ends (`HiddenRunLimit`).
  Limits: a slide's text comes from tree reads, which are taken only
  while the recorder checks the screen, so a short slide can have none;
  the screen below is recognised only where the dialog has no node; and
  whether TalkBack on the phone stops on hidden pages is still to be
  seen in a phone run.
- **Phone run at 48e0382.** The tester's request (**observed** in a
  screenshot) asked for the app to be returned to "Session ending"
  (Dialog 1), with the app on Screen 2, the fixture's screen. Node 1 is
  always the window the exploration started on, so the run started
  with the dialog in front, and the dialog was taken as home (**Checked**
  against `AndroidAppExploration.cs`). Its Continue tap closed it onto
  the fixture's screen, a new node, and nothing could bring the dialog
  back. This was not the slide-show screen match fixed earlier. Now a
  dialog the exploration starts on hands home to the first screen of
  the app it closes onto (`AndroidNavigationGraph.Rehome`), no Back is
  sent there, and while home is still the dialog the tester is asked
  for any screen of the app, never for the dialog (**Checked** by unit
  tests that fail without the fix).
- **Phone run at 3a8445f.** The run started on the fixture's screen
  (**observed** in its report). Fixes 1 and 2 of the aca4aa9 run held:
  each carousel slide had its own words, matching its picture, and no
  pager-edge strip was reported. Session ending appeared 7.4 s after
  arrival and became Dialog 2. Its Continue tap closed it onto the
  fixture's screen, which was not matched to Screen 1 and became
  Screen 3. Back was sent there and closed the app. The launcher reopen
  was refused, because the exploration's own phone controls had not
  verified the active Android user (**inference** from the code), so
  the tester was asked. Now Back is never sent once the window of a
  dialog that appeared without input is gone, the controls verify the
  user themselves, and the report gives the reopen's reason and how the
  closed-onto screen's tree differed from the screen below
  (`AndroidNavigationGraph.Closed`; **Checked** by unit tests that fail
  without the fix). Still open, each needing this run's trees, which
  the report does not hold: why Screen 3 did not match Screen 1 outside
  its moving areas; why the dialog's top edge was still taken as a
  slide show of the dialog (region 27,985 to 1026,1051); and why the
  swipe pass reached only 2 of 8, ending with no new verified stop on a
  left swipe. Tab reached 7 of 8, with 2 stops on hidden pager pages
  listed.
- **Causes, from the 3a8445f run's recording.** Each is fixed as a
  general rule, with the fixture as one test case:
  - Dialog edge. While Session ending showed, Android listed only the
    system bars and the dialog, not the fixture's window (**observed**).
    The dialog's window was 39 px larger than its content all round,
    and the carousel changed in that edge. The rule for a window's
    transparent edge needed a listed window behind it. Now a window
    that, with the windows above it, does not cover the display shows
    what is beneath it wherever it has no node.
  - Screen 3. Its trees differed from Screen 1's only inside the
    carousel and pager (**observed**). The first watch reported the
    pager's visible page text, which kept its place, and the picture
    rows below it as separate items (**inference** from the code), and
    neither area held the pager, so its pages off the screen, which
    differ from page to page, stayed in the shape. Now moving items
    whose changed tiles touch and that change at the same moments are
    one moving thing with one area for matching.
  - Swipe 2 of 8. The swipe pass reached See delivery on a left swipe,
    but the pager had moved it between the focus event and the tree
    read (**observed**: 401 then 334 px from the left), so the stop
    was not verified and the left swipes ended. Now a focused node
    that is the only node with the event's window, package, class,
    resource name and text is the stop wherever it has moved, and the
    evidence says so.
  The modal window and moving-focus cases fail before the fix and pass
  after it in the unit tests (**Checked**); the pager's matching is
  checked against the navigation graph. That the phone shows the same
  is **inference** until the next phone run.
- **Causes, from the ff7d842 run's recording.** No dialog appeared, so
  the modal edge rule was not exercised. The swipe pass went past See
  delivery this time, and reached 5 of 8. Two causes, each fixed as a
  general rule:
  - Stale trees. The picture showed the pager's See delivery page from
    about 3.5 s before a tree did; the trees in between still had See
    discount on the screen and See delivery off it (**observed**). The
    fixture slides its pages with a view animation, which sends no
    accessibility events, and the companion read each snapshot through
    Android's node cache, which only events update (**inference** from
    the recording and Android's documented cache). The model's See
    delivery was matched by place to See discount, so Tab was credited
    for the wrong button and Explore by Touch and the tap were skipped.
    Now the companion reads past the cache, and a proposal whose words
    the tree gives only to a node off the screen is ambiguous, with a
    note that the tree and the picture disagree, not matched by place.
  - Slide words. The carousel changed from slide 1 to slide 2 between
    TalkBack's focus event and the tree read 0.6 s later
    (**observed**), so the stop was not verified and the left swipes
    ended before Show notice and See events. Now a focused node that is
    the only node with the event's window, package, class, resource name
    and place is the stop, and the evidence says its words changed.
  The matching and slide-words cases fail before the fix and pass after
  it in the unit tests (**Checked**). The companion change has no unit
  test; that it reads fresh nodes is **inference** until a phone run
  with the updated companion.
- **Causes, from the c5381e0 run's recording.** The companion's
  version matched the build, and the trees now followed the pager and
  the carousel as the picture did (**observed**), so reading past the
  node cache works on the phone. Swipe reached 7 of 8, Explore by Touch
  6, Tab 7 and touch 6. The carousel slide with no words in the tree is
  the fixture's picture-only slide, a real finding. Two causes, each
  fixed as a general rule:
  - Focus outline as a slide. The pager was reported with 4 slides.
    The fourth was page 3 with TalkBack's outline round its words, and
    the outline's top and bottom lines lay on two rows of the points the
    tracker samples, so 40 of its 80 tiles differed (**observed**). A
    tile now counts as repainted only when at least 2 of its 16 points
    changed and they span more than one row and more than one column of
    points.
  - Targets on another slide. Explore by Touch and the tap skipped See
    events and See discount as not uniquely reverified. Each was on a
    slide or page that was not shown at that moment and was shown again
    seconds later (**observed** from the frames). When a target is under
    a followed slide show that is still moving, Explore by Touch and the
    tap now wait, with no input, for one cycle of the slides seen or up
    to 30 seconds, then test it, and the result says how long they
    waited. This is a stage 1 measure; the swipe and Tab passes still
    reach such a target only if its slide is shown, which stage 2's
    slide child screens address.
  Both cases fail before the fix and pass after it in the unit tests
  (**Checked**). That the phone shows the same is **inference** until
  the next phone run.
- **Causes, from the second c5381e0 run's recording.** The companion's
  version code was still the c5381e0 build's (**observed**), so the
  fixes above were not on the phone. Swipe reached 2 of 7, Explore by
  Touch 6, Tab 6 and touch 6. Tab reaching the pager's hidden pages and
  a swipe reaching the off-screen Offer 3 of 3 are real findings, as
  are New messages not announced, the carousel slide with no words, and
  the pager moving while focused. Three causes, each fixed as a general
  rule:
  - Focus taken off the screen. A left swipe reached Offer 3 of 3, the
    pager turned its page, and the next tree had the focused text not
    visible. The next swipe sent no focus event, and TalkBack's log said
    it found no focused node to go on from (**observed**). The pass now
    puts the focus back on the latest stop of its direction still shown,
    by Explore by Touch, checks it landed, and goes on in the same
    direction past stops already reached, at most twice a pass. The
    touch credits no item.
  - Proposal lost when matched again. After the Session ending dialog,
    Screen 1 was matched again while the pager showed another page, so
    See discount had no match (**observed**). Matching by place no
    longer takes another item of the same kind when the earlier words
    are on an item off the screen, and the recorder waits, with no
    input, up to 30 seconds for a tree in which such proposals match.
  - Dialog edge. The dialog's window was 39 px wider than its content
    on the right, and the pager showed through (**observed** from the
    frames). The picture tiles there are centred outside the window, so
    they were never counted as the screen beneath (**inference** from
    the code), and testing stopped. The strips round a modal window's
    content are now left out of its picture checks.
  All three fail before the fix and pass after it in the unit tests
  (**Checked**). That the phone shows the same is **inference** until
  the next phone run.
- **Causes, from the rerun at 04e99dc.** The first run at 04e99dc
  stopped on physical phone input just after TalkBack was turned on
  (**observed**); the rerun did not show it, and its cause is not
  known. In the rerun, swipe reached 6 of 8 and Tab 1 of 8. Four
  causes, each fixed as a general rule:
  - Tab ended early. See events, on carousel slide 2, was reached on
    Tab 2; the slide moved on, and Android put input focus back on
    Show notice (**observed**). Returning to a stop already reached is
    no longer the end when the stop the key before reached is no
    longer shown, at most twice a pass.
  - Pager slides overcounted. The 3-page pager was reported with 8
    slides. A page sliding in a column of tiles at a time was taken
    frame by frame into the slide being shown (**inference** from the
    code and the slide pictures). A frame is now taken in only while it
    stays close to the slide as first taken.
  - Drawn button on another slide. Join now, with no node, was tapped
    while another slide was shown (**observed**). The model's
    screenshot is kept with the screen, and a target only the picture
    shows waits for its slide when the picture there no longer looks as
    the model saw it.
  - Swipes went by a page not shown. See delivery was not reached by
    swipe; Explore by Touch and the tap reached it after waiting for
    its page. After a completed swipe pass, up to 3 such targets are
    swiped to again once shown: focus by touch, one swipe left, then
    one swipe right, which must bring the focus back to the target.
  All four fail before the fix and pass after it in the unit tests
  (**Checked**). That the phone shows the same is **inference** until
  the next phone run.
- **Causes, from the run at 3fc99ab.** Swipe reached 6 of 7, Explore
  by Touch 6 of 7, the tap 6 of 7 and Tab 1 of 7, and the pager was
  counted with its 3 pages (**observed**). Two causes, each fixed as a
  general rule:
  - Tab ended early again. Tab 2 moved input focus to See events
    (**observed**), but its slide took the button away before the tree
    was read, so the stop could not be verified and Tab 3 coming back
    to Show notice ended the pass. A node the key's only focus event
    names, gone from the tree read after it, is now the latest stop,
    not counted as verified.
  - See discount never matched again. The start tree caught its page
    sliding in (**inference** from its bounds and the model's box),
    and the target's identity included its
    exact place (**inference** from the code). On content the quiet
    watch saw moving, the only node with its identity apart from
    position is now taken as it, and must still cover the point.
  Both fail before the fix and pass after it in the unit tests
  (**Checked**). That the phone shows the same is **inference** until
  the next phone run.
- **Cause, from the run at 49d9bf5.** Testing stopped after the first
  input with about 7% of the app picture changed outside the areas
  left out (**observed**). The pager's page text changed in the quiet
  watch and took the tiles it overlaps, but only its box was left out,
  so the page colour round it counted as a screen change (**inference**
  from the code and the screenshots). Each watched item is now left
  out with the tiles it changed in. TalkBack's speech caption, drawn
  over the bottom of the screen with no window listed for it, added to
  the change (**observed** caption; its share is **inference**). It was
  handled later, after run 162208 (below). The fix fails before and
  passes after it in a unit test (**Checked**).
- **Cause, from the run at ccdc63b.** The Session ending dialog came
  before any input and closed onto Screen 1's own Android window
  showing another slide (**observed** in the recording). Screen 1 was
  matched by its tree's shape only, so it was taken for a screen not
  found before (**inference** from the code). A dialog that closes
  onto the window the screen below was last read from is now that
  screen; the window is the evidence and the tree difference is
  reported as inference. A change inside the same window just as a
  dialog closes, such as a fragment replacing the screen, is also
  taken as the screen below; that is the rule's cost.
- **Cause, from the run at e37fbe7.** The dialog came during Explore
  by Touch while Android listed the app's window as inactive and the
  dialog's window not yet (**observed** in the recorded tree). The
  no-active-window check stopped before the new-window check ran. Any
  scope check that stops for a cause inside the app with no input in
  flight now looks for a window of the app that came by itself, and
  reads the tree again for about 2 s when there is no evidence yet.
- **Matrix test.** The dialog arrives in each phase, listed in front,
  with no app window active, or with two, and closes onto the same or
  other content: 42 cases. They failed alike in 30 cases at 3fc99ab,
  49d9bf5, ccdc63b and e37fbe7, and all pass with the two rules
  (**Checked**). e37fbe7's change to the quiet watch changed no case
  and was removed.
- **Cause, from the run at d8beb2a.** The run finished, with the
  dialog handled, but the swipes never reached the heading, the two
  status lines, Show notice, the carousel or its three buttons
  (**observed** in the recording's markers). Each left run reached
  the pager's text, the page turned, and the next swipe moved nowhere
  (**observed**). Putting the focus back by touch chose the app bar's
  title both times, because the watched area overlapped the page
  buttons by 5 px and the title was where the left run began
  (**observed** and **inference** from the code). TalkBack reads that
  title last (**observed**). Three general rules:
  - Putting the focus back ends the run when it would only start it
    again from its first stop or an earlier touch's stop. The pass
    then touches the first item of the tree it did not reach outside
    the moving content, swipes away from the moving content to the end
    of TalkBack's order, and swipes back toward it until it meets a
    stop already reached. The touch credits nothing. The item is
    chosen by tree order, which can differ from TalkBack's order; the
    swipe away from the moving content corrects that when TalkBack has
    items before it.
  - An item is moving only when at least half of it lies in a watched
    area.
  - A target the swipes could not get to past moving content is not
    tested by swipe, with the reason, not not reached.
  All three are **Checked** in unit tests. That the phone shows the
  same is **inference** until the next phone run.
- **Cause, from the run at 0d34ea0.** Every matched target was reached
  by swipe (**observed** in the report). TalkBack's log shows that a
  swipe past an end it has just reported goes on to the other end
  (**observed**: "Reach edge" at 90.1 s, then the next left swipe from
  the heading went to the app bar's title). The sweep's leg away from
  the moving content therefore went round the whole screen, through
  the pager, and only got past it because the page did not turn under
  the focus (**observed**). Two general rules:
  - The leg away from the moving content ends at a stop already
    reached; the focus is put back on the item touched, and the sweep
    toward the moving content starts from there.
  - The touched item counts as reached by swipe when a swipe went to
    it; the swipe back to it is sent only when none did.
- **Cause, from the same run.** On the second investigation See
  discount had no clear match. The recorder waited for its page and
  matched the tree read when the button was first reported visible,
  at x 475 while sliding in; the next read, 0.1 s later, had it at
  395 (**observed** in the recording's trees). The wait now ends only
  when each item waited for is at the same place in two reads in a
  row, or an unchanged tree is read again. All three rules are
  **Checked** in unit tests; on the phone they are **inference** until
  the next run.
- **Cause, from the run at aa515b3.** Every target but See discount
  was reached by every method (**observed** in the report). The check
  by swipe after the pass put TalkBack's focus on See discount by
  touch, and the left swipe moved it to the page's text (**observed**
  in the focus event and the tree read 0.06 s later). The page turned
  about 0.5 s after the swipe, and the tree read after the fixed
  1.1 s settle had the text hidden, so the check reported that the
  focus moved to no other item (**observed** in the recording; the
  cause is **inference** from the code). The page is shown for about
  4 s, and the check took about 4.4 s (**observed**). Tab reached the
  button while its page was not shown (**observed** in the event and
  tree), but the target's row said not reached. Three general rules:
  - The check reports what it saw. A page that moves on during it
    gives not tested by swipe, with the reason, not not reached.
  - Each input of the check is read as soon as its focus event
    arrives. The check starts when the page is still, waits for the
    page to come round when too little time is left, and is tried
    once more.
  - A target reached by swipe or Tab only while Android reports it as
    not visible gets "Reached only while not shown", with the input,
    event and tree, and still counts as a failure.
  All three are **Checked** in unit tests; on the phone they are
  **inference** until the next run.
- **Run at e51b415.** All 7 targets were reached by every method.
  The check by swipe after the pass reached See discount by its swipe
  right (**observed**); Tab reached it while shown, so the result for
  a target reached only while not shown was not exercised on the
  phone. Three report wordings were changed: the check is told before
  the swipe of it that reached the target, one target reads "The 1
  vision target was reached", and bounds with no area are said to
  mark no place on the screen (**Checked** in unit tests).

### Fixture

The Dynamic Fixture's carousel gains:

- a fourth slide that is only a picture: its words are drawn, and the
  slide's text view is empty;
- a fade between slides of about 0.8 seconds, so the settle time is
  tested against a transition, not an instant change.

### Done when

The fixture run reports one slide show of 4 slides, each with a crop,
in order and with the period; lists the picture-only slide for review;
reports Pause slides as stopping it, and its second tap as starting it
again; and no slide is taken in the middle of a fade.

## Stage 2: modal dialogs and the screen hierarchy

### Today

- **Checked** (`AndroidScreenSignature.cs`): a window is a dialog when a
  window of the same app is below it, or when it is narrower than the
  widest app window. Screens are identified by window and the shape of
  the tree.
- **Inference, corrected by run 085604 (2026-12-04)**: a modal drawn
  inside the app's own window, as Compose and Flutter dialogs and many
  bottom sheets are, was expected to change the shape of the tree and
  be recorded as a new screen. **Observed** instead: the check for
  leaving the screen compared only the window and the package, so an
  in-window change was recorded as staying on the screen. The
  reachable panel grew the tree in window 720 from 17 to 22 nodes, and
  testing stopped at the picture check ("The picture changed beyond
  the tapped target"). The Details tab was also recorded as staying,
  so its Count visits was skipped, the walk ended on a screen it could
  not name, and the tester was asked for home.
- **Not checked**: whether content behind a modal can be reached by
  TalkBack or Tab. This is tested in this stage.
- **Checked** (`AndroidSlideTracker.cs`, `AndroidSlideShow.cs`): the
  stage 1 extension keeps a picture and the tree text of each slide of
  a slide show, and nothing on a slide is tested. The model proposes
  targets from the screen's first picture only, so a control on any
  other slide is never proposed, and a tap inside the slide show lands
  on whichever slide is shown at the time.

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
5. **Slides as child screens.** Every slide of a slide show recognised
   by the stage 1 extension is a child screen of the screen it is on,
   whether or not its part of the tree has any nodes: a slide built as
   a picture can still show a call to action (owner, 2026-12-01: "All
   slides are child screens").
   - **Kind and key.** The child is a slide, not an overlay: it
     replaces one area while the rest of the screen stays live. It is
     keyed by its parent screen, the slide show's area, the slide's
     picture signature and the shape of the tree inside the area.
     Moving between slides is never a new screen and never leaves the
     parent.
   - **Investigation.** Each slide is investigated as a screen. The
     vision model runs first on the slide's picture, using the image
     model in the settings, and its proposals are then matched to the
     tree inside the area. Each proposal gets the swipe, Explore by
     Touch, Tab and direct touch passes. Proposals outside the area
     belong to the parent and are not tested again. A slide with no
     proposals is still a child, reported as having no targets found.
   - **Holding a slide still.** Testing a slide needs it to stay put:
     1. When the stage 1 pause check showed a control stops it, the
        recorder pauses it and steps to each slide with the slide
        show's own next and previous controls, or the scroll action on
        its node, or a swipe across it as a fallback. Each step is
        checked by picture to have reached the expected slide.
     2. When it cannot be paused but can be stepped, the recorder steps
        to each slide and, before each input and before crediting each
        result, checks by picture that the slide under test is still
        shown. A slide that moved on during a test makes that result
        "the slide moved on", not a response, and the slide is tried
        again once.
     3. When it can be neither paused nor stepped, the slide's
        proposals are reported as found but not testable and are not
        tapped. The slide is listed for review against WCAG 2.2.2
        Pause, Stop, Hide.
   - **Edges.** The edges from the parent to each slide are recorded
     for each method: the pause tap, the next and previous taps, the
     scroll action or swipe, and whether TalkBack and Tab reach the
     controls that step it.
   - **Findings.** For each slide the report states:
     - controls drawn in the picture with no node, so not in the tree
       for TalkBack or Tab, and what a direct tap on them did;
     - nodes of slides not shown that are still in the tree, and
       whether swipe, Explore by Touch or Tab reached them;
     - whether TalkBack and Tab can reach only the slide shown.
   - **Returning.** After the last slide, the parent is put back as it
     was found: a paused slide show is started again with the same
     control and checked to move. A control on a slide that opens
     another screen is an ordinary edge from the child; the checked
     Back that returns lands on the parent, and the slide shown then is
     identified by picture before testing goes on.
   - **Asking.** The rules for risky controls, typing and forms apply
     to slides as to any screen.
   - **Report.** Each slide is a section under its parent screen with
     its crop and its targets table, and the hierarchy list shows the
     slides under the parent.

### As built: in-window overlays and tabs (2026-12-04)

Changes 1 to 4 are built for screens drawn inside the app's own
window (`AndroidInWindowArrival.cs`). Change 5, slides as child
screens, is built too; see "As built: slides as child screens"
below.

- **Leaving the screen inside its window.** After a tap that keeps
  the app in the same Android window, the tree is compared with the
  one before by its shape, leaving out areas that move by themselves
  and controls that only expand or collapse in place. A changed frame
  outside the tapped target is read again after the motion settle
  time, so a slide show does not count. A change is a new screen when
  it is an overlay or a tab, or when the tree did not just grow in
  place; content that only grew stays on the screen.
- **Overlay signals, without AI.** In this order: a new pane title; a
  new node marked dismissable; a new layer covering at least 90% of
  the content that holds a smaller container; or, failing those, the
  added nodes together covering less than 80% of the content. The
  picture outside the panel is then measured against the frame before
  the tap on a 16 pixel grid: it is darkened only when at least 80% of
  at least 40 samples are 15% to 80% darker, with an even spread. Class
  names such as dialog or bottom sheet are added as declarations only.
  The vision model is not asked about the boundary; when no tree
  signal holds, the change is not called an overlay.
- **Overlay nodes.** An overlay is a node named "Overlay N" under the
  screen it opened over, with its panel, its signals and how many
  nodes of the screen behind Android still reported as important.
  Targets outside the panel are not tapped there: they belong to the
  screen behind, where their taps were tested.
- **Background reachability.** Every pass runs on an overlay. A
  TalkBack swipe, Explore by Touch or Tab stop on a node outside the
  panel is recorded as reaching the screen behind, and the report
  groups these as "Reached behind the panel". A darkened background
  that was reached is listed for review. After the overlay's
  investigation, TalkBack is turned off and one tap is sent at the
  point outside the panel furthest from any control behind it; the
  report says whether it closed the panel. When a tap inside the panel
  closed it during the investigation, the walk comes back to the panel
  for this one tap.
- **Tabs.** A tapped node that becomes selected while the item selected
  before it, in the same parent that stays in place, stops being
  selected, makes the new content a tab beside the screen it came
  from. The walk returns by tapping the tab selected before, as a
  person would, because Back would leave the screen the tabs are on.
  Tabs whose content has the same shape stay one screen.
- **Hierarchy.** The report's navigation section has a "Screen
  hierarchy" list after the graph. Each line is a path from home with
  the relation, marked as inference: a panel over a screen, a tab
  beside one, a child confirmed by Back, an item screen opened by
  several items of a list, a dialog opened from a screen, or a window
  that appeared without input.
- **Tests.** `AndroidInWindowArrivalTests` covers the signals, the
  darkening measurement, tabs, growth in place, moving areas, the
  outside point and the hierarchy on synthetic trees and pictures.
  Two exploration tests walk a same-window app with a panel and with
  two tabs, end to end, without asking the tester and without Back on
  home.

### Run 114745 on the Overlays screen (2026-12-04)

- **Observed**: the run ended after 12 investigations, a count that
  included return visits to the same screens, so the Tabs screen and
  the bottom sheet were not investigated. **Changed**: no limit on
  screens, visits, time or inputs; a screen's return visits end when
  one sends none of its remaining taps. Stop exploration ends the run
  with a report marked as stopped manually.
- **Observed** (tree 388): with the modal panel open, every node of
  the screen behind was reported as not important for accessibility,
  but the shape ignored importance, so the modal matched the reachable
  panel's overlay. **Changed** (`AndroidScreenSignature.Part`): the
  shape marks such nodes "n".
- **Observed** (frames 8317 and 8419): the screen behind the reachable
  panel was evenly about 60% darker, but only 79.3% of samples counted
  as darker; the rest were under the status bar and navigation bar
  windows, above the app's. **Changed** (`AndroidInWindow.Darker`):
  points under windows above the app's are left out, giving 91.7%.
- **Observed**: Close panel's tap brought no click event; the trees
  show the panel removed and focus back on Show reachable panel.
  **Inference**: Android sends the click event after the control's own
  action, and the control was then detached. **Changed**: when none of
  the panel's items are in the tree after a tap, the touch result is
  "Closed its panel" and is not listed for review.
- **Changed** (report): targets on the screen behind a panel are listed
  under "Reached behind the panel" with each pass's result, not counted
  as needing review; a stop behind the panel names its class once.

### Run 133416 at 226348b (2026-12-04)

The modal panel and the bottom sheet were overlays of their own, the
reachable panel's background was flagged, and the tabs and list item
screens passed. Three faults remained.

- **Observed** (Overlays 12 and 13): Tab 1 focused the panel's card,
  and with Tab 2 Android sent `TYPE_WINDOW_STATE_CHANGED` from the
  same window with change types 0 and the pane-titled card as source.
  **Declared** (Android source, `View.onFocusChanged` and
  `notifyViewAccessibilityStateChangedIfNeeded`): a view with a pane
  title sends its own state changes, focus loss among them, as window
  state changes. **Changed** (`PaneStateChange`): such an event, from
  the screen's own window, with no pane appeared, disappeared or title
  change type, whose source is a pane of the starting and current
  trees by class, bounds and pane title, is not a window change. The
  real close, with pane disappeared, still stops.
- **Observed** (tree 502): the darkening layer is a clickable, unnamed
  full-window `FrameLayout`, not important for accessibility, with the
  same key as two of the window's own containers, so no point it
  covers could be checked and Explore by Touch skipped every point;
  the swipe pass then had no starting focus. **Changed**
  (`VisibleTree.Find`, `Places`): a node whose key is not unique is
  matched by its key and its place in the tree, the class and child
  position of it and each ancestor; targets are found by their own
  node.
- **Observed**: Back on Caught Back opened Leave this screen?, which
  had no route and stayed not investigated, and the tester was asked
  for home, a wait of about 6.5 minutes. **Changed**: a Back on an app
  screen other than home that opens an app screen or dialog other than
  the one expected is how that screen was found, so routes take it
  again; an app screen or dialog not yet investigated that the phone
  lands on, with a route from home, is investigated where it is before
  the tester is asked (`PlaceAsync`); a return where Back has gone
  elsewhere taps a control known to reach the screen below, when there
  is one.

### Run 143948 at eb1a9c9 (2026-12-04)

Every screen and both dialogs were investigated, Leave this screen?
where Back opened it, and the tester was never asked. Two faults
remained.

- **Observed** (home, Date and time): the touch was skipped because
  motion covered the point. The screen had slid back into place after
  Settings; the decoded video shows the slide over the Date bar, then
  the phone only sent its last picture again every 100 ms or so. The
  check used that picture, whose own time was within 750 ms of the
  slide. **Changed** (`AndroidPreviewMotion.Detect`, `MotionAt`):
  recency of motion is measured from the latest time the picture was
  shown, its repeats included, and short term motion uses only
  pictures shown since the return to the screen was confirmed
  (`InvestigationViewport.Returned`).
- **Observed** (Overlays 11 and 12, tree after Close panel): the
  panel was gone, but Count taps and the status text of Overlays,
  whose middles lie under the panel, were still there, so the tap was
  reported as opening another screen. Overlay 13, the bottom sheet,
  was credited. **Changed** (`PanelClosed`): when
  the tree holds a node with the panel's bounds, the panel's items
  are the nodes below it; otherwise the middle rule is kept.

### Run 153800 at adb5190 (2026-12-04)

Every screen and dialog was investigated without the tester, Date
and time gave its expected result, and Close panel was credited on
all three panels. Two faults with panels remained.

- **Observed** (tree 561, Overlay 13): the darkening layer and the
  content view are the whole window, but the action bar container
  (0 to 298 px) is a later-drawn sibling of the content view. The tap
  outside the sheet, at (32, 168), was on the action bar, and the
  sheet stayed open. **Declared** (fixture): a tap on the layer
  closes the sheet. **Changed** (`OutsidePoint`, `DrawnAbove`): the
  point is not on any later-drawn sibling of the nodes from the
  panel's own node up to the root, as Android sends a touch to the
  child drawn last that holds it.
- **Observed** (Overlay 13): the model proposed the dimmed background
  as a way to close the sheet, matched to the layer (node 12). Its
  middle lies outside the sheet, so it was listed as on Overlays,
  where its taps were tested, and not tapped, though Overlays has no
  such node. **Changed** (`Holds`, `OnPanel`): a target whose node is
  the panel's own node or one of its ancestors is the panel's own and
  is tapped.

### Run 162208 at 5c36cdf (2026-12-04)

Both panel fixes held: the tap outside Bottom sheet closed it, and
the dimmed background was the sheet's own target. One swipe stop was
listed as reached only while not shown.

- **Observed** (Next screen, event 215, trees 88 to 90): the focus
  event for Open tabs screen had its source visible at 1393 to 1530
  px, and tree 88 showed it there. Tree 89, read 29 ms later and the
  last before the next swipe, reported every node of the app window
  but its root as not visible, 2287 px lower, below the screen. Tree
  90 was normal again. **Inference**: tree 89 was read while Android
  was placing the window's content; why is unknown.
- **Changed** (`VerifiedFocus`, `BlankRead`): when the tree read shows
  nothing of the window but its root, and the focus event's source
  was visible inside the window, the read is no evidence of a stop
  off the screen. The stop is the event's, shown, at the event's
  place, with a note that the tree read disagreed. A stop on an
  off-screen page, where the pager and other content stay shown, is
  still reported as reached while not shown.
- **Observed** (motion notices): every screen reported repeated
  visual motion over about 1 to 5% of the window, as in earlier runs,
  though the fixture declares nothing moves. The flagged area at the
  bottom of the screen is TalkBack's speech output box, white text on
  dark grey showing what it speaks, over the navigation bar. No
  window is listed for it and no event is sent. Its share matches the
  notices: about 1% for a short line, about 5% for a full-width one.
- **Observed** (offline, the motion rule over the decoded video and
  the speech log): the box changes 44 to 335 ms after a speech line
  begins (10th to 99th percentile). Of the flagged tiles in the box,
  91% changed each time within 0.6 s after a speech line began; of
  the other flagged tiles, none. Those were screen slides around taps
  and returns and a list's selection highlight, which come and go.
- **Changed** (`AndroidInvestigationPicture.Check`, `SpeechLead`):
  motion tiles keep their change times, and a tile whose every change
  came within 0.6 s after TalkBack began speaking is in step with its
  speech. It is left out of the screen-change check as before and
  reported in its own note, as inferred from the times, not as video
  or animation. A tile with any other change, or without change times,
  stays motion. Without TalkBack's speech log, nothing changes.
- **Observed** (the next run, motion notices): the speech note
  appeared on three screens, but the motion notice stayed on 10 of
  13, at 1 to 5%. On this phone the speech output box sits in the
  navigation bar, which the check already leaves out, so it explained
  few of the notices; the conclusion above that it explained most was
  wrong.
- **Observed** (offline, the motion rule over that run's video and
  its accessibility events): every flagged tile not in step with
  speech changed each time within 0.5 s after an event caused by input
  or a window change, such as a click, a selection, a focus move, a
  touch or a window state change. The frames show press feedback, list
  and tab selection highlights, the modal panel's darkening layer
  fading as it closed, and screens changing after a tap. **Inference**:
  the remaining notices were responses to the recorder's own input.
  Which checks set them could not be replayed exactly, as the focus
  band and tap exclusions need the live trees.
- **Changed** (`Sending`, `InputTimes`, `InResponse`, `InputLead`):
  the investigation notes the phone time of each input it sends. The
  phone's own start time is used for taps, Explore by Touch points,
  Tab focus requests and swipes. For input the phone does not time,
  the latest time a picture was shown is used: after a Tab key, and
  both before and after a change of TalkBack mode, a return or
  reopening the app. A motion tile not in step with speech whose every change came
  within 1 s after an input, and whose changes never ran on for more
  than 1 s without a pause of more than two sample intervals, is a
  response to input. It is left out of the check as before and
  reported in its own note (`InputResponseNotice`), as inferred from
  the times, not as video or animation. The pause rule keeps video
  that plays through frequent input as motion.

### As built: slides as child screens (2026-12-04)

Change 5 is built (`AndroidSlideChildren.cs`), with the departures
from the plan listed at the end.

- **When.** After a screen's own investigation, when no window
  appeared, no tap left it unconfirmed and it has no slides yet, each
  of its slide shows with at least two kept slide pictures, a known
  area and changes that pause between slides is taken in turn. A show
  that never stops changing, such as video, is not.
- **Slide nodes.** Each kept slide is a node named "Screen N, slide
  show S, slide K", with the relation Slide and the screen as its
  parent. Slides keep the parent's number and signature: they are not
  counted as screens, never matched as an arrival, and never a route's
  target. A screen reached from a slide is a child of the slide.
- **Stopping the show.** When the screen's own pause check found a
  control that stopped the show, it is tapped again and the area is
  checked to stay still for twice the period plus 1 s, up to 12 s. A
  pause control is found again by its node, or, as its words often
  change when tapped, by the one node of the same class and view id
  at the same place.
- **Showing a slide.** The slide shown is told by the picture: the
  kept slide whose crop differs in at most a fifth of its samples,
  sampling every second pixel, and clearly less than the next best
  (`AndroidSlideShow.ShownSlide`). It must stay on the slide for two
  pictures at least 0.3 s apart. Step controls are tapped first. A tap
  steps the show only when the area starts to change within 1 s of the
  tap, the show's own timing does not explain the change, and the area
  then shows a different kept slide; one whose tap changes nothing
  within 1 s, or leaves the same slide, is dropped. Without one, the recorder waits for the show to come round,
  starting a stopped show again and stopping it once the slide shows.
- **Step controls, by evidence.** A control outside the show's area
  whose direct tap on the parent was followed within 1 s by the start
  of a slide change is taken to step the slides; a pause check's
  control is not. The observation is the timing; that the control
  steps the show is inference.
- **Investigating a slide.** With TalkBack off, the phone is checked
  to be on the parent first. The model is asked about the screen with
  the slide shown, and only proposals whose centre lies inside the
  show's area are kept: the rest belong to the parent, investigated
  already. Every pass then runs as on any screen. A slide with no
  proposal inside the area is finished with "No targets found" and
  how many proposals lay outside.
- **Returning.** After the last slide, a show the recorder stopped is
  started again with the same control and checked to move again.
  A tap on a slide that opens a screen is an ordinary edge from the
  slide; the route back to it shows the slide first ("Show" step),
  and a step off a slide needs no input ("Leave" step).
- **Reading the slide show while input is sent.** The slide tracker
  notes the recorder's own inputs: a slide shown again within 1 s of
  one, as after Previous, does not close the cycle, so a step back no
  longer makes the count too low.
- **Report.** The parent's navigation line lists, for each show, how
  many slides were investigated, the step controls with the parent's
  TalkBack swipe and Tab outcomes for each, the pause and restart
  taps, and slides not shown with the reason. Each slide is a section
  under its parent with its picture and targets, and the hierarchy
  lists the slides under the parent.
- **Departures from the plan.** No swipe across the slides and no
  scroll action: the companion's inputs are Explore by Touch, Tab and
  tap only. No separate edges per method from the parent to each
  slide; the parent's own findings on the step controls carry them.
  Nodes of slides not shown are not reported apart from each slide's
  own passes and the parent's "reached while not shown" outcomes. A
  slide's taps that went to another screen are not resumed later; the
  slides after it are marked not investigated, with the reason, as are
  those after a window that appeared without input, and they are not
  tried again.
- **Fixes after run 200245 (2026-12-04).** The show's own pause
  tap went to another control when the tree's node indices shifted,
  so the show moved on during the slides and a tap was read as
  opening a new screen. Now: a pause or step tap counts only when
  Android's click is on that control, by its box or words; a slide
  inherits its parent's quiet watch and pause result rather than
  watching again; a tap after which the screen is found again by its
  signature keeps its result on the screen; a tap answered only by a
  toast is "App message only"; the swipe pass puts TalkBack's focus
  on a target by Explore by Touch when there is no single focus; and
  Tab retries an unreached slide target from the stop before it once
  its slide shows. A show that cannot be stopped, such as one that
  plays by itself with no controls, is still a slide show and its
  slides are still children.
- **Fixes after run 103915 (2026-12-05).** With the six fixes not
  yet in the build, all 7 slides were child screens, but taps on Show
  notice and on a slide's Join now were taken as leaving the screen:
  the offer pager turned during each tap, and its hidden pages, kept
  in the tree with bounds of no width at its edges, changed the shape
  outside its two separate moving areas. Now a container that holds a
  node inside a moving area and a node Android reports as not
  visible, with nothing visible outside the areas, is left out whole
  when shapes are compared. Watching also stayed paused after the
  unconfirmed return, and the report said the carousel stopped
  changing when it did not; time away from the screen is now not
  counted as quiet, and an unfinished pause is reported as changes not
  watched after that tap. Both were confirmed against the run: the
  carousel's change events went on every 4 s after the tap, and with
  the new rule all 943 of the window's trees match its starting
  shape, against 213 before.
- **Fixes after run 115204 (2026-12-05).** The carousel's pause
  check failed although its tap held the show: Android reported the
  click with the control's new words, Play slides, and the recorder
  required the click's bounds to equal the model's box. The click's
  source now counts when its window-clipped bounds hold the control
  with a matching class, or its words match; a click tied to another
  view still counts as a pause when the picture shows the show held;
  and the control is found again by the innermost node of its class
  and view id that holds it. A step control was credited with the
  show's own move: the tracker now records every start of motion after
  a still spell of 0.3 s, the show's rhythm is the median gap between
  starts with no input near them, and a change counts as a tap's only
  when it came soon after the tap and sooner after the last move than
  the rhythm allows. The restart line now uses the show's first own
  move, not a later tap's step. Last, a pager's turn ends with no
  Android event, so the tree kept the page before: the model's
  screenshot of a slide was matched to that tree, and touches on the
  slide hit the old page's buttons. Before a slide is investigated and
  before input on a target inside an area that moves by itself, the
  recorder now asks the companion to read every window again, and uses
  the read only when it started after the picture and the area stayed
  still until a picture after it. Replaying the run's data with the
  new rules credits Next slide and Previous slide, not See discount,
  on the carousel (rhythm 4.01 s), credits Previous offer and Next
  offer on the pager, and finds the carousel moving again 5.2 s after
  its restart.
- **Fixes after run 130522 (2026-12-05).** Four faults showed, each
  fixed as a general rule. The swipe pass had no starting TalkBack
  focus and no target shown to touch for one, as the model took about
  7 s to look at the slide and the pager moved off its only target;
  the recorder now waits for the target's slide or page, touches the
  target and swipes from there, and says why when it is not shown
  again. A slide's inherited watch counted each show's quiet from the
  parent's last look, so a show that had moved on was taken as stopped
  and its target was not waited for; each item's quiet now counts from
  the slide's start, except for a show the recorder's tap holds still,
  and a wait for a slide or page ends when the content has been seen
  still for as long as a stopped show is. Explore by Touch put the
  focus on a slide's button, but the slide moved within a second and
  the read after the usual settle time found the button off the point;
  inside an area that moves by itself the result is now read as soon
  as a tree shows it. The Tab check after the pass sent a fixed number
  of keys, and a carousel button the pass had not found, then a focus
  jump with no key, left it on the wrong stop; it now sends one key at
  a time, reads focus after each, goes on past unknown stops and from
  wherever focus lands, sends at most two rounds of the order, and
  counts the unknown stops in the report.
- **Fixes after run 211916 (2026-12-05).** The report said Show
  notice stepped the offer pager, then that it changed nothing; three
  faults, each fixed as a general rule. On the parent, a focus
  highlight drawn inside the pager's area, and its clearing by the
  Show notice tap, each repainted a quarter of the area and were
  taken as starts of the show's motion. The tracker now counts a
  motion as a start only when the area then shows a different picture
  from before it, by its own same-slide test (most tiles repainted),
  so a highlight, a press or its clearing is neither a start nor part
  of the show's timing. In the slide run, the tap's change was the
  pager's own move, 1.9 s after the tap, before the recorder had seen
  when the pager last moved, and the timing guard needs that move.
  Now a tap steps the show only when the area starts to change within
  1 s of the tap, timed from the tap as on the parent, and ends on a
  different kept slide; when the show's last move has not been seen,
  the result is unclear and the control is tried again with no
  credit. Last, the step controls line was written when the run first
  returned, from the parent's suggestion; it is now written when the
  exploration ends, from the run's final state, including taps on
  later routes back to a slide, and a control the parent suggested
  but the slide run dropped is said so.
- **Confirming step controls (run 111122).** On the phone, the offer
  pager, which has no pause control, came round by itself to each
  slide while the recorder turned TalkBack off and waited for the
  screen to settle, so no slide needed a step tap, and the report said
  whether its step controls step it was not confirmed. Slides are
  tested in the show's own order, so this can happen on any show free
  to move. Now, once a show's slides are investigated, each step
  control that no tap of the recorder's has yet been seen to step it
  with gets a tap of its own, with the same rules as a tap to show a
  slide. A held show is tapped before it is started again. A show free
  to move whose own timing is known is tapped just after its own
  move, once the area is still on a kept slide, so a change within 1
  s of the tap comes too soon for its own timing. A control is tapped
  at most twice, the second time only when the first left it unclear.
  The report notes each such tap, and its step controls lines say the
  result came from showing the slides or from these taps.
- **Tests.** `AndroidNavigationGraphTests` covers slide nodes, their
  names, routes through Show and Leave steps and the report lines.
  An exploration test walks a show of three slides with Previous,
  Pause and Next, whose one slide has a button opening a screen, end
  to end, and checks each slide inherits the watch. Unit tests cover
  the area filter, the slide matcher, a pause control whose words
  change, a click on another control, the held area, a tap
  answered only by a toast, a pager with hidden pages at its edges
  turning between two trees, and whether content stopped changing
  when watching was paused after a tap.

### Fixture

Add to the Navigation Fixture:

- an in-window modal with a darkened layer whose background stays
  reachable (the fault);
- one that hides its background correctly;
- a bottom sheet;
- two tabs.

Add to the Dynamic Fixture:

- Previous slide and Next slide buttons for the carousel (case 1);
- a slide with a real button that shows a toast;
- on the picture-only fourth slide, a button that is only drawn, whose
  area responds to a direct tap with a toast but has no node;
- a second carousel built as a pager that keeps its neighbouring slides
  in the tree, with next and previous controls and no pause control
  (case 2).

Case 3 is covered by unit tests on recorded fixture data.

The Dynamic Fixture's part is built (2026-12-01). The pager's pages
not shown are moved off to either side and clipped, as a pager keeps
its neighbouring pages. Before change 5, a backward step to a slide
already seen closed the cycle early, so the slide count could be too
low (**inference** from `AndroidSlideShow.Describe`); the slide
tracker now leaves such steps out of the cycle.

The Navigation Fixture's part is built (2026-12-03). Next screen opens
**Overlays**, with the reachable panel, the modal panel and the bottom
sheet, each drawn inside the screen's own window over a darkening
layer, and **Tabs**, with two tabs that report a tab class name, a
one-row collection and their selected state. Run 085604 showed how the
recorder before the in-window work handled them (see Today above). The
fixture's README gives the graph expected with this stage.

### Done when

Both in-window modals are overlay nodes, only the first is reported as
reachable behind, and the tabs and the list are shown in the hierarchy.
Every slide of both carousels is a child screen under the Dynamic
Fixture's screen; the real button is tested by every method, the drawn
button is reported as not in the tree with its tap's toast, the pager's
hidden slides are reported where swipe, Explore by Touch or Tab reached
them, and the first carousel is moving again at the end.

## Stage 3: complete screens: scrolling

### Today

- **Checked** (`AndroidScreenInvestigation.cs`): investigation runs on
  the visible viewport only. A scroll event with movement stops the
  pass; a scroll with no distance while the list's items have not moved
  is let through.
- **Checked** (`AndroidScreenInvestigation.cs`): the passes have no
  count limits (removed 2026-12-04); every planned point and tap is sent,
  and swipes and Tabs run until they wrap or end.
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
     not fling. A slow swipe inside the container, away from proposed
     targets, is the fallback.
   - After each step, the tree and a picture are taken once scrolling
     has settled. Each step is a segment.
   - Android's answer to the scroll action is recorded but not trusted:
     an app can accept the action and not move, or refuse it and move
     anyway. A step counts as a scroll only when its tree and picture
     show the container's content moved: items matched across the step
     shifted, new items appeared, or the container's area in the
     picture changed. An accepted action with no movement seen is
     reported as such (observation), and the fallback swipe is tried
     with the same check. A refused action that moved the content
     counts as a scroll, with the refusal reported.
   - Mapping has no page limit, as a run has had no count limits
     since 2026-12-04: no count can be right for every app. It stops
     only when it makes no progress: neither the scroll action nor the
     fallback swipe moved the content, or a step moved it but brought
     nothing new into the tree or the picture, as at the end of a list
     that bounces. The collection's size, where Android gives one, is
     reported, but is not taken as the end of the content on its own.
   - A list that keeps loading more items, such as an endless feed, is
     told apart by what keeps arriving, not by its length (step 3).
     One that is not told apart is mapped until Stop exploration is
     selected. The report then gives what was mapped and tested, with
     the screen marked partly mapped and stopped manually.
   - Mapping inputs are setup, not test evidence.
3. **Endless lists, by content pattern.** No length marks a list as
   endless: a long catalogue ends, and an endless feed can be short
   when it starts. What marks it is that each step brings more of the
   same kinds of item, and that the list grows as its end is reached.
   - **Evidence from the tree.** After a step, the items it brought
     are compared with the items mapped already: each item's shape
     (class, view id, and the classes and order of its children, as in
     the screen's shape) and its text. A step whose new items all have
     shapes seen before, with different text, brings more of the same
     kinds. Growth is any of: the container's reported item count or
     scroll range rising after it had reached its end, an item that
     appears at the end and gives way to more items, as a loading
     indicator does, or new items arriving with no input after a step
     ends.
   - **A list that comes round again.** When the items a step brings
     have the shapes and the text of items mapped already, in the same
     order, the list has come back to its start, as a looping list
     does. Mapping is then complete; it is reported as a list that
     repeats, with where it came round (observation from the tree).
   - **Model help.** When the tree shows more of the same kinds and
     growth, or when the container's items are not in the tree, as in
     web content, Flutter or a canvas, the model is asked about the
     segment pictures mapped so far: whether the list keeps loading
     more items of the same kinds, which kinds of item it holds, and
     whether any segment shows content of another kind after the list,
     such as a footer. It is asked only then, not on every screen, and
     its answer is inference, reported as the model's.
   - **What follows.** A list judged endless, by the tree and the model
     agreeing, or by the model where the tree has no items, stops
     being mapped once a step brings no kind of item not mapped
     already: further steps would bring nothing new to test, so this
     is a no-progress stop, not a length limit. Every kind of item
     mapped is tested; items past the mapped part are not, and the
     report says why. When the tree and the model disagree, mapping
     goes on as for any list, with both answers reported.
   - **Report.** The list is named as loading more as it is scrolled,
     with the evidence for it and its status: the shapes and growth
     seen (observation), the model's judgement (inference), and the
     kinds of item mapped. Content the model saw after the list, or
     that the tree places after it, which a user who scrolls may not
     reach while more items keep loading first, is listed for review
     (inference).
4. **Stitch.**
   - Items are matched across segments by window, class, resource name,
     text, description and order in the container.
   - The offset comes from the shift of matched items. Android's
     reported scroll distance is checked against it, and used only
     when no item matches across the step; the segment is then marked
     as placed by Android's report (inference).
   - Pictures are joined at the same offset for a full-screen image.
     The image is labelled as stitched, and each target's crop comes
     from the segment it was seen in.
   - Nodes that do not move across segments, such as a top bar or a
     bottom bar, are kept once and marked fixed.
5. **Vision.** The model runs once per segment, because each is a
   phone-sized picture. Proposals are then matched to the stitched tree
   and duplicates in overlaps are merged.
6. **Testing the complete screen.**
   - **TalkBack swipe and Tab:** these move into content that is off
     screen, and the app scrolls. The stop guard allows scrolling in
     the mapped container. The passes have no step limits (removed
     2026-12-04): swipes and Tabs run until they wrap or end, with the
     guards that end a pass making no progress. In a list judged
     endless (step 3), a pass that has gone past the mapped part
     reaches only more of the kinds of item tested already, which is
     no progress, so it ends there, with a note. A target reached after
     scrolling is reported as such.
   - **Explore by Touch and direct touch:** these reach only what is on
     screen. The recorder scrolls each segment into view, checks it
     against the map, and then tests that segment's targets; targets in
     an overlap are tested once.
   - **Returning to the start:** before each method and at the end, the
     recorder scrolls back to the start and checks the first segment
     against the map. Back is never used for this.
7. **Moving content on a long screen.** A slide show, carousel or other
   moving content can sit anywhere on a long screen, and can be cut by
   the top or bottom of the screen, or by a fixed bar, at the place
   the screen was first seen or at any step of the map.
   - **Finding it.** Each segment, once settled, is watched as the first
     screen is, for the quiet watch's 5 s, so moving content past the
     first screen is found, and its pictures are not taken as scrolling
     or as a failed stitch. Moving areas are left out of the picture
     match that places a segment.
   - **Cut off.** An area is cut off when its tree bounds, or its moving
     area in the picture, meet the edge of the screen or a fixed bar,
     or when Android reports part of its content not visible on screen.
     Its controls, such as pause, previous and next, are found as in
     stage 1a, and may be off the screen too.
   - **Bringing it into view.** Before the show is watched, its pause
     check is made and its slides are shown and tested, the recorder
     scrolls the screen so the show's whole area, and its controls
     where they fit with it, are on the screen and clear of fixed bars.
     It asks Android to show the show's node on screen first, then
     scrolls by the distance needed, measured from the map, with the
     slow swipe as the fallback. As for any scroll, Android's answer is
     not trusted: the tree bounds and the picture must show the whole
     area on screen before testing goes on.
   - **When it cannot all be shown.** When the show and its controls do
     not fit on the screen together, the show's area is shown whole and
     the screen is scrolled to each control in turn when it is tapped,
     then back, with the show checked by its picture each time. When
     the area itself does not fit, it is tested in the best place found
     and the report says which part was off the screen (observation
     from the bounds and the picture).
   - **Routes.** The scroll position the show was tested at is part of
     the route to each of its slides, so a return to a slide scrolls
     there before showing it. Slides keep their stage 2 identity as
     children of the long screen.
8. **New checks, from bounds and the tree:**
   - TalkBack or Tab focus on an item mostly covered by a fixed bar
     (focus hidden behind a fixed bar);
   - content reached by scrolling and touch but never by swipe or Tab;
   - a scrolling container with no scroll actions;
   - a list with no collection information, so TalkBack cannot say an
     item's position in the list.
9. **Screen identity.** Mapping never makes new screen nodes. The
   stitched tree's shape becomes the screen's shape.

### As built: slice 1, scroll actions and the movement check (2026-12-06)

Stage 3 is built in slices. Slice 1 is the foundation for steps 1 and 2
and changes no run: nothing calls it yet.

- **Phone app, protocol 13.** An `interaction-scroll` request sends one
  accessibility action to one node: scroll forward, backward, up, down,
  left or right, or Show on screen. The recorder names the node by its
  child positions from the window's root, with its class, view id and
  bounds. The phone app reads the window afresh and acts only when the
  node there still has all three, so a request made from an older tree
  never acts on another node. It returns Android's answer, accepted or
  refused, which says only whether the app took the action. An
  `interaction-drag` request drags one finger slowly between two points
  in the app's window and holds it still for 300 ms before lifting, so
  a list follows the finger and is not flung. It runs only without
  TalkBack's touch exploration, where one finger drags rather than
  explores. Protocol 13 refuses older phone apps, as each protocol
  change has; the installer bundles the new one.
- **Recorder, step 1** (`AndroidScrollContainers.cs`). A container is
  any node on screen that Android marks scrollable or that offers a
  scroll action. Each is listed with the nearest container it is inside,
  its scroll actions and its collection size where Android gives one.
  Its axis comes first from directed actions (up, down, left, right),
  then from the collection's shape, then from how its children are laid
  out, and is unknown when none of these says. The main container is
  the largest on screen that is inside no other and does not scroll only
  sideways.
- **Recorder, step 2's check** (`AndroidScrollMovement`,
  `AndroidScrollStep`). A step is judged from the trees before and after
  it, not from Android's answer. Items in the container with words of
  their own are matched by class, view id, text and description; words
  held by more than one item, such as repeated "Read story" buttons, are
  left out, since they cannot say which moved where. Matched items
  must keep their size, so an item cut at the container's edge is not
  paired across a step. The content moved when at least half the
  matched items share the median shift and that shift is more than one
  pixel, or when nothing matched and new items arrived. New words beside
  items that stayed put, as when a slide changes, are a change, not a
  scroll. The picture decides only when the container is found but has
  no items to match, as in a canvas. Each step is reported as scrolled,
  moved though refused, accepted but not moved, refused, or not sent.
- **Not yet tested on a phone.** The phone app code is compiled and the
  recorder's side is covered by unit tests; no phone run uses it until
  the mapping slice.

### As built: slice 2, mapping the whole screen (2026-12-06)

Slice 2 is step 2. Explore app maps each screen on its first visit,
before any testing input, in `AndroidScreenMapping.cs`. Mapping input is
setup, not test evidence: a marker before and after it says so, and the
report lists it under its own heading.

- **Three phases.** The main container is first stepped back until a
  step does not move it, because a screen can be first seen part way
  down; where that ends is the screen's start. It is then stepped
  forward until a step does not move it, or moves it but brings no
  words not seen before. Last, it is stepped back until the first
  segment's items are where they were. Finding the start first means a
  list that comes round is never stepped back for ever: a step back must
  also bring something new, or the stepping back ends there and the map
  says no start was found.
- **One step.** The step sends the container's own forward or backward
  action, or the plain one when it lists neither, since an app can act
  on an action it does not declare. The recorder waits for the
  container's picture to settle and reads a tree taken after that
  picture. When the picture keeps changing, as with a slide show inside
  the container, it reads the tree after the motion settle time and the
  step says so. The step is judged by slice 1's check, not by Android's
  answer. When it is not seen to move, the slow drag is tried: from
  three quarters to one quarter of the container's length, at the place
  across it that crosses the fewest touchable controls not inside it,
  avoiding anything drawn over it. The container is named afresh from
  each tree, so a bar that collapses as the list scrolls does not lose
  it.
- **No limits, only guards.** There is no page limit. Forward mapping
  ends at the end of the content, at a step that brings nothing new, or
  at Stop exploration. The way back ends at the start, at a step that
  does not move, or once it has taken more steps than the way there.
  Mapping stops, with no testing input, when another window or app comes
  to the front, on physical phone input, when the container is lost, or
  when the phone app does not answer within 5 seconds.
- **Testing.** The screen is tested from its start, from a tree read
  after mapping. A later visit to the same screen steps its container
  back to the start the same way before its input. The report gives
  the map's summary and every step: its purpose, the input, Android's
  answer, what the trees showed, and the tree and frame it was judged
  on. The summary for the run says how many segments each screen was
  mapped in.
- **Limits of this slice.** Only the main container is mapped; sideways
  rows and containers inside others are counted in the map but not
  mapped yet. Testing still covers only the first segment, at the start;
  the segments below it are mapped but not tested. An endless list,
  and a canvas whose picture keeps changing as it scrolls, are mapped
  until the tester selects Stop exploration; recognising an endless
  list by its content is slice 3. The slow drag runs only when
  TalkBack's touch exploration is off; otherwise the step reports why
  it was not sent. A drag down at the top of a list can start a pull to
  refresh in some apps; the steps record what the trees showed, and no
  refresh is detected yet. The single-screen Investigate window does not
  map; only Explore app does.
- **Tests.** Unit tests drive a simulated list through the whole map:
  a long list to its end and back, a container that accepts the action
  but moves only by the drag, a list that comes round, a screen first
  seen part way down, no container, another app in front, physical
  input, Stop, and Explore app testing a mapped screen from its start.
  Not yet tested on a phone.

### As built: slice 3, endless lists by content pattern (2026-12-06)

Slice 3 is step 3. While a screen is mapped, `AndroidEndlessLists.cs`
follows the main container's items step by step, and the map ends in
two new ways: the list came round, or it was judged to load more.

- **Items.** The container's items are its children on screen, or,
  where it holds one wrapper that covers it and has no words or actions
  of its own, as a scroll view holds its column, that wrapper's
  children. A single card in view is an item, not a wrapper. Each item
  has a shape (short class, view id, and the shapes of its children in
  order) and its words (text and content descriptions in the item).
- **Items cut by the edge.** Android gives a node only the part of its
  bounds in view, so an item cut by the container's edge touches it,
  and its shape and words are only the part in view. An item touching
  the top or bottom edge is taken as cut where the container offers to
  scroll that way, as Android does only while there is more content
  past that edge; where it offers no scroll action at all, either edge
  may cut. Cut items are recorded as seen, but they are never judged
  new, never counted as a kind, and never the item that gives way. This
  is the fix for the f5aac07 phone run, where a radio group cut by the
  bottom of the screen showed one choice, and once a step brought all
  of it into view the cut one was reported as an item that gave way.
- **More of the same kinds.** A step whose new items all have shapes
  mapped already, with different words, brings more of the same kinds;
  a step with a new shape brings a new kind. Both are counted and
  reported (observation from the tree).
- **Growth.** Any of these is recorded as growth, each with the step it
  was seen on (observation): the container's row count in Android's
  collection information rising; the item count or vertical scroll
  range in Android's scroll events from the container rising; the last
  item in view giving way, where the item before it is still in view
  and is now followed by a new item; and new items arriving at the end
  while the items before them stayed put. That last case is progress,
  so mapping goes on although the step did not move the content. A rise
  is recorded whenever it is seen, not only after the end was reached.
- **Came round.** When a step brings no new words and every item it
  brings was mapped already, some of them not in view before the step,
  in the order they were first mapped, counted on from the last back to
  the first, the list has come round. The map ends as such, with the
  item where it came round. Items seen only cut may lie between them in
  that order. A list that bounces at its end, showing the same items
  again, does not count.
- **Model question.** The model is asked only when the tree shows a
  step of the same kinds and growth has been seen, or when the items
  have no words, as in a canvas, web content or a list of pictures. It
  is shown every segment picture so far, each scaled to 160 pixels
  wide, in order left to right and then top to bottom in one near square
  sheet with grey gaps, scaled down as a whole to 1,280 pixels at most;
  there is no cap on how many segments it holds. It answers whether the
  list keeps loading more items of the same kinds (yes, no or unclear),
  the kinds it sees, and any content of another kind after the list,
  such as a footer. It is asked again only once the map has doubled
  since it was last asked: at 2, 4, 8 segments and so on. The question
  uses the project's complex vision model, with the live budget of 55
  seconds, and markers before and after it. A failed or unusable answer
  is reported, and mapping goes on.
- **What follows.** When the model says the list keeps loading more,
  mapping ends there as a no-progress stop: the tree's agreement is the
  condition for asking, or there are no words for the tree to judge.
  When the model says no or cannot tell, mapping goes on as for any
  list, and the report gives both the tree's evidence and the model's
  answer. With no model selected, the report says the model was not
  asked, and an endless list is mapped until Stop exploration.
- **Report.** The Screen map section lists what the mapping showed
  about the items: the kinds by shape, the steps of the same kinds and
  of a new kind, each sign of growth, where the list came round, and
  each model answer with when it was asked, all with their evidence
  status. Content the model saw after the list is listed for review by
  hand, as a user who scrolls may not reach it while more items keep
  loading (inference from the model). The run summary says when a
  screen was judged a list that keeps loading more or comes round.
- **Limits of this slice.** Only the model is asked about content after
  the list; the tree's placement of such content is not checked yet.
  Testing still covers only the first segment, so the kinds of item
  past it are mapped but not yet tested. Items are compared within the
  main container only. Growth from new items arriving with no input at
  all, while the recorder waits, is not watched for separately; it is
  seen only in the next step's tree.
- **Tests.** Unit tests drive the simulated list as a feed that loads
  more, with the model agreeing and disagreeing, a loading row that
  gives way in place, a fixed list of one kind for which the model is
  not asked, items with no words for which it is asked at 2, 4 and 8
  segments, a model question that fails, an endless feed with no model
  stopped by the tester, and a list that comes round; and the sheet,
  the items through a wrapper, reading the model's answer, a group cut
  by the edge, and which edges cut where the container can or cannot
  scroll. The simulated list offers its scroll actions only the ways it
  can still scroll, as Android does. Not yet
  tested on a phone.

### As built: slice 4, testing a scrolled list and finding the screen again (2026-12-06)

Slice 4 builds part of step 6 and step 9. It answers two faults seen
on phone runs at 872862d. On the long page, testing ended at TalkBack
swipe 28, when the swipe scrolled the page and the stop guard took the
scroll for a screen change. On the feed, Explore app could not find
the feed screen again once its list had moved (observation from the
run). The cause, diagnosed from the code, is that a screen's signature
holds the shapes of the items in view, so a moved list no longer
matched.

- **What testing is given.** Each investigation of a mapped screen is
  given the list mapping stepped through: its node, its direction,
  whether it was judged to keep loading more, and the items mapping saw
  whole with words (`AndroidTestedList`).
- **Scrolling during swipe and Tab.** An Android scroll event from that
  list, matched by class and by the bounds it had at the start or where
  it was last found, no longer stops testing. While the list is
  scrolled, its area is left out of the picture check for screen
  change and of the check that controls moved, and text changes inside
  it do not stop testing. Any other change still stops testing as
  before.
- **Back to the start.** Before each Explore by Touch point, before the
  switch to TalkBack off, before direct touch, before each direct tap
  and at the end of testing, a list that was scrolled is stepped back
  to its start, by the same steps as mapping, until the items shown at
  the start of testing are where they were, checked against the start
  tree. When it cannot be brought back, testing stops there with a
  message that says so, and the remaining input is not sent. This input
  is setup, not test evidence.
- **Past the mapped part.** On a list judged to keep loading more, a
  right swipe or a Tab that reaches an item of the list that mapping
  never saw ends that sweep or pass, because what follows is only more
  of the kinds of item tested already. Left swipes then go back as
  usual. The report says where it ended and that anything after the
  list in TalkBack's or Tab order was not reached by that pass
  (inference from the map).
- **Report.** A List scrolling part gives, for each time the list was
  scrolled, the input that first scrolled it, the last, how many inputs
  did and the first Android scroll event, then how it was brought back
  and with how many inputs, or that it was already back at the start
  and no input was needed (observation from the events and the tree).
- **Screen identity.** Mapping still makes no new screen nodes. A
  screen whose list was seen to scroll during mapping, with words in
  its items, keeps the list's node and the items mapping saw. When a
  screen is met again in the same window, with the same shape once the
  moving areas and the list's area are left out, and the list shows at
  least one whole item that mapping saw there, it is the same screen.
  The screen's description says it was found again this way (inference
  from the map). A map whose list did not scroll or had no words is not
  used to match.
- **Limits of this slice.** Investigation without model proposals
  still stops on any change of the tree. Explore by Touch and direct
  touch still test only the first segment; scrolling each segment into
  view for them is not built. A target first reached after the list
  scrolled may not be credited to its vision target, because a node's
  key holds its bounds. A list that comes round may not step back to
  exactly where it started. Bringing a slide show into view (step 7),
  placing content after the list from the tree, and the step 8 checks
  are not built. Where the slow drag is the fallback for stepping back
  while TalkBack is on, TalkBack may take the drag for touch
  exploration.
- **Tests.** Unit tests drive the simulated list with Tab input that
  scrolls it, with a list that steps back and one that is stuck, a Tab
  pass and a swipe sweep on a feed judged to keep loading more, and the
  screen found again with its list scrolled, or not matched when its
  map did not scroll or had no words. Not yet tested on a phone.

### As built: slice 5, stitching the segments' trees (2026-12-08)

Slice 5 builds the tree side of step 4. Joining the pictures is the
next part.

- **What is kept.** For each segment, mapping keeps its tree, the
  container in it, and the container's scroll events since the segment
  before (`AndroidScreenStitch.Piece`).
- **Placing a segment.** Each segment is placed against the one before
  it:
  - By the shift of the container's items matched across the steps
    between them, with the movement check of slice 1 (observation from
    the tree). Android's scroll distance for the same steps is then
    checked against the shift, and the report says whether it agreed;
    the shift is used either way.
  - Where no item matched, by the distance Android's scroll events
    gave (inference from Android's report). That distance is the
    change in the scroll position where Android gives a scroll range,
    as a scroll view does, from the last position known; or else the
    sum of the scroll distances the events give. An event that gives
    -1, Android's value for a distance it does not know, makes the sum
    unknown. A step whose events give no range leaves the position
    after it unknown. A distance of 0 counts as none, since the step
    brought new items.
  - Otherwise the segment is not placed, and nor is any segment after
    it, since its place would depend on the one before. Their nodes
    are left out of the stitched tree, and the report says why.
- **Joining the trees.** The stitched tree is the first segment's
  screen with the container's content laid out at full length:
  - Nodes outside the container come from the first segment. A node
    with the same kind, view id, words and Android position at the
    same bounds, within a pixel, in every placed segment is marked
    fixed, as a top or bottom bar is, and kept once. One that is not is
    marked changed and kept as the first segment showed it.
  - The container and the nodes that hold it grow by the stitched
    length; nodes below or right of it move on by that length, as they
    would on a screen shown whole.
  - Nodes in the container come from every placed segment, moved by
    its offset. A node seen in more than one segment is kept once,
    from the segment that showed it largest, with the extent of every
    part seen. Two placings are one node when they have the same kind,
    view id, words and Android position, cover the same span across
    the way the list scrolls, overlap or meet along it, and share a
    start or an end, or are each cut by the container's edge where
    they meet. Android gives bounds cut to the screen, so an item cut
    by the list's bottom in one segment and by its top in the next is
    joined from its two parts. Two whole items with the same words one
    after the other share no edge, and stay two.
  - A node in the container that is the only one with its kind and
    words on both sides of a step, and stayed at the same place on the
    screen while the content moved, is marked sticky, as a header that
    sticks to the top of a list is, and kept once.
- **Movement check.** Building this showed a gap in the movement check
  of slice 1. An item that meets only the list's bottom edge before a
  step and only its top edge after it may be the bottom and then the
  top of one item that happen to be the same size, so it no longer
  counts as matched whole on both sides (`AndroidScrollContainers.cs`).
  Before, such an item could give a false shift.
- **When.** A map is stitched when mapping brought more than one
  segment and no step was taken as a change of layout
  (`AndroidScreenMap.Stitch`).
- **Report.** Under the screen's mapping lines, the exploration report
  says how each segment was placed, with its evidence status, and what
  the stitched tree holds: content nodes, fixed nodes with examples,
  sticky and changed nodes, and the stitched length.
- **Limits.**
  - The vision pass still runs on the screen as first seen. The
    pictures are joined in slice 6.
  - A list whose steps bring no item that is whole on both sides, and
    whose scroll events give no distance, has its later segments left
    unplaced. That happens where a step moves by nearly a whole page.
  - A sticky header is found only where its words are unique in the
    list on both sides of a step.
  - For a list that comes round or keeps loading, the stitched tree
    holds every segment mapped, including what repeats.
- **Tests.** Unit tests build stitches from made-up screens: fixed and
  changed bars, a bar with the same words that moved, nodes below and
  right of the list, an item cut in one segment and whole in another,
  the two cut parts of one item, two same-word items one after the
  other and two same-word buttons side by side, a sticky header and
  headers that are not sticky, each source of Android's distance, the
  -1 and 0 cases, an unplaced segment and those after it, Android's
  distance agreeing and disagreeing, and a sideways list. The simulated
  list is mapped and stitched by items and by Android's distance, and
  not stitched after a change of layout. Not yet tested on a phone.

### As built: slice 6, joining the segments' pictures (2026-12-08)

Slice 6 builds the picture side of step 4, on the placings of slice 5.

- **What is kept.** Each segment's piece keeps the recording frame of
  its snapshot, where the snapshot has screen coordinates, so the
  picture lines up with the tree. A snapshot without them gives no
  picture.
- **Joining.** The stitched picture is laid out as the stitched tree
  is (`AndroidStitchedPicture.Join`):
  - It is as wide as the phone's screen and as long as the screen plus
    the stitched length, or the other way round for a sideways list.
  - Lines outside the container come from the first segment: those
    before it in place, those after it moved on by the stitched
    length.
  - Each placed segment's lines across the container are drawn at its
    offset, the first segment's first. A line already drawn is not
    drawn again; it is compared instead. A point differs where its red,
    green and blue differ by 30 or more in all, the measure the slide
    show check uses.
  - Content lands only on the content's lines. A segment that shows
    content from before the first segment's, or past the stitched
    length, has those lines left out, so they are neither drawn over
    nor compared with the parts outside the container.
  - The places of a later segment's sticky nodes are left out of both
    drawing and comparing, since a sticky header stays on the screen
    while the content moves under it.
  - A segment with no picture, or a picture of another size than the
    first segment's, is taken as having none. Lines that no segment's
    picture showed stay grey, and are counted.
  - Where the first segment has no picture, the pictures are not
    joined, since the stitched picture is laid out on its screen.
- **The check of the placing.** For each later segment, the share of
  the points compared that differ where its picture overlaps those
  before it is kept with its seam. At 5% or less the pictures agree
  with its placing (measurement from the pictures). Above it, the
  placing may be off or the content changed between the segments
  (inference from the pictures). With no overlap, or an overlap that
  sticky nodes cover wholly, the pictures cannot check the placing.
- **Report.** Under the stitched tree's lines, the exploration report
  says how large the stitched picture is and in how many parts, which
  pixels each segment's picture added, from which recording frame, and
  what its overlap showed. It then shows the stitched picture in parts
  one screen long, each with a caption saying which pixels it covers
  and where a segment's picture begins; dashed lines mark those places
  on the picture.
- **Limits.**
  - The stitched picture is held whole in memory, about its width
    times its length times 3 bytes, with no cap. A cap could be offered
    as a setting.
  - The vision pass still runs on the screen as first seen, not on the
    stitched picture.
  - Where a later segment's sticky nodes fall on lines no other
    segment showed, those points stay grey.
  - A segment's offset across the way the list scrolls is not used; a
    list that moves both ways is joined along its scrolling axis only.
  - An overlap that differs is reported, not used to correct the
    placing.
  - The report has not yet been seen from a phone run.
- **Tests.** Unit tests join made-up pictures at full length, with a
  picture that does not match, a segment with no picture and one of
  another size, no picture for the first segment, a sticky header in
  overlapping and in new lines, an overlap that only the sticky header
  covers, content before the first segment's, and a sideways list. The
  simulated list's pictures are joined at the tree's offsets, with each
  item's colour checked at its place. Mutants of the rules were run
  against the tests. One guard, for content past the stitched length,
  is not reached by any test: the stitched length is the largest
  offset, so it is reached only if the container's size changed
  between segments. Not yet tested on a phone.

### As built: slice 7, mapping by measured drags (2026-12-08)

Slice 7 changes how mapping steps a list forward, so that the segments
overlap and slices 5 and 6 can place and join them.

- **Why.** On run 190515, the fixture's feed was mapped in 3 segments,
  but only the first was placed. Its second step was the scroll action
  forward, and no item was in view whole both before and after it;
  Android's scroll events gave no distance. So segment 2 was not
  placed, and segment 3 could not be placed after it (observation from
  the report). Android's own list view moves by a whole page for the
  action: AbsListView's scroll forward calls `smoothScrollBy` with the
  list's height less its top and bottom padding
  ([AOSP AbsListView.java](https://android.googlesource.com/platform/frameworks/base/+/refs/heads/main/core/java/android/widget/AbsListView.java)),
  so a step by the action can leave nothing in view on both sides of
  it.
- **The measured step.** Each step forward is a slow drag, measured from
  the tree before it (`Reach`):
  - It moves the content two thirds of the container's length on
    screen at most, so the segments' pictures overlap by a third.
  - It is shortened so the furthest item in view whole lands an eighth
    of the length in from the edge the content moves to, and so is in
    view whole on both sides of the step.
  - An item counts when the movement check could pair it: by Android's
    item positions where the container's children give them and none
    repeats, otherwise by words of its own that are unique in the
    container (`Pairable`). It must be within the container across the
    way it scrolls and end short of the far end, where the edge would
    cut it.
  - An item that would make the step less than a quarter of the length
    is not kept. Where no item is kept, the step is two thirds of the
    length, and the step says so.
  - The drag's time grows with its length: 800 ms for half the length,
    held between 200 ms and 1200 ms. It starts where the existing
    measured drags do, an eighth in from the edge, at the place across
    the container that crosses the fewest controls that respond to a
    touch.
- **When a drag does not work.** Where the measured drag moves nothing,
  the scroll action is sent from the screen as the drag left it, with
  no second drag. Where the action then moves the content, the list
  takes no drags, and the rest of that mapping steps it by the action.
  Where a drag is not sent, as when TalkBack's touch exploration is on,
  no measured drag is tried again in that mapping. This now holds for
  the fallback slow drag too, which before did not record that it was
  not sent. Each mapping tries the measured drag afresh.
- **Growth seen through a cut row.** Shorter steps often bring a feed's
  loading row only part way into view, and the rule that a last item
  "gave way to new items" had left cut items out. A cut item after the
  last whole one now gave way when, after the step, the last whole item
  is still in view, followed by a new item, and no item has all the cut
  item's words. The rest of a cut item coming into view leaves its
  words all there, with any the edge hid, so it is judged by its words,
  not its shape, and one with no words is never judged gone. The
  growth line says the edge cut the item. That the words are the cut
  item's is inference: Android gives only the parts in view.
- **Tests that changed with the steps.**
  - Lists now map in more segments: the 30-item list in 6, not 4.
  - A list whose labels come round stops sooner, at row 12, not 15,
    since the first step reaches fewer rows before it brings only words
    mapped already. The Tab and swipe passes then end where mapping
    stopped.
  - The tests of an app that numbers the rows on screen now use six
    labels. With five, a five-row step brings the same words to each
    row on screen, and nothing shows that the positions do not follow
    the items. The whole-page steps had the same blind spot, for steps
    of a whole number of label cycles.
  - The tests of segments placed only by Android's scroll distances now
    run with touch exploration on, so the action steps whole pages.
  - New tests: the reach rules, a list that takes no drags, a drag not
    sent at the start and partway, a second mapping, and a cut loading
    row with its guards. Mutants of the new rules were run against the
    tests, and two clauses that the quarter-length bound made redundant
    were removed.
- **Limits.**
  - A drag starts on whatever is under the finger, which may be a
    control, though the start avoids them where it can. Since slice 17
    a start on an item the last movement left in place, such as a map
    behind a panel, is moved onto content that moved.
  - The list must take drags for the steps to overlap; one that takes
    only the action is stepped a page at a time, as before.
  - A measured step can stop short of the end of the content, so the
    end is found, as before, by a step that moves nothing; growth at
    the end shows through the rules above.
  - Where an app numbers the rows on screen and its labels come round
    in a whole number of rows equal to the step, the positions look as
    if they follow the items. Checking the positions' shift against
    Android's scroll distance or the pictures would show it; that is
    not built.
  - Not yet tested on a phone.

### As built: slice 8, leaving out what is drawn over the list (2026-12-08)

Slice 8 changes how the stitch treats nodes drawn over a list's box, as
an app's bars over the top and bottom of a list are.

- **Why.** On run 213914, the fixture's feed was mapped in 6 segments,
  all placed by items, and the pictures were joined into one of 1080 by
  9645 pixels. Every overlap differed by 30% to 45%, more than the 5%
  for agreeing, though the placings by items were right to within
  about 2 pixels (observation from the report, measurement from the
  joined picture).
  The screen runs, top to bottom: Android's status bar, from 0 to 161;
  the app's "Feed" bar, from 161 to 270; the list's items in the clear,
  from 270 to 2147; the app's "Newest" bar, from 2147 to 2287; and
  Android's navigation bar, from 2287 to 2404 (measurement from the
  first screen's picture). The list's box runs from 161 to 2287, under
  both of the app's bars: the fixture draws them over a list that fills
  the window and is padded clear of them (checked in the fixture's
  source). So each segment's picture drew the "Newest" bar at its seam,
  hiding an item there, and the 249 pixels of the two bars were
  compared as content. The two bars account for the share of each
  overlap that differed (inference from the overlap arithmetic).
  Android's own bars lie outside the list's box, so they were already
  drawn once, at the start and end of the picture.
- **Which nodes are drawn over the list** (`AndroidScreenStitch.Overlays`).
  In each placed segment's tree, a node is taken as drawn over the
  container when it is:
  - in the container's window and shown to the user;
  - not in the container's content;
  - over part of the container's box.
  A node over all of the box is taken as one that holds the screen's
  parts, as a frame that holds a floating button does, since one that
  hid all of the box would hide the list; so are the container and the
  nodes that hold it. A segment's tree is the app's window only, so
  Android's own bars are never among these nodes. Android's tree orders
  a view's children by their place on the screen, not by the order they
  are drawn in, so a node over the box may be drawn under the list.
  Leaving it out costs only that its place is taken from another
  segment.
- **The picture** (`AndroidStitchedPicture.Join`).
  - In every segment, the first included, the places of the nodes drawn
    over the container are left out of both drawing and comparing, as a
    later segment's sticky nodes already were. What one segment's bar
    hid is drawn from a segment that showed it clear.
  - Segments are now drawn point by point, not line by line, so a line
    can be drawn partly from one segment and partly from another, as
    beside a floating button. A line counts as overlapping where any of
    its points fell where a segment had drawn already.
  - The first segment's nodes drawn over the container are then drawn
    once, from its picture, over the content: at their place when they
    lie nearer the container's start along the way it scrolls, moved on
    by the stitched length when nearer its end. So a top bar stays at
    the top and a bottom bar or floating button follows the content, as
    on a screen shown whole.
  - A line counts as grey, unseen, only where no point of it was drawn.
    Before, a line wholly under a sticky node counted as drawn though it
    stayed grey.
- **The tree.** The same nodes, from the first segment, take the new
  role `Overlay`, placed as the picture draws them. Before, a node over
  the box was fixed or changed, and one over its far end stayed where
  it was on the first screen, in the middle of the stitched content.
- **Report.** The stitched tree's line counts the nodes drawn over the
  container, with up to three of their words, and the picture's lines
  say that the segments' pictures were left out under them and that
  they are drawn once.
- **Limits.**
  - An app that draws its list under Android's own bars, edge to edge,
    has those bars over the list's box, but they are in windows of their
    own, so they are not left out and are drawn at each seam.
  - Nodes drawn over the list only in later segments, as a button that
    appears once the list has moved, are left out of those segments'
    pictures but not drawn, since the stitched screen is the first
    segment's.
  - A node over the list with no node of its own in the tree, as a
    shadow or a bar drawn by the list's parent, is not seen.
  - Points that every segment had under a node drawn over the list stay
    grey where the node is drawn elsewhere, as along a side index that
    runs the list's whole length.
  - Not yet tested on a phone.
- **Tests.** Unit tests join pictures with bars over the top and bottom
  of a list, down and sideways, with a floating button in a frame over
  the whole screen, and with a node in another window and one not shown
  over the list. In the simulated list mapped by drags, a button over
  the list's bottom edge is now drawn over it. Mutants of the rules
  were run against the tests; one clause, for the container and the
  nodes that hold it, was removed, since the rule for a node over all of
  the box already covers them.

### As built: slice 9, mapping past "loads more" and stitching what testing reached (2026-12-09)

Slice 9 changes when mapping stops on a list judged to load more, and
what the stitched screen is built from.

- **Why.** On run 095805, the fixture's feed was mapped in 2 segments
  and the stitch covered rows 0 to 12. Testing then showed row 13, by
  TalkBack swipes and Tab keys, and the list had loaded 24 items, rows 0
  to 23, of which rows 14 to 23 were never shown (observation from
  Android's scroll events in the recording). Two rules made the stitch
  smaller than what the run saw (checked in the code):
  - Mapping stopped at the first judgment that the list loads more,
    though the list still held items it had loaded and not shown.
  - The stitch was built only from mapping's segments, so what testing
    scrolled to was left out.
- **Rule 1: mapping goes on past the judgment** (`AndroidScreenMapping.cs`,
  `AndroidListWatch.Judge` and `Shown` in `AndroidEndlessLists.cs`).
  When the tree and the model agree that the list loads more, mapping
  notes what the list had loaded then and goes on stepping, without
  asking the model again, until every item it had loaded then has been
  in view. The measures, each kept only when Android also shows how far
  along it the list is in view:
  - the item count from Android's scroll events, checked against the
    last item position in view by those events;
  - the row count from Android's collection information, checked
    against the rows Android gave items in view, where those rows can
    be trusted;
  - the scroll range down or along, checked against the farthest scroll
    position the events gave.
  With none of these, the list growing again counts, as a list loads
  more when the end of what it holds comes near (inference, said as
  such). With none of these and no words in the items, nothing can show
  how much the list had loaded, so mapping stops at the judgment and
  says so. Mapping still ends on any of its other ends, as when a step
  brings nothing new, and the summary then says that the judgment came
  first.
- **Rule 2: the stitch holds every view testing reached**
  (`AndroidScreenStitch.Build`, `AndroidListView`,
  `InvestigationViewport.NoteListView`).
  - During testing, for each input that scrolled the mapped list, the
    last tree read after that input that passed every check that the
    phone was still on the screen is kept as a view, with its picture
    and the list's scroll events since the view before. The recorder's
    own returns to the start are setup and are not kept; views between
    two returns form one chain.
  - After each visit, the stitch is built again from mapping's segments
    and every view kept on the screen's visits so far. Each view is
    placed against the view before it in its chain, or, for the first,
    against the screen as testing began, which is itself placed against
    mapping's segments. A view is placed by the shift of the items
    matched in both, by the sum of the distances Android's scroll
    events gave where no item matched, or else against any view or
    segment placed already that shares items with it, latest first.
  - A placed view becomes a segment when it reaches further along the
    list than every segment before it. Views that reach no further, and
    views that cannot be placed, are counted.
- **Report.** The map's summary says after how many segments the list
  was judged to load more and what showed that everything it had loaded
  then had been in view, or why mapping stopped there. Each segment
  added from testing says which input's tree it is and what it was
  placed against; one line says how many views testing scrolled to and
  what became of them.
- **Limits.**
  - A view's picture is taken during testing, so it can show TalkBack's
    focus outline or a keyboard focus highlight, which the overlap check
    then counts as difference.
  - Views before the start of the stitch, as when testing scrolled the
    list back past where mapping began, are not added.
  - Android's last item position in view counts an item that is only
    partly in view or under a bar, so mapping can stop with the last
    item it had loaded only partly seen.
  - Where a measure Android gave stops being given, as when its scroll
    events stop, mapping goes on until another of its ends; on a feed
    that keeps loading, that can be only the tester's stop.
  - Not yet tested on a phone.
- **Tests.** Mapping tests cover a feed that gives item positions, one
  with no measure that grows again, and one with no measure and no
  words, which stops at the judgment. Unit tests stitch views placed by
  items, by Android's distance and against a segment, with views that
  reach no further and one that cannot be placed. An exploration test
  checks that the Tab pass's view past what mapping saw is stitched on.
  Mutants of the rules were run against the tests; one, stopping three
  items short of the count, behaves the same as the rule in the
  simulated feed, since one step moves more than three items, and was
  caught at ten items short.

### As built: slice 10, the last item seen whole and targets after an endless list (2026-12-09)

Slice 10 changes when mapping counts the last item a list had loaded as
seen, what is tested after a list judged to keep loading, and some
report wording.

- **Why.** On run 112844, the fixture's feed was judged to load more
  with 34 items loaded, and mapping stopped once Android's last item
  position in view reached the 34th (checked in the code). In the
  recording, the tree at that segment shows the 34th item at the list's
  bottom edge, with 298 of its 521 px inside the list and part of that
  under the app's Newest bar (observation from the tree). Both TalkBack
  swipes and Tab keys later ended on that item (observation from the
  events and the tree), so the pass ended on an item mapping had seen
  only cut. The report also said little about which inputs tested past
  the first screen, the target after the list was left as not reached
  by swipes or keys with no reason given, and some lines used plural
  wording for one item.
- **Rule 1: the last item counts as seen only when shown whole and
  clear** (`AndroidListWatch.Cleared` and `Shown` in
  `AndroidEndlessLists.cs`, `AndroidScreenStitch.DrawnOver`).
  - Each step's item positions come from the last scroll event of the
    step. Where the tree holds as many items as the event's range, each
    item gets its own position; otherwise only the first and last are
    known.
  - An item counts as clear when the container's edge does not cut it
    and no node outside the container is drawn over it, by the same
    test that leaves those nodes out of the stitched picture.
  - The last item loaded at the judgment counts as seen when its
    position, or row, was clear in some step, or when a later step's
    first item in view is past it, so it has passed through the view.
    The scroll range and growth rules are unchanged.
- **Rule 2: targets after the list** (`AndroidAfterListChecks.cs`,
  `InvestigationViewport.SwipesEndedInList`, `TabEndedInList` and
  `OutsideList`).
  - When the right swipes ended in a list judged to keep loading, each
    target outside the list that the swipes did not reach is checked
    after the pass, as a target on a slide is: Explore by Touch on it, a
    swipe left and a swipe right back. The swipe right that reaches it
    credits it. A target not shown is not tested by swipe, with the
    reason.
  - When the Tab keys ended in such a list, each target outside the
    list that Android reports can take input focus and that the keys
    did not reach is not tested by Tab, with the reason: Tab keys move
    input focus only forwards, and no input the recorder sends puts
    input focus on a control without pressing it.
  - A target counts as outside the list when none of its node's parents
    on the starting screen is the list's container.
- **Report wording.**
  - The map note says that Explore by Touch and direct touch tested
    only the first screen, while TalkBack swipes and Tab keys tested as
    far as they scrolled the list.
  - Items past the judgment that mapping never saw are "not mapped",
    with a note that a TalkBack swipe or Tab pass that scrolls the list
    ends at the first of them it reaches and no others are tested.
  - Stitch lines say "it" or "them" by count.
- **Limits.**
  - An item under an app's bar counts as not seen, even where the bar
    is see-through or the item's words are clear of it.
  - Tab keys alone do not reach content after a list that keeps
    loading (inference from the map and the tree). Slice 11 checks it by
    Shift+Tab, which goes round the Tab order from its start to its end
    where Android's own focus search moves input focus. Slice 14 stops
    taking that for granted, as a list can keep the keys to itself.
  - The swipe check after the pass starts from Explore by Touch, so it
    shows that a swipe right reaches the target from the stop before
    it, not that right swipes from the start of the screen do.
  - Item positions assume the step's last scroll event matches the tree
    read after it.
  - Where Android gives no item positions, the existing fallback that
    matches a focus stop to a target at the same place can credit a
    target in a scrolled list with a stop on another item that took its
    place (checked in a test fixture); not changed in this slice
    (fixed in slice 12).
  - Not yet tested on a phone.
- **Tests.** A theory covers the last item cut, under a node drawn over
  the list, or both, by positions and by rows, seen clear or passed. A
  unit test checks that an item under such a node is covered. One
  exploration test checks the swipe check on a target after the list,
  with a target in the list that the swipes missed and that is not
  checked; another checks a focusable target after the list is not
  tested by Tab, and a non-focusable one is not given that reason.
  Mutants of each rule and of the wording were run and caught.

### As built: slice 11, Shift+Tab after an endless list, late placing and report format (2026-12-09)

Slice 11 checks targets after a list that keeps loading by Shift+Tab,
places views testing scrolled to against views read after them, makes
the report's wording consistent and gives the exploration report's
Word document a table of contents and numbered headings.

- **Why.** On run 124852, the Tab pass ended in the feed, and the
  Compare button after it was reported as not tested by Tab, because
  Tab keys move input focus only forwards. Android's focus order goes
  round: Shift+Tab from its first stop goes to its last (FocusFinder's
  previous focusable), so a keyboard user can reach that button. Two
  views the swipe pass scrolled to were not placed: the last scrolling
  right swipe moved the list a whole page, so the only row seen in both
  views was whole in one and cut by the list's top edge in the other,
  and no item matched (observation from the trees). Later Tab views
  showed rows of that view whole, but placing only looked at views read
  before it. The pass summaries said the pass had ended in the list
  twice, and a target with no line of its own read "Not verified by
  Tab" while the results table said "Not tested".
- **Rule 1: Shift+Tab after the Tab pass** (`TabAfterListAsync` in
  `AndroidAfterListChecks.cs`, `ShiftTabAsync` and
  `ShiftTabUnsupportedAsync` in `AndroidInvestigationModes.cs`).
  - When the Tab keys ended in a list judged to keep loading, or whose
    content repeats, each target outside the list that Android reports
    can take input focus and that the keys did not reach is checked by
    Shift+Tab keys, sent after the list is put back at its start, with
    `input keycombination KEYCODE_SHIFT_LEFT KEYCODE_TAB`.
  - Android before Android 13 (API level 33) sends a key combination
    with no Shift state on the Tab key (checked in Android's
    `InputShellCommand` source for Android 12 and 13), so on such a phone
    no Shift+Tab key is sent and the target is not tested by Tab, with
    the reason.
  - Where Android puts input focus as the keys begin is not assumed.
    Each key's stop is verified as a Tab key's is, and each stop credits
    the targets it matches.
  - The keys end, with the sweep complete, when they come back to a stop
    the Tab pass reached or into the list after going round. They end,
    with the sweep not complete, when they move input focus forwards, to
    the stop after the one before in the Tab pass's order, as Tab does;
    reach an item of the list the Tab pass did not; come back to a stop
    they reached already before going round; or two keys in a row give
    no stop. They also end when every target checked is reached.
  - A target the keys did not reach in a complete sweep is not reached
    (inference from the keys' stops); otherwise it is not tested by Tab,
    with the reason.
- **Rule 2: placing views late** (`PlaceTested` in
  `AndroidScreenStitch.cs`).
  - A view testing scrolled to that the in-order pass could not place
    is tried again once the rest are placed: against the view before it,
    if that is placed now, or else against any view placed, including
    views read after it. This repeats until a round places none.
  - A view placed late becomes a segment, numbered after the others,
    when it reaches further along the list than every segment; otherwise
    it is counted as within them.
- **Report wording.**
  - The swipe and Tab summaries say once that the pass ended in the
    list; the endless-list sentence says "for as long as the list goes
    on" for both passes, and the check after the pass is one sentence
    that starts with the targets it covers.
  - A target a pass gave no line of its own reads with the results
    table's word: "Not tested: reason.", "Not reached: the Tab pass
    ended without reaching it." or "Not tested in this run."
  - A view that could not be placed matched no other view mapping or
    testing placed.
- **Word document.** The exploration report's Word document has
  "Contents", over Word's Heading 1 to 3, and headings numbered by
  Word's heading styles, as the client report has. The list's items,
  the mapping steps, the stitching and the stitched screen are headings
  under "Screen map", and each vision target's heading is "Vision target
  N: label". The screen investigation report keeps no contents or
  heading numbers, so its summary starts on page 1.
- **Limits.**
  - The Shift+Tab check sends keys after the pass, from where Android
    puts input focus once the list is back at its start, not the keys a
    keyboard user sends from the start of the screen.
  - A late view is placed only by items whole in both views; a row
    whole in one view and cut in the other does not place it (lifted
    in slice 12).
  - The table of contents lists every vision target of a screen, so it
    is long for a screen with many targets.
  - Not yet tested on a phone.
- **Tests.** A theory covers the Shift+Tab check reaching the target,
  going round without it, a phone before Android 13, Shift taken no
  notice of, keys moving through the list, and a target that cannot
  take input focus. The modes test checks the key command and the API
  level rule. A stitching test places a view that shares items only
  with views read after it, and the view after it. Mutants of each rule
  were run and caught.

### As built: slice 12, cut items, scrolled places and touch wording (2026-12-09)

Slice 12 measures a scroll by the edge of an item that the list did
not cut, stops tying a stop to a target by its place once the content
round it has scrolled, and leads a target's touch line with the
results table's word.

- **Why.** Slice 11 left three limits. An item whole in one tree and
  cut by the list's edge in the other was never paired, so a step of
  nearly a whole page, which leaves only such an item in both, could
  not be measured or placed. Without Android's item positions, a stop
  whose words were in no node of the starting tree was tied to the
  starting node at the same place, so after the list scrolled by whole
  items another item could be credited to a target it had come to the
  place of. A target not tapped read "Not tapped: reason." while the
  results table said "Skipped".
- **Rule 1: the edge the list did not cut**
  (`AndroidScrollMovement.Compare` in `AndroidScrollContainers.cs`).
  - Android gives an item's bounds cut to what is on screen, so an
    item that meets an end of its container may be cut there.
  - Along each way, an item the same size in both trees is measured by
    its start, as before, unless it meets one end before and only the
    opposite end after, where it may be two cut parts of one item.
  - An item of different sizes is measured by the edge that met no end
    of the container in either tree: an item whole in one tree and cut
    by the top in the other is measured by its bottom. Where both edges
    met an end, or neither did, as an item whose size changed, it is
    not paired.
  - The same pairs serve mapping's steps, placing segments and placing
    views testing scrolled to.
- **Rule 2: no place once the content has scrolled** (`ScrolledAround`,
  `FocusTargets` and `FocusRow` in `AndroidScreenInvestigation.cs`).
  - A stop inside a scrolling container is matched to a starting node by
    its bounds, or by its place alone, only when the content round it is
    shown not to have moved: the container is where it was, and every
    other node shown in it, apart from the stop's own node, the nodes
    that hold it and the nodes inside it, has a node with the same
    identity and place in the starting tree. A node the quiet watch saw
    changing by itself is known by its place alone.
  - Otherwise, the stop is matched only by its identity apart from
    position, when one starting node has it, as for moving content, and
    no target is credited when none does.
  - Where Android's item positions say which item a stop is in, they
    decide, as before.
- **Rule 3: touch wording.** A target not tapped is led by the results
  table's word: "Skipped: reason.", as in "Skipped: overlaps proposal 1
  without a clearly separate touch target.", or "Not tested in this
  run.".
- **Limits.**
  - Content that changes by itself inside a scrolling container, and
    that the quiet watch did not see change, now makes the place
    unusable, so a stop whose words changed there is not credited.
  - An item cut by an edge that is not the container's, as by a
    parent's padding, is still not paired when its size differs.
  - Not yet tested on a phone.
- **Tests.** A theory covers an item whole before and cut after, cut
  before and whole after, cut by the same end in both, cut by opposite
  ends, and grown. Mapping and stitching tests now count the cut items
  paired. A Tab test has the keys skip a target in a list with no item
  positions while later items scroll to its place, and checks that the
  target is not reached. The Shift+Tab theory checks that the list is
  back at its start before the first key. The investigation test checks
  the touch line's word. Mutants of each rule were run and caught.

### As built: slice 13, the Tab order going round, and Explore by Touch wording (2026-12-09)

Slice 13 ends the Tab pass when the keys come round the Tab order on a
list that scrolls, and leads a target's Explore by Touch line with the
results table's word.

- **Why.** On a list that scrolls, the key after the last stop goes
  round the Tab order to the first, and the list scrolls back to show
  it, taking the last stop off the screen. The rule that lets the keys
  go on when a slide takes the focused item away read this as Android
  putting input focus back on an earlier item, so the keys went round
  twice more: 88 keys for 29 items in a unit test (**checked**). A
  target Explore by Touch did not sample read "Not sampled: reason."
  while the results table said "Skipped".
- **Rule 1: the order going round** (`AndroidScreenInvestigation.cs`,
  the Tab pass, `InvestigationViewport.LastScroll`, `Earlier`).
  - A Tab key that reaches a stop already reached, while the stop the
    key before reached is no longer shown, ends the pass as a revisit
    when all of these hold: the mapped list scrolled during this key,
    by Android's scroll event; the stop now reached was not shown in
    the tree read just before the key; and it lies wholly above, or on
    the left of, the place the stop the key before reached had.
  - Then the key itself scrolled the list back to an earlier stop, as
    Tab does from the end of its order to its start. When a slide takes
    the focused item away, the next key goes to an item already shown,
    with no scroll, so that case still goes on from there, as before.
  - A key that scrolls on to a later item with an earlier item's words
    brings it in after the stop before, so it is not taken as the order
    going round.
  - The note says what was seen: the scroll event, the two trees, and
    that ending there is an inference.
- **Rule 2: Explore by Touch wording.** A target not sampled reads
  "Skipped: reason.", and one with no line of its own reads with the
  table's word, as "Not tested in this run.".
- **Limits.**
  - A list laid out right to left, whose earlier items are on the
    right, does not meet the place rule, so it still goes round up to
    twice more, as before.
  - The swipe pass has its own recovery rule, which puts TalkBack's
    focus back when moving content carries it off the screen and the
    swipe finds nothing to move to. TalkBack swipes do not go round, so
    it does not meet this case (**inference** from the code).
  - Not yet tested on a phone.
- **Tests.** The two Tab tests on lists that scroll now check that the
  keys go round once: 31 keys for 30 items and 30 keys for 29 items. A
  new test has the list move on during a key, taking the stop before
  off the screen, while focus goes back to an item shown all along, and
  checks that the keys go on. A list whose labels repeat, with item
  positions that do not follow the items, checks that a key scrolling
  on to an item with earlier words does not end the pass. A list whose
  content jumps back to its start with no scroll event from the key
  checks that the keys go on. A theory checks which boxes come before
  others, above or on the left. The investigation tests check the
  Explore by Touch lines' words.

### As built: slice 14, Shift+Tab stops, held focus, segment count and the focus highlight (2026-12-09)

Slice 14 fixes five issues found in the report of run 154954 on the
feed, where the Shift+Tab check after the Tab pass marked "Newest" as
not tested.

- **What the run showed.**
  - Android's focus search goes round within a window: Shift+Tab from
    the first focusable gives the last (`FocusFinder`, previous
    focusable), and `ViewRootImpl` maps Tab to forward and Shift+Tab to
    backward (**checked** from Android's source).
  - A `ListView` handles Tab and Shift+Tab itself, as moving down or up
    through its items; only when it cannot move does the window's
    focus search take over (**checked** from Android's source).
  - The 7 Shift+Tab keys went to the last item in view, then up the
    list item by item to its first. The last two keys each moved input
    focus to the list, which handed it straight back to its first item
    (**observed** from Android's events and trees). The keys never went
    round, and never reached "Newest".
  - With the Tab keys going on through the endless list, and Shift+Tab
    held at its first item, "Newest" may not be reachable by keyboard
    from the list (**inference** from the keys' stops).
- **Issue 1: going round stated as fact** (`AndroidAfterListChecks.cs`).
  The report said that the keys "go back through the Tab order and
  round from its start to its end". Now the keys are sent "to go back
  through the Tab order". The summary says that going round happens
  where Android's own focus search moves input focus, that a view can
  handle the key itself, as a list does, and so going round is judged
  from the keys' stops. A target found to be in neither part of the
  order says that the keys went round as an inference.
- **Issue 2: held focus is not reached, not "not tested".** When two
  keys in a row each leave input focus on the node it was on before
  them, by the trees read before and after each key, the keys are held
  there and cannot go back past it. A target they did not reach is then
  not reached, with a note that neither Tab nor Shift+Tab from the list
  reached it, so it may not be reachable by keyboard (inference). This
  holds whatever focus events come between, such as a list taking focus
  and handing it back. It holds only once a key has given a stop: keys
  that never gave one may not have been acted on, so the target is
  still not tested by Tab, with that reason.
- **Issue 3: each key's stop.** The summary lists what each Shift+Tab
  key did: the stop it moved input focus to or selected, with its event
  and tree; that it left input focus where it was, with Android's
  input-focus events between; or that it gave no stop.
- **Issue 4: the focus highlight at a join** (`AndroidStitchedPicture.cs`,
  `AndroidScreenStitch.Highlight`).
  - Segment 23, a view testing scrolled to after TalkBack swipe 224,
    differed by 8% where it overlapped segment 22. Measured from the
    two recording frames: TalkBack's green outline made about 77% of
    the differing points, a button's drop shadow, which Android draws
    by the view's place on the screen, about 17%, and the list's scroll
    bar in segment 22's frame about 6%. The placing was right; without
    the outline 2.1% differ (**observed**, measurement from the frames).
  - Android draws the screen reader's focus highlight inside the box of
    the node with accessibility focus (View's accessibility focus
    drawable, set to the view's bounds), at a colour and thickness the
    user can choose. So that node's box, cut to the container, is left
    out of the comparison and drawn from its segment only where no other
    segment's picture showed it, after all the others have drawn. The
    stitch line names the node, and says whether the box was drawn from
    other segments or from this one, where it may show the highlight.
- **Issue 5: the summary's segment count.** "Mapped by scrolling in 22
  segments" now goes on to say that testing scrolled the list further,
  adding 1 segment, so the stitched screen has 23 placed segments
  (`AndroidScreenMap.SegmentCount`).
- **Limits.**
  - The scroll bar and position-dependent shadows are still compared;
    in this run they stayed under 5%.
  - A box drawn from its own segment can show the highlight in the
    stitched picture; the stitch line says so.
  - Held focus is judged from the trees, so a tree read before Android
    moved focus could look held; two keys in a row are needed.
  - Not yet tested on a phone.
- **Tests.** The Shift+Tab theory checks the new wording and each key's
  stop, and adds a list that holds focus at its first item and keys
  that never give a stop. A stitch theory paints a highlight ring in a
  focused item's box, inside and outside the overlap, and checks the
  comparison, where the box is drawn from and the stitch line. The feed
  test checks the summary's segment count with and without testing's
  segments.

### As built: slice 15, a swipe the app undid, stop names and summary wording (2026-12-09)

Slice 15 fixes eight issues found in the report of run 165735 on the
feed, where the swipe pass ended one row before the end of the mapped
list, so "Newest", after the list, was never checked.

- **What the run showed.**
  - Swipe 267 (right) moved TalkBack's focus from the row of Story 143
    to its "Read story" button. The app then loaded 10 more items, with
    two content-change events, and Android's next focus event put the
    focus back on the row. The tree read after the swipe showed the
    row focused, as before the swipe (**observed** from the events and
    the tree).
  - The swipe check needs exactly one focus event to verify a stop, so
    with two it found none. With no stop, the final right sweep ended,
    one row before the mapped list's last row, so the swipes never
    reached past the mapped part, and the check after the pass for a
    target after the list never ran (**checked** from the code).
  - The list moved the focus back as it laid out its items again after
    its data changed (**inference**).
- **Issues 1, 2 and 4: a swipe whose move the app undid**
  (`AndroidSwipeInvestigation.Undone`). When a swipe gives no verified
  stop, and its timed TalkBack focus events in the app's window are
  two, the first going to a node shown in the tree read after them,
  another stop than the one focused before the swipe, then a content
  change or scroll in the window, then the second putting the focus
  back on the stop focused before the swipe, where the tree read finds
  it, the swipe reached the first stop.
  - When that stop is new, it is counted, with its target lines saying
    the focus was then put back, and the swipes go on from where the
    focus was put back, passing again the stops after it, as after a
    touch puts the focus back. The summary says what happened, with the
    events and the tree.
  - When that stop was reached already, the swipe brought no new stop,
    so the swipes in that direction end there, as after any swipe with
    no new stop. This is the guard against the same undone move coming
    round again.
  - Content-change events of every kind are now kept for this
    (`AndroidTalkBackSignals.ContentChangesAfter`); before, only text
    and description changes were kept. When some may have been missed,
    the swipe is not counted.
  - With no content change between the two focus events, nothing shows
    the app laid its content out again, so the swipe is not counted.
- **Issue 5: the starting focus is named.** The summary's last sentence
  names the starting TalkBack focus, and when no swipe returned to it,
  says so.
- **Issues 6 and 7: stop names** (`AndroidTalkBackExploration.StopLabel`).
  A node with no words of its own is named by the words of the nodes
  inside it, as a screen reader speaks them, for example
  `Unlabelled LinearLayout holding "Story 143: ..." and "Read story"`.
  A node whose label another node in its window shares is named with
  the item it is in, the nearest node Android gives an item position,
  by the item's words and that position. Used for the Shift+Tab steps,
  the focus highlight at a join, the past-mapped lines of the swipe and
  Tab passes, the undone swipe and the starting focus.
- **Issue 8: summary wording** (`AndroidAfterListChecks.cs`). "The one
  target outside the list that Android reports can take input focus,
  and that the keys did not reach, was checked after the pass by ..."
  and "The one target outside the list that the swipes did not reach
  was checked after the pass by Explore by Touch, a swipe left and a
  swipe right back, and was reached by that swipe right". For several
  targets, the counts agree with "was" or "were".
- **Limits.**
  - Exactly two focus events are needed; with more, which stop the
    swipe reached is left open, and the swipe is not counted.
  - Not yet tested on a phone.
- **Tests.** A feed theory has a swipe whose move the app undid after a
  content change: it is counted and the swipes reach past the mapped
  part, so the target after the list is checked and reached; when the
  undone move comes again on a stop already reached, the right swipes
  end there; with no content change, the swipe is not counted. A unit
  test checks the stop names. Mutations removing the content-change
  requirement, the passing reset and the new-stop guard each fail a
  test; without the guard the repeated case never ends.

### As built: slice 16, how the swipes ended, and focus event names (2026-12-09)

Slice 16 fixes three issues found in the report of run 182457 on the
feed. In that run slice 15 worked: swipe 323's undone move was counted,
the right swipes ended past the mapped part at swipe 328, and "Newest"
was checked after the pass and reached by its swipe right (**observed**
from the report).

- **Issue 1: a contradiction, added in slice 15.** The swipe summary
  said "right swipes did not return to it, so no swipe reached it",
  and the next sentence said the check after the pass reached the
  starting focus by a swipe right (**observed**). The words "so no
  swipe reached it" are gone: a target's own lines give its outcome.
- **Issue 2: the wrong reason for the end, older than slice 15**
  (`AndroidSwipeInvestigation.cs`). Reaching past the mapped part ends
  the right sweep by treating the swipe as bringing no stop, so the
  returning right sweep's end read "right swipes did not return to it.
  This is not proof of a traversal boundary", as in run 154954 too
  (**checked** from the code). Now, when the right swipes ended past
  the mapped part, the summary says that they "ended in the list, as
  said, before they could come back to it".
- **Issue 3: focus event names** (`AndroidTalkBackExploration.EventLabel`).
  The input-focus events between Shift+Tab keys were named by their
  source alone, as "Read story (Button)". Now an event's source is
  named as the node of the tree read after it that is the source, by
  its key, or failing that by its key but for its place, with the stop
  names of slice 15; when no single node is, by its own label. A node
  Android reports as a list or grid is not named by its items' words,
  as a screen reader names it by its kind and size.
- **Limits.** Not yet tested on a phone.
- **Tests.** A feed test starts the swipes on the target after the list,
  as in the run, so the left swipes go first and the returning right
  swipes end past the mapped part, and checks the summary and that the
  check after the pass reaches the target. Unit tests check focus event
  names and that a list is not named by its items. Mutations removing
  the end-in-list flag, the list rule and the stop name of an event's
  node each fail a test.

### As built: slice 17, a panel over a map: first step, drag starts and naming what moved (2026-12-09)

Slice 17 fixes five of six issues found in run 195745 on a real transit
app, whose main container is a scroll view filling the window and
holding a map and a panel over it. All five are older than slices 15
and 16 (**checked** from the code). Android sent no scroll event in the
whole recording, and mapping ended at step 1 as a change of layout
(**observed** from the recording). The sixth issue, a screen whose
panel was left in another place taken as a screen not found before, is
fixed in slice 18.

- **Issue 1: the first step was not judged for a change of layout**
  (`AndroidScreenMapping.LayoutChange`). No event had come before
  mapping began, and a step with no event before it was not judged,
  since events missed during it could not be told from their indices
  (**observed**; a limit stated since stage 3's layout rule). The phone
  app numbers each connection's events from 1 (**checked** from the
  phone app's code), so a first event numbered 1 says none were missed
  before it. The event signals now record whether the first thing
  observed was a gap or an event numbered other than 1
  (`AndroidTalkBackSignals.StartComplete`), and a step with no event
  before it is judged from the first event on when none were missed
  before or after it.
- **Issue 2: drags down started on the map** (`DragLine`,
  `StartOnContent`). A measured drag down starts an eighth of the
  container's length in from its top, which was on the map whenever
  the panel's top was lower, and eight drags moved nothing
  (**observed**). A finger moves only what is under it. Mapping now
  keeps, from the last step that moved the content, the container's
  items that moved with it and those it left where they were, as the
  map. A drag whose start is on an item left where it was, and not on
  one that moved, starts instead at the nearest place on an item that
  moved, along the same line, and its end goes with it, held inside the
  container. The record is kept while later steps move nothing and
  dropped when a step moved the content without showing which items
  moved; with no record, drags start as before. A list filling its
  container, as a feed, has no item left in place under the start, so
  its drags are unchanged.
- **Issue 3: a drag that moved nothing was repeated longer from the
  same place** (`ApproachAsync`). The return to the screen as first
  seen sent drags of 545, 1090, 1635 and 1803 pixels from the same
  place on the map (**observed**). A drag that moved nothing is now not
  followed by another from the same place the same way: the approach
  ends there, a no-progress guard, and the return goes on with steps.
- **Issue 4: the stop named only a picture change**
  (`AndroidScreenInvestigation`). After TalkBack swipe 6 no focus event
  came and the container's content moved by itself (**observed**);
  TalkBack had moved it to bring the hidden tabs into view
  (**inference**). A stop for a picture change now adds, when the tree
  shows it, which scroll container's content moved since the tree read
  when the investigation began: the container by its class and view id,
  up to three words of the items that moved, how far and which way, and
  where the first of them had its leading edge and has it now, as an
  observation from the trees.
- **Issue 6: the request to the tester did not say what moved**
  (`AndroidAppExploration.AskForHomeAsync`). The request said the app
  was on a screen not found before and asked for Screen 1. On a screen
  not found before in home's window, it now says, compared with home
  as first seen, which container's content moved and where, in the
  same words as issue 4, and asks the tester to move that content back
  or go to home.
- **Limits.** The drag start rule needs a step that moved the content
  first, so the record of what moved exists; the first drag of a
  mapping starts as before. An item that moved with the content can
  lie under one left in place, as a button over a panel; the start is
  moved only off items left in place and onto ones that moved, so
  which is drawn on top is not judged. The words name only scroll
  containers that Android reports. Not yet tested on a phone.
- **Tests.** A panel fake gains a container filling the window that
  holds the map, which a drag on moves nothing, and drags that move
  nothing anywhere. Tests check that a first step with no event before
  it is judged when the first event is number 1 and not when events
  were missed before it, the start record, that drags begin on the
  panel and the return reaches the screen as first seen, that a drag
  that moved nothing is not repeated from the same place, the stop
  line naming the moved content, and the request to the tester.
  Mutations of each rule fail a test.

### As built: slice 18, a screen with its panel left elsewhere (2026-12-09)

Slice 18 fixes the sixth issue found in run 195745. The issue is older
than slices 15 to 17 (**checked** from the code): placing the phone
after testing has only ever matched a known screen by its shape, and
scrolled back only a list showing items not seen before.

- **Issue 5: a screen whose panel was left in another place was taken
  as a screen not found before** (`AndroidAppExploration.PlaceAsync`).
  Testing input left the panel in another position, and the panel's
  positions change the tree's shape: closed, a frame and a list drop
  out of the tree; fully open, two floating buttons do (**observed**
  from the recording). The screen was not found, and the tester was
  asked to return to Screen 1 (**observed**). Mapping now notes, for a
  screen whose mapping found a change of layout, the container whose
  steps changed it and the axis (`AndroidScreenMap.LayoutTarget`,
  `AndroidScreenNode.LayoutMoves`). When the phone is on a screen not
  found before, in the app, in that screen's window, with that screen's
  shape when the container and its moving areas are left out, and with
  items of the container as first seen now in other places
  (`AndroidNavigationGraph.MovedLike`), the recorder says so and moves
  the content back as mapping does after a change of layout
  (`AndroidScreenMapping.RestoreLayoutAsync`): measured drags by the
  distance left first, then steps the way back, then the other way,
  each judged against the screen as first seen. The phone is then
  placed again. A known screen found there is where exploration goes
  on, without the tester; otherwise the tester is asked as in slice 17.
  The inputs are marked as setup, not test evidence.
- **Limits.** Only screens whose mapping saw a change of layout are
  moved back; a panel that mapping never moved is not known to move.
  The shape check leaves the whole container out, so a container that
  fills the window, as in run 195745, leaves little outside it to
  compare; the match is only a reason to move the content back, and
  whether the app is on the known screen is decided by the normal match
  afterwards. The move back is tried once for each placement, a
  no-progress guard: when it fails, the tester is asked. Not yet tested
  on a phone.
- **Tests.** The panel fake gains a lock, which refuses scroll actions
  and makes drags move nothing, a heading that can change and a button
  that can appear over the map. Tests check that a panel left closed by
  testing is moved back and the screen found again without the tester,
  that with drags moving nothing the first step is the way back, that a
  screen whose panel items are not those first seen, or which changed
  outside the panel, is not moved back and the tester is asked, and
  that a locked panel is moved back once and the tester then asked with
  slice 17's words. That last test was a slice 17 test, changed on
  purpose: with slice 18 an unlocked panel is moved back before the
  tester is asked. Mutations of each rule fail a test: no screen
  matched, the way back reversed, the shape check removed, the moved
  items check removed and the once-per-placement guard removed.

### As built: slice 19, a drag back down from a part-open panel (2026-12-10)

Slice 19 fixes issues 1 to 3 found in run 212354 on the real transit
app, with slices 17 and 18 in place. The issues are older than slices
15 to 18 (**checked** from the code): slice 17's rule for where a drag
starts did not cover this case.

- **Issue 1: drags down from a part-open panel moved nothing.** The
  move back after testing, and mapping's own return, each ended after
  13 inputs. Every drag down with the panel part open moved nothing,
  three times; drags up, and a drag down from fully open, moved it
  (**observed** from the trees and the screen video).
- **Issue 2: those drags started on the map.** The container is a
  scroll view filling the window, so a measured drag down starts an
  eighth of its length from the top, at y 300. With the panel part
  open, the map above it runs from the top to y 539 or more, across
  the whole width, so y 300 is on the map whatever the line across
  (**checked** from the trees). Which line was used is not recorded
  (inference: the one at a sixth of the width).
- **Issue 3: the map was taken as content that moved**
  (`AndroidScrollMovement.Parts`). The map's top is at the container's
  top edge. When the panel rose 286 pixels the map shrank from 825 to
  539 pixels tall. Items are paired as an edge can cut them off, so its
  move was measured from its bottom edge: 286 pixels up, the content's
  shift. Slice 17 keeps a start that is on an item that moved, so the
  drag stayed on the map (**checked** from the code and the trees).
  Now, for where a drag starts, an item counts as moved with the
  content only when every edge moved by the shift. One left where it
  was, or whose edges moved by different amounts, as a view that
  changed size, counts as not moved, and a start on it is moved along
  the line to the nearest item that moved whole
  (`AndroidInteractionExploration.StartOnContent`). A view at the edge
  that changed size cannot be told by its bounds from an item the edge
  cuts off, so an item cut off by the edge counts as not moved too; a
  start on one moves to a whole item along the line, still on the
  content. When no item that moved whole crosses the line, the start
  is unchanged, as before.
- **Limits.** Only where a drag starts changes. Pairing items and
  naming what moved are unchanged: the line naming the moved content
  can still name a view that changed size. Not yet tested on a phone.
- **Tests.** The panel fake gains a map that ends where the panel
  begins, so it grows and shrinks as the panel moves. A mapping test
  checks the return drags the panel up from closed starting on the
  panel, not on the map that grew. A unit test checks that a map at the
  container's edge that shrank, and an item the bottom edge cuts off,
  are not taken as moved, that whole items are, and that a drag down
  from the map starts on the panel's heading. Mutations removing the
  whole-item check, leaving changed items out of those not moved,
  ignoring the bottom edge, and keeping every start each fail a test.

### As built: slice 20, a correction for each way and drag points (2026-12-10)

Slice 20 fixes the cause found in run 221050 on the real transit app,
with slice 19 in place. Slice 19 worked: drags down now moved the panel
(**observed** from the trees). The issue is old, from before slices 15
to 19, and was exposed by slice 19 once drags both ways moved the panel
(**checked** from the code).

- **Issue 1: one correction for both ways.** A measured drag adds to
  the next drag the difference between how far the last drag was sent
  and how far the content went (`ApproachAsync`). There was one
  difference for both ways. The panel carried on about 200 pixels after
  some drags (**observed** from tree timing), so a difference learnt
  from a drag up was used on the next drag down, and the other way
  round: a drag down went 664 pixels, and a drag up sent to cover 680
  went 479, 201 short. The return then came no closer than the closest
  yet twice and ended, after 21 inputs for mapping's return and 13 for
  the move back (**checked** from the trees and markers). Testing then
  started with the panel closed.
- **Fix.** The difference is now learnt for each way apart. Until a way
  has its own difference, from a drag that moved the content or one
  that moved nothing, the other way's is used, as before.
- **Issue 2: where drags began was not recorded,** so whether a drag
  that carried on started on the panel's header could only be
  inferred. Each drag step now records where it began and ended in
  screen pixels (`AndroidMapStep.DragFrom` and `DragTo`), and each
  step line says "from (x, y) to (x, y) in screen pixels". The steps
  of setups not in the report are now listed, with the points, on the
  lines that say how they ended: the move back after testing ("the
  move back ended after"), the scroll back to the start before a
  screen is tested again ("the scroll back to the start ended", a new
  line) and after testing ("the scroll back ended"), and the return of a mapped list during
  testing, in the sentence or stop that says it did not get back.
- **Limits.** When any drag carries content on further than is left to
  go, no drag can land it, and the return still ends at the
  no-progress guard; this is unchanged. A drag stays capped at three
  quarters of the part of the container in view. Not yet tested on a
  phone.
- **Tests.** The panel fake gains carrying on by a set amount for each
  way. A test checks a panel that carries on 60 pixels up and 40 down
  is moved back to half open in 5 drags; with one difference for both
  ways it is not. The test of drags that go past the start one way and
  then the other now has its overshoot vary within each way, as an
  overshoot that alternated with the drags lined up with their way and
  so was learnt. Step lines, the move back and the stop of a mapped
  list's return are checked for the drag points. Mutations sharing the
  difference, leaving the points out, and leaving the steps off the
  end lines each fail a test. No test reaches the case of a way whose
  first drag moved nothing after the other way had its own difference.

### As built: slice 21, stopping as close as the drags land (2026-12-10)

Slice 21 fixes two causes found in run 103607 on the real transit app,
with slice 20 in place. Slice 20 worked: each way learnt its own
difference (**observed** from the step lines). Both issues below are
old, from before slice 20 (**checked** from the code).

- **Issue 1: the return went away and back whenever it was closer
  than the shortest drag.** When the items were closer to where they
  were first seen than the shortest drag, the return dragged further
  from the start first and then back. On the panel, a drag down of 300
  pixels moved it about 480, so each trip away undid the progress: the
  move back took 19 inputs and mapping's return 29, and neither brought
  the panel back (**checked** from the step lines in the recording and
  report).
- **Fix.** For the move back after testing and mapping's return from a
  change of layout, the recorder keeps, for each way, the closest a
  drag that way has left the items, counting only drags sent the whole
  corrected distance (not drags held to the shortest or longest drag,
  or shortened to fit). When a trip away would be needed and the items
  are no further off than the closest a drag the way back has landed
  them, the return stops there: a trip away and back would land them
  no closer. The marker and the map's summary say how many pixels off
  the items were (`AndroidScreenMap.RestoredOff`). This stop is checked
  before the guard that ends the drags after two in a row no closer
  than the closest yet, as items as close as the drags land them are
  back, not short of progress.
- **Issue 2: what drags taught was lost at each scroll action.** When
  the drags did not bring the content back, the return took a scroll
  action and started its drags again with nothing learnt, so the first
  drag each way after it was uncorrected again. In run 103607 the
  first drag after each scroll action landed from 20 pixels short to
  190 past (**observed** from the step lines).
- **Fix.** The move back and mapping's return keep each way's
  difference, and the closest landings, across their scroll actions.
  The scroll back to the start before a screen is tested again, and
  mapping's own return to the start, keep the differences too, but do
  not stop early: testing's input goes to places planned from the
  start of testing, so they still need to land exactly.
- **Replay on run 103607** (**inference**, worked from the recorded
  drag numbers, as the content would only answer the same way if the
  drags were the same): the move back's first 5 drags are unchanged,
  and the new stop ends it 66 pixels off after 5 inputs, where it took
  19 and did not get back. Mapping's return ends 32 pixels off after 5
  inputs, where it took 29. In both, the old guard would have ended the
  drags at that same point and turned to scroll actions, had the stop
  been checked after it. Whether the screen is then found by its shape
  at 66 pixels off is not known until a phone run.
- **Limits.** Stopping early leaves the content up to the closest
  landing away from where it was first seen, and testing starts from
  there. Across 200 varied carry-on patterns in the panel fake,
  checking the stop before the guard changed 7: each ended 3 to 5
  inputs sooner and found the screen, but 5 of them ended further off
  than before, 10 to 40 pixels where before 0 to 15 (**checked** in
  the fake). When carry-on
  varies at random rather than by way, keeping what was learnt across
  a scroll action can also hurt; one fake case asked the tester where
  starting afresh did not (**checked** in the fake; whether real
  panels do this is not known). The AtStart test still allows 1 pixel
  (unchanged, old). Not yet tested on a phone.
- **Tests.** The panel fake gains carry-on that changes each drag in a
  repeating list for each way, and resting places a scroll action
  moves to. Tests check a move back that stops 20 pixels off after 4
  inputs and finds Screen 1, mapping's return stopping 20 pixels off
  with its summary, a move back whose stop comes after two drags no
  closer than the closest, and drags after a scroll action corrected by
  what drags taught before it. Mutations turning the stop off, starting
  afresh after each scroll action, counting capped or shortened drags
  as landings, and checking the stop after the guard each fail a test.
  Turning the stop on for the scroll back to the start during testing
  fails no test: in 50 generated list patterns it changed one, and both
  versions ended not back.

### As built: slice 22, the methods left after a stop (2026-12-10)

Slice 22 fixes the cause found in run 120119 on the real transit app,
with slice 21 in place. The move back after testing worked: 5 inputs,
33 pixels off, and the app was found on Screen 1 (**observed** from the
markers). The issue below is old: every run on this app stopped during
the swipes (**observed** in the six reports), and the code has worked
this way since the scope checks were added (**checked** from the code).

- **Issue: one stop ended every method on the screen.** At TalkBack
  swipe 1 the app picture changed substantially, as the panel moved
  1016 pixels up, so testing stopped. Keyboard Tab and direct touch had
  not begun and never ran, so no tap opened another screen and the
  exploration found only Screen 1 (**observed** from the report).
- **Why the swipe moved the panel.** TalkBack's log shows the swipe as
  "next". With no next item after the last one in view, TalkBack
  scrolled the panel's scroll view forward to find one. The app moved
  the panel but sent no scroll event, so TalkBack logged that its
  scroll failed and its focus did not move (**observed** from the
  TalkBack log and the events). This slice does not change how the swipe
  pass treats that move; see Limits.
- **Fix.** When a check that the screen is still under test stops
  testing, and the stop does not come from outside the recorder's input
  (physical input, the event feed or the video stream), the report keeps
  the methods that had not begun (`AndroidInvestigationReport.PassesLeft`).
  The method that was running is not among them. The exploration keeps
  them on the screen (`AndroidScreenNode.PendingPasses`), which makes it
  a route target again, as pending taps do. Once the screen is found
  again, which the existing move back and route do, a later visit
  matches the model's proposals to the screen again, without asking the
  model, and runs only those methods. Its results are added to the first
  visit's under "Later visit", and a target's placeholder line for a
  method the first visit did not run is replaced by the later visit's
  lines. The screen's note says which visit ran what.
- **No-progress guard, no counts.** Each later visit must begin at least
  one of the methods left for it. A visit that begins none made no
  progress: the screen is finished with them untried, and its note says
  so. The set left shrinks with each visit that begins one, so the
  visits end without a limit on their number.
- **Limits.** The method that stopped is not run again, so its targets
  after the stop stay untested. A stop during direct touch leaves no
  methods; only taps left by a tap that went elsewhere continue, as
  before. A stop before any method began, such as a picture change during
  discovery, now leaves every method, so the screen gets one more full
  attempt (new behaviour). A slide tested as a child screen does not
  continue after a stop. A later visit runs the quiet watch again; its
  result is not added. Later visits that only send pending taps still
  keep the first visit's "Not tested in this run." line before their
  own, and do not add their list notes (old). The swipe that moved the
  panel is still taken as a screen change; telling TalkBack's own scroll
  from a change of screen is a separate fix. Not yet tested on a phone.
- **Tests.** The panel fake gains Explore by Touch focus on its heading,
  so the swipe pass can start. Tests check that a swipe that slides the
  panel closed leads, after the move back, to a later visit that runs
  Tab and direct touch, adds their results and does not swipe again;
  that a later visit stopped before Tab began finishes the screen with
  both untried; and that a stop from physical input leaves nothing. One
  existing test, where testing stopped at the first Tab, now gets a
  later visit for direct touch; its fake feed moved on at the end of
  every investigation, so it now moves on once, after the first. The
  mutations each fail a test: no methods left, external stops
  continued, no progress guard, the swipe pass not marked begun, the
  route ignoring pending methods, the placeholder kept, the later
  visit's tree match kept, and Tab results not added.

### As built: slice 23, a drawer opened in the app's own window (2026-12-10)

Slice 23 fixes four of the six issues found in run 125646 on the real
transit app, with slice 22 in place. A tap on the main menu button
opened a navigation drawer in the app's own window. The explorer took
it for Screen 1 and could not return to Screen 1 from it.

- **Issue 1 (old): the drawer was not recognized as a panel.** The
  drawer made three declarations, and the recorder used none of them
  (**observed** from the trees and events). It offered Android's
  dismiss action (1048576) without the dismissable flag, and only the
  flag was read. It was 924 of 1080 pixels wide, about 86%: over the
  80% limit for a panel by size and under the 90% limit for a layer
  that covers the screen. The app sent a window state change in its
  own window (event 280), which only the stop guard read.
- **Fix 1.** A new node that offers the dismiss action is a panel, as
  one with the flag is. When the app reports a window state change in
  its own window after the tap (`AndroidInWindow.StateChange`), a new
  branch drawn over content that stayed in the tree is a panel: a new
  visible node whose parent was there before, over a sibling that was
  there before, is still visible and is drawn before it. A state change
  that says a pane closed, or that comes from a pane already in the tree
  without saying it appeared, as Android sends for any state change of a
  view with a pane title, is not counted. Both the tap during testing and
  the explorer's return use it.
- **Issue 2 (old): the drawer screen was taken as Screen 1.** Screen 1
  had a scroll view over the whole window whose content moves by its
  layout. Matching leaves the container's area out of the shape, so it
  also left out the drawer drawn over it, and the match by moved content
  took the drawer screen for Screen 1 (**observed** from the markers and
  **checked** from the code).
- **Fix 2.** Before the match by a mapped list, the "like it" match
  for a list, or the match by content moved by its layout takes an
  arrival as a screen, nothing may be drawn over the container that the
  screen as first seen, or mapping, did not show there
  (`AndroidScreenNode.NothingNewOver`). A branch is a sibling of the
  container or of one of its ancestors, drawn after it and overlapping
  it, keyed by class and view id. Mapping keeps what it saw drawn over
  the container (`AndroidScreenMap.Over`), so a button that appears only
  once the list is scrolled, such as "back to top", does not rule out
  the screen. Tree ancestry alone was not used: content behind a moving
  panel is drawn before it and can be covered or uncovered, and is
  still left out by area.
- **Issue 5 (new, slice 22): repeated "Not run. Later visit:" lines.**
  Merging a later visit appended its line for every method, even one it
  did not begin, so chained visits gave "Not run. Later visit: Not run.
  Later visit: 1 completed taps" (**observed** in the report).
- **Fix 5.** A later visit's line is added to a method's summary only
  when that visit began the method
  (`AndroidInvestigationReport.PassesBegun`).
- **Issue 6 (new, slice 22): the note named only the last later
  visit's methods.** **Observed** in the report.
- **Fix 6.** The screen keeps, for each later visit in order, the
  methods it began and whether it also stopped early
  (`AndroidScreenNode.LaterMethods`). The note lists each, as "keyboard
  Tab on the first later visit, which also stopped early; direct touch
  on the second later visit".
- **Not fixed (not requested).** Issue 3, the 11 move-back inputs sent
  with the drawer open, followed from issue 2. Issue 4, the marker that
  calls a top edge at y 0 clipped, is old.
- **Limits.** A drawer that makes none of the three declarations, with
  no darkening of the picture, is still not a panel. A drawer opened in
  the same window but not drawn over a node that stayed, as one that
  replaces the content, is classified as before. A method summary still
  reads "Not run. Later visit: ..." when the first visit did not run it
  and a later one did; that is accurate for each visit. Not yet tested
  on a phone.
- **Tests.** Synthetic trees check that a new branch that offers only
  the dismiss action is a panel; that a branch over 86% of the width
  drawn over a full-window list that stayed is a panel only with the
  app's state change; that a state change from another window, another
  app, a closing pane or a pane already there is not counted; that a
  new node beside the content, or one drawn under it, is not a panel;
  that a branch drawn newly over a mapped list or over content moved by
  its layout rules out the screen, unless the screen as first seen or
  mapping showed it; and that a screen tested over two later visits
  names each in its note and adds each method's line once. The 13
  mutations each fail a test: no dismiss action, no state change needed,
  no overlap, no drawing order, closing panes counted, other windows
  counted, each of the three matches without the check, mapping's
  branches not kept, the branch drawing order ignored, merging without
  the begun check, and the visit history not kept.

### As built: slice 24, a panel's own containers and Android's keyboard (2026-12-10)

Slice 24 fixes issues 1, 5 and 6 of the seven found in run 140529 on the
real transit app, with slice 23 in place, and reports issue 4. The
drawer was now recognized as Overlay 2, and the run went much further.

- **Issue 1 (old rule, first reached in slice 23): mapping the drawer
  scrolled the screen behind it.** A container counted as inside a panel
  when at least half its area lay inside the panel's area. The screen's
  scroll view filled the window, and the drawer covered about 86% of its
  width, so the scroll view counted as the drawer's and was scrolled
  (**observed** from the trees and markers, **checked** from the code).
  The scroll view was drawn before the drawer, under the same holder, so
  it was outside the drawer's part of the tree (**observed**).
- **Fix 1.** The arrival keeps the node that made the panel a panel: the
  node with the new pane title, the node that is dismissable or offers
  the dismiss action, the panel inside a new covering layer, or the new
  branch drawn over content that stayed (`AndroidInWindowArrival.PanelNode`).
  The screen keeps it (`AndroidScreenNode.PanelNode`), and mapping an
  overlay and putting it back where it began look for containers only in
  that node's part of the tree, wherever their bounds lie, as a list in a
  drawer can stick out past the drawer's bounds
  (`AndroidScrollContainers.Find`). When the node is not found in the
  tree, only containers wholly inside the panel's area count. A panel
  found only by the area of the nodes added has no node, and the old
  rule holds. The map says how many containers were left out as the
  screen's behind the panel (`AndroidScreenMap.Behind`), and when
  nothing in the panel scrolls it says "nothing in the panel scrolls".
- **Issue 2 (old): the return to the screen below failed.** It followed
  from issue 1: the screen below had been scrolled.
- **Issue 3 (old): Overlay 2 was tested in a changed state, so it was
  not matched.** It also followed from issue 1.
- **Issue 4 (old): the keyboard appeared at Tab 1, and no node had input
  focus or was editable.** Android listed a window of the input-method
  type, titled with the keyboard's layout, over the lower part of the
  screen, and its window state change named the framework's soft input
  window class (**observed** from the window list and events). The app's
  tree gave no node with input focus and none reported as editable
  (**observed**), so what raised the keyboard is not known from the tree.
- **Issue 5 (old): the keyboard's window was taken as a window change,
  and testing stopped.** **Observed** from the stop and events.
- **Issue 6 (old): nothing closed the keyboard.** **Checked** from the
  code: the recorder had no keyboard handling.
- **Fix 2 (issues 4 to 6).** Android's on-screen keyboard is recognized
  by Android's own reports, whatever the keyboard's maker and whatever
  the app: a window listed with the input-method window type (2), and a
  window state change naming the soft input window class
  (`AndroidKeyboard`). Before the scope checks, when a keyboard has
  opened since the investigation began, the recorder notes the input
  that raised it, the keyboard's window and what the app's tree said it
  was for (the node with input focus and whether Android reports it as
  editable, or that no node had input focus and how many nodes were
  editable), sends Back, which Android gives to a shown keyboard first,
  and checks that the window closed. The scope checks then run on the
  screen as it is. When the keyboard's events came before Android listed
  its window, the recorder waits up to four settle times for it. The
  keyboard's own events, and layer-only or accessibility-focus-only
  window changes in the same batch, are not taken as a change of screen.
  A keyboard open when the investigation began is left alone. When Back
  cannot be sent, or the window is still listed after it, testing stops
  and says so. The report lists each keyboard note under the screen's
  results, and a later visit's notes are added with "Later visit."
- **Later (2026-12-22): the keyboard pass hides the keyboard.** On a
  recorded run Tab raised the keyboard with no text field focused, and
  Back went to the app, closing a drawer (**observed** from the trees).
  Tab stands in for a physical keyboard, with which Android does not
  show the on-screen keyboard by default, so before the first Tab the
  phone app (protocol 14) hides it with Android's soft keyboard
  controller and the recorder reads the setting back; it is put back
  and checked after the pass and whenever testing ends. While it is
  hidden, Back is never sent for a keyboard. When Android does not hide
  it, Back closes it as above. Whether the controller hides the keyboard
  on the owner's phone is **not checked** until a phone test.
- **Later (2026-12-22): a window no list shows.** On another recorded
  run, just after Tab 1, a system service of another app reported a
  window state change for a window that none of the trees read after
  it, nor any tree in the recording, listed, and testing stopped
  (**observed** from the events and trees). Such an event from another
  app is now a layout note, not a stop, when a tree read after it does
  not list the window, no tree was missed since the investigation
  began, and the picture of the app's window passes its usual check.
  With no tree read after the event, one is asked for; with none, the
  event still stops testing. That the window was a service's and not
  drawn on screen is **inference** from the unchanged picture.
- **Later (2026-12-22): a place mapping left.** On a recorded run a
  card over the home screen was open in the picture saved before mapping
  and closed in the screenshot the model read after it, and every target
  tested under the card's name matched a node of the home screen
  (**observed** from the saved pictures and the report). Which of the
  eight setup inputs closed the card was not determined. After mapping
  sends any input, the phone is now placed by the usual placement, with
  nothing added to the graph; when it is not on the place under test,
  the visit is dropped untested, the map's lessons are forgotten, and
  the place is reached again by its route and tested unmapped. That the
  placement tells such a card from the screen behind it on the phone is
  **checked by test** on a fixture and **inferred** for the real app,
  whose two places had different keys in the saved state.
- **Later (2026-12-22): a return that settles a few pixels off.** On a
  recorded run Back after a direct tap returned to the home screen, the
  return was confirmed by placement and picture, and the check before
  the next tap then stopped testing: the content of the screen's scroll
  view was 9 pixels lower than in the tree read when testing began, with
  no scroll event (**observed** from the report's trees). Now, only at a
  confirmed return, such a move makes the tree and, in the container's
  area, the picture read at the return the baselines from then on, and
  the planned points inside the container move with its content. No
  pixel tolerance is added: the return's own checks are the limit. Later
  layout changes after swipes, Tab presses or taps that stay on the
  screen still stop testing, compared with the new baseline (**by
  reading code**). That the remaining taps are sent at the moved points
  and testing is not stopped is **checked by test** on a fixture; on the
  phone it is **not checked** until a phone test.
- **Later (2026-12-22): put-backs that stopped a few pixels off.** On
  recorded runs the move of a sliding panel back after testing followed
  it stopped testing 8, 10 and 13 pixels off, each after a long drag
  that fell 20 pixels short, a drag away, and a drag back that fell
  about 30 short (**observed** from the reports' drag steps). The drag
  back taught the 30, but the rule that ends the approach judged a drag
  away and back by where the drag sent with the old correction had
  landed (**by reading code**). Now a landing counts for that rule only
  with the correction it was sent with, and a new correction the drag
  back could be sent with in full is tried first. That the panel then
  comes back exactly and testing goes on is **checked by test** on a
  fixture whose drags fall further short when they turn back; on the
  phone it is **not checked** until a phone test. Why the drags back
  fell further short on the phone, such as the start point the drag
  needed to clear controls, is **not known**.
- **Later (2026-12-22): a swipe's own scroll blamed on moving content.**
  On a recorded run swipe 4 had TalkBack scroll the screen's scroll
  view 1010 pixels (ACTION_SCROLL_FORWARD in TalkBack's log, no scroll
  event, no focus move), and swipe 9 left the focus on an item Android
  reported as not visible; the quiet watch had found nothing changing
  by itself (**observed** from the report). The report still said
  content that moves by itself took the focused item away, because the
  lost-focus note and the swipe gap reason were fixed words (**by
  reading code**). Now, when a swipe of the same pass scrolled content
  with no scroll event and no focus move, and the quiet watch saw
  nothing changing by itself, or nothing where the lost item was, that
  swipe's scroll is named in the note, the sweep from the other end,
  the focus order notes and each target's reason (**checked by test**
  on a fixture panel; **not checked** on the phone). The scroll as the
  cause is an **inference**: the trees show the content moved and the
  focus was lost, not which moved the focus off. The content is not put
  back during the pass, since drags are not sent while TalkBack is on
  and the same swipe would scroll it again (**by reading code**).
  Targets the swipes missed stay not tested by swipe; calling them not
  reached would also be arguable, as the swipe's own scroll is what
  anyone swiping meets, and is left for a later decision.
- **Later (2026-12-22): placement reasons in the report named places
  by number.** When a return check or a check whether a tap left the
  screen disagreed with the screen under test, the stop reason quoted
  the placement's own reason, which numbers places for the model ("a
  new overlay over Place 1"), and ended with two full stops (**observed**
  from the report). Now each numbered place with a screen bound to it
  is named by that screen, a place with none keeps its number, and the
  reason ends once (**checked by test**; **not checked** on the phone).
  The frames of the two Map layers taps show both opened the app's map
  layers panel (**observed**): on the Schedules tab the return check's
  model reading found it and testing stopped; on the Home screen the
  tap was recorded as changing nothing, and the next tap, on My
  location, closed the panel (**observed** from frames), which the
  report took as that tap's own change (**inference**). The behaviour
  is changed in the next item.
- **Later (2026-12-22): a panel a tap opens with a delay.** Both cases
  above have one likely cause, the panel showing after the read it was
  judged from (**inference**, by reading code: frame file times are not
  capture times, so the delay was not measured, and whether the panel
  is in the accessibility tree is **inferred** from the tree changing
  when it closed). Two general rules now cover it. A tap whose first
  read after it shows no change to the tree is read again once motion
  has settled, whether or not the picture changed yet, and judged on
  that read; before, the second read was made only when the picture
  had changed. When the check after a return that sent nothing, as
  where the tap arrived was placed on the screen under test, finds the
  phone somewhere else, where the tap arrived is judged again on the
  screen as it is then: the tap's record as staying on the screen is
  taken back, and the place found is recorded as reached by the tap
  and returned from as any other (**checked by test** on fixture
  panels for both; **not checked** on the phone). Each tap that changes
  nothing costs one more wait for motion to settle, about a second.
- **Later (2026-12-22): a put-back a pixel off.** The next run on the
  phone found only the Home screen and ended. All 13 direct-tap points
  there were skipped (**observed** in the report): of the 14 targets,
  11 as the starting match not reverified or the touch targets changed,
  2 as consequential labels and 1 as overlapping another target. The move back before
  direct touch was accepted, but its last drag moved the items 292
  pixels when they were 291 away (**observed**), so they were most
  likely left about 1 pixel off (**inference**). The put-back accepts
  a pixel, as the movement check does, while each tap's check matches
  items by their exact bounds (**by reading code**), and almost every
  item on that screen is inside the panel's container. The earlier
  put-back fix let this move back finish where before it stopped short
  and testing stopped (**inference**). Now, when a move back is
  accepted with the items off by that pixel, or with no pixel off after
  an earlier rebase, the screen as it came back is the layout from then
  on, as after a confirmed return: later checks compare with its tree
  and picture, and each planned point in that container moves with it
  (**checked by test** on a fixture panel whose drag back falls 1 pixel
  short, which skips the tap on the old code; **not checked** on the
  phone).
- **Later (2026-12-22): a placement answer not in the form asked.**
  Across seven recorded runs, 6 of 165 placement answers were
  refused for their form, each 1 or 2 characters over a length limit
  (**observed** in the recorded answers); 3 were harmless and 3 were a
  correct new overlay, the map layers panel, that the tree channel
  then took as the screen beneath (**observed** against the frames).
  Now the problem names the exact fault (as "entry 1 was 121
  characters long"), and the host asks the same question again at once
  with the refused answer and that problem appended, for the same JSON
  under the same rules and limits. Nothing in an answer is repaired.
  The no-progress guard: a rule broken again for the same reading
  (the problem's text before its detail) ends the asking, and the tree
  channel decides with that reason; as each rule can end it only once,
  asking again always ends. `AskAgainCap` holds as before. An answer
  asked again is kept as the plain question's answer for that reading.
  Only the placement question is asked again; the other model questions
  are not (**checked by test** with scripted answers; **not checked**
  on the phone).
- **Later (2026-12-22): a panel that covers a control, with no report.**
  The Map layers tap opened a card over the map's own floating buttons
  with no pane title, no dismiss declaration, no window state change and
  no darkened background (**observed** in the trees and events), so the
  in-window rules found no panel and only the placement model could say
  it was an overlay. Now a new branch drawn over content that stayed
  (`OverStayed`) is a panel without the window state change when it
  wholly covers a control that stayed (`CoveredControl`): a node a person
  can act on (clickable, long clickable or focusable), visible, in the
  tree before the tap with the same class, id, words and bounds, wholly
  inside the branch's root, not the root nor one of its ancestors, and
  in a sibling branch of the root drawn before it. Content that only
  grew, or a control that changed, does not hide a control that stayed.
  The slice 23 test whose branch covered its menu button without a
  report now places the button beside the branch, and the covered case
  is its own test. Offline, over the seven recorded runs (1018
  reads), the rule changed only the reads after the six Map layers taps,
  each the card (**checked** with the replay's in-window mode against
  the trees; **checked by test** on synthetic trees for the rule and for
  a control partly covered, not a control, changed, not visible, drawn
  over the branch, or an ancestor; **not checked** on the phone).
- **Later (2026-12-22): a step named by the item under the one tapped.**
  Every tap on the map's two floating buttons, which have no words, was
  named by the map drawn under them (**observed** in the steps): the
  step's target was the smallest item with words covering the point,
  and the buttons have none. The
  recorder never tapped the map itself, and the drawing-surface rule,
  which applies to screen identity and moving content, was not involved
  (**by reading code**). Now the step names, of the items shown at the
  point that have words or that a person can act on, the one drawn on
  top: an item is over another when it is inside it, or when, where
  their branches part, its branch is drawn after the other's, by drawing
  order and then by the order the parent holds them. An item without
  words is named by its kind and id, as "Unlabelled
  FloatingActionButton (fab_layers)". Over the seven recorded runs,
  the old rule gave each of the 200 recorded names, and the new
  one changes 51 (**checked** against the trees): 22 taps on the map's
  buttons; 7 touches on the open main menu that had named the screen
  under it, where in 5 of them TalkBack's hover or the click event
  names the menu item the new rule names, and 2 have no such event; 20
  items without words that had no name: 14 on one card, where
  TalkBack's hover and focus events name the card by its id in the 10
  touches and the click event carries the card's words in the 4 taps,
  and 6 on rows without ids, where 4 touches have TalkBack focus an
  item without an id and 2 have no such event; and 2 taps outside the main menu to close it, which now name
  the list under the menu's dimmed backdrop, as the backdrop is not in
  the tree (a limit: the name is read from the tree). (**checked by
  test** on synthetic trees; **not checked** on the phone.)
- **Later (2026-12-22): the tap outside a card landed on the map.**
  In the seventh run's reports the tap outside the card drawn over the
  map, at (32,696), was on the map, which opened a place on it and a
  new screen (**observed** in the steps and the trees). This corrects
  the entry above: the recorder did tap the map, here and in two later
  steps, though not in the older runs. The panel was stored at its first
  visit and found a pixel lower at this one, so the lookup of its own
  node, which needed exact bounds, failed; with no node, nothing was
  drawn above it and every control whose box holds the panel was let
  through as a possible layer, the clickable map among them (**checked**:
  the old rule gives this point exactly from the tree, and both older
  taps outside a panel). Now the panel's own node is the first with its
  bounds, or failing that the first within a pixel at each edge. When it
  is found, only it and its ancestors are let through; a node in another
  branch that covers the panel's place is the screen behind. When it is
  not, a node whose box holds the panel is let through unless it is a
  drawing surface or below one, as a surface cannot hold the panel's
  views. The point is never on a drawing surface or a node below one,
  whether it declares a tap or not, and this also holds for the tap
  outside a window that mapping opened. Over eight recorded runs, 185
  panels, the old rule put the point on the map for 38 and the new rule
  for none, and no panel that had a point lost it (**checked** with the
  replay's in-window mode). The card over the map now gets no point: its
  own node is found within the pixel, and a full-screen layer holding
  the search bar is drawn above its branch, so every point is excluded
  and the report says the tap was not tried (**checked** against the
  tree; a limit, as that layer may not take touches where it is clear).
  (**checked by test** on synthetic trees for the map in another branch,
  the pixel but not two, an exact match first, a layer let through and a
  surface not, and a surface without a tap; **not checked** on the phone.)
- **Later (2026-12-22): taps on the map by direct touch and by route.**
  In the same run the direct-touch pass tapped a marker on the map that
  the model proposed (step 266), and a route step tapped the map at the
  point of the earlier tap outside the card, the control that had
  reached the screen it found (step 271) (**observed** in the steps).
  Now, on the tree read just before each direct tap, tap outside a
  panel and route step, the item drawn on top at the point is found as
  a step's name is (the topmost item with words or an action, by
  drawing order), and when it is a drawing surface or below one no tap
  is sent. A direct tap is skipped with the reason; a route step sends
  nothing and gives up every screen reached through that control, with
  the reason, as a control on drawn content would be reached the same
  way each time. Explore by Touch still touches such points, as it only
  reads them (5 touches on the map in the recorded runs stay). Over
  eight recorded runs, 91 taps, the rule holds back exactly the three on
  the map, steps 144, 266 and 271 of this run (**checked** with a
  re-implementation of the rule against the trees). (**checked by
  test**: a marker, the surface, a button drawn over it and one drawn
  under it, and a run where a map comes in front of a menu's buttons, so
  the touch pass skips one and the route to a page found through the
  other gives the page up, each failing with its check switched off;
  the check on the fresh tree before a tap outside a panel is **not
  checked by test**, as the chosen point already avoids surfaces;
  **not checked** on the phone.)
- **Later (2026-12-22): Back that changed only a state under a panel.**
  In the same run a direct tap on the map layers button opened the
  layers panel over the map, and Back on it left the panel open with the
  tab selected under it changed from one tab to another (step 268): the
  check after the return placed the phone on the panel, so testing of
  the screen stopped (**observed** in the markers). Earlier in the run
  one Back closed the same panel from the second tab (step 65,
  **observed**); that it would have closed it here is **inferred**. Now,
  when the check after a return by Back places the phone on the place
  Back was sent on (the same place, in any of its states) and the state
  facts the placement's tree channel reads differ from those of every
  tree a Back of this return was sent on, Back is sent again and the
  return is checked again. The loop ends when a Back leaves a state one
  of them was already sent in (a no-progress guard, which also ends a
  Back that swaps two states back and forth), when the screen under test
  is reached, or when the phone lands elsewhere, which is then judged as
  before (closing onto the screen an overlay is over, or not
  confirmed). There is no fixed count. Each Back is a step, with a
  marker naming the states before and after, and the target's
  direct-touch line says Back was sent again. Of the 38 Backs in eight
  recorded runs, only step 268 meets the rule; the two Backs that left
  the phone where it was with nothing changed are untouched (**checked**
  with a re-implementation against the placement markers). In that case
  the second Back would leave the second tab selected under the closed
  panel, not the tab selected when testing began, so the screen's
  testing would still stop there, now on the tab rather than on the
  panel, and its taps left continue on a later visit (**inferred**; a tab
  the return changed is not tapped back, which is outside this fix).
  (**checked by test**: a panel whose first Back changes the tab under
  it and whose second closes it, so the return is confirmed; and one
  whose Backs swap the tab back and forth, so Back is sent twice and not
  a third time; both fail on the old code; **not checked** on the
  phone.)
- **Later (2026-12-22): a put-back left a few pixels off.** In the same
  run the move of a sliding panel back before the next pass stopped
  testing with the panel 10 pixels off after three drags, as six
  earlier stops in five recorded runs did at 4 to 13 pixels
  (**observed** in the reports' drag steps). Every item that moved was
  off by the same amount, so a point moved by it would land on the
  item planned (**inferred**). Now, once the drags stop improving, the
  screen as they left it is taken as the layout, as after a return that
  settles a few pixels off, when four things hold. Every item of the
  container paired between the starting tree and the tree as the drags
  left it that moved more than a pixel is within 2 pixels of their
  median shift, leaving out drawing surfaces and the nodes below them.
  That shift is at most a pixel across the container's way and not 0
  along it. Every target whose center was in the container (the
  proposals' targets, or every item with words or that takes a tap
  when the investigation tests unproposed items too) is found once by
  its class, view id and words, either moved by the shift to within 2
  pixels or where it was to within a pixel, as a layer drawn over the
  container or an item fixed in it is, wholly inside the window and the
  container. And the item drawn on top at its center is the target, an
  item inside it, one holding it, or the item drawn over its center
  when testing began, found again; no target that moved had its center
  inside one that stayed. A target whose center was on a drawing
  surface, as the tappable holder of a map whose size follows the
  panel, need only have that point, moved, still on a drawing surface.
  Each planned point in the container then moves with the content,
  except one inside a target that stayed, and the Explore by Touch
  points now move as the direct taps already did. Otherwise testing
  stops as before, with the reason the screen was not taken added. The
  bound is the drags' own no-progress end; there is no fixed count.
  With the recorder's own code replayed on the starting tree and the
  tree each of the seven stops ended on, with every item with words or
  that takes a tap as a target, as the proposals are not in the
  recordings, the items moved alike at all seven, and the screen would
  be taken at six, each with the search bar, its words and two floating
  buttons found where they were; at the seventh a departure time's
  words changed during the drags (**checked** offline). The first form
  of the rule, which wanted every target moved, would have taken none,
  and taking an item drawn over a target at the start as covering it
  would have refused five; both were refined before the commit
  (**checked** offline). (**checked by test**: a sliding panel whose
  drags carry on past their target by different amounts goes on with
  the points moved, which fails on the old code, and unit tests of the
  shift, drawn content, cut, missing, covered, stayed and map-holder
  cases; **not checked** on the phone.)
- **Not fixed (not requested).** Issue 7, the keyboard changing the
  visibility of about 31 nodes of the app's tree, is held: with the
  keyboard closed before the scope checks, the trees compared have the
  same shape.
- **Limits.** A keyboard an app draws itself, as app content rather than
  in an input-method window, is not recognized as a keyboard; it is
  judged as any other change in the app. Back closes the keyboard on
  standard Android; a keyboard that does not close on Back stops
  testing. Not yet tested on a phone.
- **Tests.** Synthetic trees check that, in a panel, only containers in
  the panel's part of the tree are found, wherever their bounds lie, and
  without the node the old rule holds; that when the node is not found
  only containers wholly inside count; that a panel with nothing that
  scrolls leaves the screen's containers behind it and the map says so;
  that each kind of panel arrival keeps its node; and that exploring a
  drawer over a screen whose whole window scrolls sends no scrolling
  input while the drawer is shown. A screen where Tab raises the
  keyboard checks that testing goes on after Back, with the note's
  wording for a focused editable field and for no focus, also when the
  window is listed two settle times after the events; that a keyboard
  that stays open stops testing; and that one open at the start is left
  alone. The 14 mutations each fail a test: the exploration, the
  arrival or the screen not passing the panel's node, the panel's part
  of the tree not used, the wholly-inside rule not used, no count of
  containers behind, the sentence for them left out, the keyboard not
  closed, its events taken as a change of screen, no wait for a late
  window, keyboards open at the start not kept, the focus wording, no
  check that the window closed, and no note.

### As built: slice 25, what the user can see, and going on from a known screen (2026-12-10)

Slice 25 fixes issues 1 and 2 of the seven found in run 151607 on the
real transit app, with slice 24 in place. The run reached 16 screens
and asked the tester for help after a route went astray twice.

- **Issue 1 (old): one tab screen was found as two screens.** The
  screen's tab pages are pages of a horizontal pager. After another tab
  had been opened, the app kept that tab's page in the tree beside the
  page shown, with bounds of no width at the pager's edge, and Android
  reported its 19 nodes as not visible to the user (**observed** from
  the trees). The screen's shape counted them, so the same screen,
  reached the same way, arrived with another shape and was taken as a
  new screen. The route to the first one then went to the second each
  time, the first was given up after two failures, and the tester was
  asked (**observed** from the markers).
- **Fix 1.** A last match is added after the slide show and list
  matches (`AndroidNavigationGraph.Find`): a known screen in the same
  window parts whose shape matches with the nodes Android reports as
  not visible to the user left out, those with no visible node below
  them, is the screen (`AndroidScreenSignature.SeenShape`). A container
  with a visible node below it is kept, so the shape still nests as the
  tree does. A tree with nothing visible matches nothing this way. The
  match is made both ways, so a screen first seen with the hidden page
  is also found without it. The shape used for the screen's identity is
  unchanged: content off the screen in a scroll view is also reported
  as not visible, and leaving it out of the identity would make a
  scrolled screen a new one. The report says when a screen was found
  this way, as inference.
- **Issue 2 (old): the tester was asked though Back was known to
  work.** After the route landed on a screen already investigated that
  was not on the way there, the recorder asked the tester to return
  home, though Back on that screen had been seen to return home
  (**observed** from the markers, **checked** in the code: placing the
  phone used the stack, a screen not yet investigated, rehoming, a
  scrolled list or moved content, and otherwise asked the tester).
- **Fix 2.** When the phone is on a known screen or dialog of the app,
  off the way there, and home leads to it along known steps, the stack
  takes those steps, and exploration goes on from there without the
  tester (`AndroidAppExploration.PlaceAsync`). The next route leaves it
  as those steps came, by Back or the tab selected before, each checked
  on arrival. Back is not sent on a screen where it already went
  elsewhere, and a route that went elsewhere twice is given up, so the
  tester is still asked when nothing known is left, and this cannot go
  round without end. A start dialog that has closed still makes the
  screen it closed onto home first.
- **Not fixed (not requested).** Issue 3 (new, from slice 24): Back,
  sent to close a keyboard that opened on a drawer with no focused or
  editable node in the tree, closed the drawer and left the keyboard
  open, so the claim above that Android gives Back to a shown keyboard
  first does not hold here (**observed**). Issues 4 and 5 follow from
  it. Issue 6 (old): a window state change from a system service's
  window that Android never listed, arriving with the keyboard's
  events, stopped testing (**observed**). Issue 7 (inference): the
  keyboard may appear only because Tab is sent with Android's input
  command, which Android does not treat as a physical keyboard.
- **Limits.** Two screens whose visible parts have the same shape and
  differ only in what Android reports as not visible are taken as one
  screen (inference, stated in the report). Not yet tested on a phone.
- **Tests.** Synthetic trees check that a screen first seen without a
  hidden pager page, or with one, is found again the other way, and
  says so in the report; that a page or node the user can see, another
  window title, or another hidden container round a visible node is
  another screen; and that a tree with nothing visible matches nothing.
  An exploration where Back on a deeper screen lands on a screen already
  investigated checks that exploration goes on from it by Back, without
  the tester, and finishes. The 8 mutations each fail a test: no match
  by what is seen, no flag for the report, invisible nodes kept, an
  empty shape matching, the window parts not compared, containers above
  a visible node not kept, the stack not taking the known steps, and
  the rule not used.

### As built: slice 26, another app's screen opened inside the app (2026-12-10)

Slice 26 fixes issues 1, 2 and 3 found in run 161515 on the real
transit app, with slice 25 in place. The run reached a sign-in page
and asked the tester for help there.

- **Issue 1 (old): the launcher entry could not leave a sign-in page.**
  A tap on a sign-in button opened the app's sign-in library, which
  opened a browser's Custom Tab (**observed** from the window events).
  The recorder opened the app again from its launcher entry, as it did
  for every other app. Android said the intent was delivered to the
  task's top-most instance, and the browser stayed in front, so the
  tester was asked (**observed** from the markers and events). A Custom
  Tab is opened as an activity in the calling app's own task, so the
  launcher entry brings that task back with the tab still on top, and
  Back closes the tab (**inference** from
  [Chrome's Custom Tabs documentation](https://developer.chrome.com/docs/android/custom-tabs)
  and Android's task model; the phone's task list was not read in that
  run). The old rule never sent Back on another app's screen
  (**checked** in the code).
- **Fix 1.** When an action in the app brings another app's screen to
  the front, the recorder reads the task in front from Android's
  activity manager (`dumpsys activity activities`, read only, for the
  user under test) and parses it (`AndroidFrontTask`). When another
  app's activity is on top and an activity of the app is listed below
  it in the same task, the screen was opened inside the app, and Back
  is sent (`AndroidAppExploration.LeaveOtherAppAsync`), both when a tap
  under test left the screen and when a route step went astray. Back
  is sent again only while each one changed what the other app showed
  and Android still lists the app below it, so a page that keeps Back
  to itself stops the return. Back is never sent on another app's
  screen when the app is not listed below it in the same task, because
  Back there can end the other app's task or reach the launcher; the
  launcher entry is used then, as before, and also when the task list
  cannot be read. The edge in the navigation map is recorded as Back.
- **Issue 2 (old): the tester was told the app may have closed.** With
  the browser's tab in front, the request said "The app is not in
  front; it may have closed.", though the app's activities were still
  in the task below the tab (**inference**, as above).
- **Fix 2.** The request to the tester now says what Android's task
  list showed: another app's screen opened inside the app, with
  closing it by Back or its own close button expected to show the app
  again (inference), or another app with the app not listed below it,
  where the app may be in the background or closed. When the task list
  cannot be read, it says only that another app is in front and the
  app may be in the background or closed.
- **Issue 3 (old, minor): the launcher entry was counted as an action
  that stayed on the other app.** The navigation section said an
  action stayed on the other app when it was the recorder's own
  launcher entry, or the tester's return, that did so (**observed** in
  the report, **checked** in the code).
- **Fix 3.** Launcher-entry and tester edges are no longer counted as
  actions that stayed on a screen (`AndroidNavigationGraph.Describe`).
  They are still recorded and described as returns.
- **App finding (not a recorder issue).** Back on the app's account
  dialog was accepted by Android and changed nothing (**observed** from
  the events), so the dialog ignores Back.
- **Not fixed (not requested).** Back on the app's own first screen
  that leaves the app still opens it again from the launcher entry,
  which is right there, since that Back ends the app's task or reaches
  the launcher. The keyboard after Tab on a panel (held issue 3 from
  run 151607) recurred and is still held.
- **Limits.** The task list is parsed from the text Android prints,
  whose layout differs between Android versions; when the resumed
  activity or its task's history lines are not found, or the history
  does not start with the resumed activity's package, nothing is
  assumed and the launcher entry is used. Not yet tested on a phone.
- **Tests.** Task-list text in the Android 12 and later layout and the
  older one is read as opened inside the app or not; finishing
  activities are left out and a listed activity is counted once; empty
  text, a permission error, a task with no history, a history whose top
  is not the resumed activity and history with no resumed activity give
  nothing. Explorations check that another app opened inside the task
  is closed with one Back, or one per page, without the launcher entry
  or the tester; that a page keeping Back to itself, at once or after
  another page, stops the Back keys and the tester is told it was
  opened inside the app; that Back stops when Android no longer lists
  the app below; that another app in its own task is still left by the
  launcher entry, the tester is told the app is not below it, and the
  navigation section does not count the launcher entry as staying on
  it; that an unreadable task list uses the launcher entry and the
  tester is not told more; and that a route step going astray into
  another app inside the task is left with Back. Of 13 mutations, 12
  fail a test; the one left is the same wording change in the request
  used when home is a dialog, which no test covers separately.

### As built: slice 27, vision and touch testing per segment (2026-12-10)

Slice 27 builds plan steps 5 and 6 together: the model reads each mapped
segment, and Explore by Touch and direct touch test each segment where
mapping read it.

- **Vision per segment (step 5).** After the model reads the first
  segment, where testing begins, it reads each later segment placed in
  the stitched screen, on the picture mapping took there
  (`AndroidInteractionExploration.SegmentSightsAsync`). No phone input
  is sent for this. A segment that was not placed, or has no picture
  lined up with the phone's screen, is not read, and its section says
  why.
- **Merging duplicates (step 5).** Each proposal is placed in the
  stitched screen (`AndroidSegmentTargets.Merge`). A proposal matched
  to a node inside the mapped container in Android's tree moves with
  the content, by its segment's offset; one matched to a node outside
  it, as a button drawn over the list, stays where it was on the
  phone's screen. Without a single match, the proposal's centre
  decides: inside the container it moves, outside it, as on a bar, it
  stays. Two proposals from different segments are one target when they
  have the same words, ignoring case and spaces at the ends, and overlap
  by at least half of the smaller one. The one kept is the one the
  model saw largest, as the one least cut by an edge; on a tie, the
  earlier segment's. Proposals that followed one later replaced follow
  the one kept. This is **inference** from the model's boxes, the tree
  matches and the stitched offsets, and the report says so.
- **Testing each segment (step 6).** Once the first segment is tested
  (all four methods, as before), each later segment with targets kept
  for it is tested in turn (`AndroidInteractionExploration.SegmentsAsync`):
  TalkBack is turned off, the list is dragged to where mapping read
  the segment and checked against mapping's tree and picture there
  (`ListToStartAsync` with that segment as its destination), the
  segment's proposals are matched to the tree again, and Explore by
  Touch and direct touch test the targets kept for it. A segment the
  list could not be brought back to is not tested, and its section
  says why, with the steps sent. When all segments are done, the list
  is scrolled back to the start.
- **Deviation from the plan, recorded.** The plan said the recorder
  returns to the start before each method. On a long screen the two
  touch methods now run together on each segment, as one nested
  investigation started from the placed segment, because the
  investigation's checks (the screen-change check against its start
  picture, the tree identities of the targets, the return after input
  scrolled the list) all need the snapshot testing began from to be
  where the targets were matched. Placement uses drags, which only work
  with TalkBack off, because TalkBack takes a one-finger drag for touch
  exploration; with TalkBack on, only whole scroll actions are possible,
  and they cannot land on a segment's exact place.
- **Swipe and Tab, a known gap.** TalkBack swipe and Tab still run once
  for the whole screen, from its start, as far as they scroll the list.
  Whether they reached a later segment's targets is not yet matched to
  those targets: a later segment's table shows "Run from the start" for
  them, and its counts say where they ran instead. Crediting them is
  offered as a later fix. Slice 28 builds it.
- **Back to a segment after input scrolled the list.** Inside a
  segment's testing, input that scrolls the list is followed by a return
  to where mapping read the segment, not to the start
  (`ListHomeAsync`), and the notes say so. Where Android gives no item
  positions, the way is now taken from the words in view: the mapped
  segment that alone shares the most of them is where the list is, so
  the way is forward when it is before the goal and back when after it
  (`AndroidSegmentRuns.Way`); without a single best segment, the way
  is forward from the start, as before.
- **Visits.** Segments are tested on the screen's first visit, straight
  after the first segment. A tap that leaves for a screen Back cannot
  return from leaves the segment's remaining taps for a later visit, as
  on the first segment, and the screen stays a route target
  (`SegmentsPending`); that visit tests only the segments left. A visit
  that tests none of the segments left makes no progress, so they are
  finished untested, with the reason. There is no count limit. A screen
  with no route back finishes its segments untested, with the reason.
- **Report.** Each later segment has its own section under its screen,
  with how the list was scrolled there and its own summary and table.
  Targets tested on another segment are listed under "Tested on another
  segment" and are not counted. The exploration summary gives a line
  for each segment.
- **Limits.** Not yet tested on a phone. The merge relies on the model
  giving the same words for a target on both segments. A screen mapped
  in many segments asks the model once per segment, which takes time.
  Tested only with a vertical list in the fixtures.
- **Tests.** Merging: an item cut by the list's edge is kept where it
  was seen largest, ties go to the earlier segment, only the same words
  at the same stitched place merge, two same-word targets on one
  segment stay two, a bar outside the list stays in place, the tree
  decides for a button over the list, and followers of a replaced
  target follow the one kept. The way to a segment by words: forward,
  back, and no way on a tie, at the goal, or with no shared words. An
  exploration of a mapped list, with and without item positions, checks
  that the model reads each segment once, every later segment is
  placed exactly and tested on the first visit, every tap lands on an
  item at a mapped offset, no item is tapped twice, the button over the
  list is tapped once, on the first segment, TalkBack is turned off for
  the drags, the list ends at the start, and a later segment's summary
  leaves out swipe, Tab and the targets tested elsewhere; with a tap
  that scrolls the list 150 or 600 pixels either way, the list is
  brought back to the segment before the next tap and the note says
  so. Of 13 mutations, 12 fail a test; the one left is equivalent (the
  destination given to a segment's return is its start snapshot either
  way).

### As built: slice 28, swipe and Tab credit for later segments (2026-12-10)

Slice 28 closes the gap slice 27 left: TalkBack swipe and Tab run once
for the whole screen from its start, as far as they scroll the list,
and their stops are now given to the targets of later segments.

- **Stops noted where the list was.** While a list is mapped, each
  swipe or Tab stop is noted with where its node is, in a way that
  holds wherever the list has scrolled
  (`InvestigationViewport.NoteStop`): the node's identity apart from
  where it is on screen and which window it is in, and, in an item of
  the mapped list, that item's row in the list with the node's place in
  it, where Android gave the row and mapping trusted it
  (`AndroidListPlace`). Stops on the main swipe pass, the sweep, the
  Tab pass and stops Android reported as not visible are all noted. A
  swipe stop past the mapped part of an endless list is not noted, as
  no segment's target is there. Stops from a later visit of the screen
  are added, marked as such.
- **The rule.** Each target kept for a later segment is given the
  outcome of each pass from the start (`AndroidSegmentRuns.Credit`).
  A stop is the target's when they have the same identity and, where
  both have a row, the same row (`AndroidSegmentRuns.Same`). Without a
  row on both, the stop is the target's only when no other node of the
  stitched screen has the same words and kind. Otherwise the target is
  Unclear, with the reason. A target with no clear Android tree match is
  No tree match. A tied stop Android reported as visible is Reached; one
  seen only while not visible is Reached but hidden. With no tied stop,
  the target is Not reached when the pass ran to its end, and Not run
  when the pass stopped before its end or did not run. The tie is
  **inference** from the trees, and each line says how the stop was
  tied, by the row or by the words.
- **Report.** A later segment's table now shows the swipe and Tab
  outcomes, its counts and review count include them as on the first
  segment, and a line says the passes ran once from the start of the
  screen and how a stop is tied to a target.
- **Known limit.** Where items share words, such as a "Read story"
  button on every item, and Android gives no rows, the target is
  Unclear. The item's own words could tell it apart where they are
  unique across the stitched screen; offered, not built.
- **Limits.** Not yet tested on a phone. Tested only with a vertical
  list in the fixtures.
- **Tests.** The `Same` rule: the same row is the same item even with
  shared words, another row is another item even with unique words,
  without rows the words decide only when unique, and other words never
  match. Explorations of a mapped list, by swipe and by Tab, with and
  without item positions, with unique words and with a shared button,
  check that later segments' targets are Reached with the right tie,
  or Unclear for a shared button without rows. The slice 27
  explorations now expect a later segment's swipe and Tab outcomes in
  its table. Unit tests of the credit give a stop seen only
  while not visible as Reached but hidden, a stop seen on screen as
  Reached even after a hidden one, a pass that did not run as Not run
  even with a stop on the target, a pass that stopped early as Not run
  and one that ran to its end as Not reached, and a target with no
  tree match as No tree match; and a later visit adds the stops of the
  passes it ran, marked as later. Of 14 mutations, 11 fail a test.
  Three are left, each on a path no test reaches, not equivalent:
  noting stops on the sweep past moving content (no test has moving
  content on a mapped list), noting stops Android reported as not
  visible (no test has such a stop on a mapped list), and leaving out
  swipe stops past the mapped part of an endless list (no test of an
  endless list has targets on later segments).

### As built: slice 43, a layout change TalkBack asked for (2026-12-14)

Run 144114 at aa77ee9, on a real app on a phone running Android 17,
asked the tester to put the app on its first screen after testing an
overlay: a trip page with a floating card at the top, a map, and a
bottom sheet whose list ran on under the navigation bar.

- **What moved the sheet (observed in the recording).** TalkBack swipe
  12 moved focus from a button in the sheet's header to the sheet's
  list, which was not wholly on screen. TalkBack's log shows it then
  asked the app to bring the list on screen (ACTION_SHOW_ON_SCREEN),
  which the app accepted. The app answered by moving the sheet's
  content to the top of the window, with only content change events
  and no scroll event. Old: this is app behaviour, not caused by a
  slice.
- **The stop came late and named the wrong swipe (observed).** The
  picture check let the change pass, as a change within a second of
  input that then settles, like a panel transition. Testing went on
  over the moved sheet until swipe 18, when the picture check stopped
  it and named swipe 18. Old: the picture rule dates from earlier
  slices.
- **No rule to move it back (checked in the code).** The phone was
  then in the overlay's window with a shape not seen before. The rule
  that moves content back needs a screen whose mapping found a change
  of layout, and this overlay's mapping found no container to scroll,
  so the tester was asked. Old: the rule dates from c07814e.
- **Rule B, stop at the input.** After each input that only moves
  focus, as a swipe, a key, a touch that TalkBack reads or a change of
  TalkBack mode, the tree read after it is compared with the one read
  when the investigation began. Where a scroll container's content
  moved, with no scroll event from it, testing stops at that input,
  and the stop says which container moved, how far, and between which
  trees. Each item is judged where it is on the screen, so a panel
  whose own box slides counts too. Left out are the mapped list and
  the containers inside it or holding it, which the list checks judge,
  and containers mostly inside an area the quiet watch saw changing by
  itself. Once the mapped list has scrolled, only containers whose own
  box stayed where it was count, since a list's scrolling can carry
  others along, as chips in a header that collapses. Taps are not
  checked this way: a tap may rightly change the layout.
- **TalkBack's actions.** The recorder now reads TalkBack's log lines
  for actions it performed on views (TalkBack 17.1 wording, at log
  level Debug or Verbose). When TalkBack asked the app to bring a view
  on screen, or to scroll one, after the latest input, the stop quotes
  it, with the view's class and view id and whether the app accepted,
  and says this is TalkBack moving its focus to a view not wholly on
  screen, as it would for any user (inference from the order of the
  log and the trees). Without such a line the stop is made from the
  trees and events alone.
- **Rule A, move it back.** When testing on a screen stopped because a
  container's content moved, and the phone is then in the same window
  with a shape not seen before, the explorer moves that container's
  content back once to where it was when testing began, as mapping
  does, and places the phone again. This holds for screens and
  overlays, whether or not their own mapping found a container. The
  tester is asked only if the screen is still not found. The move back
  is setup, not test evidence, and its inputs are listed in the
  recording's markers.
- **Not covered.** A stop on a segment further down is not moved back
  by this rule. When the screen's shape did not change, the remaining
  methods still run on the moved layout, as before.
- **Tests.** On a synthetic screen, a page that fills the window holds
  a map and a panel, and mapping cannot move the page. At the first
  TalkBack swipe the app slides the panel up with only content change
  events, shows a row of options, and TalkBack's log has
  ACTION_SHOW_ON_SCREEN. Testing stops at swipe 1, quotes the action,
  sends no later swipe, and the explorer moves the panel back and
  finds the screen without the tester. The same holds without
  TalkBack's line, and a panel whose own box slides is stopped at its
  swipe too. A TalkBack log line is read into its action, view class
  and view id. An older test of a Tab that moved a page's content now
  expects the new stop, not the picture stop.
- **Mutations.** Of 9 mutations, 7 fail a test: checking taps instead
  of focus input, quoting the wrong actions or those before the
  latest input, not carrying the stop to the explorer, not moving the
  content back, counting only boxes that stayed, and not leaving out
  the mapped list (54 tests fail). Two survive, each on a path no test
  reaches, not equivalent: counting a box that moved after the mapped
  list scrolled (no test has a list whose scrolling carries another
  container), and leaving out areas the quiet watch saw changing (no
  test has a self-moving area over a container whose content moves).

### As built: slice 42, Stop heeded on screens of many alike nodes (2026-12-14)

Run 165052 at 54a693c, on a real app on a phone running Android 17,
stopped responding in the TalkBack swipe pass on a page with a map.
Neither the exploration's Stop nor Stop recording ended it, and the
recorder had to be closed.

- **The hang (observed in the recording, a stack snapshot and a
  replay of the recorded tree).** The page's tree had 766 nodes, 676
  of them map markers with the same description, all in one item of a
  scrolling container. The swipe pass's right swipes did not return to
  the start, so the recorder went to put the focus back by touch. To
  do that it works out a stop key for every node on screen. For a node
  that shares its identity, the key compares the node's item with the
  item of every other node sharing it, and each comparison walked the
  whole item again, scanning the whole tree at every level. Replaying
  the recorded tree took about 5 ms for an ordinary node and about 3.9
  seconds for a marker, so about 44 minutes for one look at the
  screen. The recorder's input stopped at about 1623 seconds into the
  recording. Old: the stop key rule dates from earlier slices. Not
  caused by slice 41; the page was first reached after it.
- **Stop not heeded (checked in the code and the stack snapshot).**
  Stop is checked between steps, and this work had none, so Stop
  waited for it. Stop recording waited, with no end, for the stopped
  exploration to end. Old.
- **The rule.** What is known of each tree read is worked out once:
  its nodes by place, each node's children, the nodes sharing each
  identity, each item's words, and each node's item and stop key. The
  item's nodes are found by walking down from it. Keys are worked out
  again when the quiet watch changes, since keys depend on it. While
  the screen is under test, working out a new stop key heeds Stop,
  also between the nodes that share an identity. Once the screen's
  input has ended, the report is made without it.
- **Stop recording.** Stopping a recording waits up to 10 seconds
  after Stop for the exploration to end. If it has not ended by then,
  the recording notes that and stops without waiting; a fault the
  exploration ends with later is observed. This is a grace after the
  tester's own Stop, not a limit on the run.
- **Checked on the recorded tree (sandbox only, not committed).** One
  look at the whole screen now takes about half a second. On every
  ordinary node and every twentieth marker, the new keys are the same
  as the old ones.
- **Tests.** A synthetic screen has 600 nodes with one description,
  several layers down in one item of a scrolling container, under a
  layer that takes taps, as on a map. The swipe pass ends with the
  same result as without them. Stopped during the pass, or a little
  after the start, the investigation stops and its report is still
  made. With the old rule the pass had not ended after 10 minutes.
  A wait helper test checks that a stopped exploration is waited for
  only for the grace, that a fault within the grace is still raised,
  and that a later fault is observed.
- **Changes that survive the tests.** Each speed change alone is
  enough on the synthetic screen, so dropping one memo, or the Stop
  checks inside the key with it, still passes. Clearing Stop for the
  report has no effect today, as no report step works out a new key.
  Renewing the keys when the quiet watch changes is reached by no
  test. Changing the order of an item's nodes, or counting a node's
  place in it from the end, changes the words of a key but not which
  stops are told apart.

### As built: slice 41, Back to a screen further down the way back (2026-12-14)

Run 100420 at 07e678e, on a real app on a phone running Android 17,
found 24 screens and went further than before, but stopped to ask the
tester to return to the first screen from a page opened from the
app's menu.

- **The stop (observed in the run's notes and trees).** The page's
  testing finished. The route to the next page of the menu was two
  steps: Back on the page, expecting the menu, then a tap on the next
  item. Earlier in the run, Back on that page had gone to the first
  screen, not the menu, so the route declined to send Back and asked
  the tester. No input was sent and no event came in the 6 seconds
  before the prompt.
- **The missing rule (checked in the code; the step count matches).**
  Where Back on a screen went elsewhere, the route already uses a
  control known to reach a screen further down the way back, such as a
  close button to the first screen, and goes on from there. A Back known
  to reach such a screen was not used that way. This page has no
  control back of its own, so nothing was left to try. Old: that rule
  dates from slice 37. Not caused by slice 40, which
  worked in this run: two screens' Home buttons now lead to the first
  screen (observed in the report).
- **The rule.** When Back on a screen went somewhere other than the
  screen below it on the way back, and every Back sent there went to
  one screen further down, the route sends Back, expects that screen,
  and goes on from there, as it does with a known control. The nearest
  screen further down is taken, and at the same screen a known control
  is taken before Back. Back that went to more than one screen, or left
  the screen in front, is not used this way, and Back is still never
  sent on home.
- **Tests.** Synthetic graphs check that a page whose Back went to the
  first screen is left by Back, expected there, with the route going on
  through the screens from there; that the nearest screen down is taken,
  Back to it over a control to one further down; that a control is
  taken before Back to the same screen; and that Back that went to two
  screens, stayed on the page, or went where the way back expects keeps
  the usual step. A walk of a menu with three pages whose Back goes to
  the first screen finishes every screen without the tester, with Back
  on a page taken as a route step to the first screen. All 6
  changes undoing parts of the rule fail a test.
- **Limits.** A Back seen once is taken as where Back goes on that
  screen. If an app sends Back elsewhere later, the route goes on from
  wherever it arrives, as after any unexpected arrival.

### As built: slice 40, empty lists left out of a screen's shape (2026-12-13)

Run 212749 at 2b281ac, on a real app on a phone running Android 17,
explored the two menu items slice 39 fixed as screens and reached the
screen behind a list row. It then stopped to ask the tester to go to
the first screen from an overlay, and could never match it.

- **The stop (observed in the trees).** A screen's home button led
  back to the first screen. The tree read there lacked two nodes the
  first screen's first tree had: a frame that holds an area for notices
  and, inside it, an empty list, with no rows, no children reported by
  Android and no words. Neither shows anything to the user. So the
  recorder took the first screen as a new one, and the rule for a
  layer covering most of the screen made it an overlay of the screen
  the button was on. Back there did nothing, and the tester prompt
  asked for a tree the app was no longer showing. A second screen's
  home button met the same problem. Old: the shape has always counted
  every node.
- **Checked.** With the frame and the empty list left out, the first
  screen's first tree and the tree after the home button have the same
  shape.
- **Not caused by slice 39 (observed).** The menu items it fixed were
  explored as screens, and the route reached the row's screen.
- **The rule.** A screen's shape leaves out every empty list, and every
  node above one that holds nothing else. An empty list is a scrolling
  container or collection with no nodes below it in the tree, which
  Android also reports as having no children. A node above holds
  nothing else when every node below it is left out this way. None of
  them may have words (text, description, hint, pane title, state or
  tooltip) or a tap, long press, context, check or typing action of its
  own, and a node at the top of the tree stays. The rule runs after
  nodes below a drawing surface are left out (slice 38).
- **Replay (checked).** All the app's trees from this run, run through
  the new rule: the first screen's first tree, its tree after the first
  home button and the tree after the second have one shape. Other
  trees that now match are the same screens with and without the same
  empty area. One is a frame of about 100 ms while a tab change was
  drawn, which showed the first tab's content with the next tab's
  empty area, so matching it to the first screen is right by what it
  shows. No tree of the next tab with its content loaded matches the
  first screen. The trees stayed out of the repository.
- **Tests.** Synthetic trees check that a screen with an empty list in
  a frame has the same key as without it, is not a change in the
  window, and is found in the graph as the same screen; that two
  frames deep and a scrolling container with nothing in it are left out
  too; that a frame holding a button as well stays, without the empty
  list; and that these stay: a list with an item, a list Android says
  has children the tree does not hold, a list with words, a frame with
  words, a frame that can be tapped, a list that can be checked, a list
  at the top of the tree, and a node with nothing below it that is not
  a list. All 10 changes undoing parts of the rule fail a test.
- **Limits.** Two screens that differ only by an empty list count as
  one. A list whose children were not read stays in the shape, by
  Android's child count, so a tree read before its rows were filled in
  can still differ from one read after.

### As built: slice 39, a control that changed, a panel that closed, and rows told apart by their words (2026-12-13)

Run 184057 at 7410c08, on a real app on a phone running Android 17,
no longer opened the same overlay again, but it stopped to ask the
tester to return to the first screen, and three screens reached from
rows of one list were never explored. The screens the report lists
more than once are expected: the app's menu is opened once for each
of its items, because Back from each item's page goes to the first
screen, and the first screen took three visits because swipes slid
its sheet, which the recorder put back each time (**checked** against
the first tree of each screen).

- **The stop (observed in the trees).** A menu item closed the menu:
  the menu's branch left the tree, and a new floating button took the
  place of the one that opened the menu. The rule for a new branch
  drawn over content that stayed, after a window state change, took
  that lone button as a panel, so the item's page became an overlay of
  the menu. As an overlay, the mapping of its list did not record the
  list as its layout target, so when a TalkBack swipe slid the sheet,
  the check for content that moved had nothing to compare and the
  recorder asked the tester. A second menu item was misjudged the same
  way. Old: the rule dates from slice 23.
- **Back on a tab (observed in the trees).** The tab return tapped the
  tab selected before only when the tab reached had been found from
  the screen it was reached from. A tap from one known tab to another
  sent Back instead, which left the tabs for the first one, stopped
  testing and forced a route, four times, with false lines saying Back
  went to the wrong screen. Old code, reached more often now that
  slice 38 takes checked rows as tabs.
- **Rows not found again (observed in the trees; that the tapped
  control was the row is inference from the tap point being the row's
  centre).** Four rows of one list are clickable groups with no id,
  text or description of their own; their words are on a child. A
  route finds a control again by its one matching node, so with four
  alike it gave up after two tries each. Old.
- **Rule 1, a control that changed.** A new branch over content that
  stayed must hold at least one node below its root. A lone new node,
  such as a button that took another's place, is a control that
  changed, not a panel, whatever it is drawn over and however large it
  is.
- **Rule 2, a panel that closed.** When a screen is reached from an
  overlay and the overlay's panel node is no longer shown in the new
  screen's tree, the tap closed the panel, so a panel or tab that came
  is over or beside the screen the panel was over, not the panel. The
  report says so, as observation from the tree. If the new screen is
  that screen itself, it takes no relation. A screen with no tree of
  its own recorded says nothing about the panel.
- **Rule 3, the tab return.** A tap the tab rule judged a move to
  another tab is returned from by tapping the tab that tap's own trees
  say was selected before, whether the tab reached was found before or
  is the first tab, on the way here. Back is not sent.
- **Rule 4, words below a row.** A control kept for a route also keeps
  the words below it when it has none of its own: the text, else the
  description, of each node below it, in tree order, as TalkBack
  reads such a row. To find it again, the one node with its class, id,
  text and description is taken as before; only when more than one has
  those is the one with the same words below it taken. Two with the
  same words are not guessed between.
- **Replay (checked).** This run's own trees, run through the new
  rules: the two menu items that closed the menu are no longer
  overlays, the menu and a panel opened from the first screen still
  are, a tap from the second chip to the third is a tab with the second
  as the way back, the menu's panel is found in the tree before the
  tap and not after, and a list row is found by its words and not
  without them. The trees stayed out of the repository.
- **Tests.** Synthetic trees check that a lone new button over content
  that stayed, after a state change, is not a panel, nor a lone node as
  wide as a branch, while the same button with a node below it is; that
  a sheet reached from a menu the tap closed is over the screen the
  menu was over, with the signal, while one reached with the menu still
  open is over the menu, and one with no tree recorded stays over the
  menu; that rows alike but for their words are told apart by them, in
  another order, but not without words, with words no row has, or with
  two rows of the same words, and that a row alone is found even when
  its words changed. A walk of three tabs returns from the second to
  the third and to the first by tapping the second, with no Back.
  Of 14 changes undoing parts of the rules, 13 fail a test. The
  other, leaving the words off the tab to tap back, changed nothing,
  because the tab rule already needs that tab to be the only node of
  its kind, so it was taken out.
- **Limits.** Back on an overlay opened after the menu closed may still
  be expected to return to the menu if the app keeps it that way;
  Rule 2 assumes the panel's closing means Back does not reopen it.
  Words below a row change when its child text changes, as a time or a
  count does, which is why they are used only to break a tie between
  rows otherwise alike.

### As built: slice 38, drawn content, checked tabs and the same panel over other screens (2026-12-13)

Run 172850 at 5e71f88, on a real app on a phone running Android 17,
stopped to ask the tester to return to the first screen while the app
was already on it. The report also listed more screens and overlays
than the app has.

- **The stop (observed in the trees).** The model proposed a map
  provider's logo on a map as a target. The touch pass's tap on it
  reached the map, which dropped a pin and opened a place panel. Back
  closed the panel, but the pin stayed. The first screen's tree with
  the pin differed from its tree without by one node, a marker not
  important for accessibility, below the map's TextureView. So the
  recorder took the first screen as a new screen, reached by Back from
  the panel. Its route to the panel then sent Back twice on what was
  the first screen, which the app ignored, and it asked the tester for
  the first screen, which the tree could never match while the pin
  stayed.
- **The status bar (checked).** Not a cause. The status and navigation
  bars are separate system windows, never part of the app window's
  signature, and the screen-change check leaves the windows above the
  app out.
- **Extra overlays (checked in the trees of run 151356).** The app's
  menu opened over each of three screens beside each other had the same
  part of the tree each time: the node with Android's dismiss action
  and everything under it. An overlay's signature is the whole window,
  so each was a new overlay, tested again.
- **Tabs taken as child screens (checked).** The row beside those
  screens is three radio buttons. Android reported them all selected
  or none, and moved its checked state to the one tapped. The tab rule
  looked only at the selected state, so each was a child screen, and
  the report called one an item screen of a list.
- **Old or new (checked).** All old. Signature matching and the tab
  rule were unchanged by slices 33 to 37, and run 151356's trees also
  have the marker nodes.
- **Rule 1, drawn content.** A screen's shape leaves out every node
  below a drawing surface: a node whose class, by its last part, ends
  in TextureView or SurfaceView. Such a view cannot hold child views,
  so a node below it is the app's own description of something drawn
  on it, such as a marker on a map or a point on a chart, which comes
  and goes with the data, like a list's items. The surface itself stays
  in the shape.
- **Rule 2, checked tabs.** The tab rule is tried first with Android's
  selected state, as before, then with its checked state, counted only
  for an item Android reports as checkable. The tapped item was not
  checked, exactly one sibling of the same class under the same parent
  was, after the tap the tapped item is checked and that sibling is
  not, and the parent stayed in place. Check boxes that stay checked
  together are not tabs.
- **Rule 3, the same panel.** An overlay notes the shape of its panel's
  own part of the tree: the node the panel was recognised by and every
  node under it, when that is more than one node, because a lone
  node's role says too little to tell one panel from another. A new overlay whose panel has the same shape as an
  overlay found before, in the same window parts, is that overlay
  opened over another screen. It keeps the earlier overlay's number,
  is named after it ("Overlay 2 over Screen 4"), is not counted again,
  and is not investigated, because its controls were tested on the
  first one. The report says so, as inference from the trees. It is
  still a node of its own, because Back from it goes to the screen it
  was opened over.
- **Tests.** Synthetic trees check that a marker below a TextureView,
  a SurfaceView or a GLSurfaceView leaves the signature, the
  screen-change check and graph matching unchanged; that the surface
  itself and a node beside it still count; and that the same node
  below an ordinary view is still a change. A row of radio buttons
  whose check moves is a tab row, all selected or none, with the one
  checked before as the way back; check boxes that stay checked,
  tapping the one checked already, and checked items Android does not
  report as checkable are not. The same panel over a second and a
  third screen is the first overlay, with its number, not a route
  target, with the next screen numbered on; a panel with another shape
  is an overlay of its own, and so is the same panel in a window with
  another title, and a panel recognised by a lone node of the same
  class as another's. Of 18 changes undoing parts of the rules, 16
  fail a test. Two checks they found to be no-ops were taken out: one
  that the earlier overlay was not itself one found again, which the
  order the overlays are kept in already ensures, and one that the
  panel's part was not the whole tree, which only an identical tree,
  and so the same overlay, could match.
- **Limits.** A map library that places its markers outside its
  drawing surface's part of the tree is not covered by rule 1. Rule 3
  applies only to a panel recognised by a node; one found by its new
  nodes together has no part of its own. It assumes a panel's controls
  behave the same whatever screen is behind it; that is inference, and
  a panel whose controls depend on the screen behind would be tested
  only once.

### As built: slice 37, a route off a screen by a known tap further down (2026-12-13)

Run 151356 at ccc2964, on a real app on a phone running Android 17,
stopped to ask the tester after it had found and investigated many
screens. The fault was in the route, not in screen testing.

- **What happened (observed in the recording and the report).** A tap
  on a menu item, with the menu open over a screen further into the
  app, opened a sign-in prompt the recorder had met before. Back on the
  prompt left it in front, as it had on its first visit. The recorder
  placed itself on the prompt along the way it was first found, with
  the app's first screen, a menu and the prompt as the screens it came
  through, and planned a route of Back to the menu and then a tap. The
  route refused that Back, because Back on the prompt was known to stay
  there, and asked the tester.
- **The way out it knew (observed in the recording).** On the prompt's
  first visit, the touch pass had tapped its close button, and the tap
  had gone to the app's first screen, which the graph recorded with the
  control. A return looked only for a known tap to the screen directly
  below, the menu, and there was none.
- **Old or new (checked).** Old. Run 161515 had the same refused Backs
  and the same screen left unvisited behind the prompt, before slices
  33 to 36.
- **The rule.** When a route has to leave a screen on which Back is
  known to go somewhere other than the screen below, and no tap on it
  is known to reach the screen below, it takes a tap known to reach a
  screen further down the way it came, the nearest such screen first.
  A tap known to reach the screen directly below is still taken before
  one further down. When the screen it reaches is among those the
  route shares with the way to its target, the route goes on forward
  from there. Otherwise it goes on down from that screen in the usual
  way, by Back or a known tap. On arrival at a screen further down,
  the recorder takes every screen above it off the screens it came
  through, as it did for one step down.
- **Tests.** An exploration test has a prompt reached from a menu and
  again from another screen, whose Back stays on it and whose close
  button goes to the app's first screen. Found again, it is left by the
  close button, the route goes on from the first screen, the tester is
  never asked and every screen is investigated. Graph tests check
  that with no known tap the first step is still Back; that the route
  takes the close button and then goes forward; that the nearest
  screen down is chosen; that a tap to a screen further down than the
  route needs is followed by Back from there; and that a tap to the
  screen directly below wins. Two more check that a screen whose Back
  returned is still left by Back, and that a tab is still left by the
  tab selected before. Of 12 changes undoing parts of the rule, 11 fail
  a test. The twelfth, leaving out the step that ends the return once
  the tap has reached a screen the route shares, behaves the same,
  because the loop ends there in any case.
- **Limits.** The rule uses only taps already recorded with their
  control; a screen with no known way off still needs the tester. A
  route's tap step adds a second edge for the same tap, because an
  edge compares the screen it expected and a tap stores none. That is
  old and changes no route; it is not fixed here.

### As built: slice 36, the swipe count and the segment a target was tested on (2026-12-13)

Run 140823 at 27814bf, on the fixture's Products screen on a phone
running Android 17, verified every target of every segment by every
method. Filter was reached by the swipe right after the pass from Sort,
the first stop the left swipes reached (event 638, tree 338), so slice
35 works on the phone. The report showed two faults.

- **Swipe count (observed in the report, checked in the code).** The
  pass summary said "70 swipes completed; 69 focus stops observed". The
  swipe right after the pass was added to the focus stops but not to
  the swipes, so 71 swipes were sent. New: slice 35 caused it. The
  rule: the pass's total counts every swipe sent, the swipe right after
  the pass among them. A touch that does not put the focus on the first
  left stop sends no swipe and adds none.
- **The segment a target was tested on (observed in the report).**
  Products 12 to 14, seen more whole on segment 2, were listed under
  Tested on another segment with that segment named, and their table
  rows said "On segment 2", but their details said "Not tested for this
  proposal" for each method. Old: every report since segment testing
  was built. The rule: for a target that is the same as one seen more
  whole on another segment, the details say for each method "Tested on
  segment N, where the same target was seen more whole, so its results
  are given there." This holds on every segment, the first and those
  further down.
- **Tests.** The six cases of slice 35 now also check that the pass's
  total is the number of swipes sent. The segment test checks the
  details sentence for a target tested on another segment, and that a
  target tested on its own segment has none. Of 7 changes undoing parts
  of the rules, 7 fail a test. The report document, in the Windows app,
  takes its sentence from the summary code the tests reach; that it
  uses it is checked by compiling, not by a test.

### As built: slice 35, a swipe right from the first left stop (2026-12-13)

Run 130511 at 9cdfbd6, on the fixture's Products screen on a phone
running Android 17, verified 14 of the first segment's 15 targets by
every method and every target of segments 2 to 5. Filter was not
reached by TalkBack swipes.

- **Evidence (observed, from the events and trees).** The last Explore
  by Touch point left TalkBack's focus on Filter, so the swipe pass
  started there. Swipe 1, right, moved the focus nowhere. The left
  swipes went to Sort, Products 15 down to 1 and the "Products"
  heading bar, where swipe 19 moved it nowhere. The right swipes went
  from the heading bar through Products 1 to 50, and swipe 70 went from
  Product 50 to the heading bar again, not to Sort. The heading bar was
  where the right swipes began, so the pass took swipe 70 as reaching
  no new stop and ended without coming back to Filter.
- **Cause (observation and inference).** TalkBack's order going right
  is not its order going left reversed here. In the tree the list comes
  first, then the heading bar, then Sort and Filter; going right from
  the list's last item TalkBack goes to the heading bar, as that order
  says, but going left from Sort it goes to the list's last shown item
  and from Product 1 to the heading bar. Why TalkBack does this is not
  known, and whether a further swipe right from the heading bar would
  go round the list again or on to Sort was not tested.
- **Old or new.** Old: run 173704 ended its swipe pass the same way,
  after 70 swipes, with Filter not reached.
- **The rule.** When the right swipes end without coming back to the
  starting focus (and not because they ended in a list judged to keep
  loading), the recorder puts TalkBack's focus by Explore by Touch on
  the first new stop the left swipes reached, which comes before the
  starting focus going left, and sends one swipe right. When that
  swipe goes to the starting focus, it is reached by swipe, credited
  as the swipe right after the pass from that stop. Otherwise the pass
  summary says where the swipe went, or that it went nowhere, or that
  the touch did not put the focus there or the stop was not shown, so
  no swipe was sent. The touch credits nothing.
- **Limits.** One swipe is sent, from one stop. A first left stop that
  has scrolled off the screen is not scrolled back to; the summary
  says it was not shown. Whether a loop in TalkBack's order keeps Sort
  and Filter from right swipes is not judged; the summary gives what
  the swipes reached, as evidence.
- **Tests.** One theory of six cases: the swipe from the first left
  stop reaches the starting focus; it goes elsewhere; it goes nowhere;
  the touch does not put the focus there, so no swipe is sent; a
  consistent order brings the right swipes back, so no check is made;
  and the first right swipes move on past the start and the left
  swipes skip it, so the first left stop, not the first right one, is
  touched. Of 9 changes undoing parts of the rule, 8 fail a test. The
  other, marking the start reached for the later sweep against content
  that moves by itself, is not reached by these tests. One earlier test,
  whose right swipes also did not come back to the start, now expects
  the check's touch; its fixture puts the focus elsewhere, so no swipe
  is sent.

### As built: slice 34, a move back that ends against the list's end (2026-12-13)

Run 184433 at d03e7b9, on the fixture's Products screen on a phone
running Android 17, mapped 5 segments and tested segments 1 to 4.
Segment 5 was not tested: the report says the recorder could not scroll
the list back to where mapping read it.

- **Evidence (observed, from the trees).** Trees 75 and 76, read for
  segment 5, show the list's last shown row at position 49 of 50 rows,
  and the list offers to scroll back but not forward. Tree 74, read
  just before, shows row 49 but still offers to scroll forward.
- **Cause (inference, from the code and the trees).** Segment 5 had
  the list at its end. Slice 31 ends a move back against the list's
  edge only for the list's start, so the drag towards segment 5 was
  sent the distance and, as slice 31 found for the start, could stop
  a pixel short, which is not back.
- **Old or new.** Old: the gap was left by slice 31, which handled the
  start only.
- **The rule.** Slice 31's rule now holds for both edges. A list shows
  it is at its end when Android offers to scroll it back but not
  forward, gives its row count (column count for a list that scrolls
  sideways), and the highest item position shown is the last. When the
  place a list is brought back to had it at its end, the drag towards
  it is sent a shortest drag further, so the end stops it exactly
  there, and the list is back when it is against that end again or
  its items are exactly where they were. A move back that would need
  no drag, a single scroll action, is allowed to finish at that end.
  Mapping's own way back to the screen as first seen keeps the start
  only, as mapping goes forward from there.
- **Limits.** A list that does not give its row count and item
  positions, or that offers no scroll actions, does not show it was at
  its end, so its move back is as before. A list whose actions lag its
  position (still offering forward at its end, as tree 74 did) is not
  taken as at its end until a later read agrees. Whether this lets
  segment 5 be tested needs a phone run.
- **Tests.** One theory of four cases, each a list that gives its item
  positions with testing at its end: a move back ends at the end with
  one drag of 247 pixels; a list that gives no rows is sent the
  distance and left a pixel short; testing 20 pixels short of the end
  is sent the distance and left a pixel short; and a move back that
  needs no drag ends at the end with one scroll action. Of 7 changes
  undoing parts of the rule, 4 fail a test. The other 3 are not reached
  by tests: two change only a list pulled past its end, which the test
  list does not allow, and one changes only a list that offers no
  forward action while its last item is out of view, which the test
  list does not produce.

### As built: slice 33, a fresh tree read before a point is skipped (2026-12-13)

In run 184433 at d03e7b9, Explore by Touch skipped 10 of 15 points on
segment 1 of the fixture's Products screen: 8 products as "the
starting Android match could not be uniquely reverified at this point"
and Sort and Filter as "the Android touch targets at this point changed
or were not unique".

- **Evidence (observed, from the trees).** All 10 skips came at about
  69.6 seconds into the recording with no input sent between them, all
  judged on tree 122. Tree 122 was the only bad read: trees 123
  onwards, from 70.9 seconds, during the swipe pass, agree with the
  start again.
- **Cause (inference, from the trees and the code).** Each point was
  judged on the latest tree read. With no input sent, no new read
  came, so one bad read decided every point that followed it. The fix
  after run 162208 handles a bad read like this, but only for swipe
  focus stops.
- **Old or new.** Old: points were always judged on the latest read
  alone.
- **The rule.** Before Explore by Touch or direct touch skips a point
  because the tree read did not agree with the start (the match could
  not be reverified, the touch targets changed, or the point was
  covered or outside the app), the recorder asks Android to read the
  app again, where it can, and judges the point on the fresh read. If
  the fresh read agrees, the point is tested and its details say the
  read in use did not agree and the fresh one did. If it does not
  agree either, the point is skipped as before, with a note that the
  fresh read did not agree. Each read is asked about once: points
  judged on a read already rechecked are not asked again.
- **Limits.** Where Android cannot be asked for a read, or no newer
  read comes, the point is judged as before. A fresh read can be bad
  too; the point is then skipped, as before. A direct touch point that
  was covered or outside the app keeps its old handling when it is not
  rechecked.
- **Tests.** One theory of five cases: a fresh read that agrees lets
  the point be tested, one that does not keeps the skip, no way to ask
  keeps the old skip, a direct touch point recovers, and no newer read
  keeps the skip. Of 8 changes undoing parts of the rule, all 8 fail a
  test.

### As built: slice 32, where Tab started in a list (2026-12-11)

Run 173704 at d03e7b9, on the fixture's Products screen on a phone
running Android 17, sent Tab 1 to Product 13, so the Tab pass never
reached Products 1 to 12. Run 184433 at the same build, with the app
force stopped and opened during the recording, sent Tab 1 to Product 1
and reached all 15.

- **Evidence (observed, from the recordings).** In run 184433 no tree
  read before Tab 1 shows input focus or a selected row; Tab 1 gave the
  list input focus and selected its first row, the first list event
  with an item index. In run 173704 the list had input focus from the
  recording's second second.
- **Cause (inference, strongly supported, from Android's ListView code
  read from the phone).** A list chooses where the first key goes from
  its own state: an item it remembers from earlier touch, selection or
  focus, the item nearest where input focus came from, or else the first
  item wholly inside its padding. Run 173704's Product 13 came from use
  of the app before the recording.
- **Old or new.** Old: the report never said where Tab started.
- **The rule.** When Tab 1 reaches a verified stop that is a list item
  with other items of the list shown on screen before it, the Tab
  summary says the pass started partway into the list, names the item
  and how many shown items came before it, says what had input focus
  just before Tab 1, explains that the start is the list's own choice
  (inference from Android's list code), and says whether later Tab keys
  reached those earlier items. The list is the node with input focus
  where the key moved a list's selection, and otherwise the nearest
  node holding the stop that scrolls or that Android reports as a
  collection. Its items are its shown children that a Tab key could
  stop on: for a selection, those Android gives an item position, where
  any has one; for input focus, those holding a node that can take it.
  Only Tab 1 shows the start: when Tab 1 reached no verified stop,
  nothing is said.
- **Limits.** The report says where Tab started; it does not move the
  start. Items scrolled out of view before Tab 1 are not counted.
- **Tests.** One theory of six cases: a list that already had input
  focus and selects its third item (both earlier items not reached), a
  pass from the first item (no note), a pass that comes round to the
  earlier item (reached), a first key with no verified stop (no note),
  rows that take input focus with a heading row that cannot (only the
  focusable row counts), and a first stop outside the list (no note).
  Of 8 mutations, 7 fail a test; the one left is equivalent (keeping
  the screen read before each key rather than the first, which only
  Tab 1 uses).

### As built: slice 31, a move back that ends against the list's edge (2026-12-11)

Run 132140 at a55b895, on the fixture's Products screen on a phone
running Android 17, tested segments 2 to 5: slice 30 did its part, and
each drag moved the list the length it was sent less Android's 20 pixel
touch slop. Segment 1, the screen as first seen with the list at its
top, had every direct touch skipped.

- **Evidence (observed, from the report).** All 14 products were
  skipped as "the starting Android match could not be uniquely
  reverified at this point", and Sort and Filter as "the Android touch
  targets at this point changed or were not unique". The move back
  before direct touch took 7 inputs and said the items were where they
  were. The report does not list that move back's steps.
- **Cause (inference, from the code, not confirmed on the phone).**
  Before slice 30, the fling carried every drag back into the list's
  top, and the edge stopped it exactly where testing began. Now a drag
  lands where it was sent, give or take a pixel. The move back ends
  once the items are within 1 pixel of where they were, but direct
  touch checks each target against the tree as testing began, bounds
  and actions included. A list a pixel from its top has its items a
  pixel off and offers to scroll back, so no target matches. Sort and
  Filter sit over the list, so the list is a target under them too.
- **Old or new.** New, caused indirectly by slice 30: the fling hid it.
- **The rule.** When the place a list is brought back to had it at its
  own start, as Android showed then (its first item in view by the item
  positions, and the scroll action forward offered but not back), the
  drag towards it is sent a shortest drag further than the distance, so
  the list's edge stops it exactly there. The list is back only when it
  is against its edge again or its items are exactly where they were,
  not merely within the pixel. This holds for the move back during
  testing and for mapping's own way back to the screen as first seen,
  so testing starts with the list against its edge too. Elsewhere in a
  list, drags are sent the distance, as before.
- **Limits.** A list that does not give its item positions, or offers
  no scroll actions, does not show it was at its start, so its move back
  is as before. Putting a sliding panel back after a layout change is
  unchanged. A drag into the edge can pull a list past it, which Android
  lists spring back from. Whether this clears the skipped direct touches
  needs a phone run; the Tab pass missing Product 1 may have another
  cause.
- **Tests.** Four, each with a list that gives its item positions: a
  move back from 200 pixels down, every drag stopping a pixel short,
  ends at the top with one drag of 247 pixels; a move back to 100
  pixels down is sent the distance and left the pixel short; a list
  input left a pixel from its top is brought back with one drag; and
  mapping's way back ends against the edge. Undoing each part of the
  rule fails at least one of them.

### As built: slice 30, a held finger that stops the fling (2026-12-11)

Run 113342 at a01a9bc, on the fixture's Products screen on a phone
running Android 17, left segments 2, 3 and 4 untested. Slice 29 did
its part: on segment 4, step 9 sent 294 pixels for 442, allowing for
the 148 that drags up had taught, where the drag the list's end cut
short at step 6 would have made it 335.

- **Evidence (observed, from the report's setup steps).** Every drag
  moved the list about 146 pixels further than it was sent, whatever
  its length. The drags came within 2 to 6 pixels of where mapping read
  each segment several times, but never within the 1 pixel the check
  allows, and each return ended once two drags came no closer than the
  closest. On segment 4, 375 pixels before the list's end, the shortest
  drag allowed, 265 pixels, moved the list about 410, so from the end
  every drag back went past.
- **Cause (checked against Android's source, not on the phone).** The
  phone app holds the finger still for 300 ms before lifting, so the
  list is not flung. Android's gesture injector sends a touch move only
  when the finger's position changes, so a finger held quite still
  sends none
  ([MotionEventInjector](https://android.googlesource.com/platform/frameworks/base/+/refs/heads/main/services/accessibility/java/com/android/server/accessibility/MotionEventInjector.java)).
  Android's velocity tracker drops the speed when the lift comes more
  than 40 ms after the last move
  ([VelocityTracker](https://android.googlesource.com/platform/frameworks/native/+/refs/heads/main/libs/input/VelocityTracker.cpp)),
  but Android's ListView works out its fling before it gives the lift
  to the tracker
  ([AbsListView](https://android.googlesource.com/platform/frameworks/base/+/refs/heads/main/core/java/android/widget/AbsListView.java)),
  so it flings at the speed of the drag's last moves. The drags are
  timed so the finger always moves at the same speed, so the fling, and
  the extra, is the same for every drag: **inference** that this is the
  146 pixels.
- **Old or new.** Old: the hold has been silent since the drag was
  added in slice 1. Nothing in slices 28 or 29 changed it.
- **The rule.** While it is held, the finger moves 1 pixel across the
  drag and back: sideways for a drag up or down, up and down for a drag
  sideways. Android is sent touch moves throughout the hold, and none of
  them moves along the drag, so the speed along the drag at the lift is
  nothing, whatever the view does with the lift. Content that moves
  only along the drag does not move with the wobble.
- **Limits.** Not tested on a phone, and the phone app is built only on
  Windows, so the change is not compiled here. A view that answers a
  move across its axis, such as one that scrolls both ways, can move by
  the pixel. A list may still not follow the finger exactly, such as by
  its touch slop, which the drags' learnt difference allows for. The
  1 pixel check and the shortest drag are unchanged.
- **Tests.** None: the repository has no tests that run the phone app's
  code, and its gestures can only be checked on a phone. The phone app's
  version code is the commit count, so this build's recorder offers to
  update it.

### As built: slice 29, a drag the list's end cut short (2026-12-11)

Run 090917 at 462f58f, on the fixture's Products screen, tested
segments 2, 3 and 5 but left segment 4 untested: the recorder could not
drag the list back to where mapping read it.

- **Evidence (observed, from the report's setup steps).** Every drag
  on the screen moved the list about 146 pixels further than it was
  sent (from about 140 to 157). On segment 4, a drag up of 1570 pixels
  moved the list 1721, so drags up were learnt to go 151 further. With
  151 pixels left and the 151 allowed for, nothing was left to send, so
  a drag further from the start came first: up 265 pixels. It moved the
  list only 220, as the list reached its end there: segment 5, placed
  371 pixels past segment 4, is the list's end, and 151 plus 220 is
  371. That drag overwrote what drags up had taught with 45 pixels
  short. The drags after it went past one way and then the other, and
  the move ended after 5 inputs, two drags towards the start no closer
  than the closest.
- **Old or new.** Old: the drag further from the start has taught the
  difference since that drag was added, before slice 28. Slice 28 did
  not touch it.
- **The rule.** A drag further from the start teaches its way's
  difference only when the list does not then show it is at its end
  that way (`AtEdgeWay`): it no longer offers the scroll action that
  way while still offering the other, as Android lists do at an end.
  Otherwise the end may have cut the drag short, and it teaches
  nothing, so what drags that moved freely taught is kept. Away from
  an end it teaches as before, so content whose drags carry on a
  different amount each time, such as a sliding panel, still learns
  from it.
- **Limits.** A list that offers no scroll actions, or keeps offering
  the action at its end, shows no end, so a drag the end cut short
  there still teaches the wrong difference. That Android's list dropped
  the forward action at its end on segment 4 is **inference** from how
  Android lists behave; the report does not list the actions. Not yet
  tested on a phone. A first, stricter rule, that a drag further from
  the start never relearns a way already learnt, broke a sliding-panel
  test whose drags carry on a different amount each time, and was
  dropped.
- **Tests.** A list of 30 items, every drag carrying it 30 pixels past
  the finger, returned to 60 pixels before its end: the first drag
  back goes 30 past, the drag further from the start meets the end and
  is cut short, and the drags after it still allow for the 30, so the
  list ends where testing began after 5 drags. Of 4 mutations, 3 fail
  a test: learning from the drag at the end anyway, reading the end the
  wrong way round, and never learning from a drag further from the
  start. The fourth, taking a list that offers no scroll actions as at
  its end, is on a path no test reaches, not equivalent: no fixture
  list offers no actions while drags move it.

### Run 092252 at 0344689 (2026-12-07)

On the feed screen the run got stuck: Explore app found a screen it did
not know and asked the tester to return to Screen 1. The tester stopped
the run. What the recording showed (observation from the trees and
Android's events unless marked):

- **Step 1, backward at the top.** The list was already at its start.
  The step stretched it: its items moved 127 pixels down and Android's
  scroll event gave a scroll position of -14 with a range of 0 to 0.
  The recorder judged that the list moved and nothing new arrived, so
  it found no start and kept the stretched tree as the start.
  Corrected after run 111207: the list was very likely not at its start
  but 127 pixels into its content, and the step moved it to its real
  start; -14 was where the list rests, not a pull (inference from run
  111207, where the same happened and the items stayed there).
- **Step 3, at the end.** Mapping reached an item "Loading more
  stories" and ended with nothing new. Android's row count rose to 24
  in a scroll event 0.44 seconds later, after mapping had stopped
  watching.
- **Steps 4 and 5, the way back.** Step 4 reached the top, but the tree
  did not match the stretched start. Step 5 stretched the list again
  and it then ran forward from item position 1 to 17. Testing began
  with items 11 to 19 in view, not the start.
- **TalkBack swipe 30, left, at the top.** The list stretched, then ran
  forward to items 26 to 33. Trees read during the run were incomplete,
  so testing stopped with "The live Android tree was incomplete." and
  the list was left scrolled. What in the app or framework made the
  list run is not known.
- **Offered actions.** At its start the list still offered backward
  and scroll up actions, so offered actions cannot tell the recorder
  that a list is at its edge (observation from the tree). Corrected
  after run 111207: this reading was wrong. The list offered backward
  because it was not yet at its start; once at its start it no longer
  offered it (observation from the trees of run 111207).

Six fixes were built as general rules (2026-12-07):

1. **A pull past the edge.** A step whose scroll events give a
   position below 0, above the range, or above 0 on a list that scrolls
   by item positions with a range of 0, pulled the list past its edge
   (`AndroidListMotion.cs`). Mapping waits for the motion to settle and
   reads the tree again, and says so. A step back that pulls the list
   at its start with nothing new means the start was reached: the tree
   before the step is the start reference, and the step is not counted
   as a move. A step at the edge then ends the way back, and the list
   counts as back when the tree before it matched the start. Changed
   after run 111207: a pull counts only when the list was in range
   before the step, and the start is the tree read once the motion
   settled.
2. **The wrong way.** When a step's scroll events show the first item
   in view moving through the item order against the step, the search
   for the start, the way back after mapping and the return before
   testing all stop there, and the map's summary says what Android
   did. The check is from the events only: a check from how the items
   shifted in the tree gave false matches on a list that comes round,
   where labels repeat (observation from a unit test).
3. **Growth at the end.** When mapping reaches the end, or a step
   brings nothing new on a list that has not come round, the recorder
   watches the end with no input for up to the quiet-watch time. New
   items count as growth only when they arrive past the last item in
   view, or the last item gives way to one of another shape, so a
   clock or count that changes in place is not growth. On growth,
   mapping goes on. A quiet-watch time of 0 turns the watch off.
4. **A tree read while the list scrolls.** When testing checks the
   screen after an input and the mapped list has new scroll events
   since the tree was read, the tree is read again until no new events
   arrive, then once more fresh, and the check uses that tree.
5. **A list that moves on.** After an input, when the list's first item
   in view moves through the item order against the input, or by more
   than the items in view before it, the report lists it for manual
   review under "A list that moved on after input". This is an
   observation from the events; what in the app moved the list is not
   known.
6. **When testing stops.** When testing stops for a reason other than
   the phone being touched or another window, and the mapped list is
   scrolled, the recorder steps it back to the start and checks the
   start items. The status says how many inputs it took, that they are
   setup and not test evidence, or that it could not.

- **Limits.** A list that reaches its edge on the way back without a
  pull, judged back because the tree before the step matched the start,
  has no unit test of its own. The way back after a run-on is not
  followed further than the stop. Not yet tested on a phone.
- **Tests.** Unit tests drive the simulated list with a pull at its
  start that is released or not, a list that loads only after its end
  is shown, a step back that runs the list forward, scroll events past
  the range, a stop by long-click and by touch while scrolled, a run-on
  past a page after an input, and a tree read while the list scrolls
  that completes or not. Each fails with its fix turned off
  (observation from a mutation run).

### Run 111207 at 44c83c8 (2026-12-07)

On the feed screen the run finished and was not stuck, but testing
ended early on most passes. What the recording showed (observation
from the trees and Android's events unless marked):

- **Before mapping.** The list's first item was at the list's top and
  the list offered a backward scroll. Step 1, backward, moved the
  items 127 pixels down, after which the list no longer offered
  backward and its first item stayed at that place in every later
  tree. The list was 127 pixels into its content when first seen, with
  its first item under the title bar (inference: the list draws under
  its padding).
- **Scroll position.** Android's scroll events gave the list a scroll
  position of -14 or -15 on every event for the rest of the run,
  including steps that moved it 1877 pixels. That is where this list
  rests, not a pull.
- **The start.** The pull rule from run 092252 took step 1 as a pull
  and kept the tree before it as the start. In that tree the first
  item was cut by the list's top, so it was never a mapped item. When
  a right swipe and a Tab later reached it, testing judged it an item
  mapping never saw, and the passes ended there.
- **The map.** The map said that a forward step reached the edge, and
  its summary said the first segment's items were where they were,
  though they were 127 pixels from there.
- **Toasts.** The app's toasts were shown 2.59 seconds apart, each
  after the one before, and the report tied two of them to later taps
  (inference: Android shows an app's toasts one at a time and holds the
  next until the one shown has gone).
- **Newest.** The "Newest" button was not reached by swipes. Explore by
  Touch left TalkBack's focus on it and swipes started there; it is
  after the list in TalkBack's order. No change was made for this.

Four fixes were built as general rules (2026-12-07):

1. **A pull is a change from in range.** A step's scroll events count
   as a pull only when the list's last scroll event before the step was
   in range, or there was none since the last gap in the events. A list
   that already rests past its range is judged from the trees. On a
   pull, the step is judged from the tree read once the motion settled,
   and that tree is kept as the start (`AndroidScreenMapping.cs`,
   `AndroidTalkBackExploration.cs`).
2. **Where the items were.** When the way back ends at the edge with
   the first segment's items shifted, the map's summary says how far,
   and says "where they were" only when they did not shift. The return
   before testing counts the list as at its start only when its items
   are where they were.
3. **Toasts held back.** When the app showed another toast less than 4
   seconds before (3.5 seconds for a long toast and 0.5 seconds for it
   to go), the report says the toast was shown after the tap, that it
   may have waited for the one before and come from earlier input, and
   does not tie it to the tap or count it as an app message
   (`AndroidQuietWatch.cs`, `AndroidScreenInvestigation.cs`).
4. **The 092252 reading corrected.** Above, the stretch at step 1 and
   the reading of offered actions are corrected.

- **Limits.** A list that rests past its range from the first event
  has no pulls found from events and is judged from the trees. A toast
  more than 4 seconds after the one before is still tied to the tap.
  Not yet tested on a phone.
- **Tests.** Unit tests drive the simulated list first seen part way
  in with a resting position past its range, a pull at the start that
  rests in a different place on the way back, the pull at the start
  that is released or not, and two toasts 1 second apart. Each fails
  with its fix turned off (observation from a mutation run).


### Run 115300 at 30f6c39 (2026-12-07)

On the feed screen some passes did not test the whole screen, and one
picture region was reported as a slide show. What the recording showed
(observation from the video, the trees and Android's events unless
marked):

- **A false slide show.** The region was one column of picture tiles,
  54 pixels wide, along the list's right edge. The only change in it
  during the quiet watch was a grey bar, 10 pixels wide, that showed as
  the list grew and Android reported it scrolled and changed, and faded
  about 1.6 seconds later (that the bar is the list's scrollbar is
  inference). The 21 later changes each came within 0.1 seconds of a
  TalkBack focus event (8 checked against the video), and the second
  "slide" shows the corner of TalkBack's focus outline and the edge of
  a photo.
- **Testing started part way down.** After mapping, the way back
  reached the real start, and then the list ran forward to items 26 to
  33 with no further step from the recorder. Testing began there, at
  Story 27. What in the app moved the list is not known.
- **A return that only went back.** When input scrolled the list to
  items 18 to 26, before where testing began, the recorder stepped it
  backward to the top, where it ran on again, and testing stopped.
  Tab and direct touch never ran (observation from the events; checked
  in the code).
- **Newest.** Not reached by swipes, as before. No change was made for
  this.

Four fixes were built as general rules (2026-12-07):

1. **Scrollbars.** A picture region whose tiles all lie in a thin strip
   along a scrolling container's edge (right or left for a list that
   scrolls up and down, bottom for one that scrolls sideways), and whose
   every change during the watch came with a scroll event from that
   container (after the region's change before it, from the tiles' whole
   kept history, and no later than half a second after the change, or
   within half a second of it when there was no change before), is
   taken to be the container's scrollbar. It is not made a moving item;
   the strip is left out of the picture check, and the watch summary
   says so, with the timing as observation and the scrollbar as
   inference (`AndroidQuietWatch.cs`). Android's scroll events are kept
   in a queue of their own for this (`AndroidTalkBackExploration.cs`).
2. **Changes caused by input.** During testing, a change in a moving
   area that comes within half a second of a TalkBack focus event whose
   outline band overlaps the area, or of a scroll event from a container
   that overlaps it, sent within 1 second after the recorder's input, is
   the input's. It is not counted as one of the area's own changes, no
   slide is taken for it, and the next change is judged from where the
   input left the area (`AndroidSlideTracker.cs`, `AndroidQuietWatch.cs`).
   A list or pager that moves by itself sends such events with no input
   before them, so its changes stay its own.
3. **Return in either direction.** The return to where testing began
   steps forward when Android's first item in view, from the list's
   last scroll event, is before the one it was at when testing began,
   and back otherwise, as before when Android gives no item positions.
   It stops when a step does not move the list, moves it the other way,
   reaches the edge, brings nothing new, or when the way turns, as whole
   steps cannot reach a start they went past (`AndroidScreenMapping.cs`).
4. **Run-ons after setup scrolls.** When Android's scroll events from
   the last step of a way back, through the tree read once the motion
   settled, show the list's first item moving the other way from that
   step, the report lists it for manual review under "A list that moved
   on after input", with the events, saying the input was the recorder's
   setup scroll (`AndroidScreenMapping.cs`,
   `AndroidScreenInvestigation.cs`).

- **Limits.** A scrollbar strip that also changes with no scroll before
  it is still followed as moving content. A real slide change that
  begins within half a second of a focus move or scroll after input is
  not counted. A return whose steps cannot land on where testing began
  still stops testing. Why the feed runs on after its way back is not
  known. Not yet tested on a phone.
- **Tests.** Unit tests drive a scrollbar that shows with a scroll and
  fades in the watch, strips that change with no scroll, wider regions
  and other views' scrolls; slide changes with a move after input, with
  no input and with a move elsewhere; a return forward to a start one
  page down; and a run-on after a setup step back. Each fails with its
  fix turned off (observation from a mutation run).

### Run 124537 at 78d4480 (2026-12-07)

Exploration stopped on the feed screen and asked the tester to go to
the screen it was already on. What the recording showed (observation
from the video, the trees and Android's events unless marked):

- **The way back after mapping ran on.** The way back was sent with the
  list at its first item, and the list then ran forward by itself to
  item 17, as in run 115300. What in the app moved the list is not
  known. The report's new run-on note listed it.
- **Testing began past the mapped part.** Mapping saw items 0 to 14
  whole. Testing began at item 17, which mapping never saw.
- **The return overshot.** Swipes scrolled the list back to item 9. The
  return stepped forward to item 15 and then item 21, past item 17
  where testing began, so the way turned and testing stopped. The stop
  said "after 2 inputs back" although both steps went forward (checked
  in the code).
- **The screen was not recognised.** A screen with a mapped list is
  matched only when the list shows an item mapping saw whole (checked
  in the code). The list was left at items 21 to 29, none mapped, so
  exploration took the screen as one not found before and asked the
  tester.
- **The request contradicted itself.** It said the app was on "Feed", a
  screen not found before, and asked the tester to go to "Feed".
  Continue was not selected; it would have met the same match.
- **A scrollbar missed.** A strip along the list's right edge showed at
  16.54 seconds, Android reported the list scrolled at 16.61 seconds,
  and the strip faded at 18.14 to 18.32 seconds, during the watch
  (observation from the frames and events). The live preview keeps
  pictures at least 150 ms apart (checked in the code), so the
  appearance was likely dated after the scroll (inference), and the
  scrollbar rule, which needed the scroll after it, did not apply.

Five fixes were built as general rules (2026-12-07):

1. **Items seen in testing.** During testing, each tree that passes
   every scope check is a tree of the screen under test, so the mapped
   list's whole items with words in it are noted as the screen's own.
   Exploration adds them to the items mapping saw, and later arrivals
   are matched against both (`AndroidScreenInvestigation.cs`,
   `AndroidNavigationGraph.cs`, `AndroidAppExploration.cs`).
2. **Scroll back before asking.** When the phone is on a screen not
   found before that has the shape of a known screen with a mapped
   list, with the list's nodes and its moving areas left out, in the
   same window parts, the recorder scrolls the list back to its start
   once, as on a return before testing, and places the phone again.
   It asks the tester only when that does not find a known screen. The
   scroll is setup, not test evidence, and markers say so
   (`AndroidAppExploration.cs`, `AndroidNavigationGraph.cs`).
3. **A clearer request.** When the tester is asked, a screen with that
   shape is described as having the shape of the known screen with its
   list scrolled to items the recorder has not seen, so it is not
   confirmed as that screen. When the known screen is home, the tester
   is asked to scroll the list back to its start or to go to home
   (`AndroidAppExploration.cs`).
4. **Scrollbar timing.** A scrollbar change is explained by a scroll
   event from the container no earlier than half a second before the
   region's change before it, rather than after it, to allow for the
   picture's sampling (`AndroidQuietWatch.cs`).
5. **The stop after a return that turned.** The stop says how many
   setup steps were sent to return the list and, when the way turned,
   that the steps went past where testing began, as each step moves the
   list a whole step (observation from Android's item positions)
   (`AndroidScreenMapping.cs`, `AndroidScreenInvestigation.cs`).

- **Limits.** The run-on after the way back and the overshoot of a
  return are not fixed: testing can still begin past the mapped part
  and still stops when the return cannot land where it began. The
  scroll back before asking can meet the same run-on. Whether the tree
  after the return in run 124537 passed the scope checks, so that fix 1
  alone would have matched the screen, is not known. A row with the
  same words at every place, such as a loading row that mapping saw, is
  an item seen, so a list left showing it is matched to the screen
  (observation from a unit test). A scroll up to half a second before
  a scrollbar's appearance now counts for it. Not yet tested on a
  phone.
- **Tests.** Unit tests drive matching by items testing saw and the
  shape-only likeness, with nothing kept for a screen with no mapped
  list; exploration on a feed left past the mapped part, where items
  seen in testing match, a feed that then moves on is scrolled back
  without asking, and one that cannot be scrolled leads to one clear
  request; a scrollbar whose appearance was sampled after its scroll;
  and the stop after a return whose way turned. Each fails with its fix
  turned off (observation from a mutation run).

### Run 134303 at c55c80e (2026-12-07)

Exploration again did not complete. The five fixes from run 124537
worked: the feed was recognised by its mapped items, the scrollbar was
recognised, and the stop used the new wording; Explore by Touch
reached 7 of 7 targets and swipes 6 of 7 in 40. What the recording
showed (observation from the video, the trees and Android's events
unless marked):

- **A step back from the start.** Before mapping, the list was at its
  top and did not offer to scroll back, but the recorder sent the step
  back anyway, as an app can act on an action it does not declare. The
  list came to rest 15 pixels past its top, and that became the start
  of the map.
- **The way back was thrown forward.** The last step of the way back
  after mapping was sent about 202 pixels below the top. The list
  reached its top and then, about 70 to 170 ms later, moved forward 17
  items by itself, so testing began at item 17. The same pattern was in
  runs 124537 and 115300.
- **Why it was thrown (inference).** In Android's AbsListView source,
  the backward scroll action scrolls smoothly by a page; when the list
  meets its edge with distance left, it goes into overscroll, and on
  crossing 0 a new fling starts the other way
  ([AbsListView.java](https://raw.githubusercontent.com/aosp-mirror/platform_frameworks_base/main/core/java/android/widget/AbsListView.java)).
  This is from the source, not checked on the phone's Android 17.
- **The return went past.** During testing the return stepped from
  item 9 to item 15 and then item 21, past item 17 where testing began,
  so the way turned.
- **No slow drag was possible.** The phone app's drag, a slow stroke
  held still 300 ms before lifting, is refused with
  "direct-touch-unavailable" while TalkBack's touch exploration is on
  (checked in the code), and the return before keyboard testing ran
  before TalkBack was switched off.

Four fixes were built as general rules (2026-12-07):

1. **No step back at a shown start.** When the list's first item, item
   0, is in view, from the items' places in the tree or Android's scroll
   events, and the list offers to scroll forward but not back, no step
   is sent towards the start: the map says the list showed it was at
   its start and where that was seen. A list that offers no scroll
   actions at all is still tried, as before (`AndroidScreenMapping.cs`).
2. **Measured slow drags for the rest of the way.** Once the start's
   items are in view, the rest of the way back, after mapping or in a
   return, is a slow drag by the distance the items are from where they
   were, measured from the tree. The distance the finger moves before
   Android takes the touch as a drag is learnt from each drag and added
   to the next, and a drag too short to be taken as one is preceded by
   a drag further from the start. When Android's item positions show
   the start is less than the items in view away, a half-length slow
   drag goes first. A list nothing could move back is taken as at its
   own start, where its first item in view is item 0. A backward step
   with item 0 in view and backward offered is a slow drag, not a
   scroll action. Scroll steps are used only while at least a whole
   step is left (`AndroidScreenMapping.cs`).
3. **The return after TalkBack is off.** The return before keyboard
   testing or direct taps comes after TalkBack is switched off, when
   the slow drag can be sent. Where TalkBack must stay on and a drag
   cannot be sent, scroll actions are used only while a whole step is
   left; otherwise the return stops and says why, with the phone app's
   answer (`AndroidScreenInvestigation.cs`, `AndroidScreenMapping.cs`).
4. **The bounce named.** When a list ran on after a step back that
   reached its edge, and the list is an Android ListView, GridView or
   ExpandableListView, the run-on note says this fits Android's list
   code for it (inference from Android's AbsListView source, not
   checked on this phone), and that people who scroll by scroll actions,
   such as with TalkBack's scroll commands or Switch Access, may meet
   the same (inference) (`AndroidScreenMapping.cs`).

- **Limits.** The drags rely on the phone app's drag being taken by
  the list without a fling, and on Android's scroll events when the
  tree gives no item places. Where TalkBack must stay on and less than
  a whole step is left, the return still stops rather than reaching the
  start. Whether the overscroll and fling seen in the run come from the
  AbsListView code on Android 17 is not checked. Not yet tested on a
  phone.
- **Tests.** Unit tests drive a list that shows it is at its start, a
  list first seen with its first item in view, a way back that would be
  thrown forward by a step that reaches the edge with distance to go, a
  start past the list's own start, a return from less than a step away
  by measured drags, a return held because no drag can be sent, a
  return with TalkBack on that is finished by a drag once TalkBack is
  off, and the run-on note for a list thrown back. Each fails with its
  fix turned off (observation from a mutation run).

### Run 151419 at 91b29e2 (2026-12-07)

The four fixes from run 134303 worked. The list was first seen 112
pixels down and offering to scroll back; the first step was the slow
drag, as its first item was in view, and the next tree showed the list
at its top. The way back after mapping was a near drag and then a
measured drag, and left the list as the first map began. The returns
before keyboard testing and before direct taps came after TalkBack was
switched off and left the items where they were, with no run-on. What
the recording showed (observation from the trees, Android's events and
the report unless marked):

- **The start was called not found.** The report said a step moved
  the content but brought nothing new, as in a list that comes round,
  so no start was found. The step was the slow drag to the list's own
  top: the list's first item had been in view, so the drag brought no
  new words, and after it the list showed it was at its start. The
  search for the start took a step that brought nothing new as a sign
  of a list that comes round before asking whether the list showed it
  was at its start (checked in the code). Only the summary's wording
  depends on it (checked in the code).
- **A new stop taken for one already reached.** After Tab 13, input
  focus was on story 13's "Read story" button, and the report said it
  was a stop already reached. The earlier stop was story 9's "Read
  story" button. The Tab keys had scrolled the list, and the two
  buttons were at the same place on screen in different trees. Stops
  with the same words, class and view ID as another node of the tree
  were told apart by their bounds (checked in the code), and a list
  view reuses its rows as it scrolls, so another item's button can come
  to the very place an earlier one had.
- **The note gave the wrong cause.** The recovery note said content
  that changes by itself took the focused item away. The quiet watch
  saw no such content; the Tab keys scrolled the list.
- **The risk (inference from the code).** After the recovery limit, a
  coincidence like this ends the Tab pass early with "A previous stop
  was revisited".
- **Not issues.** Newest, in the bottom bar after the endless feed, was
  not reached by swipe or Tab, and is rightly listed for review.
  TalkBack's starting focus was Newest, from the last Explore by Touch
  point. In one tree, focus was on a "Read story" button under the
  bottom bar; the check for focus hidden behind a fixed bar is planned
  (stage 3 step 8) and not built. Why the list was first seen 112
  pixels down is not known.

Two fixes were built as general rules (2026-12-07):

1. **The start found after a step back.** In the search for the start,
   a step that moved the list and leaves it showing it is at its start,
   with its first item in view and offering to scroll forward but not
   back, is the start reached, whether or not it brought new words. A
   step that brought nothing new is still taken as a list that comes
   round only when the list does not show it is at its start
   (`AndroidScreenMapping.cs`).
2. **Stops told apart by their item.** Where a focus stop has the same
   words, class and view ID as another node of its tree, and it is in
   an item of a scrolling container, it is told apart by that item and
   its place in it, when that alone tells it apart. The item is the
   container's child it is in, or, where that child is a wrapper with
   no words or actions of its own that covers the container, the
   wrapper's child. The item is named by its row and column where
   Android's collection item information gives them, otherwise by its
   own words, and the stop's place is which of the item's nodes with
   its identity it is. Otherwise the stop is told apart by its bounds,
   as before. This holds for swipes, Tab keys and the checks again
   after a pass. The Tab recovery note says what was seen: that the
   mapped list had scrolled during testing, or that the quiet watch saw
   content that changes by itself, or that why the stop went is not
   known (`AndroidScreenInvestigation.cs`,
   `AndroidTalkBackExploration.cs`).

- **Limits.** Items with neither collection item information nor words
  of their own are still told apart by bounds. Two items with the same
  words and no item positions are taken as the same item, so their
  stops are told apart by bounds. Not yet tested on a phone.
- **Tests.** Unit tests drive a list first seen with its first item in
  view whose drag to the start brings no new words, and Tab keys
  through a scrolling list whose items each hold a "Read story" button
  that comes to the same place on screen, with and without item
  positions; the Tab recovery notes are checked for a scrolled list and
  for a screen with neither a scroll nor a quiet watch. Each fails with
  its fix turned off (observation from a mutation run).

### Run 155832 at c266768 (2026-12-07)

The two fixes from run 151419 worked. The list was first seen part way
down, and one step back reached its start. Keyboard Tab sent 15 keys
and verified 13 items, ending at an item mapping never saw, with no
stop taken for one already reached. Swipe made 42 swipes with 40 stops,
Explore by Touch reached 6 of 6 targets and the quiet watch found
nothing. Newest, in the bottom bar, was again not reached by swipe or
Tab. What the recording showed (observation from the trees, Android's
events, the video and the report unless marked):

- **Direct touch stopped after its first tap.** The run ended with
  "The picture changed beyond the tapped target", about 7% of sampled
  app points within (60, 291) to (1033, 2245). The tap on Story 1's
  "Read story" button gave its click and the toast "Story 1 opened".
  From 126.75 s to the tap at 127.66 s the video matches the picture
  testing began with, and after the tap only the toast and the tapped
  button changed.
- **What the check compared with (checked in the code).** The picture
  check compares the screen with a reference, first the picture testing
  began with. After each check that passes, the reference of every
  sample then in motion was copied from the picture, including samples
  the check had left out, such as those in the mapped list while input
  had scrolled it. Once the list was back at the start, those samples
  were compared with pictures of the scrolled list.
- **Where the stale samples came from (inference from a replay of the
  check on the run's frames).** Replaying the motion detection and the
  copies on the recorded frames, the stale samples in the list came
  from copies made while the swipe and Tab passes had the list
  scrolled. Copies made during the way back, when the list's top
  stretched as it overscrolled, added about 0.4% of samples, and the
  final wait after the way back ended after the stretch had settled.
  Without the copies of left-out samples, the list area differed only
  at the toast and the tapped button. Which checks made the copies is
  not recorded.
- **Not issues.** Newest, in the bottom bar after the endless feed, is
  rightly listed for review, as in run 151419.

One fix was built as a general rule (2026-12-07):

1. **Motion is brought up to date only where it was checked.** After a
   check that passes, the reference of a sample in motion is copied
   from the picture only where that check compared it. A sample left
   out, such as one in a mapped list the recorder's input scrolled or
   in a band around the focus, keeps its reference, so once the list is
   back at the start or the focus has moved on, the area is compared
   with how it looked at the start. Samples in the tapped target and in
   areas the quiet watch saw changing by themselves are brought up to
   date as before (`AndroidPreviewMotion.cs`).

- **Not built.** A wait for a still picture after the recorder's own
  scrolls was proposed and dropped, as the replay showed the way back
  had settled before the next check.
- **Limits.** A sample that moves while it is checked is still copied
  as it looked at that check. Not yet tested on a phone.
- **Tests.** A unit test drives an area left out of the check whose
  content moves, then shows the start picture again once it is checked,
  and then a real change in it. It fails with the fix turned off
  (observation from a mutation run).

### Run 165657 at ee8ed34 (2026-12-07)

The fix from run 155832 worked. The run finished, and direct touch
gave an Android click on all 6 targets with no stop. Swipe made 61
swipes with 59 stops, Explore by Touch reached 6 of 6 targets, Tab sent
26 keys and verified 21 items, and the quiet watch found nothing.
Newest, in the bottom bar after the endless feed, was again reached
only by Explore by Touch and direct touch, and is rightly listed for
review. What the recording showed (observation from the trees,
Android's events and the report unless marked):

- **Scroll events counted as scrolls when the list did not move.** The
  report said all 26 Tab keys scrolled the mapped list. After each of
  Tabs 1 to 6 the ListView sent a scroll event with the same items in
  view (0 to 6), scroll position 0 and no scroll distance, and the
  trees read after them showed the list's items where they were; the
  first move came after Tab 7 (event 468, items 0 to 7). The same held
  for swipe 28's event 243, the first of the swipe pass's scrolls, and
  for the tap on Newest (event 657), which the report said scrolled
  the list. Any scroll event from the mapped list was taken as a
  scroll (checked in the code), so the list's area was left out of the
  screen-change check from Tab 1 and a return was sent before direct
  touch. That a list view sends a scroll event when it lays out its
  rows again, as on a focus change, is inference from the events.
- **The first list question gave no answer that could be used.** After
  3 segments the model answered in about 5.5 s, but its answer was not
  used, and the answer itself is not kept, so why is not observed. The
  recorder takes at most 12 kinds of item and 120 characters for each
  name and for the content after the list, and the model was not told
  these limits (checked in the code); the answer after 6 segments used
  107 characters for the content after the list. That the first answer
  was past a limit is inference. The report line had no full stop and
  said the same thing twice.

Two fixes were built as general rules (2026-12-07):

1. **A scroll event counts only when the list moved.** A scroll event
   from the mapped list is taken as the list scrolling unless it
   reports no scroll distance (0, or -1 for unknown), a tree read after
   the event shows the list in the same place, and every node inside
   it is where it was, with the same words, as in the tree the last
   check passed. Such events are listed in the report, the list stays
   in the screen-change check, and no return is sent for them. A tree
   read before the event cannot show this, so the event counts as a
   scroll then (`AndroidScreenInvestigation.cs`).
2. **The list question states its limits, and the report names the one
   broken.** The model is told to name at most 12 kinds and to keep
   each name, and the content after the list, to 120 characters on one
   line. An answer that is not used now says why, such as words for the
   content after the list longer than the limit, and the report line
   ends with a full stop (`AndroidListVision.cs`, `AndroidEndlessLists.cs`,
   `AndroidInteractionScan.cs`).

- **Limits.** A list that moves by less than a pixel, or whose rows
  change only in state such as focus, counts as unmoved. The model's
  answer is still not kept, so a problem past the named checks is not
  observed. Not yet tested on a phone.
- **Tests.** A unit test drives Tab keys that send scroll events
  without moving the list, then keys that scroll it, with trees read
  after the events and before them. Unit tests cover each problem an
  answer can have, the limits and the question's words. A replay of
  the item comparison on the run's trees found the list's items
  unchanged through Tab 6 and changed after Tab 7 (inference from the
  replay). The Tab test fails with the rule turned off, and with the
  check for a tree read after the event removed (observation from
  mutation runs).

### Run 173541 at 9cbf53f (2026-12-07)

The run finished. What the recording showed (observation from the
trees, Android's events, the video and the report unless marked):

- **Scroll events counted as scrolls when no tree had been read after
  them.** After each of Tabs 1 to 6 (events 377 to 402) the ListView
  sent a scroll event with the same items in view (0 to 6), scroll
  position 0 and no scroll distance, and the list's scrollbar showed
  without its items moving. Each scroll event came about 0.1 s after
  the focus event, and no tree was read until the next key: after
  event 377 the next tree came 1.41 s later. The fix from run 165657
  takes such an event as a scroll when only a tree read before it is
  at hand (checked in the code), so these counted as scrolls. Events
  425 and 443 were told apart only because trees happened to start
  0.05 s and 0.04 s after them. Swipe 28's event 228 had a tree 0.22 s
  later, but was judged before that tree came, and the tap on Newest
  (event 482) had no later tree at all.
- **A list that loaded more was put down to the TalkBack switch.** At
  90.16 s the list grew from 24 to 34 items, with items 13 to 21 in
  view, about 1.3 s after swipe 42 showed the loading row and 40 ms
  before the notice that TalkBack was turned off (90.20 s). The report
  blamed the switch. That the first fix covers this, since the list
  is then no longer taken as scrolled from Tab 1 on, is inference.
- **The recorder's own scroll back was taken for video or animation.**
  The report gave a motion notice at 18%. A replay of the motion
  detection on the run's video gave 16% at about 96.0 s and 23% at
  about 122.0 s, each just after the recorder scrolled the mapped list
  back to its start (inference from the replay). In the code (checked):
  the return's scroll actions are not noted as inputs, so the changes
  they make count as other motion; after each return the list's area
  is compared again; the scroll stays in the 2.2 s motion history for
  about 0.75 s; and the list's scrollbar (21 points in one column)
  stays visible for about 0.7 s in areas marked as moving.

Two fixes were built as general rules (2026-12-07):

1. **A scroll event waits for a tree read after it.** When a scroll
   event from the mapped list reports no scroll distance (0, or -1 for
   unknown) and only a tree read before it is at hand, the check asks
   Android for a fresh tree and waits for it, for up to 8 rounds. It
   counts the event as a scroll only when no tree read after the event
   comes, or when that tree shows the list moved. The rule from run
   165657 then judges the event from the later tree
   (`AndroidScreenInvestigation.cs`).
2. **The recorder's scroll back to the start is not motion.** When the
   recorder has scrolled the mapped list back to its start, the motion
   seen so far is cleared, and short-term motion is judged only from
   pictures shown since the check that found the list back, as it is
   after leaving and returning (`AndroidScreenInvestigation.cs`,
   `AndroidLivePreview.cs`).

- **Limits.** A scroll event that reports a distance still counts as a
  scroll without waiting. When Android gives no fresh tree within the
  rounds, each a 250 ms wait, the event counts as a scroll, as before.
  Video or animation elsewhere on the screen is judged again from the
  pictures after a return, so its notice can come a little later. Not
  yet tested on a phone.
- **Tests.** A unit test drives Tab keys that send scroll events
  without moving the list, with trees read after the events, trees
  read only before them with fresh reads that can be asked for, and
  trees read only before them with no fresh reads. A second unit test
  maps a list that loads more, with a scrollbar that shows after each
  scroll and pictures timed as on a phone, then Tabs through it and
  checks that the scroll back before direct touch gives no motion
  notice. Each test fails with its fix removed (observation from
  mutation runs).

### Run 182222 at bc648c6 (2026-12-07)

Both fixes from run 173541 worked. The run finished. Direct touch gave
an Android click on all 6 targets, and the report had no motion
notice. What the recording showed (observation from Android's events
and trees unless marked):

- **Scroll events.** After each of Tabs 1 to 6 (events 370 to 395) the
  list again sent a scroll event with the same items in view and no
  scroll distance. A fresh tree was asked for each time and started
  about 1.1 s after the event, within the rounds allowed, so none of
  them counted as a scroll. The first move came after Tab 7 (event
  400, items 0 to 7 in view). The tap on Newest (event 478) was not
  counted either. The list growing from 24 to 34 items with the same
  items in view (event 304) was not put down to the TalkBack switch.
  Tab keys came about 1.8 s apart, against about 1.4 s in run 173541
  (observation from the times).
- **Toasts held back.** Direct touch tapped about every 1.2 s (events
  468 to 475), and the app's toasts came 2.6 s apart (events 467,
  471, 474, 479 and 480). The toast for Photo 2 came after the Story 3
  tap, so it was rightly not tied to a tap, and the toasts for Story 5
  and Photo 6 came after testing ended and were not in the report. No
  result was wrong, since each tap had its Android click, but the toast
  evidence for the later taps was lost. The toasts' windows were not
  in Android's window list (observation from the trees).

One fix was built as a general rule (2026-12-07):

- **A direct tap waits for the app's last toast to go.** Before each
  direct tap, the recorder waits with no input until 4 s have passed
  since the app's latest toast, Android's longer toast time and about
  0.5 s for it to come and go, as already used to tell when a toast
  may have been held back. A toast shown during the wait, held back
  from an earlier tap, is waited for too. The direct-touch line says
  before how many taps the recorder waited (`AndroidQuietWatch.cs`,
  `AndroidScreenInvestigation.cs`).
- **Guard.** Each further wait needs a toast not waited for already.
  When the app has shown more toasts during the pass than the taps
  sent, it shows toasts without input, which waiting cannot tell from
  a tap's own; the recorder then stops waiting for the rest of the
  pass and says so (observation from the events).
- **Limits.** A toast that comes more than 4 s after the one before it
  is still taken as shown at once. Toasts from other apps are not
  waited for. A pass with toasts is slower, by up to 4 s a tap. Not
  yet tested on a phone.
- **Tests.** A unit test taps three controls whose toasts Android
  holds back 2.6 s apart, and checks that each toast is tied to its
  own tap after two waits. A second test has the app show a toast of
  its own during each wait, and checks that the waiting stops and the
  report says why. The first fails with the wait turned off, giving
  no response for the later taps as in the run, and the second waits
  on for 101 rounds with the guard turned off (observation from
  mutation runs).

The owner then asked how the recorder knew a toast was Android's, as an
app can show toast-like messages of its own. It did not: the check was
a class name containing "Toast", and the name is set by whatever sends
the event. Android's own toasts send their notification event with the
class name `android.widget.Toast` (Android's `ToastPresenter`), and
Android keeps a toast on screen for the longer of its own time and the
phone's "Time to take action" setting
(`secure/accessibility_non_interactive_ui_timeout_ms`), which can be up
to 2 minutes, so the fixed 4 s could be too short (Android's
`NotificationManagerService`). Three fixes were built as general rules
(2026-12-07):

- **Android's queue only for Android's toasts.** Only a notification
  event whose class name is exactly `android.widget.Toast` is waited
  for, counted by the guard, or judged as held back by an earlier
  toast. Any other notification event with "Toast" in its class name
  is still reported after a tap, with its class, and the report says
  it may be the app's own message, so Android's toast queue and times
  are not known to apply to it (observation from the event's class).
  An app can give its own event Android's class name too, so the name
  is the evidence, not proof.
- **The toast time comes from the phone.** At the start of each
  direct-touch pass the toast time is taken from the phone's setting as
  recorded: the longer of 3.5 s and the setting, and about 0.5 s for
  the toast to come and go. Both the wait and the held-back check use
  it, and the held-back sentence names it. When the pass waited or
  judged a toast held back, the direct-touch line says what time was
  used and from which setting; when the setting was not read, or is not
  a time, 4 s is used and the line says that a toast the setting keeps
  longer is not allowed for (`AndroidQuietWatch.cs`,
  `AndroidSettingsCollector.cs`).
- **The longest toast wait is a project setting.** The most the
  recorder waits before a tap for the last toast to go, in seconds,
  default 121: Android's longest choice and about 0.5 s, rounded up.
  Past it the tap is sent, a toast after it that comes within the
  toast time of the earlier one is not tied to it, and the direct-touch
  line says before how many taps this happened (projects.md, "The
  project's models"; migration 0050).
- **Limits.** Toast-like messages that send no notification event,
  such as a Snackbar or a message drawn by Compose or Flutter, are
  still not seen as messages. The window change near a toast that is
  not stopped on still allows 6 s after the toast, which a longer
  toast time can pass. Not yet tested on a phone.
- **Tests.** Unit tests check the toast time for each kind of setting
  value; that messages of another class are reported with their class,
  never waited for, and not judged held back by an Android toast just
  before them; that a 10 s setting makes the wait about 10 s
  and a toast 6 s after another held back; and that a 5 s cap stops a
  30 s wait at 5 s and the report says so. Each was checked to fail
  with its rule broken (observation from mutation runs).

### Run 221800 at b5683db (2026-12-07)

A run on the fixture's looping list: cards in seven colours that come
round, about 236 pixels each, so each label is in view twice on one
screen. Android gave the list 2,147,483,647 rows and gave each card its
row as its item position. Mapping took one step forward and then sent
58 slow drags back to the start until it was stopped by hand. What the
recording showed (observation from Android's events and trees, each
card followed by its item position, unless marked):

- **The step forward was measured against the wrong cards.** The
  report said 3 matched items shifted 362 pixels up; the list moved
  2014. Red, Orange, Yellow and Green were each in view twice on one
  side of the step, so the movement check left them out, as it leaves
  out any words two items share. Blue, Indigo and Violet were each in
  view once on both sides, and each was paired with the card of that
  colour seven rows on: Blue at row 4 before, at row 11 after. 2014
  less one round of seven cards, 1652, is 362.
- **The way back never came near the start.** Each measured drag aimed
  at the start's cards one round on, so the recorder took itself to be
  about 147 pixels from the start while the cards in view were rows 4
  to 17, never row 0. One tree showed row 7 at the top, which looks
  just like the start one round down; had the drags settled there, the
  way back would have been taken as reaching the start.
- **Drags move further than sent.** By the item positions, a drag of
  362 pixels moved the list 509, one of 265 moved it 410 and one of 557
  moved it 704: about 147 pixels more each time, except where a drag
  reached the list's edge in earlier runs. That the list goes on
  moving after the finger lifts, as in a fling, is an inference, not
  checked.
- **The no-progress guard did not end the way back** (checked in
  `ApproachAsync`): a drag away from the start first, to leave room,
  is not judged for progress, and the next drag is judged against the
  distance after it, so drags that alternate always look like progress.
- **Only drags that fall short are learnt from** (checked in
  `ApproachAsync`): the extra distance learnt is what a drag fell short
  by, never what it went past by.
- **The report lost why mapping forward ended** (checked in
  `MapAsync`): all seven labels were in view on the first screen, so
  the one step forward brought nothing new and mapping forward ended,
  but the stop by hand on the way back replaced that end, and the
  report said the screen was partly mapped after one segment.

One fix was built as a general rule (2026-12-07):

- **Items are matched by Android's item positions where they can be
  trusted.** The movement check pairs the container's own children by
  the row and column Android gives each of them, rather than by their
  words, so an item whose label comes round again cannot be taken for
  another. The positions are not trusted, and items are matched by
  their words as before, when no child with a position is in view whole
  on both sides, when two children on one side give the same position,
  or when a child at the same position has other words after the step
  than before, as when an app numbers its rows on screen rather than
  its items. Only the container's own children count: a position
  belongs to the collection its item is in, so one on a part inside a
  card belongs to another collection. Items matched by position need no
  words of their own, so a card that is only a picture is matched too.
  Every measurement mapping makes goes through this check: a step's
  shift, the distance to the start on the way back, and the return to
  the screen as first seen. Each step's line in the report says when
  its items were matched by Android's item positions
  (`AndroidScrollContainers.cs`, `AndroidScreenMapping.cs`).
- **Limits.** A list that gives no item positions is still matched by
  words, so labels that come round can still pair the wrong items
  there. Positions the app gets wrong in a way the three tests above do
  not show are trusted. The other findings of this run are not fixed.
  Not yet tested on a phone.
- **Tests.** Unit tests give seven cards in five colours a step of 400
  pixels and check that the positions give 400 where words give 100 the
  other way; that positions two cards share, positions that stay with
  their place on screen, and positions on parts inside the cards are
  not trusted; and that cards with no words are matched by position,
  with one cut by the container's edge left out. A mapping test has a
  list whose five labels come round every 250 pixels take scroll
  actions of 300, and checks the step is measured as 300 by position,
  the drags back are measured by position too, and the list ends at
  its true start; without positions the same list ends a round of
  labels from it, taken as back at the start. Each rule was checked to
  fail with it broken (observation from mutation runs).

### Run 100245 at 4182416 (2026-12-08)

A run on the same looping list, stopped by hand after about four
minutes, when it seemed to be testing with the keyboard's Tab. What the
recording showed (observation from Android's events and trees, unless
marked):

- **The Tab pass never began.** From when TalkBack was turned off, 76
  seconds in, to the stop at 251 seconds, Android sent no focus events,
  only 849 scroll events from the list. The recorder was moving the list
  back to where testing began, before the Tab pass.
- **The return swung without end.** By the item positions, the list
  swung between about 4,400 and 5,500 pixels down, rows 18 to 23,
  about every 6 seconds, by drags of about 700, 415, 705 and 410
  pixels. Testing began at 0. The middle of the swing, about 4,956
  pixels, is three rounds of the seven cards (inference from the
  arithmetic).
- **Words were used though Android gave positions** (checked in
  `AndroidScrollMovement.Compare`). The start showed rows 0 to 9 and
  the list showed rows 17 to 26, so no position was in view on both
  sides, and the check fell back to words, which paired the start's
  cards with others of the same colours three rounds on.
- **The no-progress guard still did not end the drags** (checked in
  `ApproachAsync`): each drag was judged against the distance before
  it, so drags that go past the target one way and then the other keep
  looking like progress. This is the guard finding of run 221800.
- **Drags still moved further than sent**: one of 362 pixels moved the
  list 516.
- **The step forward was again measured by words.** It moved 2014
  pixels of a 2126 pixel list, so the one card in view on both sides
  was cut by the list's edge both times, and the report said 3 matched
  items shifted 362 pixels up. The way back after mapping did reach
  row 0, by the item positions.
- **Other findings, not fixed.** TalkBack's first swipe began on a card
  cut by the list's bottom edge, where Explore by Touch had left focus,
  and TalkBack scrolled the list a page; the report credited the cards
  then focused to targets with the same colours on the first screen,
  though they were other cards. The report does not say that a return
  to the start was under way when the run was stopped.

Two fixes were built as general rules (2026-12-08):

- **Words are never used where Android's item positions can be
  trusted.** The positions are trusted when both sides have children
  with positions, no two children on one side share one, and no child
  at a position on both sides has other words after than before. Where
  they are trusted and no child is in view whole on both sides, the
  shift is not known: no items are matched, and the items that came
  and went are counted by position. A step's line in the report then
  says how many new items came by Android's item positions and that how
  far the content moved is not known. The rest of the way to a start is
  then found from the positions, as the way back after mapping already
  did: steps while the start's first item is more than a screen of
  items away, a slow drag of half the list while it is nearer, and
  measured drags once a start's item is in view whole. The return to
  where testing began also counts a step as bringing something new when
  it shows item positions not seen on the way, as well as words, so a
  list whose labels come round is not stopped after its first step
  back (`AndroidScrollContainers.cs`, `AndroidScreenMapping.cs`).
- **Measured drags end when they stop getting closer.** Progress is
  judged against the closest the start's items have been since the
  drags began, not against the drag before. Two drags towards the
  start in a row that come no closer than that end the drags, so drags
  that go past one way and then the other, or that aim at the wrong
  items, end rather than going on (`AndroidScreenMapping.cs`).
- **Limits.** Drags that go past are still not learnt from, so a list
  that carries on after the finger lifts can end its drags short of the
  start, and the report says the items were not where they were. The
  swipe credits and the report gap above are not fixed. A list that
  gives no item positions is still matched by words. Not yet tested on
  a phone.
- **Tests.** Unit tests check that cards in five colours twenty rows on,
  and cards a step of nearly the list's length on with the only shared
  row cut, are not paired by words, with the new items counted by
  position. A test of the return has input scroll a list whose labels
  come round 2000 and 2120 pixels down, and checks the list ends where
  testing began. A test of the drags has each drag carry the list 30
  pixels past, and checks the drags end after five, 30 pixels away,
  where before they went on. A test has the return's second step back
  run the list forward to items it had already passed, and checks the
  return ends there. A test checks the step's line. Each rule was
  checked to fail with it broken (observation from mutation runs).

### Run 125910 at 7dac71f (2026-12-08)

A run on the same looping list, stopped by hand when the Tab pass went
on without end. What the recording showed (observation from Android's
events and trees, unless marked):

- **Fixes A and B worked.** Mapping ended at 16.3 seconds, with 4
  inputs, on a step that brought nothing new. Step 2 said that 9 new
  items came by Android's item positions and that how far the content
  moved is not known. Before the keyboard pass, the return took 3
  inputs and the cards were where they were.
- **The Tab pass did not end.** Each Tab moved the list's selection
  (Android's selection event, with the item index) to the next row,
  and the list scrolled a row. From 150 seconds to the stop at 224
  seconds, the selection went from row 39 past row 58, a key about
  every 1.8 seconds: 80 keys, 71 of which scrolled the list.
- **Why no rule ended it** (checked in code). A stop is keyed by its
  words only when they are unique in the tree; the selected card's
  colour was always also in view seven rows up, so each stop was keyed
  by its row, every stop was new, and the check for a stop reached
  again never fired. The check that ends the pass past the mapped part
  of a list applied only to lists judged to keep loading more, and only
  to items with words mapping never saw.
- **Other findings, not fixed.** Tab and swipe credits still go to
  cards with the same colours on other rows. Why one target shows as
  not tested by Tab is not diagnosed.

One fix was built as a general rule (2026-12-08):

- **The Tab pass and right swipes end where the list comes round.**
  Mapping keeps the positions Android gave every item it saw in the
  main container, whole or cut by its edge, when the item is one of
  the container's own children. The positions are not used when two
  items in one view gave the same position, or one position was seen
  whole with other words at another time, as when an app numbers the
  rows it shows rather than its items. On a list whose mapping ended
  on a step that brought nothing new, or brought again items mapped
  already, a Tab stop or right swipe that reaches an item whole at a
  position mapping never saw, with the words of an item mapping saw,
  ends the pass there: further keys or swipes would reach only items
  with the words mapped already, for as long as the list goes on. The
  report says so, as an inference from the map and Android's item
  positions, and that anything after the list in the order was not
  reached (`AndroidEndlessLists.cs`, `AndroidScreenMapping.cs`,
  `AndroidScreenInvestigation.cs`, `AndroidSwipeInvestigation.cs`).
- **Limits.** A list that gives no item positions is not ended this
  way. A list that is long but finite, whose items all look alike, is
  ended at the first item past the mapped part, as mapping was. The
  credits above are not fixed. Not yet tested on a phone.
- **Tests.** On a list whose labels come round, a test has each Tab
  move input focus one item on and checks that the pass ends at the
  first item position mapping never saw, and not before; another does
  the same for TalkBack's right swipes, and checks the left swipes go
  back to the starting focus. A test has the app number its rows on
  screen, and checks the positions are not kept and do not end the
  pass. Each rule was checked to fail with it broken, except the rule
  that keeps positions only from the container's own children, which
  no test reaches (observation from mutation runs).

### Run 140135 at 268c1cc (2026-12-08)

A run on the same looping list, which finished by itself. What the
recording showed (observation from Android's events and trees, unless
marked):

- **Fix F worked.** The Tab pass ended at Tab 18, and the right swipes
  at swipe 10, each at row 18, the first row mapping never reached,
  with the new reason in the report.
- **Every Tab stop was a pixel from its starting card.** Tab 1 put the
  list's selection on the orange card at 508 to 742; the starting
  orange card, a target, was at 509 to 743. Tab 2 put the yellow card
  at 744, where the start had it at 745.
- **Credit fell back to words** (checked in code). A stop was credited
  to a target when its bounds matched exactly, and otherwise to the one
  node in the starting tree with its words. The red and orange cards
  each show twice on the first screen, so they were never credited,
  though Tab 1 reached row 1, Tab 7 row 7 and Tab 8 row 8, each a
  target. Tabs 9 to 17 reached rows 9 to 17 and were credited, by their
  words, to the first screen's cards with the same colours, though they
  were other cards.
- **Every swipe credit was another card.** Explore by Touch left
  TalkBack's focus on the orange card at row 8, which the list's edge
  cuts, and swipe 1 scrolled the list a page, so it reached row 9; the
  swipes' credits to the first screen's cards all came from rows 9 on.
- **The list was not quite back.** Before the keyboard pass the report
  said the starting items were where they were, a pixel off. That the
  check allows a small offset is inference; it was not checked in code.

One fix was built as a general rule (2026-12-08):

- **Tab, swipe and Explore by Touch stops are credited by Android's
  item positions where they can be trusted.** A stop in an item that is
  one of a scrolling container's own children, and gives its row and
  column, is credited to the node at the same place, among the nodes
  alike, in the starting tree's item at the same position. A stop at a
  position the starting tree did not show is credited to none, though
  its words may be a starting item's. The positions are used only when
  no two of the container's children in view give the same one in
  either tree, the container is found again in the starting tree, the
  starting item at that position has the same words, and, where the
  screen's map scrolled that container, mapping trusted its positions.
  Otherwise stops are credited by bounds and then words, as before
  (`AndroidScreenInvestigation.cs`, `AndroidSwipeInvestigation.cs`).
- **Limits.** A list that gives no item positions is still credited by
  words. A swipe that starts on a cut card and scrolls the list still
  begins the swipes away from the first screen; its stops are now
  credited to none rather than to the wrong cards. Not yet tested on a
  phone.
- **Tests.** On a list whose labels come round, a pixel from where
  testing began, a test has each Tab move focus one item on and checks
  that the cards whose labels show twice on the first screen are
  credited, each with its own Tab, and that a card further on with a
  starting card's label is credited to none; another does the same for
  right swipes. A test has the app number its rows on screen and
  checks such a stop is not credited by them. Unit tests check the
  match for a button inside an item, and that the positions decide
  nothing when they do not follow the items. Each rule was checked to
  fail with it broken, except passing the tree in the swipes of a sweep
  from the screen's end, which no test reaches (observation from
  mutation runs).

### Run 150017 at d0474a7 (2026-12-08)

A run on the same looping list, which finished by itself. What the
report and recording showed (observation from Android's events and
trees, unless marked):

- **Fix D worked for Tab.** Tabs 1 to 9 reached rows 0 to 8, and each
  of the 9 cards was credited to its own Tab. Tabs 10 to 19 reached
  rows 9 to 18 and were credited to none. Tab 19, at row 18, ended the
  pass, as fix F does.
- **The right swipes began past the first screen.** Explore by Touch
  left TalkBack's focus on the orange card at row 8, which the list's
  edge cuts. Swipe 1 scrolled the list and reached row 9; swipes 2 to
  10 reached rows 10 to 18, where fix F ended them. None of these was
  credited to a starting card, correctly.
- **The left swipes ended early.** Swipes 11 to 19 went back from row
  17 to row 9, and swipes 20, 21 and 22 reached rows 8, 7 and 6, each
  credited to its own card. Then the report said no new verified stop
  came on the last left swipe, and rows 0 to 5 were never reached by a
  swipe.
- **Why they ended** (checked in code). A stop was told apart by its
  words whenever no other node in the tree had them, so that a stop on
  moving content is the same stop wherever the content takes it. The
  violet card at row 13, reached by swipe 15, was the only violet card
  in view then; so was the violet card at row 6, reached by swipe 22.
  The second was taken for the first, a stop already reached, so the
  left swipes ended there.

One fix was built as a general rule (2026-12-08):

- **On the mapped list, a stop is told apart by Android's item
  position.** A stop in an item of the list the screen's map scrolled
  is told apart by the row and column Android gives that item, with
  its words, even when no other node in view has its words. This
  applies only when the item is one of the list container's own
  children, no other child in view gives the same position, mapping
  trusted the list's positions, and mapping saw that position.
  Otherwise a stop is told apart as before
  (`AndroidScreenInvestigation.cs`).
- **Why only positions mapping saw.** Past what mapping saw, a list
  may go on without end, and positions would make every stop there
  look new. There, words still tell stops apart, so a list that comes
  round still ends the swipes.
- **Limits.** The swipes still begin from where Explore by Touch left
  TalkBack's focus, which may be a cut card that scrolls the list on
  the first swipe; the left swipes now come back over the first
  screen instead. A list that gives no item positions, or whose
  positions mapping did not trust, is told apart by words as before.
  The rule applies to every pass that tells stops apart, the Tab pass
  included. Not yet tested on a phone.
- **Tests.** On a list whose seven labels come round, with the swipes
  starting from the last whole card in view, a test checks that the
  left swipes go on to the list's first item, and that each of the
  first screen's cards above the start is credited to a left swipe. A
  unit test checks that a position decides only for a child of the
  mapped container, at a position mapping saw, given by no other child
  in view, and only when mapping trusted the positions. Each rule was
  checked to fail with it broken, except limiting the rule to the
  mapped list inside the stop key: in the test rig, every list that
  scrolls is the mapped one (observation from mutation runs).

### Run 160402 at cc17309 (2026-12-08)

A run on the same looping list, which finished by itself. What the
report showed (observation from Android's events and trees, unless
marked):

- **Fix H worked.** Every method reached all nine cards of the first
  screen. Tabs 1 to 9 were credited in order, and left swipes 20 to 28
  were credited to the cards at rows 8 back to 0.
- **The screen was first seen part way down.** Mapping found the list
  about 112 pixels down from its start when the screen was first seen.
  Not fixed.
- **Mapping still said the step brought nothing new.** All five labels
  were in view on the first screen, so the step forward brought only
  words mapped already, at rows mapping had not seen. Mapping ended
  saying the step "moved its content but brought nothing new", as it
  did in runs 125910 and 150017, though the row numbers showed the list
  had gone further along.

Three fixes were built as general rules (2026-12-08), two of them for
findings from earlier runs:

- **C. Drags learn from going past, not only from falling short.**
  When the recorder drags a list back to where testing began, each drag
  that moved the content now teaches the next by the difference between
  how far it was sent and how far the content went, short or past. A
  drag that went past takes that much off the next, where before only
  drags that fell short were learnt from, as run 221800 showed
  (`ApproachAsync` in `AndroidScreenMapping.cs`).
- **E. A stop by hand during a return says so.** When the tester stops
  the run while the recorder is scrolling the mapped list back to the
  start, the status now says so, and before what: for example, "while
  the recorder was scrolling the mapped list back to the start before
  direct touch, which is setup, not test evidence". In run 100245 the
  report gave the Tab pass as not run with no word of the return
  (`AndroidScreenInvestigation.cs`).
- **G. A list that brings known words at new rows comes round.** Where
  a step that moved the list brought only items whose words were mapped
  already, mapping now ends saying the list comes round when Android's
  row numbers show the step went further along: every whole item in
  view has a position, no two share one, none has other words at a
  position seen before, mapping trusted the positions until then, and
  at least one is at a position mapping had not seen. Otherwise, as
  where Android gives no positions, gives them to rows on screen, or at
  a list's end, mapping says the step brought nothing new as before
  (`AndroidEndlessLists.cs`, `AndroidScreenMapping.cs`). The report
  marks the row numbers and words as observation, and that the list
  goes on repeating them as inference. When mapping stops is
  unchanged; only how its end is told and named changes, and, as for a
  list that comes round by its order, the recorder does not then wait
  at that point to see whether the list grows.
- **Limits.** None of the three has been tested on a phone. E covers a
  stop during the scroll back to the start of the mapped list, not
  other setup. G needs row numbers that Android gives the list's own
  items; a list with repeating words and no row numbers still ends with
  nothing new.
- **Tests.** A test with drags that go 30 pixels past checks that the
  return ends where testing began, by 3 drags, and the earlier test of
  drags that go past by turns was updated for the learning. A test
  stops the run on the first drag of the return before direct touch
  and checks the status. A test maps the five-label list with row
  numbers and checks the end, its words and the report lines, and two
  tests check that without positions, or with positions on screen, it
  still ends with nothing new. A unit test checks each condition of G
  item by item. Each rule was checked to fail with it broken
  (observation from mutation runs).

### Run 172021 at d8a8546 (2026-12-08)

A run on the same looping list, which finished by itself. What the
report showed (observation from the report, unless marked):

- **Fix G worked.** Mapping ended saying a step brought, at positions
  not mapped before, only words mapped already, starting with "Yellow
  card", and the Tab and swipe passes ended at row 18 with the same
  wording. Every method reached all nine cards, as in run 160402.
- **Fixes C and E were not exercised.** No drag back went past, and
  the run was not stopped by hand.
- **The screen's summary line was wrong.** It said "Its list comes
  round to its start", the words for a list that brings its items
  again in order; this list brought known words at new rows (checked
  in `AndroidInteractionReportDocument.cs`).

One fix was built (2026-12-08): the summary line now says "Its list
comes round to items mapped already, by Android's row numbers" where
mapping found it so, and keeps the old words otherwise. The report
code is in the Windows app, which the tests do not reference, so the
change is checked by the app build only. Not yet tested on a phone.

### Fixture

A Long Screen Fixture with:

- a plain scroll view of about 30 mixed controls;
- a recycling list of 50 items;
- a top bar and a bottom bar that can cover focused items;
- a sideways carousel;
- a list that loads more items at its end, with content after it, such
  as a footer, that more items keep pushing away;
- a list that comes round to its start again;
- a slide show with pause, previous and next controls, placed so the
  first screen shows only part of it and its controls are below the
  first screen.

Built as the separate Long Screen Fixture app
(`android/long-screen-fixture/README.md`, 2026-12-06), before any stage
3 recorder code. Its long page holds 34 controls under fixed top and
bottom bars that the content scrolls behind, a row of eight cards that
scrolls sideways, and a slide show sized and placed from the space
between the bars, so on any phone the first screen shows only the top
of its card and none of its controls, yet the whole show fits once
scrolled into view. It adds three faults for the new checks: a drawn
control reached by touch only, hidden from accessibility services and
keyboard focus; a box that scrolls by touch with no scroll actions; and
a list of plain rows with no collection information. Its other screens
are a recycling list of 50 products, a feed of three item kinds in a
repeating order that loads 10 more after a 1.5 second loading row,
without end, ahead of a footer, and a list of seven colour cards that
repeat without end. The lists are framework `ListView`s, because the
fixture build has no androidx libraries; a `RecyclerView` or Compose
list is not covered.

### Done when

Every target on the fixture is found. Each method's result is given
for every target, focus hidden behind a bar is reported where the
fixture has it, and every method ends back at the start. The list that
loads more is reported as such, with its evidence, and the content
after it is listed for review; the list that comes round is mapped
once. The slide show cut by the first screen is scrolled whole into
view before it is watched, its pause check is made and each of its
slides is tested.

## Stage 3a: Android widgets and selectors

Added 2026-12-14, after run 170011 at 52f1d9a on a real app stopped on
a settings page. Mapping took a dropdown control for a scrolling list,
and its setup drag opened the dropdown's list in a window of its own.
The explorer then had no rule to close it, and asked the tester. The
same gap covers every Android control that holds a value or opens a
selector. Mapping can change such a control while calling it setup,
and direct touch can change it and leave it changed. This stage
handles them as a group, before stage 4. Stage 5's forms build on its
rules, and its earlier list of other inputs (switches, sliders,
spinners and pickers) moves here.

The controls come from Android's own widgets (the
[android.widget package](https://developer.android.com/reference/android/widget/package-summary)),
Material's components (the
[Material 3 component list](https://m3.material.io/components)) and
Compose's roles (the
[Compose Role reference](https://developer.android.com/reference/kotlin/androidx/compose/ui/semantics/Role):
Button, Carousel, Checkbox, DropdownList, Image, RadioButton, Switch,
Tab and ValuePicker).

### What run 170011 showed

What the recording showed, from Android's events and trees unless
marked:

- **The only scrollable node was a dropdown.** On the settings page,
  the one node Android marked scrollable was a Spinner 59 pixels tall,
  beside a row's label. It offered click, long click and Show on
  screen, and no scroll action. The page had no list or scroll view.
  Old: the container rule dates from stage 3, slice 1.
- **Mapping took it as the main container (checked in the code).** The
  container search counts every node on screen that Android marks
  scrollable or that offers a scroll action, and the largest one that
  does not scroll only sideways is the main container
  (`AndroidScrollContainers.Find`). Old.
- **The scroll action was refused, so a slow drag followed (checked in
  the code).** Mapping's first step, a scroll action backward, was
  refused, and nothing moved. Mapping then sent its slow drag: 800 ms,
  from a quarter to three quarters of the container's length, here
  about 30 pixels inside the Spinner (`AndroidScreenMapping.DragPoints`,
  `DragLength`). Old.
- **The drag opened the dropdown's list.** Android reported a long
  click on the Spinner, then a new window of the app titled "Popup
  Window", holding a list of three options under the Spinner. That the
  slow drag counted as a long press is an inference: at about 37 pixels
  a second, the finger stayed within Android's touch threshold for most
  of the press. Which Android path opened the list is not checked (see
  the open points).
- **Android left the page out of its window list.** While the list was
  open, Android reported the page's window as removed and the popup's
  window as added, and the trees listed only the popup among the app's
  windows. The popup counted as a dialog only because it was narrower
  than the screen (`AndroidScreenSignature.Of`, checked in the code).
  Old.
- **The drag is missing from the report (checked in the code).** A
  mapping step is added to the list of steps only after the tree read
  that follows it. That read found another window in front and stopped
  mapping, so the report gave one input, the refused action, when two
  were sent. Old.
- **Nothing closed the list (observed, and checked in the code).** A
  mapping stop for leaving the screen ends the visit. The next route
  found the phone on a screen not in the graph and asked the tester at
  once (`AndroidAppExploration.FollowAsync`, `AskForHomeAsync`). No Back
  or other key was sent between the stop and the request. Old.

None of these was caused by slices 41 to 43.

### Today

- **Checked** (`AndroidScrollContainers.cs`): any node marked
  scrollable or offering a scroll action is a container. No control
  that holds a value is left out.
- **Checked** (`PhoneTreeChecks.cs`, `PhoneContextChecks.cs`): the
  passive checks already leave a Spinner out when judging scroll
  containers, and name Spinner, SeekBar, RatingBar and Slider as
  controls that select a setting. The explorer does not use either
  rule.
- **Checked** (`AndroidProposalInputPlan.AcceptsTouch`): a checkable or
  editable node counts as accepting a touch, and direct touch taps it.
  Nothing taps it again or reads its state to restore it.
- **Checked** (`AndroidInWindowArrival.cs`): an expanded state, or an
  expand or collapse action, is one of the signals for a panel opened
  in the app's own window. It is not reported as the control's state.
- **Checked** (`AndroidScreenSignature.cs`): a window is a dialog when
  a window of the same app is below it, or when it is narrower than the
  widest app window.
- **Inference, from Android's source:**
  - Android's seek bar, the base of SeekBar and RatingBar, offers
    scroll forward and backward. Each one moves the value by a
    twentieth of its range
    ([AbsSeekBar](https://android.googlesource.com/platform/frameworks/base/+/refs/heads/main/core/java/android/widget/AbsSeekBar.java)).
  - Android's NumberPicker, used in its time and date pickers, marks
    itself scrollable. Its scroll actions change the value by one, and
    with wrapping on they never reach an end
    ([NumberPicker](https://android.googlesource.com/platform/frameworks/base/+/refs/heads/main/core/java/android/widget/NumberPicker.java)).
  - So on a screen with no larger list, mapping can make a slider or a
    number picker its main container, change its value at every step,
    and report the input as setup. No phone run has shown this yet.
  - A Spinner shows its options in a dropdown anchored to it or in a
    dialog
    ([Spinner](https://developer.android.com/reference/android/widget/Spinner)).

### Rules for every control

1. **Recognised by what Android reports, then by behaviour.**
   - The class Android reports for the node, with the classes it is
     built on.
   - Its states: checkable and checked, including partly checked
     ([AccessibilityNodeInfo](https://developer.android.com/reference/android/view/accessibility/AccessibilityNodeInfo.html)),
     selected, range info, expanded state and collection info.
   - Its actions: set progress, expand and collapse, scroll, and the
     others in Android's
     [action list](https://developer.android.com/reference/android/view/accessibility/AccessibilityNodeInfo.AccessibilityAction).

   A class name is a declaration only, never proof. Good practice is
   never assumed, so a control that declares nothing is recognised by
   what it does after an input: a small window that opens beside it, a
   value that changes in its own text, or content that is not a scroll.
   Each recognition says which signals it used, as observation or
   inference.
2. **Setup never changes a value.** Mapping, routes and moving content
   back send no input to a control that holds a value or opens a
   selector. A change from a setup input that is not a scroll stops
   that setup with a reason and is undone (change 4).
3. **A test input that changes a value is put back.** The value is read
   before and after the input, and restored. The restore is checked
   and the result reported. A restore that fails is reported as an
   item for review, with the value the app was left with.
4. **Choosing an option is asked about first.** Options in a selector
   change what the app does, so they are tapped only after the tester
   allows it, as for risky controls (see
   [Asking the tester](#asking-the-tester)), unless the project's
   instructions explicitly allow it (stage 4). Until that question is
   built, options are reported as skipped, with the reason.
5. **States are reported.** For every control, the state before and
   after each input, and whether TalkBack spoke the change.

### Changes

1. **Controls that hold a value are not containers.** Mapping leaves
   out a node when any of these holds:
   - Android reports it as a Spinner, Gallery, NumberPicker, SeekBar,
     RatingBar, or a class built on one;
   - it has range info, or offers the set progress action;
   - it is checkable;
   - after a scroll action, its own text, state description or range
     value changed while nothing inside it moved.

   The last rule catches a custom control that declares nothing else.
   The report lists each control left out, with the reason, so a real
   list that is left out by mistake can be seen.
2. **Drags that are not long presses.**
   - A setup drag moves fast enough to leave Android's touch threshold
     well before the long-press time. The touch threshold scales with
     the screen's density. The long-press time is read from the phone,
     since a user can set it in Android's accessibility settings.
   - Where the container allows, a drag starts away from nodes that
     offer a long click and from the screen's edges, where Android's
     system gestures and the edge swipe of a drawer start.
   - A long click that Android reports during a setup drag is a stop,
     with the node it was on.
3. **Setup steps are listed as they are sent.** A step is added to the
   list when it is sent, and its result is filled in once the tree is
   read. A step after which mapping stopped is listed with that stop.
4. **Undoing a setup input that opened a window.** When a setup input
   brings another window of the app to the front:
   - on screens other than home, one checked Back is sent, only while
     that window is still in the tree, and the screen must then be the
     one under test, with its controls' values as before;
   - on home, Back is not sent (the rule above all stages). The window
     is closed by a tap outside it, where no control declares a touch,
     as overlays are closed in stage 2, or by Android's dismiss action
     where the window offers it, and then checked the same way;
   - when neither works, the tester is asked, and the request names
     the window and the input that opened it.
5. **Popups as selectors.**
   - **Signals, without AI.** A new window of the app that appears
     after an input on a node, near that node or over it, and holds a
     list. Android may drop the window behind it from its list while
     it shows, as in run 170011. A dialog holding a list of checkable
     items is a selector too.
   - **Selector or menu.** A selector has a chosen item, shown checked
     or selected, or shown as the text of the control that opened it.
     A menu's items are actions. Both are overlays.
   - **Node.** The popup becomes an overlay node under the screen it
     opened over, keyed by the control that opened it and its own
     shape, as stage 2 does for panels. It is never a new screen.
   - **Report, as separate items.**
     - The options, and which one is chosen.
     - Whether the opening control has a role and name, and whether
       it gives its value and its expanded or collapsed state.
     - Whether TalkBack focus moved into the list when it opened.
     - Whether the options can be reached by TalkBack swipe, Explore by
       Touch and Tab.
     - Whether content behind it can be reached, as in stage 2.
     - Whether Back closes it, and where focus goes afterwards.
   - **Closing and checking.** After testing, the popup is closed as in
     change 4. The opening control must show the same value as before.
   - **Choosing.** Only under rule 4. After a choice, the original
     option is chosen again the same way and checked.
   - **Menus.** A menu item is a target like any other. It may open a
     screen or change something, so the risky-control rules hold.
6. **A popup as wide as the screen.** The dialog rule also takes a
   window as one over the screen when it appeared after an input on
   the screen, and the screen's window left Android's window list at
   the same moment. Width alone does not decide it.
7. **Two-state controls.**
   - **Covers** Switch, CheckBox, RadioButton, ToggleButton,
     CheckedTextView, chips that filter, segmented buttons and toggle
     groups, and their Compose forms.
   - **Evidence.** A change of state is the activation evidence: the
     checked state, the partly checked state, or the selected state.
     Whether TalkBack spoke the new state is reported.
   - **Restore.** A second tap restores a toggle. A radio button or
     segment is restored by tapping the one chosen before. Both are
     then checked.
   - **A system window opened by a change**, such as a permission
     request after a switch is turned on, is another app in front. It
     is closed with a checked Back, which refuses the request. The
     switch's state is then read again, and the whole sequence is
     reported.
8. **Controls with a range.**
   - **Covers** SeekBar, Slider and range sliders, RatingBar, and
     Compose sliders.
   - **Report.** The range info: its least, greatest and present
     values, as Android gives them. Whether TalkBack speaks the value
     on focus and on change.
   - **Test.** Each method's own way of changing a value, one step at
     a time, then one step back, with the value checked each time:
     TalkBack's adjust gesture or scroll action, arrow keys for the
     keyboard, and a short drag along the control for touch.
9. **Pickers.**
   - **Covers** DatePicker, TimePicker, CalendarView, NumberPicker and
     Material's date and time pickers, in a dialog or on the screen.
   - **Recognised** by their classes, or by a dialog holding controls
     with a range or number wheels.
   - **Testing.** They are tested for reaching and naming each part,
     and for whether a value can be changed by each method. Any change
     falls under rules 3 and 4. A picker in a dialog is closed by its
     cancel control or by Back, and the value it was opened from is
     checked.
10. **Drags that do something else.**
    - **Pull to refresh.** A drag at the start of a list, past its
      edge, is the refresh gesture. Mapping's step back to the start
      sends exactly that. At the start edge, mapping uses the scroll
      action, or ends a drag before the edge. A refresh seen after a
      setup step, such as a progress indicator at the top and the
      list's items read again, is reported.
    - **Swipe to dismiss.** Setup drags run only along the
      container's axis, and never start on an item that offers a
      dismiss action. An item that is gone after a setup drag is a
      stop.
    - **Drag handles.** A drag never starts on a node that offers
      Android's drag start action.
11. **Expanding and collapsing.**
    - **Covers** groups in an expandable list, accordions, and controls
      that show or hide content in place.
    - **Report.** The expanded state before and after (collapsed,
      partly expanded or fully expanded, as Android 16 added it,
      [API 36 changes](https://developer.android.com/sdk/api_diff/36/changes/android.view.accessibility.AccessibilityNodeInfo)),
      the expand and collapse actions offered, and whether TalkBack
      spoke the change.
    - **Restore.** The control is collapsed again and checked. Bottom
      sheets keep the rules of stage 3.

### As built: slice 13, focus behind an open overlay, and content the swipes never reached (2026-12-18)

Slice 12's judgements showed two gaps: focus that went to a control
behind an open drawer was judged only as an order departure, and text on
the screen that a swipe pass never reached was not reported at all. Two
checks close them. The success criteria they report against are named in
one place, so a change of mapping is one edit.

1. **Check A, stops that may be hidden.** For each stop in a pass, the
   tree as testing began is measured for content drawn after it. A node
   is drawn over the stop when it is neither the stop's ancestor nor
   under it, and where their branches part its branch comes later in
   Android's drawing order (the order Android reports when the two
   differ, and otherwise the order in the tree). Only nodes with
   something to show count: text, a description, or a node that responds
   to a tap or a long press. Empty containers are often see-through
   hosts that span the whole window, so they do not count. A stop is
   asked about when content drawn over it covers at least half its box,
   or when a panel is open and the stop lies outside it (measurement
   from the tree).
2. **Check A, the model's answer.** The tree cannot recover an open
   panel's extent in every case, so for each stop asked about the model
   answers whether it is visible, partly hidden or entirely hidden, by
   what, and whether an open overlay is modal, not modal, absent or
   unclear, with a confidence and its evidence (inference from the
   model). Focus outside an overlay judged modal is a failure of WCAG
   2.4.3 Focus Order. A Tab stop judged entirely hidden is a failure of
   WCAG 2.4.11 Focus Not Obscured (Minimum). A swipe stop judged entirely
   hidden is listed without a success criterion, since 2.4.11 is about
   keyboard focus. A stop judged partly hidden is listed for review, and
   a stop with no usable judgement is listed for review with its
   measurement.
3. **Check B, text the swipes never reached.** Only a swipe pass that
   ran to its end is checked, and only when TalkBack's speech for the
   whole pass was kept or not collected at all. The text that should be
   reached is each shown node with words, at least half inside the app's
   window, not mostly under content drawn after it, not content that
   changes by itself and, with a panel open, inside it. A text is reached
   when a stop read its node (the stop itself and, when it has no
   description of its own, the nodes under it with words down to the
   next stop), or when TalkBack spoke its words during the pass, so a
   label TalkBack gives another control counts as reached.
4. **Check B, the findings.** Each text the complete pass never reached
   is one finding. The model answers whether it lies behind an open
   overlay that is modal, and whether it carries information found
   nowhere else on the screen (inference from the model). Text behind a
   modal overlay is not a failure, since the swipes should not reach it
   while the overlay is open; Android rightly hides content beside an
   open modal drawer from accessibility services. Otherwise, text in the
   tree is a failure of WCAG 1.3.2 Meaningful Sequence, and text Android
   reports as not important for accessibility, which hides it from
   accessibility services, is a failure of WCAG 1.3.1 Info and
   Relationships. The information judgement never removes a failure.
   With no usable judgement on the overlay, the text is listed for
   review, since the tree alone cannot tell text a modal overlay rightly
   hides from text the app leaves out.
5. **One question.** Both checks join slice 12's question for the
   visit: the picture numbers the stops asked about and, on a separate
   mark, each unreached text, and the answer holds `departures`,
   `hidden` and `unreached`. It is parsed strictly as before.
6. **The report.** Each pass in the Focus order section gains "The pass
   did not run to its end", "Focus outside the open overlay", "Focus on
   hidden content", "Content the swipes never reached", with the texts
   behind an open modal overlay and those for review listed apart, and
   "Text hidden from accessibility services". The run summary adds a
   paragraph counting check B's results.
7. **Checking without the phone.** The replay tool's `focus` command
   measures the cover of each stop from the live tree it matches and
   TalkBack's speech from its log. A recording does not say whether a
   swipe pass ran to its end, so check B is "not checked" by default;
   `--assume-complete` treats every pass as complete, to exercise the
   model, and then overcounts, since many passes were really cut short.
   Over four past recordings, an open drawer's Tab pass gave exactly one
   failure of 2.4.3 for focus outside the drawer and one of 2.4.11 for a
   stop the drawer hid entirely, and the text beside the open drawer was
   judged behind a modal overlay. The model's departure judgements
   varied between runs with the larger question (inference from the
   model), which leaves every failure unchanged.
8. **Not in this slice.** A TalkBack scroll that moves a bottom sheet
   still ends the investigation; that guard is unchanged.
9. **Commit.** Built in commit `c463cfa` (2026-12-18), on `main`
   after `8a29523`: 16 files, 1,656 lines added and 131 removed.
   - **New.** `AndroidFocusReach.cs` holds the success criteria's names
     (`AndroidFocusCriteria`), the cover rule, the panel rule, what a
     stop reads, and check B. `AndroidInteractionExplorationTests.FocusReach.cs`
     holds its 11 unit tests.
   - **Changed.** The model's question (`AndroidFocusVision.cs`, prompt
     `live-focus-order` version 2, with `hidden` and `unreached` in the
     answer's schema), the strict reader (`AndroidFocusModel.cs`), the
     measurement and the investigation's record of each pass
     (`AndroidFocusOrder.cs`, `AndroidFocusCapture.cs`,
     `AndroidScreenInvestigation.cs`, `AndroidSwipeInvestigation.cs`),
     the question and its explorer note
     (`AndroidExplorationFocusOrder.cs`), the findings
     (`AndroidFocusOrderReport.cs`), the report
     (`AndroidInteractionReportDocument.cs`), the live caller
     (`AndroidInteractionScan.cs`), the replay tool's `focus` command
     (`FocusReplay.cs`) and slice 12's tests, whose answers now carry
     the two new lists.
   - **Checked offline.** The full test suite passed 4,080 of 4,091,
     with 1 skipped and the 10 known browser evidence and Chromium
     launcher failures, none in this slice. The placement replay over
     three past recordings was byte for byte the same as before, and
     scored 697 places right, none wrong and 8 undecided. Without
     `--assume-complete`, the replay of one past recording reported
     check B as not checked on all 9 swipe passes and gave the same one
     failure of 2.4.3 and one of 2.4.11 for its open drawer.
   - **Not yet checked on a phone.** Check B can only be tested fully
     on a phone run, where the investigation records whether each swipe
     pass ran to its end.

### As built: slice 12, whether a focus order failure harms meaning, and the report (2026-12-18)

Slice 11 measures each pass's focus order and makes every departure a
failure of WCAG 2.4.3. The owner's decision (2026-12-18) adds a hybrid:
the failure stays strict, and the model says whether it considers each
departure harms meaning, since what harms meaning is relative and focus
out of the visual order seriously affects someone using magnification.

1. **The picture.** When testing begins, the investigation keeps the
   app's part of the screen, cut from the status bar to the navigation
   bar, and the tree then. It is kept only for a pass with departures.
   Each stop shown on it, a stop read before the list scrolled, gets a
   tab at its box's top left corner with its number in focus order:
   white on magenta with a thicker magenta outline for a departure,
   white on dark blue otherwise. Stops read after the list scrolled are
   not drawn.
2. **One question per screen visit.** After a visit's input passes end,
   the explorer asks the complex model once about every pass with
   departures not yet judged: one picture per pass, the tree, the
   project description, the place's name and description, and each
   pass's order in words with every stop's bounds and why a stop was not
   compared. Slide visits are asked in the same way.
3. **The answer.** For each departure, exactly one item: the pass, the
   stop's number, `harms_meaning`, `meaning_kept` or `unclear`, a
   confidence, and evidence of at most 600 characters. The answer is
   parsed strictly: a missing, extra or repeated item, or an unknown
   value, makes the whole answer unusable, and nothing is repaired. The
   reply is kept in an explorer note, with the words "Every departure
   stays a failure of WCAG 2.4.3".
4. **No judgement.** With no picture kept, the model is not asked and the
   report says so. With no usable answer, the report gives the reason
   and says the failure stands on the measurement.
5. **The report.** Each screen gains a "Focus order" section before "How
   the test ran", with, for each pass, its summary, the failures of
   2.4.3 one per item, and the order focus took. Each failure gives the
   measurement and then the judgement, marked as inferred by the model.
   A departure judged to keep meaning adds that it stays a failure, as
   it still moves the focus away from where someone using magnification
   expects it. The run summary counts the failures, the screens they are
   on, and the model's judgements.
6. **Checking without the phone.** The replay tool's `focus` command
   takes `--shots` and `--model`, and `--description` for recordings
   without a project description, and asks each investigation's
   question as the explorer would, with the screenshot taken last
   before the investigation began and the tree then. Over three past
   recordings, the measurement was unchanged (12 departures in 9
   passes) and the model answered all 12 in 9 questions: 3 judged to
   harm meaning, 8 to keep meaning and 1 unclear (inference from the
   model). All three harms judgements, and the unclear one, rest on a
   stop the model could not see as part of the place: a control behind
   an open drawer, a list the starting tree does not have, or a control
   the picture does not show.

### As built: slice 11, focus order measured against the layout (2026-12-18)

WCAG 2.4.3 Focus Order asks that focusable components receive focus in
an order that preserves meaning and operability
([Understanding 2.4.3](https://www.w3.org/WAI/WCAG22/Understanding/focus-order.html)),
and WCAG2ICT applies it to software
([WCAG2ICT](https://www.w3.org/TR/wcag2ict-22/)). The owner's decision
(2026-12-18) is strict: visual order is the requirement, as focus that
moves out of it seriously affects someone using magnification, and a
model may add a judgement of whether a departure harms meaning but
never removes one. This slice records each pass's order and measures
it. Slice 12 adds the model's judgement and the report sections.

1. **Recording the order.** The swipe and Tab passes note each stop the
   first time they reach it: its label, its bounds, whether it comes
   after the starting focus in the order (a stop a left swipe reached
   first comes before it), whether the recorder had put the focus back
   just before it, and, for a screen with a mapped list, whether the
   stop is in the list's content, where the list's box was, and which
   view of the list it was read in. Stops credited from content
   Android reported as not visible, stops on content that changes by
   itself, stops lying mostly outside the app's window, and stops
   reached by the sweep from the other end of the screen after moving
   content stopped the swipes are kept and marked as not compared, with
   the reason.
2. **One frame.** While the list never scrolled, every stop is where
   Android reported it. Once it had, a stop in the list's content is
   placed along the joined list by the offset of the view it was read
   in, from the same placing the stitch uses (measurement). Along a
   horizontal list that is the whole frame; along a vertical one, stops
   outside the list go before it when above it and after it when below,
   and a stop over or beside it by whether its centre is nearer the
   list's top or bottom. A stop whose view could not be placed is not
   compared.
3. **Visual order.** Reading goes top to bottom and left to right, or
   right to left when most of the screen's letters are of a
   right-to-left script (measurement from the tree's text). A stop that
   holds another, such as a list reached after its items, has no place
   of its own and is not compared. Two stops share a row when they
   overlap vertically by at least half the shorter one's height. A
   stop overlapping two stops that do not overlap each other spans
   rows: it goes before them when it lies wholly on the side reading
   starts from, as a panel down that side, after them when wholly on
   the other side, as a switch beside a label and its description, and
   otherwise by its top.
4. **Departures.** The stops left out of the longest run whose visual
   places rise in focus order are the fewest that would have to move
   for the orders to match. Each one is a departure, written as one
   item: its number in focus order, its place in visual order, and the
   stops it lies between on the screen (measurement from the trees).
   Every departure is a failure of 2.4.3. Each pass is measured
   separately, and a later visit's passes are kept as later visits.
5. **Checking without the phone.** The replay tool's `focus` command
   estimates each investigation's passes from a recording's focus
   events. For recordings made before the Explorer channel, a swipe
   stop is the first accessibility focus event after TalkBack's log
   recognized a swipe to the next or previous item, on the phone's
   clock, within 2 seconds and with no touch between; the focus held at
   the pass's first swipe is the start; an input focus change is a Tab
   stop; and stops after Android reports a scroll are not compared.
   Three corpus recordings gave 120 passes and 435 compared stops, with
   12 departures in 9 passes (estimate). Two earlier versions of the
   estimate were wrong and are recorded here: matching swipes by the
   time the log reached the recorder, which runs behind the events,
   gave each focus the previous swipe's direction; and a 2 second
   window took stops reached by Explore by Touch as swipe stops.
   TalkBack navigates with wrapping on (observed in its log), so a swipe
   past the end of its order goes on from the other end.

### As built: slice 10, the explorer on the timeline (2026-12-18)

The player showed the explorer's notes among the tester's markers, and
showed none of its inputs: the explorer sends them through the companion
app or ADB, not through the touch screen, so the phone's touch records
do not hold them. Replaying a recording did not say what each input was
for. This slice puts the explorer's work on a timeline lane of its own,
Explorer, with a filter of its own.

1. **A channel of its own.** New recordings hold the explorer's records
   on the channel `exploration.android`: one step for each input it
   sends, one decision for each placement, and its notes. The Markers
   lane keeps the tester's own markers only. The player's Explorer
   filter shows or hides the lane, and the properties panel shows a
   record in words before its values.
2. **A step for each input.** Every input the explorer sends is written
   as a step, at the session time it began sending it: a direct tap, an
   Explore by Touch touch, a swipe to the next or previous item, Tab,
   Shift+Tab, Back, a slow drag, an accessibility action such as a
   scroll, opening the app again, and turning TalkBack on or off or
   putting the phone's modes back. Each step holds its number, the
   input, the point and the end point of a drag, the node under the
   point with its words and class, the place last decided, the reply
   (sent, refused or failed, with the phone's own answer), and the
   phone's time for it when the companion gave one (measurement). The
   Tab guard, which checks the window before a Tab key and sends
   nothing, is not a step.
3. **What the input was for.** Each step holds the activity the explorer
   was doing when it sent it: testing by direct touch, Explore by Touch,
   swipe or Tab; mapping the screen; returning to the screen under
   test; following a route; finding where the phone is; putting a value
   back; cancelling a picker; putting content back; scrolling a list to
   the segment tested next; closing what opened over the app; or setting
   the phone's modes. The activity is set where that work begins and
   holds for the inputs it sends, so a new kind of work that forgets to
   set one is not hidden: its inputs are written as "activity not
   known", and the exploration report lists them by input
   (measurement). Inputs of a testing activity are marked as test
   evidence; the rest are setup. The step's intent says it in one
   sentence, as "Tap "Search" (Button), to test it by direct touch, on
   Place 1, Home." These are the explorer's own records of why it sent
   an input, not a judgement of the app.
4. **A decision for each placement.** Each placement writes the place it
   decided, with the node bound to it, the verdict (known, new,
   undecided, other app or loading), the channel that decided it
   (trees or model), whether it was an arrival or a check, its reason,
   and the line the notes already hold.
5. **Older recordings.** The player finds events by their recorded
   channel, so the explorer's notes in recordings made before this
   slice stay on the Markers lane; for a phone recording with no
   Explorer records, the filter summary says so. The replay tools read
   notes from both channels.

The TalkBack exploration window's own swipes, an older tool apart from
Explore app, are not steps yet.

### As built: slice 9, pickers as named overlays and pickers inside the app's window (2026-12-18)

Slice 8 cancelled a picker in a window of its own but recorded nothing
for it, and it did not check panels the app draws inside its own
window. A picker opens over the screen it was opened from and can only
be cancelled or confirmed, so by the design rules it is an overlay of
that screen, not a screen. This slice records it as one.

1. **A picker is an overlay of the screen it opened over.** After a tap,
   the place the phone shows is placed as for any tap, so the model
   names and describes it as any place. When it is a picker, it is
   kept as an overlay over the screen the tap was on, in a window of
   its own or in that screen's window, numbered as an overlay, as
   "Overlay 5, Date picker, over Screen 3". The tap is
   recorded as an edge to it. The placement host keeps it as an
   overlay over the same place, so later questions see it as one.
2. **Not explored.** Its testing is marked not explored, with the note
   that it is cancelled with Back each time it opens and its parts are
   not tested yet. No route goes to it. The graph's summary counts
   pickers apart from screens and dialogs.
3. **A picker found again.** Only a place found for the first time is
   checked. A place found before is a picker when it was taken as one
   then, so the same picker opened again is cancelled without another
   question.
4. **Pickers inside the app's window.** When a tap changed the screen's
   own window and the change is taken as an overlay, by the tree's
   panel signals or by the placement model, the same check is made on
   that overlay. For the tree, only the nodes the tap added count,
   inside the panel's area where it is known, so a date field the
   screen already held inline is not taken as a picker that opened.
   For the model, the question names the panel and its bounds in phone
   pixels; the prompt is at version 2.
5. **Cancelled with Back.** A picker in its own window is closed when
   its window is gone, and one inside the app's window when none of
   the nodes it added are left. Back is sent again only after a Back
   that closed another window, as in slice 8. The return Back is kept
   as the picker's unconfirmed edge back to the screen.
6. **The tree decides only for a dialog-sized window or panel.** A
   window or panel covering nine tenths of the display or more may be
   a screen with a date field or calendar inline, so the tree's picker
   classes do not decide it; the model is asked. This narrows slice 8,
   which took any new window with a picker class as a picker.
7. **A picker Back did not cancel.** The phone placed on a picker is
   never a place to go on from, since its only way out already failed,
   so the tester is asked, as for any return that fails.

Still not built: the items listed after slice 8.

### As built: slice 8, switches put back and pickers cancelled (2026-12-18)

A real-app phone run turned off three switches on a preferences
screen with direct taps and left them off, then tapped the screen's
confirm button. Taps on a date field and a time field opened Android's
pickers, which were recorded as two new screens named only as dialogs,
and the run ended in the time picker. The switch taps and the pickers
as screens were old behaviour: rule 3 and changes 7 and 9 were planned
but not built (observation from the report).

This slice builds the put back of rule 3 for two-state controls
(change 7) and the cancel of change 9.

1. **Values compared after each direct tap.** Once the screen under
   test is confirmed after a tap, by staying on it or by a confirmed
   return, the values of the controls that hold one are compared with
   the tree read before the tap. A control is matched by view id,
   class and place among nodes with both, as mapping already matched
   them. A control mostly inside an area that changes by itself is
   left out, since no input explains its change. A control that is
   gone is not a change.
2. **Two-state controls put back.** A control that is checkable before
   and after, with its checked state changed, is two-state. When one
   option became chosen and exactly one other was cleared, as a radio
   button or segment, the recorder taps the one chosen before.
   Otherwise, as a switch, check box, toggle or filter chip, it taps
   the same point again. The tree is then read and compared with the
   tree before the first tap. The report gives the sequence, with both
   tree numbers, as observation from the trees.
3. **A value left changed is an item for review.** When the restore
   tap is not sent, the control is outside the app's window, or the
   tree still shows the changed value, the value is listed under "A
   value a tap changed and the recorder did not put back". A value of
   another kind, such as a field's text or a slider's position, is
   listed there too, with the reason: those are not put back yet.
4. **The count in the report.** "How the test ran" says how many values
   taps changed, how many were put back and checked, and how many were
   left changed, with each one listed.
5. **Pickers recognised by the tree.** When a tap opens a new window of
   the app, it is a picker when its tree holds Android's DatePicker,
   CalendarView, TimePicker or NumberPicker, a class from Material's
   date or time picker packages where Android reports one, or, in a window that covers less than
   nine tenths of the display, an enabled control with a range that
   takes input. A progress bar showing a load has a range but takes no
   input, so it does not count.
6. **Pickers recognised by the model.** A picker the app draws itself
   may declare nothing. For any other new window of the app, the
   complex vision model is asked whether it is a picker, from the
   project's description, the place the tap was on and its description,
   the control tapped, the app's part of the screen with the window
   open, and the window's tree. The answer is held to its schema, a
   kind (date, time, date and time, date range, number, colour, another
   value, not a picker, unclear), a confidence and the evidence, and
   is recorded as a marker, as an inference from the model. A list of
   options or a menu is not a picker. With no usable answer, the window
   is handled as before.
7. **A picker is cancelled, not explored.** Back is sent, which cancels
   a picker dialog without choosing a value. When the picker's window
   is gone, the screen under test is confirmed as for any return, and
   no screen or edge is recorded for the picker. Back is sent again
   only after a Back that closed another window, such as the keyboard,
   so each Back must make progress. In the run above, the first Back
   on the time picker closed only the keyboard (observation from the
   report). A picker still open after a Back
   that closed nothing ends the return, and the tester is asked as for
   any return that fails.
8. **The tap's result.** A tap with no Android click that opened a
   picker reads "Opened a picker, cancelled" in place of "Opened
   another screen or app". A click Android reported keeps its result.
   After the cancel, the opening control's value is checked as in
   items 1 to 3.

Still not built: testing a picker's parts and changing its value
(change 9), controls with a range (change 8), the system window a
change can open (change 7), choosing options (rule 4), and the
question before a risky tap. A failed model call does not yet stop the
run.

### As built: slice 7, the frame round a list, setups tried in turn, the edge that moved, and segments past an empty first (2026-12-15)

Built after the phone run at slice 6, which reached 26 screens and then
asked the tester to go back to the first screen while the phone was
already on it. The tester stopped the run. It holds fixes for five old
issues seen in that run, and for a sixth old issue found while testing
this slice; none was caused by slice 6. Slice 6's fix A worked in that run
(observed). In the recorder only. No phone run has checked this slice.

**What the recording showed.**

- **Old, since the match of a list scrolled to items not seen (checked
  in the trees and the code).** The phone was on the first screen, in
  its own window. The explorer took it as a screen found later, in
  another window, whose list ran nearly the full height of the screen.
  Two screens in the same window parts are told apart by their shape
  with the list's nodes left out. The rule that leaves them out allows
  a margin of a tenth of the list's size round it, so with a list that
  big, every view the size of the screen was left out too. Only the
  root was left, and every screen of the app has one, so any screen
  with the same window title matched.
- **Old, a consequence of the first (observed).** The explorer then
  scrolled that screen's list back to its start. On the first screen
  that scroll went to a bottom sheet, which slid down, so the map above
  it grew to fill most of the screen.
- **Old (inference from the code and the markers).** Placing the phone
  tried a scroll back or a move back, but a single flag stood for both.
  After the scroll back found no known screen, the move back of
  content a container moved was not tried, and the move back of a
  layout change that stopped testing had been dropped. So the first
  screen, in a sheet layout not seen before, was never set up again,
  and the tester was asked.
- **Old (checked in the trees and the code).** The line that says what
  moved quoted the leading edge of the first item, here the map's top.
  The map's top was at the edge of its container both times, where
  Android cuts an item's bounds, so the line gave the same place for
  its top before and after. Its bottom was what had moved.
- **Old, since the model read each segment further down (checked from
  the report's words and the code; model replies are not in the
  recording).** On the screen with the
  long list, the model correctly saw no targets on the first segment,
  which held only text. Testing then ended before the model read the
  segments further down, so two links on the last segment, which
  Android gives as clickable and focusable, were never tested. The
  report listed the screen as investigated, with no word that the
  segments further down were not read.

**Found while testing this slice.**

- **Old, since the model read each segment further down (checked by a
  test and the code).** A segment further down that the model did not
  read, because it could not be placed in the stitched screen or had no
  picture lined up with the phone's screen, was to be given its reason.
  The loop that gave it changed the list of segments while reading it,
  which .NET does not allow, so the run stopped at a recorder error.
  It holds for any long screen with such a segment, as when TalkBack's
  touch exploration is on and Android gives no scroll distances. Fix D
  sends more screens down this path, so it is fixed here (Fix F).

**Fix A, the frame round a list is compared**
(`AndroidScreenSignature.ShapeAround`, used by
`AndroidNavigationGraph.Find`, `ScrolledLike` and `MovedLike`).

- The shape compared for a screen with a mapped list, and for content a
  container moves, leaves out the nodes inside the container, as
  before, but keeps the container and every view that holds it. So what
  is compared is the screen's own frame round its list, whatever the
  list's size.
- A tree in which the container is not found has no such shape, so it
  is not like that screen.
- The views kept stay in the shape even when every node below them was
  left out, which would otherwise count them as empty.

**Fix B, each setup is tried once in one placing**
(`AndroidInteractionExploration.PlaceAsync`).

- On an app screen not known, the scroll back of a list left scrolled
  and the move back of content a container moved are each tried at most
  once in one placing, whichever comes first.
- A scroll back that finds no known screen leaves the move back to be
  tried, both the move back found by mapping and that of a layout
  change that stopped testing. The scroll may itself have moved the
  content, as on a sheet that answers a scroll by changing its size.
- The tester is asked only when neither finds a known screen.

**Fix C, the edge that moved is named**
(`AndroidScrollMovement.Described`).

- The line follows the first item whose leading edge moved by the
  content's shift, as an item seen whole does.
- When every item that moved is cut by an edge of the container, the
  first item's trailing edge, its bottom or its right edge, is named,
  with a note that its other edge is at an edge of the container, where
  Android cuts an item's bounds.

**Fix D, segments past a first segment with no targets are read**
(`AndroidInteractionExploration.VisitAsync`, `SegmentSightsAsync`).

- When the model sees no targets on the first segment of a mapped,
  stitched screen, it still reads each segment further down, and the
  segments with targets are tested in their own sections, as when every
  target of the first segment was seen more whole further down.
- A screen that is not mapped, or not stitched, ends as before.
- TalkBack swipes and Tab keys run once for the whole screen, from its
  start, with the testing of the first segment. With nothing tested
  there, they do not run; this is not changed here.

**Fix E, the report says what was read**
(`AndroidInvestigationSummary`, `AndroidInteractionReportDocument`).

- With no targets on any segment, the screen's line says the model
  proposed no vision targets on any of the segments it read, and how
  many, so no phone input was sent.
- With targets further down only, it says none were on the first
  segment, and how many segments further down are tested in their own
  sections. The report's summary line for the screen says the first
  segment was not tested and gives each later segment's result.
- A later segment's summary, and the screen's mapping note, say that
  TalkBack swipes and Tab keys did not run, as nothing was tested on
  the first segment, where they start.

**Fix F, a segment not read no longer stops the run**
(`AndroidInteractionExploration.SegmentSightsAsync`).

- Each segment further down that the model did not read is given its
  reason in place, by its index, not while the list is enumerated. The
  run goes on to the next screen.

**Tests.**

- In `AndroidNavigationGraphTests`: a list nearly the size of the
  screen matches only a screen with the same frame round it, and not
  a screen in the same window parts with a sheet and no such list, nor
  one with the same list in another frame; the shape round a container
  is null when the container is not in the tree.
- In `AndroidScrollContainersTests`: the words for a move follow the
  first item whose leading edge moved, and otherwise name the bottom or
  right edge with the note, down and across.
- In `AndroidInteractionExplorationTests.NoTargetsFirst.cs`: with no
  targets on the first segment, every segment is read; with targets
  further down they are tested there, and with none no input is sent;
  the reason given is the headline in both cases. With no targets and
  any other reason, the headline says nothing was tested. A screen that
  is not mapped and has no targets still says no model proposals were
  available. Segments that could not be placed are not counted as read,
  each says why it was not read, and the run does not stop at an error.
- In `AndroidInteractionExplorationTests.Placing.cs`: a scroll back
  that finds no known screen still leaves the move back to be tried,
  for the move back found by mapping and for that of a layout change
  that stopped testing, and the first screen is found without the
  tester; when neither finds a known screen, each is tried once and the
  tester is asked once, whether or not mapping found the layout change.
  A move back that finds no known screen still leaves the scroll back to
  be tried, again each once, for both kinds of move back.
- Also in `AndroidNavigationGraphTests`: a frame that holds a list and
  views not shown stays in the shape round the list; the shape kept for
  a mapped screen's list is the frame round it; content moved in a
  container nearly the size of the screen is only like a screen with the
  same frame round it.
- The report document's words are not covered by tests, as the test
  project does not build the app's window code. They were checked by
  reading.

**Mutation testing.** Each mutant was run against the tests for this
slice.

- Fix A: 12 of 13 mutants were killed, for the container's views kept
  in the shape, the shape being null when the container is not found,
  the views that hold it, the views kept being left out or used as
  wholes, the views kept counted as empty, and the shape round the list
  in each place it is compared or kept. Three of them first made no
  difference, so tests were added: a frame that holds a list and views
  not shown, the shape kept for a moving list, and content moved in a
  container nearly the size of the screen. One made no difference, so
  the code was simplified: a check that the shape round the container
  was found, before it is compared with the screen's, which the split
  of the moved content already needs.
- Fix B: 8 of 9 mutants were killed, for each setup's guard, the
  layout change that stopped testing being kept past the scroll back,
  and each flag passed on by each of the three setups. Five of them
  first made no difference, so tests were added for a move back that
  comes first and for placing with and without a layout change found
  by mapping; one of them, which tries the scroll back without end,
  crashes the test process. One made no difference, so the code was
  simplified: the guard on the move back of a layout change that
  stopped testing, as the move backs pass no such change on.
- Fix C: all 8 mutants were killed, for the first item whose leading
  edge moved, the trailing edge, the words for the bottom and the right
  edge, the place given for each, the note on the cut edge, and when an
  item counts as whole.
- Fix D: all 8 mutants were killed, for the return before the model
  reads the segments further down, the condition on mapping in it,
  ending the screen, the count of segments read and of those not read,
  the count of segments tested, and the guard that let only a first
  segment with targets go on. Two of them first made no difference, so
  tests were added for a screen not mapped and for segments not placed.
- Fix E: the 1 mutant, for the headline taking the reason that counts
  the segments, was killed.
- Fix F: both mutants were killed, for the list being changed while it
  is read, and the reason not given.

The full test suite passed apart from tests that need PostgreSQL,
Chromium or Windows processes, which this build environment lacks;
none of them is an Android test.

### As built: slice 6, a return that meets a layout change, and errors that end a run (2026-12-15)

Built after the phone run at slice 5, which ended after about half an
hour with the message that the app exploration report could not be
completed, so no report was made. It holds fixes for three old issues;
none was caused by slice 5. In the recorder only. No phone run has
checked this slice.

**What the recording showed.**

- **Old, since the placement rule for a list scrolled part way (cause
  checked from the trees, markers and code; the error's type is an
  inference).** Testing of a screen ended when its bottom sheet slid up
  to fill the screen. The explorer took the phone as another screen
  already found, with its list scrolled part way, and scrolled that
  list back to its start before testing. The first step back slid the
  whole sheet down most of the screen's height. Android sent content
  change events for it but no scroll event (observed in the events).
  A step that moves items with no scroll event is taken as a change of
  layout, not a scroll, and ends the step with an error that only
  mapping handled. The return to the start before a visit did not
  handle it, nor did the exploration, so the error ended the run. The
  error's type was not recorded, so that it was this one is an
  inference: it fits the timing, the trees and the code, and no other
  path fits.
- **Old (checked in the code).** Any error the exploration does not
  expect ended the whole run in the window that shows the report. What
  had been found and tested until then was not reported.
- **Old (checked in the code).** The error's type went only to the
  program's trace, which is not kept, and not to the recording.

**Fix A, a return to the start ends at a step that was not a scroll**
(`AndroidInteractionExploration.ToStartAsync`, `ListToStartAsync`).

- The return to a list's start before a later visit ends at a step
  taken as a change of layout, as mapping's does. The step is kept,
  with its words saying why it was not taken as a scroll, and the screen
  is read again once the phone has settled, for the caller's own
  checks.
- The return of a list to where testing began, during testing and
  after testing stopped, ends there too. Its report line says the
  return stopped at that step, which was taken as a change of layout,
  and testing goes on as for any return that did not get back.
- A segment's placement uses the same return. Its steps' words already
  say the step was taken as a change of layout, so nothing was added to
  its report line.

**Fix B, an unexpected error ends the run with its report**
(`AndroidInteractionExploration.ExploreAppAsync`).

- Any error the exploration does not handle itself now ends the run as
  the expected stops do. The report is still made, with every screen
  tested until then. Its status says the exploration stopped at an
  error in the recorder, names the error's type, and says that no
  further input was requested.
- The results of the screen or slide being tested when the error came
  are not in the report, since its testing did not end. Its input is in
  the recording, and the navigation section lists it with the screens
  not yet investigated.
- Errors the window meets in making the report itself still show that
  the report could not be completed.

**Fix C, the error is named in the recording**
(`AndroidInteractionExploration.FailureWords`).

- An error that ends an exploration, or that stops its report being
  made, is written in the recording as a marker: its type, its message
  on one line, and the names of up to four of the recorder's own
  methods it was raised in, from the innermost out, without file paths
  or parameters.

**Tests.** In `AndroidInteractionExplorationTests.Errors.cs`: a return
to the start before a visit ends at a step that was not a scroll, with
no error, and returns the screen as read once a sheet still moving has
settled; a return to where testing began, during testing and after a
long click stopped testing, ends at such a step and says so in its
report line; an error in model discovery of the second screen ends the
exploration with a report of the first screen, the second listed as not
yet investigated, the error named in a marker, and the end marker still
written; an error while a slide is tested leaves that slide out of the
report and the report is still made; and an error is put in words with
its type, its message on one line and the recorder's own methods.

**Mutation testing.** Each mutant was run against the tests for this
slice.

- Fix A: 7 of 8 mutants were killed, for the return before a visit
  ending at the step, its wait for the phone to settle, the screen read
  again after it, the return of a list to where testing began ending at
  the step, its words, and each of the two report lines that say why.
  One made no difference, so it was removed: taking the list's place
  from the step, which the return finds again from the screen read
  after it.
- Fix B: all 3 mutants were killed, for the run ending with its report,
  the marker naming the error, and leaving out a slide whose testing
  did not end.
- Fix C: all 7 mutants were killed, for naming only the recorder's own
  methods, leaving out parameters, naming a method that called itself
  once, the limit of four, the message on one line, its full stop, and
  an error with no methods to name. Three of them first made no
  difference, so the test was made to raise an error from a library
  method and from a method that calls itself, and a mutant first
  written wrongly was written again.

The full test suite passed apart from tests that need PostgreSQL,
Chromium or Windows processes, which this build environment lacks;
none of them is an Android test.

### As built: slice 5, drags kept off cards, status bar windows, bare buttons and lost route controls (2026-12-15)

Built after the phone run at slice 4, which ended early with most
screens partly explored or not explored. It holds a fix for an issue
slice 4 caused, and fixes A, B and C for three old issues. Fix E, Back
once on a screen not found before, and the shape-change choice offered
after slice 3 are still held. In the recorder only. No phone run has
checked this slice.

**What the recording showed.**

- **New, caused by slice 4's fix A (checked from the trees and
  markers).** On a screen with a bottom sheet over a map, a measured
  drag up started on a row that responds to a touch. Slice 4 moved it
  down the least distance that took its start off the row. The new start
  was on an alert card, a later child of the same scrolling container,
  drawn over the foot of the sheet. The drag moved the card, not the
  sheet, and nothing was seen to move. The next step's scroll action
  overshot, a drag back down opened a panel, and mapping ended with
  `PanelOpened`. In the run before slice 4 the same drag, sent from its
  first start, moved the sheet, and mapping finished.
- **Old (checked from the events and trees).** A later visit to a
  sign-in dialog, in its own window, stopped before any input. Android
  had removed a small system window inside the status bar, the chip
  saying the location is in use, with a TYPE_WINDOWS_CHANGED event that
  named no package. The window change stop took it as the screen
  changing.
- **Old (checked from the trees).** The dialog's close control was
  saved for routes as a bare `android.widget.Button`, with no text,
  description, view id or children, which does not respond to a touch.
  The dialog held three such buttons, so the control could not be told
  apart and was "not found again". The clickable area holding it, with
  the description "Close" below it, was the only one of its kind.
- **Old (observed from the markers).** Five screens not yet explored
  were each tried twice and given up, each time failing on the same
  first step, the dialog's close control. The run then ended with no
  screen left to route to, without trying another way off the dialog
  or asking the tester.

- **Drag-start fix, a moved drag starts on no card drawn over the
  content** (`AndroidScreenMapping.Free`, `Apart`, `CoveredFrom`,
  `TouchedFirst`). Android offers a touch to a parent's children from
  front to back, the one drawn last first, and to the parent itself
  only when no child takes it
  ([ViewGroup](https://android.googlesource.com/platform/frameworks/base/+/refs/heads/main/core/java/android/view/ViewGroup.java),
  `dispatchTouchEvent`). Whether a view takes a touch is not in the
  tree: a card that reports no click can still take it, as the one in
  the run did (observed: nothing moved). So the first offered is taken
  as the one that may take it.
  - What a drag's first start is on is taken as the container's child
    that a touch there is offered first, following, at each level from
    the window's root, the visible child that holds the point and is
    drawn last, by drawing order and then by place in the tree. Where
    no child of the container is offered it, the container is taken.
  - A start moved off a control, by slice 4's fix A or by slice 2's rule,
    is not taken where it would still be inside what the first start
    was on but a touch there would be offered first to something else,
    a card, bar or panel the app draws over it, in the container or
    outside it.
  - Where no move is left, slice 4's rules apply as before: the drag is
    not sent there, and the map says so.
  - A card drawn before the content, behind it, or reported as not
    visible, does not count. The container is found as mapping finds
    it elsewhere, with its bounds allowed to have changed.
- **Fix A, a system window inside the status bar is not a window
  change** (`AndroidInteractionExploration.BarWindow`). A
  TYPE_WINDOWS_CHANGED event does not stop testing when its window is
  of Android's system type, neither active nor focused, and lies wholly
  inside another system window, on the same display, listed with the
  same bounds in the tree read when testing began and in the one read
  now. Such a window adds nothing to the app's screen. A system window
  over the app's content, or reaching past the bar, still stops it, as
  does the bar itself moving or going. The window under test is always
  of Android's application type, so the system type rules it out with
  no separate check (checked in the code).
- **Fix B, a bare button is saved as the area a tap reaches**
  (`AndroidInteractionExploration.ControlOf`). When the node a tap was
  matched to does not respond to a touch (not clickable, not long
  clickable, no click or long click action) and cannot be told apart
  from others in the tree, the control is saved as its nearest ancestor
  that responds to a touch, when that ancestor holds the node and can
  be told apart as itself, as by the words below it. A touch no child
  takes goes to the parent as an ordinary view, so a tap on the bare
  button reaches the area
  ([ViewGroup](https://android.googlesource.com/platform/frameworks/base/+/refs/heads/main/core/java/android/view/ViewGroup.java),
  `dispatchTouchEvent`). Otherwise the node is saved as before.
- **Fix C, a route control not found is counted on its screen**
  (`AndroidNavigationGraph.NotFound`, `Lost`, `GiveUpThrough`,
  `AndroidInteractionExploration.FollowAsync`). A route's control that
  is not found again is counted for that control on that screen, for
  every route that takes it, not for the one screen the route was going
  to. After two such failures it is lost.
  - A lost way back down off a screen is no longer planned. On the
    second failure the explorer asks the tester to return the app to
    home, and goes on from there to the screens left. Later routes off
    that screen plan Back, which the explorer already declines to send
    where Back went elsewhere, so they ask the tester too. The tester
    request keeps its own limit.
  - A lost way forward gives up, at once, every screen whose path from
    home takes that control on that screen, with the reason. A screen
    reached by another control, or by the same control on another
    screen, is still explored.
  - A step with no control keeps the old rule, counted for its target.

**Tests.** In `AndroidInteractionExplorationTests.Panels.cs`: a
measured drag moved off a row does not start on a card drawn over the
content, and moves the other way; a card drawn behind the content or
not visible does not keep it off; the container is still found when its
bounds have changed; a setup drag likewise; where every start is on the
row or the card, no drag is sent and the map says so. In
`AndroidInteractionExplorationTests.FocusWindowEvents.cs`: a system
window inside the status bar coming or going does not stop testing,
while one over the content or past the bar does; and each condition of
the rule on its own (event type, window type, active, focused, inside
itself, inside an application window, other display, bar moved, bar
gone, reaching past the bar). In `AndroidInWindowArrivalTests.cs`: a
bare button is saved as its clickable, long clickable or click action
area when the area's words tell it apart; it is kept when the area has
no words, when it is the only one of its kind, when it responds to a
touch itself, when it reaches past the area, and when the area is not
visible. In `AndroidNavigationGraphTests.cs`: a known tap off a screen
not found twice is no longer planned and Back is planned instead, with
counts kept per screen; giving up through a control gives up only the
screens reached through it on that screen. In
`AndroidInteractionExplorationTests.FurtherDown.cs`: a dialog's close
button with other words when found again is tried twice, then the
tester is asked, and the screen left is still investigated; a menu
button with other words is tried twice and gives up only the page it
leads to.

**Mutation testing.** Each mutant was run against the tests for its fix.

- Drag-start fix: 14 of 15 mutants were killed. These covered the new
  check in `Free` and in `Apart`, each call that passes it, the
  container for setup and measured drags, each axis, the child drawn
  last, drawing order, visibility, what the start is on, the moved
  start staying inside it, and the container found with its bounds
  allowed to change. One made no difference, so it was removed: a check
  that the first start was offered to the container at all. Without it,
  a start already on something drawn over the container is taken as on
  the container, which keeps a moved start off other things drawn over
  it too.
- Fix A: 13 of 15 mutants were killed, for the event type, the call,
  each of active, focused and system type, the window looked up now and
  when testing began, the bar being another window, of system type, on
  the same display, still listed now with the same bounds, and holding
  the window. Two made no difference, so they were removed: the checks
  that the window was not the one under test, at the start and now,
  which the system type already rules out.
- Fix B: all 9 mutants were killed, for each condition on keeping the
  node, passing over a layout that does not respond to a touch, the
  area holding the node, the area found as itself, and each of click,
  long click and the click actions.
- Fix C: all 10 mutants were killed, for routes ignoring a lost
  control, the limit and its comparison, asking the tester at once or
  never, treating a way back as a way forward, the old rule for every
  step, and giving up through a control without the screen or the
  control check, or not at all.

The full test suite passed apart from tests that need PostgreSQL,
Chromium or Windows processes, which this build environment lacks;
none of them is an Android test.

### As built: slice 4, drags that start off controls, panels that hide the page, and taps-only visits (2026-12-15)

Built as fixes A, B and D, offered after the phone run at slice 3, which
stopped about 40 minutes in. Fix C, a check of the screen's shape before
testing begins, is the next slice. Fix E, Back once on a screen not
found before, is held. In the recorder only. No phone run has checked
this slice.

**What the recording showed.** Each step below is an old issue, not
one caused by slices 1 to 3; slice 2's fixes A and B did not cover it.

- A setup drag on a form page in a WebView started on a dropdown's
  button, which sat inside a larger clickable section, and ended past
  the button. The page moved about 12 pixels, and the dropdown's list
  opened anyway (observed from the trees and events). Slice 2 moved the
  drag only so that it did not start and end on one control.
- The list, a dialog in the WebView's own tree, hid the page's nodes,
  so no item was seen on both sides of the step. The panel check then
  took the step's reach as unknown and did not apply its dialog rule
  (checked in the code). The step's events were scroll events of 44
  pixels in all; the finger travelled 251.
- Testing began with the list open, the first Tab closed it, and
  Android's window change stopped the pass (observed). The screen
  that was left was taken for another screen scrolled, and the explorer
  asked the tester for help (observed); the run waited there until it
  was stopped.
- Earlier in the same run, one screen went back and forth for about
  six minutes between visits that sent only the taps left and visits
  that ran only the methods left, sending its close button again on
  each (observed from the markers).

- **Fix A, a drag starts on no control** (`AndroidScreenMapping.DragLine`,
  `Free`). A finger that goes down on a control can be taken as a tap
  on it even when it lifts off elsewhere (inference from the run).
  - Controls are as in slice 2: visible nodes that respond to a touch,
    other than the container and what holds it. A control inside a
    larger one counts, as does the larger one.
  - At each place across the container, in slice 2's order, the drag
    is kept where it is when its start is on no control. Otherwise it
    is moved whole along the line, keeping its length and way, by the
    least distance that takes its start off every control, within the
    span clear of the screen's edges and, where the container has
    parts that stay still, still starting on content that moves. Each
    control's ends are tried, nearest first.
  - Only where no place allows such a start does the drag start on a
    control, with slice 2's rule: not to go down and up on one, moved
    off it, or no drag at all.
  - The map's summary says each drag that was moved and off which
    control, and, once, that drags started on controls where no place
    was clear of them. The second note is expected on lists whose rows
    each respond to a touch and abut, such as most native lists
    (checked in the tests). There a slow drag starting on a row is how
    a person scrolls, and the list takes the touch over once the finger
    moves.
  - Change in behaviour (checked in the tests): a drag that started on
    one control and ended past it is now moved off its start. An
    existing test's expected drag moved from (150, 409) to (150, 379)
    to (150, 379) to (150, 349).

- **Fix B, a panel that hides the page is found**
  (`AndroidInteractionExploration.Reach`). After a slow drag, or with
  no input since the step was read, the content moved no further than
  the finger's travel and the scroll events say, even when no item is
  seen on both sides of the step. Mapping's drags end with a hold, so
  the content does not fling on, and a snap to a page, which can move
  it further, comes with scroll events. The reach is still unknown
  after a scroll action with no item seen on both sides, and when an
  event gives neither a distance nor a position. With the reach known,
  slice 2's dialog rule finds the list, mapping stops with
  `PanelOpened`, and slice 2 closes it before testing.

- **Fix D, a taps-only visit leaves no methods**
  (`AndroidSegmentRuns.MethodsLeft`, used for screens and for segments
  further down). A visit that only sends the taps left runs no method of
  its own; its taps are kept as pending taps. Its stop no longer leaves
  its direct touch pass as a method for a later visit, which sent every
  tap of the screen again, including one that leaves it. A taps-only
  visit that stops before its first tap now finishes the screen
  partly, and its note adds that the taps left were not tried. The
  other half offered, never sending a tap that was already sent, then
  follows: a method left is only one that had not begun, so its taps
  were not sent (checked in the code), and no separate check was
  added.

**Tests.** In `AndroidInteractionExplorationTests.Panels.cs`: a drag
starting on a button and ending past it is moved off its start; a drag
does not start on a button inside a larger control; a drag is not moved
out of the container, either way, to start off a control; a moved drag
still starts on content that moves; where abutting controls cover the
line, the drag starts on one but not to end on it, and the map says
so; the reach after a step with no item on both sides, with and without
a finger and events; a panel that hides the list from the tree when it
opens is found and closed. In `AndroidInteractionExplorationTests.cs`:
a taps-only visit that stops before its first tap finishes the screen
partly, with the note, and is not followed by a "remaining methods
only" visit; one that stops just after sending every tap left gets no
such note. In `AndroidInteractionExplorationTests.Mapping.cs`: a
segment further down whose taps-only run stops before its first tap
is finished, and the tap that left it is sent once. In
`AndroidSegmentTargetsTests.cs`: what a stop leaves
for a later visit, for each kind of visit. Five existing tests were
updated for the new start rule and summary wording.

**Mutation testing.** Each mutant was run against the tests for its
fix.

- Fix A: all 15 mutants were killed. These covered turning off the
  first phase, each condition on a moved drag (still on a control, out
  of the container at either end, no longer starting on content that
  moves), the order of the shifts tried, each shift's edge, both notes,
  and the direction of each overlap check. Two parts made no
  difference, so they were removed: a second ordering of the shifts,
  and a filter that took shifts only from controls the line crosses.
- Fix B: both mutants were killed (the old condition, and the
  condition without the finger).
- Fix D: the mutants for each part of `MethodsLeft`, for the screen's
  use of it, for the segment's use of it, and for the note's "taps not
  sent" condition were all killed. Two mutants survived against every
  exploration and segment test: dropping the "appeared without input"
  flag at the screen and at the segment. Both rules were there before
  this slice and were only moved into `MethodsLeft`, so these are old
  gaps in the tests, not new behaviour.

### As built: slice 3, focus moving between windows (2026-12-14)

Built as D′, offered after slice 2. In the recorder only. No phone run
has checked this slice.

**The rule.** Input moves focus, and Android reports that as a change to
the windows: a window becoming active or focused, or gaining or losing
accessibility focus (`WINDOWS_CHANGE_ACTIVE`, `WINDOWS_CHANGE_FOCUSED`
and `WINDOWS_CHANGE_ACCESSIBILITY_FOCUSED`, on `TYPE_WINDOWS_CHANGED`,
[AccessibilityEvent](https://developer.android.com/reference/android/view/accessibility/AccessibilityEvent)).
A `TYPE_WINDOWS_CHANGED` event whose change types are only these no
longer stops an investigation, for the app's window or any other, in
the Explore app's passes and in the live investigation's. None of them
adds, removes, moves or retitles a window. Any other change type in the
same event (added, removed, title, bounds, layer, or none given) still
stops it, as does every `TYPE_WINDOW_STATE_CHANGED`.

**What still finds focus leaving the app (checked in the code).** The
tree read after each input gives the active app window; another app
window becoming active stops the investigation as before. A Tab, swipe
or Explore by Touch point is credited only when the app's window holds
the focused node, so keys that move focus to another window, as the
navigation bar, give no stop, and two such keys in a row end the Tab
pass.

**What it changes for the run after slice 1 (checked from the
recording, a correction).** Slice 2 left unchecked whether the
accessibility-focus window events alone would have stopped the pass.
They would not have. Both had only `WINDOWS_CHANGE_ACCESSIBILITY_FOCUSED`,
and the recorder's event buffer already leaves out window events with
only that change type, so the stop check never saw them. The stop came
from the open list's window state change, which slice 2's fix B
removes. This slice changes the outcome only where the active or
focused window changes, or accessibility focus changes along with
them, during input.

**Tests.** `AndroidInteractionExplorationTests.FocusWindowEvents.cs`
(2 tests, 16 cases): in an Explore app Tab pass, active, focused and
accessibility-focus changes, alone or together, on another window or
the app's, do not stop it and the pass and touch go on; added, removed,
title, bounds and layer changes with a focus change, and a change with
no types given, still stop it. In a live investigation's touch pass,
focused and active changes do not stop it and an added window still
does.

**Mutation testing.** 12 mutants of the new rule: 11 were killed, with the
change types left out or added one at a time, the rule turned off,
taken for any focus bit, or allowed with no change types given. One
made no difference: the check that the event is `TYPE_WINDOWS_CHANGED`.
Android gives change types only on that event, so the check was
removed. Dropping accessibility focus from the existing rule for the
app's own window's layer changes was killed too.

### As built: slice 2, drags kept off one control and panels a step opened (2026-12-14)

Built for the phone run after slice 1, where the explorer stopped on
screen 27. Fixes A and B, in the recorder only. Fix C, a check of the
screen's shape before investigating, is held. Fix D is held too, because the
recording showed its premise was wrong (see below). No phone run has
checked this slice.

**What the recording showed (observed from the trees and events).**
The page was a web page in one WebView. A slow setup drag went down
and up on a dropdown in the page without moving the content much
(scroll events of 1 to 6 pixels). The page took it as a tap and opened
the dropdown's list, an AlertDialog inside the WebView's own tree, in
the app's window. The list appeared about 0.27 seconds after the
step's settled tree was read, so mapping did not see it, and ended as
NothingNew. The keyboard pass that followed then stopped on a window
state change that came from the open list, not from its own input.

- **Fix A, no drag goes down and up on one control**
  (`AndroidScreenMapping.DragLine`, `Apart`). A finger that goes down
  and up on one control, with the content under it not moving with
  the finger, can be taken as a tap on it (inference from the run: a
  web page can keep its content still under a slow drag).
  - Controls here are visible nodes that are clickable, long
    clickable, or offer the click or long click action (16 and 32,
    [AccessibilityAction](https://developer.android.com/reference/android/view/accessibility/AccessibilityNodeInfo.AccessibilityAction)),
    other than the container and what holds it.
  - When one control holds both the drag's start and its end, the
    drag is moved whole along the container, by the least distance
    that takes one end past one of that control's edges. It keeps its
    length and way, stays inside the span clear of the screen's edges
    (slice 1, change 2), must not then go down and up on another
    control, and must still start on the content where the container
    has parts that stay still.
  - Places across the container are now tried in order: fewest
    controls crossed, then not starting on a control that responds to
    a touch and hold, then the usual order. The next place is tried
    only where the drag cannot be moved off a control at one place.
  - Where no place works, no drag is sent and the scroll action is
    used, as for a drag that is too short.
  - The map's summary says each drag that was moved, by how much and
    off which control, and each place where none could be sent.
  - Change in behaviour (checked in the tests): a drag on a single
    tappable row is now moved. An existing test's expected drag moved
    from (150, 428) to (150, 398) to (150, 409) to (150, 379).
- **Fix B, mapping stops when a step opens a panel in the app's
  window** (`AndroidInWindow.Opened`, `AndroidScreenMapping.Panel`,
  `Reach`, new end PanelOpened). After each mapping step, the tree
  before the input is compared with the tree read after it, in the
  same window of the same app:
  - a panel the in-window rules already find (an overlay, as in slice
    23) that lies outside the container stops mapping;
  - a panel inside the container stops mapping only when it lies
    further from the container's edges, along the way the container
    scrolls, than the step can have moved the content;
  - a new visible node over the container whose class name contains
    "Dialog" stops mapping on the same distance rule, wherever it is in
    the tree. This is a declaration from the app, not proof. The web
    page's list was such a node, inside the WebView's own tree;
  - how far a step can have moved the content (`Reach`) is the most
    of the finger's travel, the shift of items seen on both sides,
    and the scroll events' deltas, or their change of position where
    an event gives no delta. It is unknown, and the last two rules are
    off, when an event gives neither, or when no item is seen on both
    sides of the step, as when a scroll action jumped a whole page;
  - the last tree read is compared again with the tree read when
    mapping ends, for a panel that opened after its step was read, as
    in that run.
  When mapping stops this way, the step is listed with why, and the
  panel's area and the node it was known by are kept. The explorer
  then closes it (`UndoSetupWindowAsync`): with TalkBack off, a tap
  outside the panel at a point clear of every control on the screen
  behind, only while the panel is still open; off home, if the panel
  is still open, Back. It then checks the panel is gone, the screen is
  found again and every control's value is as before mapping, as in
  slice 1, change 4. The visit is finished partly, with a note.

**Fix D held (old issue, checked from the recording).** D proposed
leaving the navigation bar's focus event out of the keyboard pass's
stop. That event came from leaving touch mode, a side effect of the
pass, and was not what stopped it. The stop came from the window state
change from the open list (`IsWindowChange`). Fix B removes the cause.
A narrower rule, D′, was offered here and is built as slice 3, which
also checks whether those events alone would have stopped the pass.

**Limits (inference).** The distance rule is cautious: where the
distance is unknown, a dialog inside the container is not found. A
panel outside the container that a scroll itself brings in, rare in
apps, would stop mapping. After a clean close the visit is still
finished partly, as in slice 1.

**Tests.** `AndroidInteractionExplorationTests.Panels.cs` (23 tests,
32 cases): a drag moved off one control keeping its length and way,
and by how much; a drag not moved onto another control; a drag beside
a control, or on a container that responds to a touch, not moved; the
place across that crosses the fewest controls taken first; no drag
where every place is on one control; a drag over several controls not
moved; the summary's words, and the next mapping starting with no
notes; a dialog inside the content and a panel outside the container
stop mapping; a panel that opens after the last read is found when
mapping ends; a dialog class scrolled in at the edge, after a jump of
unknown distance, or within the finger's travel, does not stop it; the
step's reach from the finger, items, deltas and positions; the panel
closed by a tap outside on home and by Back off home, with the tap
leaving it open on home and off it; nothing closed when it has gone,
or when only a node of another class or area, or a hidden one, is
left; a window in front closed as a window; and the explorer closing
the panel and finishing the screen partly. `AndroidInWindowArrivalTests`
gained 4 tests (14 cases) of `Opened` itself: the distance along the
way the list scrolls, or both ways when that is not known; a node that
sticks out of the list; a class that names no dialog; a hidden node; a
dismissable panel near the list's edge, deep in it and outside it; and
a panel found only by the darker picture, inside the list and outside
it. The list in the mapping tests gained a panel, inside or outside
it and hidden, item classes, a control over the list, and hooks before
an action and after settling.

**Mutations.** 63 changes to the new rules were each run against
these tests. 32 were caught by the tests written with the code. Of the
31 that were not, three showed code that made no difference, which was
taken out: a check that the step read before was the one just sent
(every mapping input reads the screen first), a filter that kept the
stop from listing the step twice (listing is already once only), and,
for the dialog rule, the node being in the container's own tree (a
dialog over the container that no scroll could bring in is a panel
either way). A test was added for each of the other 28, which now
catches it. Four more changes to the simplified code were run: one
showed one more check that made no difference, a step having been
sent, which was taken out, and the other three were caught.

### As built: slice 1, value controls, safe drags, listed steps and closing a setup window (2026-12-14)

Built for run 170011: changes 1 to 4, in the recorder only. The Widget
Fixture app is not built yet, so no phone run has checked this slice.

- **Change 1, controls that hold a value are left out**
  (`AndroidScrollContainers.ValueControl`, `LeftOut`). A node that
  scrolls or offers a scroll action is not a container when:
  - Android reports its class as Spinner, AbsSpinner, Gallery,
    NumberPicker, AbsSeekBar, SeekBar or RatingBar. The class is
    compared as Android gives it. Android's widgets report their own
    base class, so most app subclasses give one of these (inference);
  - it has range info, or offers the set progress action
    (`android.R.id.accessibilityActionSetProgress`, 16908349,
    [AccessibilityAction](https://developer.android.com/reference/android/view/accessibility/AccessibilityNodeInfo.AccessibilityAction));
  - it is checkable;
  - a scroll step changed its own text, state description or range
    value while nothing moved (`AndroidScreenMapping.ValueChange`).
    Then the opposite scroll action is sent once to put the value
    back, the value is checked from the tree, and mapping stops with
    the new end ValueControl. The control is learnt for the rest of
    the exploration, by package, class, view id and place in the tree,
    and the explorer maps the screen again without it. This repeats
    only while each run learns a new control. The earlier mappings and
    their steps are kept in the report, each under its own heading.

  The map's summary names every control left out, with its class, its
  words, its bounds and the reason. A page whose only scrolling node
  is such a control, as in run 170011, is not mapped, and the summary
  says why.
- **Change 2, drags that are not long presses**
  (`AndroidTouchTiming`).
  - The phone's touch and hold delay and density are read once per
    exploration with `settings get secure long_press_timeout` and
    `wm density`, the override density first. Where either cannot be
    read, Android's default of 400 ms is taken
    ([ViewConfiguration](https://android.googlesource.com/platform/frameworks/base/+/refs/heads/main/core/java/android/view/ViewConfiguration.java),
    DEFAULT_LONG_PRESS_TIMEOUT), and 640 dpi, the highest usual
    density, so the distances below are not too small.
  - The touch slop is 8 dp (TOUCH_SLOP, same source). Each setup
    drag's time is cut so the finger passes the slop within a quarter
    of the touch and hold delay. Run 170011's drag moved 30 pixels
    over 800 ms against the phone's 500 ms delay. The recording does
    not give the phone's density. At 480 dpi, for example, the slop
    is 24 pixels, so such a drag is not sent (see the next point), and
    a 48 pixel drag would take 250 ms.
  - No drag is shorter than twice the slop. Where the container
    leaves no room for one, the drag is not sent and the scroll action
    is used.
  - Drag points stay 50 dp from the sides of the screen. Android's
    back gesture area is 30 dp
    ([gestural navigation overlay](https://android.googlesource.com/platform/frameworks/base/+/refs/heads/main/packages/overlays/NavigationBarModeGesturalOverlay/res/values/config.xml)),
    and the tester can widen it up to 1.66 times
    ([config.xml](https://android.googlesource.com/platform/frameworks/base/+/633415235771dea4d2236ecfe900019f59b82d9a/core/res/res/values/config.xml),
    [GestureNavigationSettingsObserver](https://android.googlesource.com/platform/frameworks/base/+/master/core/java/com/android/internal/policy/GestureNavigationSettingsObserver.java)).
    They stay 48 dp from the top and bottom, Android's navigation bar
    height
    ([dimens.xml](https://android.googlesource.com/platform/frameworks/base/+/refs/heads/main/core/res/res/values/dimens.xml)).
    The drag is moved whole inside that span, and shortened only where
    the container is shorter.
  - Across the container, the drag's line still crosses the fewest
    touchable controls, and among equal lines it avoids starting on a
    node that offers a long click.
  - A TYPE_VIEW_LONG_CLICKED event from the app during any mapping
    step stops mapping with the new end LongPressed, naming the control
    from the event. When a stop for another reason follows the long
    click, as when the dropdown's window then comes to the front, the
    long click is given as the cause, unless physical input was seen.
  - The report says how drags were timed and placed, and where each
    figure came from.
- **Change 3, steps listed as sent** (`InputAsync`, `MapSettledAsync`).
  Every mapping input is kept until its step is judged. When mapping
  stops first, the step is listed with the new outcome Stopped and the
  reason, as "Mapping stopped before what the step did could be
  judged". An input the phone app did not answer, or that the tester
  stopped while it was being sent, is listed too.
- **Change 4, closing a window a setup input opened**
  (`AndroidAppExploration.UndoSetupWindowAsync`). When mapping ends
  with LeftScreen or LongPressed and another window of the same app is
  in front:
  - off home, Back is sent once, after checking the window is still in
    front;
  - on home, Back is not sent. TalkBack is turned off, and a tap is
    sent outside the window, at a point clear of every control of the
    screen as read before mapping (`AndroidInWindow.OutsidePoint` with
    `everyControl`), only while the window is still in front;
  - then the screen must be found again in the graph. Its window id
    may differ, as Android removed and added the page's window in run
    170011. The values of its controls are compared with the tree read
    before mapping (`ControlChanges`): checked state, range value,
    text, state description and the text inside, for each checkable,
    range, editable, described or value control, matched by view id,
    class and order;
  - when this works, the map says what was sent and what was found,
    and the visit is finished partly, with a note. When it does not,
    the reason, the window's title and bounds, and the step that opened
    it are told to the tester first when the explorer next asks for
    help.

  Android's dismiss action is not used yet. It comes with popups as
  selectors (slice 2).

**What did not change.** `AndroidScreenSignature.IsList` still counts
a Spinner as a list when it gives a screen's shape (checked in the
code). TalkBack's own touch and hold is not affected. The touch rules
are read only by the explorer on a phone; without them, as in older
tests, drags are planned as before.

**Seen while testing (old, checked in the code).** During a step that
moved the content, any event with no scroll event from the container
is taken as a change of layout (`LayoutChange`), even an event from
another app's window. Not changed here.

**Tests.** `AndroidWidgetControlsTests` (16 tests) and
`AndroidInteractionExplorationTests.Widgets.cs` (19 tests): the
settings page of run 170011's shape, with no recorded content; seek
bar, number picker, set progress, checkable and learnt controls; the
touch timing read and the time cut; the drag span; control values
compared; a long click, from the app and from another app; the step
after which a window came to the front; drags timed and placed for a
160 dpi phone; a value change undone and the control left out, and the
explorer's second mapping; and the window closed by a tap outside on
home and by Back off home, with a value changed, a window that stays
and Back that goes on to another screen. Others check that drags are
cut for a short touch and hold delay, kept clear of the screen's top
and of its side across a narrow container, and not sent when shorter
than twice the slop, and that the tap outside is clear of a control
that held the window's place.

**Mutations.** 26 changes to the new rules were each run against these
tests. Four had to be written another way first, because the compiler
took the plain change for code that can never run, or for a possible
null. 19 were caught by the tests written with the code. Seven were
not, and a test was added for each, which catches it: timing applied
to drags, the drag's place across the container, the shortest drag,
the clearance from the screen's top and bottom, the tap outside clear
of every control, Back off home when the same window is still in
front, and the check that the phone came back to the same screen. That
last one is caught only where the screen holds no value, since values
not found again also fail.

### Not in this stage

- Text fields, search fields and Material text fields: stage 5.
- Snackbars, which are timed and can hold an action, and tooltips,
  which open on a long press: a later stage, with stage 1's rules for
  content that changes without input.
- Progress and loading indicators, which hold a state but take no
  input: reported with stage 1's live regions.
- Video players and media controls, which change by themselves: a
  later stage.
- Web views, whose content TalkBack reads as HTML: a later stage.

### Fixture

A Widget Fixture app, with fixed content and no network, and
screens for:

- a settings page whose only scrollable node is a dropdown Spinner,
  beside switches, as in run 170011, with no list on the page;
- a Spinner in dialog mode, an autocomplete field with a list, a
  dropdown as wide as the screen, an overflow menu and a context menu
  opened by a long press;
- a screen whose only scrolling nodes are a seek bar, a rating bar and
  a number picker;
- a radio group, a checkbox that can be partly checked, filter chips
  and a toggle group;
- date and time pickers in dialogs;
- a list with pull to refresh, a list whose items are dismissed by a
  swipe, and a list with drag handles;
- an expandable list and an accordion;
- controls that declare nothing, to test rule 1 without good practice:
  a dropdown drawn on a plain view that opens its own popup window,
  and a switch drawn on a plain view with no checkable state;
- the same controls built in Compose, on one screen.

Each control records what the fixture did, such as a value changed or
a list refreshed, so a test can tell a restored value from one never
changed.

### Tests

- Unit tests on synthetic trees for each rule, with mutations, and a
  replay on a synthetic settings page of the same shape as run
  170011's, with no recorded content.
- A phone run on the fixture, chosen by the owner, then a run on a
  real app.

### Order of work

1. Controls that hold a value left out of mapping (change 1), safe
   drags (change 2), steps listed as sent (change 3) and undoing a
   setup input that opened a window (change 4). These settle run
   170011.
2. Popups as selectors, and as wide as the screen (changes 5 and 6),
   without choosing options.
3. Two-state controls, restored (change 7).
4. Controls with a range, and pickers (changes 8 and 9).
5. Drags that do something else (change 10).
6. Expanding and collapsing (change 11).
7. Choosing options, once the question to the tester is built
   (rule 4).

### Open points

- **Not checked:** which Android path opened the dropdown in run
  170011. Android reported a long click, and the tree marked the
  Spinner as offering one. Android's code for opening a list by
  dragging from its control ignores a view that has its own long click
  handler
  ([ForwardingListener](https://android.googlesource.com/platform/frameworks/base/+/refs/heads/main/core/java/android/widget/ForwardingListener.java)),
  so the long click itself may have opened it. The fixture's first
  screen settles it.
- **Not checked:** whether Android leaves the window behind out of its
  list for every popup that takes focus, or only for some. The
  fixture's popups settle it.
- **Not checked:** that the phone app can read the long-press time
  the user set. Settled on the owner's phone.
- **Not checked:** which class names Compose reports for its
  DropdownList, ValuePicker and Carousel roles on Android 17. The
  fixture's Compose screen settles it.
- **Not checked:** that Back closes every kind of popup without
  changing its value. A dropdown is expected to close unchanged
  (inference). Each fixture popup settles it.

### Done when

On the Widget Fixture, mapping changes no control's value, every
popup is an overlay of the screen it opened over and is closed without
the tester, every value a test changed is restored and checked, and
each control's states are reported. The settings page of run 170011's
shape is mapped, tested and left without asking the tester.

## Stage 3b: screens, states, overlays and recovery

Added 2026-12-16, and agreed by the owner the same day. Every phone run
on a real app so far has ended on a screen the explorer could not
place or could not leave. The owner stopped the cycle of one fix per
run and asked for a design (owner, 2026-12-16: "please think this
through carefully and plan a course of remediation rather than fixing
each issue as if it is in isolation"). This stage is that design. It
was checked first by replaying past recordings outside the repository,
with the replay tool `tests/ExploreReplay`, and by a blind trial of the
screen understanding on two of them. Every rule is general, for any
real app, and nothing assumes good practice by the app.

### What the replay showed

From the recorded trees, events and screenshots, unless marked:

- **A state change became a new screen.** A list with its search field
  opened, and a page still loading its content, were each recorded as
  screens of their own.
- **Shape matches put the phone on the wrong screen.** A sheet moved to
  a new height matched another screen of a similar shape.
- **Two rules for "where is the phone".** The investigation's return
  check and the graph's lookup used different tests, so one rejected
  places the other accepted.
- **No replanning.** A route step that reached a known screen other
  than the one expected ended the route and asked the tester, though a
  route from there existed.
- **Back known not to work was tried again.** An edge already recorded
  as Back leading elsewhere was not used to plan.
- **The tester was asked while the phone was home.**
- **Another app in the app's own task**, such as a browser page, was
  not left by relaunching the app.
- **Setup input opened a dialog**, and a sheet over a screen was not
  moved back, so later passes started from the wrong place.
- **The same rejection repeated** for the same input on the same
  target.
- **Inference:** the tree alone cannot settle these. Much of what
  identifies a screen, such as a map's share of the screen or a panel
  drawn without nodes, is only in the picture.

### What the trial showed

A strong vision model, given the project description, the screenshot
and a summary of the tree, was asked blind where the phone was at each
recorded decision of two runs.

- **Measurement:** it named the right screen at every decision. The
  explorer was wrong at about one decision in four, and the model was
  right at each of those.
- **Measurement:** after the owner's answers on full-screen overlays,
  the model's only remaining errors called a full-screen overlay a
  state of the screen beneath. Rule 4 below and the prompt address it.
- **Limits:** one scoring rule was settled after the answers were
  seen; the tree summary left out nodes with no name, which hid a
  control with no name, role, state or action; repeatability and cost
  were not measured.

### Today

- **Checked** (`AndroidNavigationGraph.cs`): the graph has one kind of
  node, `AndroidScreenNode`. Its `Relation` marks it as a screen, an
  overlay or a tab, but an overlay is numbered, stored and routed like
  a screen. There are no states.
- **Checked** (`AndroidScreenSignature.LabelOf`): a screen's label is
  its first heading, else its window title, else its first pane title,
  else "Untitled screen". It is for the report only, and markers name
  screens by number only.
- **Checked** (`AndroidInteractionExploration.cs`): the route
  follower, the investigation's return and the move back each have
  their own exit that asks the tester.

### Rules

1. **A menu that opens over content is an overlay, never a screen**
   (owner, 2026-12-16).
2. **A screen keeps its identity in every state.** A map screen is the
   same screen at any map size, and a screen with tab panels is the
   same screen whichever panel is open (owner, 2026-12-16).
3. **Each screen and overlay is understood** by the project's model
   for complex vision questions, from the project description (owner,
   2026-12-16).
4. **A view that fills the screen but can only go back to the screen
   it opened from is a full-screen overlay** over that screen, such as
   a full-screen search or a full-screen sign-in prompt with a close
   control (owner, 2026-12-16).
5. **A screen with the same layout and controls showing different
   content is one screen**, such as the details pages of two list
   entries (owner, 2026-12-16).
6. **Each screen and overlay has a meaningful name, given by the
   model**, as well as its number (owner, 2026-12-16: "I want the
   models to name each screen and overlay ... The numbers are a good
   identifier, but I need actual meaningful names too").
7. **The tree and the model complement each other.** The model is given
   every visible node, including nodes with no name, and what it sees
   that the tree lacks is evidence too (owner: "We should be also using
   the model analysis of content on the screen to complement the tree
   use and catch content and controls otherwise unknown").

### Changes

1. **Screen, state and overlay.** The graph keeps three ideas apart.
   - **Screen:** a place in the app and a node in the graph. It carries
     its reference tree, reference picture and words, and its
     understanding (change 2). Its identity holds across states, open
     overlays and the item it shows.
   - **State:** how a screen currently looks, as a set of facts, each
     with a type, a value and its evidence:

     | Fact type | How it is seen | How it is restored |
     |---|---|---|
     | Split or sheet position | A container's bounds differ from the reference; an area in the picture grew or shrank | The learnt move back, on any screen or overlay |
     | Open tab panel | The selected tab in the tree; the panel's content; the model's reading of the tab row | Tap the tab that was selected |
     | List scroll position | List content moved within the same frame | The scroll back, as now |
     | Text field open or holding text | An editable node not in the reference, or holding text; a field and clear control in the picture | The field's clear or close control if there is one, then Back, each step verified |
     | Loading | Few or no words, a progress node, or a picture still changing | Wait until the tree and the picture are both stable, with the wait as a setting |
     | Section, selector or value | The widget and tab rules of stages 2 and 3a | Their restore rules |
     | Item shown | Same layout and controls as the reference, different text; the understanding says it is the same screen | Not restored; it is part of the visit |

   - **Overlay:** opens over a screen's content without replacing it:
     a menu, a pop-up, dialog or sheet, a sign-in prompt, Android's
     keyboard, or a full-screen overlay (rule 4). It belongs to the
     screen it opened over, has its own reference and understanding,
     and is investigated like a screen, but is never counted as one.
     It is closed by its own close, cancel or dismiss control if there
     is one, else by Back, and each step is verified.
   - **Full-screen overlay or screen.** The understanding and the tree
     (the screen beneath often stays in the tree) give a provisional
     answer when it is found. Each later edge confirms or corrects it.
     A view taken as an overlay that is later seen to lead somewhere
     other than its screen becomes a screen, and the change is
     recorded with its evidence.
   - **Placement** is where the phone is: screen, state and open
     overlays. A new screen is made only when no known screen explains
     the evidence in any of its known states, with or without its
     known overlays. A screen seen while loading is placed only once it
     settles.
2. **Screen understanding.** Made once for each new screen or overlay,
   when it has settled. It replaces stage 4's changes 2 and 3.
   - **The model gets:** the project description; the screenshot, and
     the stitched screenshot once the screen is mapped; every visible
     node of the tree, with its role, name, view id, flags and bounds,
     including nodes with no name; the screen's own titles where
     Android gives them (pane title, window title, first heading); and
     how the screen was reached.
   - **It answers in a fixed structure:** name (change 3); kind
     (screen, overlay, full-screen overlay, another app's window, or
     still loading); purpose; parts, with their bounds on the
     screenshot; which parts are state; which controls open overlays;
     and visible controls with no tree node.
   - The model runs with a fixed seed, and the first valid answer is
     kept. Every statement from it is marked as inference.
   - **Uses:** telling screens apart when placement is ambiguous
     (change 4); masking the state parts when pictures are compared;
     stage 4's predictions and risky-control checks; and a finding for
     each visible control with no tree node, marked as model
     observation.
3. **Names for screens and overlays.**
   - **Every screen and overlay is named** by the understanding call,
     so naming adds no model call. The name says what the place is for
     the user, such as "Route list", "Item details" or "Main menu".
   - **Evidence:** the project description, the screen's visible title
     and headings, its purpose and how it was reached. Android's own
     titles go to the model as evidence and are not used alone,
     because a window title is often the app's name on every screen.
     This is why naming needs the model: the non-AI title cannot tell
     such screens apart.
   - **The number stays the identifier.** Markers, the graph and the
     report give both, such as "Screen 12, Route list" and "Overlay 2,
     Main menu, over Screen 1, Home". Other records refer to the
     number.
   - **The app's own words** are kept where the screen shows a title,
     in whatever language it uses. Otherwise the name is in the
     report's language.
   - **Unique in a run.** A name already used by another place is asked
     again with both understandings, to tell them apart. If the model
     still cannot, the number tells them apart, and the report says so.
   - **Stable.** The first valid name is kept. If a later finding
     changes what the place is, such as a full-screen overlay found to
     be a screen, the new name and the reason are recorded. A name is
     never changed silently.
   - **Without a model**, or when its answer is not valid, the place is
     named by its number and today's label, and the report says the
     model's name is missing.
   - **Marked as inference.** The report states once that names and
     purposes are the model's, and gives each place's evidence.
   - **Questions to the tester** name the place the explorer believes
     the phone is on by number and name.
4. **One placement resolver.** It answers "which screen, which state,
   which overlays" for every caller: the investigation's return check,
   the graph's lookup, placement after a move back, the route follower
   and the recovery planner.
   - **Tree:** the signature, shape, moving areas, list match and
     words, as today, scored rather than taken as a first match.
   - **Picture:** the screenshot compared with each screen's
     reference, with Android's status bar and navigation bar cropped
     and the state parts masked.
   - **Model:** asked only when the tree and the picture do not give
     one clear candidate. It gets the known places' understandings and
     reference pictures, and answers from a fixed list, with the first
     valid answer kept.
   - The channels' scores, the model's answer and the reason are
     recorded with each placement. A disagreement between channels is
     recorded, and content one channel shows that another lacks is a
     finding.
5. **One recovery planner.** It replaces the separate exits that ask
   the tester.
   1. On the goal screen, close its overlays and restore its state.
   2. Otherwise route from the resolved placement on observed edges. A
      Back known to lead to a screen is an edge to that screen.
   3. Where the graph has no edge, try exits that work for any app:
      Back; a control the tree or the understanding labels as close,
      cancel, dismiss, done or navigate up; the app's own home control
      if one was seen; and another app's own close control.
   4. Resolve after each step. On a known screen other than expected,
      replan from there. Routes start only from the resolved placement,
      never from a remembered stack. Each step's real result is
      recorded as an edge.
   5. **No-progress guard:** stop only when every route and exit from
      the current placement has been tried without reaching a placement
      not already visited in this recovery. There is no fixed count or
      time limit, and any cap is a setting. Then reset (change 6), and
      ask the tester only if that fails, naming the placement.
6. **Verified reset to home.** At the start, the explorer records the
   launcher's package, the result of launching the app and home's
   placement. A reset relaunches and resolves. If the same other window
   comes back, its exits are tried, then the app is relaunched. If the
   phone is still not home, Back is sent one step at a time, resolving
   after each, until home or the launcher, where the app is launched
   and checked. A reset that ends anywhere but home is not counted as
   one. The app is still never started with a clear-task flag.
7. **Prevention.** Before each investigation input pass, the screen's
   placement is recorded, and the planner restores it before the next
   pass. When the same input on the same target produces the same
   change again, the result is reused instead of restarting the pass.

### Proof before the phone

Replayed on past recordings, outside the repository:

1. **Resolver:** at every recorded decision, the placement agrees with
   the checked ground truth, and differences are listed with reasons.
   Model answers are stored, so reruns repeat.
2. **Planner:** at each recorded stop, the first step is not to ask the
   tester, and the recording shows it is possible there. Whether the
   whole recovery works stays inference until a phone run.
3. **Graph rebuild:** each run's graph is rebuilt with screens, states
   and overlays. State duplicates collapse, and screens that really
   differ stay apart.
4. **Understanding and names:** the understandings and names for two
   runs are read by the owner before they are relied on.

Phone runs resume only after these pass, and the owner chooses the run.

### Tests

- The fact types, placement before a new screen, the full-screen
  overlay rule and its correction by a later edge, on recorded trees.
- Names: unique in a run, kept once given, recorded when changed, and
  the fallback without a model.
- The resolver's channels and their recorded scores, with stored model
  answers.
- The planner's steps, replanning, generic exits, the no-progress
  guard and the reset, on scripted placements.

### Order of work

1. The project description (stage 4, change 1), built.
2. Screen understanding with names, stored with each place and shown
   in the report, the markers and the graph.
3. Screen, state and overlay, and the placement resolver, proved by
   replay.
4. The recovery planner and verified reset, proved by replay.
5. Prevention.

### Step 3 build plan: screens, states, overlays and one placement resolver (agreed 2026-12-16)

Step 3 gives the explorer one answer to "where is the phone": which
screen, in which state, with which overlays open, and every caller
uses that answer. A state of a known screen is no longer made into a
new screen. Step 3 does not change how the explorer gets back when it
is lost: the exits that ask the tester stay until step 4, the
recovery planner, and become rarer because the phone is recognised
where today it is not.

#### Owner's decisions

- **Tab panels are states of a screen.** Each panel's content is
  still investigated, as a state visit of its screen, and the report
  shows it under its screen, not as a screen of its own.
- **The model does its work: accuracy over speed.** The model channel
  is part of placement on every run. There is no setting to turn it
  off, and no lower-confidence placement made without it when the
  tree and the picture leave doubt. The margins that decide when the
  tree and the picture alone are enough are settings.

#### Today (checked in the source)

Five places decide where the phone is, each with its own rule:

1. **The graph's lookup** (`AndroidNavigationGraph.Find`): the first
   screen that passes any of these, in order: the exact key, the shape
   with moving areas left out, the shape around a mapped list, the
   visible-only shape.
2. **The "shape of" tests** used when placing (`MovedLike`,
   `ScrolledLike`): frame comparisons that pick a screen to move
   content back for.
3. **The investigation's return check**
   (`AndroidScreenInvestigation.ReturnMismatch`): same window, same
   bounds, and for an in-window change the same shape outside the
   moving areas. It never consults the graph.
4. **The route follower and the slide checks:** "is `Find` the screen
   I expected", with no notion of state.
5. **Arrival after a dialog** (`ArriveAfterDialog`): its own window
   rule.

A screen has one reference, the tree from when it was first seen
(`AndroidScreenNode.Signature`), and every later shape is computed
from it, whatever state it was read in.

#### Lessons from the latest run (checked by replaying its trees through the repository's own code)

- **A reference read in a passing state poisons every rule.** A
  screen's search state was first seen with Android's keyboard up.
  That tree held a frame that was not visible and later left the
  tree, and with the keyboard covering the bottom one list row's
  separator was reported not visible. Once the keyboard closed, no
  rule matched the screen again. Old in kind: the same failure is in
  the corpus of earlier runs.
- **The restore target and the identity check must be the same
  reference.** The move back aimed at the tree from when testing
  began; the identity check then compared with the first-seen tree.

#### Design

1. **Screen, overlay and state, kept apart.**
   - A screen is a place in the app, with a number, a name, an
     understanding (step 2) and a set of references.
   - An overlay opens over a screen without replacing it: an
     in-window panel, menu or sheet, a dialog window, Android's
     keyboard, or a full-screen overlay. It belongs to the screen it
     opened over, keeps its own number, name and understanding, is
     investigated like a screen and is never counted as one.
   - A state is a set of facts about how a screen looks now, each with
     a type, a value and its evidence, of the types in the table
     above.
   - A placement is a screen, its state facts and its open overlays,
     with the evidence and scores that chose it.
2. **A screen's references.**
   - Only a settled tree becomes a reference: no keyboard window in
     front of the app, the tree and the picture still for the settle
     wait (a setting), and the tree whole.
   - A tree that is not settled is still placed but never made a
     reference. With the keyboard up, the keyboard is an overlay and
     the area it covers is left out of the comparison; a screen still
     loading is placed once it settles.
   - A screen gains a reference for each confirmed state: first
     settled, testing start, after a confirmed move back or scroll
     back, and each tab panel. Each records which facts differ from
     the first.
   - A move back aims at a named reference, and the identity check
     after it compares with that same reference first.
   - Nodes not visible to the user never decide identity on their
     own, in any channel.
3. **One placement resolver.** It scores every known screen and
   overlay against all their references, instead of taking the first
   match.
   - Tree channel. Gate: the same window parts and package. Score:
     the visible-only shape with state areas left out, and the overlap
     of visible words with a mapped list's item text left out. State
     areas are the understanding's state parts, the moving areas, the
     mapped list and a sheet's container. Differences are explained
     by fact: a new editable node or a clear control is the text-field
     state, a changed selected tab the tab state, a moved container
     the sheet or scroll state. An exact key is a full tree score, not
     a shortcut past the other channels.
   - Picture: the app's part only. The screenshot is cropped of
     Android's status and navigation bars, by the bounds of their
     windows in Android's window list, not fixed sizes. Its pixels are
     used for one thing, stillness: a tree becomes a reference only when
     the app's part of the picture also stayed the same for the settle
     wait. Pixels do not decide which place it is. (Changed 2026-12-16
     at the owner's direction, after a pixel comparison prototype:
     strict enough to make no wrong choice, it doubted 172 right tree
     answers; looser, it chose wrongly where the true place was new.
     Its causes were frames caught mid-transition, transparent
     containers, sheet positions, small scrolls and TalkBack's focus
     ring, which a description of the place is not upset by.)
   - Model channel: asked at every decision, matching by the places'
     descriptions. Its question gives the project description, every
     known place numbered as the resolver numbers it, each with how the
     recorder holds it (a screen, or an overlay over a screen), its
     name and its step 2 description, and for the places the tree
     channel ranks highest (a setting, 4) a reference picture of the
     app's part, in the tree's own state where one was kept; then the
     app's part of the picture now, Android's window list, the place's
     titles and the tree brief. The tree channel's scores are not
     given, so the model's answer is its own. It answers from a fixed
     list: a known place, with the screen beneath when it is an
     overlay; a new screen, overlay or full-screen overlay, with the
     screen beneath; another app; still loading; or unclear, with the
     overlays it sees open, the state facts it reads, how the screen
     differs from the place's reference and why that is state, the
     runner-up, its confidence and its evidence. The first valid answer
     is kept, nothing in it is repaired, and each answer is recorded in
     full with the request's hash and a hash of the question that does
     not depend on the model's provider, so a replay repeats it.
   - The decision. The model's usable answer decides. Android's
     evidence of another app's package in front decides over it, and an
     answer of another app while the app's own package is in front is
     left undecided, as the channels disagree. With no usable answer,
     the tree channel's verdict stands, and the reason says the model
     gave none and why. Every decision records whether the tree
     channel agreed, differed or could not decide.
   - Each placement writes one marker: the winner, its state facts and
     overlays, each channel's top scores, the model's answer if asked,
     and the reason. A disagreement between channels is recorded, and
     so is content one channel shows that another lacks, as on screens
     whose content is missing from the accessibility tree.
4. **New places.** A new place is made only when no screen or overlay
   explains the evidence in any reference, with or without its known
   overlays. The model's answer at the decision decides screen or
   overlay, and the step 2 understanding then describes and names it, with the tree's evidence, such as the screen beneath still
   in the tree. A full-screen overlay later seen to lead somewhere
   other than its screen becomes a screen, with the change and its
   evidence recorded and its name kept unless the model renames it
   with a reason.
5. **Every caller uses the resolver:** the graph's lookup and arrival,
   including after a dialog; placing after a scroll back or move back,
   with the reference the move aimed at; the investigation's return
   check, whose window checks stay as Android's own evidence while the
   in-window shape test becomes a placement through the host; the
   route follower's step check and the slide checks, as "is the
   placement the expected screen, in any state"; and the prompt to the
   tester, which names the placed screen and state instead of
   comparing with Home.

#### Proof by replay

The replay's decisions mode reads a recording's trees, screenshots and
markers and writes one line per recorded decision about where the
phone was, with the tree in front, the app window, the screen key, the
nearest screenshot and the place the explorer chose. Each later part
replays the resolver at the same decisions. Ground truth, labels and
stored model answers stay outside the repository. It passes when every
decision is placed as the checked ground truth says, with each
difference listed with its reason; the rebuilt graph collapses state
duplicates (a search state, loading stages, tab panels made into
screens) and keeps screens that really differ apart; and the model
calls are counted and timed.

#### Build order

Each part ends with the full suite passing, a local commit and a
replay report.

1. The replay's decisions mode and ground-truth sheets. No recorder
   change.
2. Place model, references and the settle rule, with the tree channel.
   The resolver runs in shadow: recorded and replayed, nothing acts on
   it.
3. Model channel asked at every decision, matching by the places'
   descriptions, with stored answers for the replay, and the picture's
   app part for stillness. (Rewritten 2026-12-16 at the owner's
   direction: the picture channel with cropping and masks became
   stillness only, and the model channel, part 4 before, joined this
   part.)
4. Switch every caller to the resolver: states replace new screens,
   overlays include the keyboard and full-screen overlays, and the
   report shows states under their screen.
5. As built, CHANGELOG and wiki. Phone runs resume after part 3's
   proof, unless the owner chooses otherwise.

Where an existing test pins behaviour step 3 changes on purpose, such
as a tab panel being its own screen, the commit lists it with the
reason before changing it.

### As built: moving content that is not a slide show (2026-12-17)

A real-app phone run reported a slide show on the first screen. The
screen has a map and a tab panel, and no slide show. The recording
shows this chain.

1. The quiet watch found an area of the picture that changed by
   itself, with no node's text changing there, and the slide tracker
   followed it (observation from the markers). The same area was
   listed as a picture region that changed by itself in three earlier
   runs (observation from those reports, old). Taking it for a slide
   show and investigating its slides as child screens was new in this
   run.
2. The first picture kept of the area lies inside one view with no
   child nodes, which draws the map, and no node of the tree lies
   inside the area (observation from the tree when the area was first
   watched). What changed there was drawn on the map, which the tree
   cannot tell apart.
3. The second picture kept was taken once the sheet's list had slid up
   over the area (observation from the trees and the picture). The
   content that held the area when it was first watched had moved
   away, and a row shown below it before then covered it. So the
   "slide" was the layout covering the area, not a slide.
4. Two different pictures were enough for the tracker to call it a
   slide show, and nothing asked what the area was (checked in the
   code).

The rule: moving content is named a slide show only when it is one.
The model judges what the area is, the tree's rules support it, and a
picture taken while other content covers the area is not a slide.

A. A picture settled under covering content is not a slide. While an
   area is followed, each picture that settles is checked against the
   tree of the watched window now, compared with the tree when the
   area was first watched. The area is covered when a node that was
   shown then, covering less than half of the area, now covers at
   least half, and that node is not inside the deepest of the nodes
   that covered at least half of the area then and still do. Nodes
   that cover nine tenths or more of the window are left out, as they
   hold everything. So a sheet sliding over a map that stays, or
   content moving away with the map, covers the area; a carousel's
   next card moves inside the carousel's own container, and a new
   page was not shown before, so neither covers it. Such a picture is
   counted, not taken as a slide, and the report says how many were
   left out (observation from the tree). The next change is judged
   from it, so the area coming back to its slide is no slide change.
B. A drawing inside one view is not a slide show from the picture
   alone. When a shown node with no child nodes, by Android's count
   and in the tree read, holds nine tenths or more of the area and is
   at least twice its size, and no shown node lies mostly inside the
   area, the area's report says it is a drawing inside one view, such
   as content drawn on a map (observation from the tree, with the
   naming as inference).
C. The model is asked before a slide show is named. Before a screen's
   slide shows have their slides investigated as child screens, the
   explorer asks the model about each area that was followed as a
   slide show and kept two or more different pictures. The question
   gives the project description, the place's name and description,
   the app's part of the screen when the area was first watched with
   the area outlined in magenta, the pictures of the area kept, in the
   order first seen, the tree of the app's window when the area was
   first watched, and what the recorder saw of the area, with the
   drawing sentence when B holds. The model answers slide show, map
   content, video, animation, loading, covered, other or unclear, with
   confidence and evidence, in JSON held strictly to its schema and
   never repaired. The instructions say a slide show may have no
   control to stop it and still be one. The reply is recorded as a
   marker, as an inference from the model.
D. Naming. An area is named a slide show when the model judged it
   one; with no usable answer from the model, when B does not hold.
   Only a named slide show has its slides investigated as child
   screens and is reported as a slide show. Otherwise the report gives
   the model's judgement or the drawing sentence, calls it moving
   content, not a slide show, keeps the pictures of its area for
   review, and lists it for review against WCAG 2.2.2 as moving
   content when it was listed for review.

Honest limits. The model is asked only during exploration, for areas
followed with two or more pictures kept; a screen investigation run on
its own uses the tree's rules alone. The model is given the tree when
the area was first watched, not the tree at each kept picture. The
investigation's summary can be built before the model's answer, so a
summary line may still call such an area a slide show while the report
does not (inference from the order of the code, not seen on a phone).
A fixed map with no sheet or list over it is named only by the model;
with no model and no drawing by B, it can still be followed as a slide
show. A phone run is needed to see the model's answer on the real
screen.

Tests: a sheet that slid over a map that stays covers the area by the
tree, and so does content that moved away with the map; a card
carousel whose next card was partly shown, a carousel's container that
stays, a new page not shown before, and an area the tree held nothing
over do not; a small area inside one view with no child nodes is a
drawing, and a picture view the size of the area or a node inside the
area is not; the model's judgement names a slide show and, without it,
the tree decides; a picture settled while the area is covered is not a
slide and the return to the slide is no slide change; the model's
answer is read only in the form it is given; an exploration whose
model judges the area map content has no slide child screens, and one
whose model judges it a slide show has them.

### As built: routes that restore their state, model help for missing controls, overlays in new windows (2026-12-17)

A real-app phone run ended early with every route through one control
of its first screen dropped. The recording shows this chain.

1. The phone was back on the first screen, which the placement host
   and the model both placed correctly, with a sheet fully expanded
   over a map (observation from the markers and the model's state
   facts). Cause of the expansion: unknown.
2. Each route's first step taps a control on the map, under the sheet.
   The tree did not hold it, so it was "not found again", twice, a
   few seconds apart, with no input between, and every route through it
   was dropped (observation from the markers). Old behaviour: content
   was moved back only when testing had moved it, or when the tree no
   longer matched the screen, and here the tree still matched.
3. An offline check of the recording's trees against the screen as
   first read finds the content of the screen's main scroll view
   moved up by most of the screen's height at that moment, with the
   route's control gone from the tree; the same
   container had been moved back three times earlier in the run
   (check). Whether the move back would have succeeded at that moment
   on the phone is an inference.

The rule: a route step's control was seen on its screen in the state
the screen was first read in. Before a control is counted as not
found, that state is brought back, and the model is asked where the
tree still does not hold it.

A. Routes start from a state. When the tree does not hold a step's
   control at a point that can be tapped, the tree now is compared
   with the screen as first read. When the content of a container
   moved, it is moved back as mapping does; otherwise, when the
   screen's list shows none of the items seen there, it is scrolled
   back to its start. The tree is then read again and the phone placed
   again; when it is still on the screen, the control is looked for
   again. Each input is marked as setup, not test evidence, with its
   steps. When bringing the content back leaves the screen, the phone
   is placed again from where it is and nothing is counted.
B. The model is asked when the tree lacks the control. With a model
   wired, a new question gives the project description, the place's
   name and description, the place's reference picture with the
   control outlined in magenta, the app's part of the screen now with
   its tree, and the control as recorded with its box in phone pixels.
   The answer is JSON held strictly to its schema, never repaired:
   shown with a box in phone pixels inside the app's window, hidden
   with what hides it (moved content, scrolled away, another tab, an
   overlay, other), gone, or unclear, with confidence and evidence. A
   shown control is tapped at its box's centre, and the arrival is
   checked as for any route step; the marker says the model located
   it, an inference. Hidden by moved content moves back the container
   the screen's mapping found to change its layout, and scrolled away
   scrolls the list back, each only when that way was not tried in
   step A. Anything else is counted as not found, as before. The reply
   is recorded as a marker. With no model wired, nothing is asked and
   the trees decide alone.
C. The model's overlay call is used for new windows. A tap that opens
   a window of the app's own, not the window it was on, which the
   model judged a new overlay or full-screen overlay, is now an
   overlay over the known screen the model named beneath, or else over
   the screen it opened from, in a window of its own. It is named
   "Overlay N, name, over Screen X", and the report says it is an
   overlay in a window of its own. It has no panel inside another
   window, so no tap outside a panel is tried. Before, the model's
   kind was used only for content in the same window, so such windows
   were screens.

Honest limits. The count of two misses before routes through a
control are dropped stays; each miss now follows its own put back and
model question, so two empty retries a few seconds apart no longer
drop them. C fixes the kind, the name and what the overlay is over; it does
not shorten the route back to an overlay that a tap closed, which
still has to reopen it from its screen.

Tests: a control under content that moved is found again after the
move back, with no model question; a control the tree does not hold
is tapped where the model located it, left not found when the model
says gone, and not asked about with no model wired; a model that says
scrolled away has the list scrolled back once; a route taps a control
where the model located it when the tree no longer holds it, and
nothing is given up; a new window the model judges an overlay is an
overlay over the screen it opened from, and a screen without that
judgement; the answer is read only in the form the model is given;
the control is outlined on the reference picture at its phone-pixel
box.

### As built: a covered tab row and moved content on a tab state (2026-12-17)

A real-app phone run on part 4d ended early with every destination
dropped. The recording shows this chain.

1. While a tab state was tested, TalkBack moved its focus to a view
   not wholly on screen and asked the app to scroll it on screen. The
   app slid its sheet up over the map and the tab row, with no scroll
   event, and testing stopped there (observation from the trees, the
   events and TalkBack's log). The same stop on the screen itself,
   earlier in the run, was put back by the drag back and the run went
   on (observation from the markers). Old behaviour.
2. The placement host placed the phone on the right place, and the
   model's state facts said the sheet was fully expanded and the tab
   row not visible. The tab fact read "<tab> (row not visible)"
   (observation from the markers).
3. The explorer looked tab states up by that text, which included the
   note, so it found no state and took the phone to be on the screen
   in the state of the tab first seen (checked in the code). New with
   part 4d, which made the lookup.
4. The drag back for content moved while tested applied only when the
   node placed on was the node tested, so with the screen placed and
   its state tested, nothing was moved back (checked in the code).
5. Routes then started from the screen as first seen. With the sheet
   over the map and the tabs, no route's first control was on screen;
   each destination was not found twice and dropped, and all were gone
   in under a minute with no input sent (observation from the markers).
   The gap, that a control not found on a placed screen counts against
   the destination before the screen's state is restored, is old and
   is left to the recovery planner.

Two changes, both general rules:

1. **A tab is named by its label alone.** `AndroidPlaceEvidence.Tabs`
   holds each row's chosen label and, apart, whether Android reports
   the chosen tab visible. The tab fact's text is unchanged, so the
   tree channel, the model's question and the replay see the same
   words. `AndroidExplorerPlaces` keys states, and compares the tab a
   screen was bound with, by the label alone, so a row that content
   slid over or scrolled off still places the phone on that tab's
   state, and a tab tap with the row covered makes no second state for
   the same tab.
2. **A screen and its tab states are one screen for the drag back.**
   `AndroidInteractionExploration.SameScreen` is true for a node and
   itself, a screen and a state of it, or two states of one screen.
   Content that moved while one of them was tested is away on any of
   them, since they share a window and its content, so it is moved back
   whichever the host places the phone on. The no-progress guards are
   unchanged.

#### Tests

- New: `ATabRowScrolledOffTheScreenStillNamesItsChosenTabAndSaysTheRowIsNotVisible`
  (placement): the fact text with and without the note, and the label
  and visibility held apart.
- New: `ATabStateWhoseTabRowIsCoveredIsStillPlacedOnThatStateNotOnItsScreen`
  (exploration): a control on the second tab covers the tab row; every
  placement with the row covered names the state, and no other node is
  made. With the old lookup put back for a check, it failed: the
  placement named the screen.
- New: `AScreenAndItsTabStatesAreOneScreenForPuttingBackContentMovedWhileTested`
  (graph): `SameScreen` for a screen, its states, and another screen
  and its state.
- The drag back itself is covered by the existing layout and sheet
  tests on a screen. The rig that moves content has no tab row, so the
  drag back on a state is covered by the rule's test, not by an
  exploration test.

#### Results

- Full suite: 4000 passed, 1 skipped, 10 failed, all in
  `BrowserEvidenceReceiverTests` and `ChromiumLauncherTests`, the same
  ten that fail on Linux in every earlier full run (old; checked
  against the earlier logs).
- Replay: the three recordings' output is byte-identical to the 4d
  replay's, scoring 697 right, 0 wrong and 8 undecided or loading, with
  53 places, none merged or split (measurement). The tab fact's text
  is unchanged, so the host saw the same words.

### As built: step 3 part 4d, tab panels are states (2026-12-17)

Built as the design below says, with these specifics.

1. `AndroidScreenNode.StateOf` and `StateTab` mark a state of a screen.
   `Name` and `Numbered` give the screen's then the tab, as
   `Screen 1, tab "Details"`.
2. `AndroidNavigationGraph.State` adds a state with its screen's number.
   Numbering for new nodes skips states and overlays found again.
   `States` lists the states. `AndroidNavigationGraph.Under` gives the
   screen whose report section holds a slide's or a state's section;
   the App's report uses it for both.
3. `AndroidExplorerPlaces.ArriveAsync` makes a state where 4c made a tab
   node, with the marker "... is a state of Screen N, the same place
   (...) with "..." selected; its panel is investigated as a state visit
   of that screen." `Named` never moves a state's understanding to the
   place.
4. `Describe` counts screens without states, adds a sentence for the
   states found and a progress sentence for them, and a state's line
   says it is a state of its screen (inference from the placement)
   before the tap's signals and the way back. `Hierarchy` says "a state
   of Screen N, with "..." selected, in its window".
5. `ToUnderstand` is false for a state. `AndroidScreenUnderstandingReport`
   opens a state's understanding with a line that the screen's section
   has it, and calls it "a tab state of a screen".
6. The end marker reads "N app screens and dialogs found, M tab states,
   K investigated" when there are states, and as before when there are
   none. The status when no route is left counts unfinished states
   apart.
7. The App's navigation paragraph says a newly selected tab that the
   placement takes as the same place is a tab state of that screen,
   with the screen's number and its section under the screen's.

Routes were not changed: a state's route is the observed tab taps from
its screen, and leaving it is the tap on the tab selected before, as
the graph already did for tabs.

#### Tests

- Renamed and changed:
  `ATabThatChangesTheSameWindowIsAStateOfTheScreenAndIsTestedWithoutAskingTheTester`
  (was `...IsATabBesideTheFirst...`). It now checks the names
  `Screen 1` and `Screen 1, tab "Details"`, `StateOf`, `States`, the
  shared number, both investigated, the counts and the state sentence
  in `Describe`, the hierarchy line, the return by the tab, and the end
  marker "1 app screens and dialogs found, 1 tab state, 2 investigated".
- Changed: `ATapFromOneKnownTabToAnotherReturnsByTappingTheTabSelectedBeforeNotByBack`
  checks the names `Screen 1, tab "Second"` and `Screen 1, tab "Third"`
  and that both are states of home. Its walk and its "no Back" checks
  are unchanged and pass.
- New: `ATabStateHasItsScreensNumberIsNotCountedAndIsRoutedToByItsTabAndLeftByTheTabSelectedBefore`
  (graph): the shared number, the next screen's number, `States`,
  `Under`, `ToUnderstand`, the counts, the hierarchy line, the route to
  the state by its tab and the way out by the tab selected before.
- The App's report composition is not in the test project, which does
  not build the App; it uses `Under`, which the graph test covers.

#### Results

- Full suite: 3995 passed, 1 skipped, 9 failed, all in
  `BrowserEvidenceReceiverTests` and `ChromiumLauncherTests`, which
  fail on Linux before and after this part (old).
- Replay: the three recordings' output is byte-identical to the 4c
  replay's, scoring 697 right, 0 wrong and 8 undecided or loading, with
  53 places, none merged or split (measurement). The replay calls the
  host, not the graph, so this part could not change it.

### Step 3 part 4d design: tab panels are states (2026-12-17)

Part 4c kept a tab node of its own for a tap the host placed on a known
screen with another tab selected. This part makes that node a state of
its screen, as design 8 and the owner's decision say: each panel's
content is still investigated, as a state visit of its screen, and the
report shows it under its screen, not as a screen of its own.

#### What a state is

1. **A state of a screen is the screen with another tab selected.** It
   is made only where the host places a tap's arrival on a known
   screen's place while the tree shows other tabs selected than when
   the screen was first seen (the tab fact the tree channel already
   holds). A tap whose arrival the host places on a new place stays a
   screen of its own, whatever the trees said: a bottom bar whose tabs
   open different screens opens screens, and the model and the trees
   decide which, as in 4c.
2. **It keeps a record of its own, held by its screen.** Investigating a
   panel needs its own proposals, progress, pending passes and visits,
   and a route target, which the graph already keeps per node. So a
   state is a node in the graph's list with `StateOf` set to its screen
   and `StateTab` set to the selected tab in words. Every route,
   progress, give-up and no-progress guard works on it unchanged. It is
   not a screen: it takes its screen's number, is not counted with the
   screens, is not matched by signature, and is not named by the model,
   because the model names places and the state is its screen's place.
3. **Its name is its screen's name and its tab.** For example
   `Screen 3, tab "Second"`, or with the model's name for the screen,
   `Screen 3, Departures, tab "Second"`. Markers, progress, the summary
   list and the report use that name.
4. **Its route is the screen's route and then the tab taps that reached
   it, as observed.** A state found from the screen is the screen's
   route and one tab tap. A state found from another state keeps the
   tap from that state, so its route goes through that state's tab tap
   too. No step is added that was not observed: a tap on the third tab
   from the first is not assumed to show the third panel until it has
   been seen to. Leaving a state is a tap on the tab that was selected
   before, never Back, as for tabs today. This refines design 8, which
   said "the screen's route and then the tab": with one tab tap from the
   screen it is exactly that.
5. **Its visits are state visits.** The investigation of a state is
   recorded as a visit of the state's record, which belongs to its
   screen. The report composes each state's section under its screen's
   section, one heading level down, as slides are, and the summary list
   names it under its screen's name. A state whose screen is missing
   from the report is listed on its own, as slides are.
6. **A tab reached by a tap that is a screen of its own keeps the tab
   relation for its way back,** tapping the tab selected before, and
   stays a screen, described as "a tab beside" the screen it was tapped
   from, as today.

#### What changes

1. `AndroidScreenNode` gains `StateOf` and `StateTab`; `Name` and
   `Numbered` give the screen's name and the tab for a state.
2. `AndroidNavigationGraph.State(screen, signature, label, selected)`
   adds a state with the screen's number. Numbering counts neither
   overlays found again nor states. `States` lists them.
3. `AndroidExplorerPlaces.ArriveAsync` makes a state where 4c made a
   tab node; its marker says the node is a state of the screen, the same
   place, with the tab selected, and that its panel is investigated as a
   state visit. The 4c "until tab panels are states" words go.
4. `Describe` counts states apart from screens: "Found 2 screens and
   0 dialogs in the app ... with 1 tab state". A state's line says it is
   a state of its screen with the tab selected, then how it was first
   reached and how the recorder returns from it. `Hierarchy` says
   "a state of Screen 1, with "Second" selected, in its window".
5. The model is not asked to understand a state
   (`AndroidScreenNaming.ToUnderstand`), and its report has no "What the
   model judged" section of its own; its screen's applies.
   `AndroidScreenUnderstandingReport` calls it "a tab state of a
   screen".
6. The exploration's end marker and its status when no route is left
   count states apart: "2 app screens and dialogs found, 1 tab state, 3
   investigated"; the words for no states are unchanged.
7. The App report's navigation paragraph says that a newly selected tab
   on the same screen is a state of that screen, reported under it.

#### No-progress guards

A state is a node for every guard: a control not found again
(`LostAfter`), a give-up, and the put-back guards keyed by node and
content. A state found again with the same tab selected is the same
state, so no state is made twice.

#### Tests

- `ATabThatChangesTheSameWindowIsATabBesideTheFirstAndIsTestedWithoutAskingTheTester`
  is renamed for a state: the graph's nodes are `Screen 1` and
  `Screen 1, tab "Details"`, the state's `StateOf` is home, it is
  investigated, the return is by the tab, and the hierarchy line names
  the state.
- `ATapFromOneKnownTabToAnotherReturnsByTappingTheTabSelectedBeforeNotByBack`
  keeps its walk and its "no Back" check; its names become states.
- Graph tests of `InWindow` with a tab relation do not use the host and
  keep a screen beside a screen, which is still right for a tab that
  opens a screen of its own (rule 6); they are unchanged.
- New: a state is not counted with the screens, takes its screen's
  number, and the next screen found takes the next number; a state is
  not asked to the model to understand; the report composes a state's
  section under its screen.

#### Replay

The replay calls the host, not the graph, so it does not make nodes;
its output must be byte-identical to the 4c replay.

#### Known limits of 4d

- A state's investigation tests every control it shows, including the
  screen's own controls outside the panel, such as the tab row and the
  header, which its screen's visit tested already. This was so for tab
  nodes too (old); testing only the panel's content needs the panel's
  part of the tree, which is a later part.

### As built: step 3 part 4c, the explorer asks the host (2026-12-16)

Built as the design below says, with the rules the first test run
showed were missing. The first run of the suite after the switch had 30
failures; they came from five shared causes in the switch itself, not
from earlier parts, and each was fixed by a rule for all apps or, where
a test fixture broke an agreed rule, in the fixture.

- **The model in the app.** `AndroidInteractionScan.PlaceAsync` asks
  the complex vision model, chosen as for understanding, with the app's
  part of the picture, the tree brief, the windows and titles, every
  known place with its name, description and reference picture, and the
  project description. Any failure is a reply with a problem, so the
  tree channel decides and the run goes on. The app sets it with
  `PlaceScreensWith`, with a started and an ended marker for each
  question.
- **An undecided check.** A check the host leaves undecided, or still
  loading, answers with the tree channel's own choice: the best place
  when its score is at least halfway from low to accept, else none. A
  slide turned or a list scrolled scores there, and the phone is still
  on that place. An arrival learns from the same choice.
- **The trees' evidence where the model gives no answer.** The explorer
  reads the trees before and after a tap in the same window, and passes
  what they show to the host as `AndroidPlacementTrees`. It decides only
  when the model gave no usable answer and the tree channel would put
  the tree on that place or on none.
  - A panel that opened over the place is a new overlay over it, as an
    app need not mark the content behind a panel. Its kind reason says
    it is an observation from the trees.
  - Another tab selected is the place in that state, learnt as a
    reference, as a tab panel is a state of its screen.
  - A model answer always decides, and another place the tree channel
    chose stays its decision.
- **The model's kind stands.** When the model judges a new place a
  screen, the node is a screen even where the trees showed a panel; the
  relation from the host is used as it is, none included, and is not
  replaced by the trees' relation.
- **Putting a screen back in its investigated state.** The host places
  the phone on a screen in any state, but testing and routes rely on the
  state it was investigated in. When the screen's own shape rules no
  longer match the tree, and its list was scrolled past the items seen
  there, or a container moved its content since it was first seen, or
  content moved while it was tested, the screen is put back with the
  same scroll back and move back as for a screen not found, before going
  on. The marker says this input is setup, not test evidence. Two
  no-progress guards: a put back that left the content as it was is not
  tried again from that content, and the same state read again with the
  screen's testing no further on is not put back again. So content that
  cannot be moved is tried once and the screen is tested in its state,
  and a screen whose content moves each time it is tested is put back
  once for each step its testing makes.

#### Proof

- The full suite passes but for the 10 tests that need Windows
  (measurement).
- The replay over the three recordings gives the same output, byte for
  byte, as at part 4b: 697 right, 0 wrong, 8 loading, 53 places with
  none merged or split (measurement). The trees' evidence is not read by
  the replay, so this is as expected.

#### Tests changed, with the reason for each

- A screen whose container items are not the known screen's, and a
  screen changed outside its container: the host places the phone on
  the screen, so the tester is not asked. The banner outside the
  container is a state of the screen, and the moved panel is moved back
  once.
- Content that cannot be moved back: tried once, then the screen is
  tested in its state. The tester's message about which content moved
  is kept for screens the host does not place, and its wording is no
  longer asserted here.
- A list left scrolled past, which cannot scroll: the scroll back is
  tried once, the phone is placed on the screen, the tester is not
  asked, and the remaining methods run.
- The chain fixture's screens now have controls and words of their
  own. They had one layout with other numbers, which under the agreed
  rule is one screen; the tree channel's words are letters only.
- A dialog that closes onto another window: the next screen's fixture
  differs from the first as another screen does, and the difference the
  report gives follows from that.
- A route's way off a screen not found again: counting the times the
  tester was asked skips placement markers.

#### Tests added

- The host, with no model answer: the trees' panel makes a new overlay
  over their place, found again as that overlay; the trees' tab is the
  place in another state and is learnt; and neither overrides a model
  answer or another place the tree channel chose.
- The explorer, with a scripted model: a new place the model calls an
  overlay is an overlay over the screen it opened from, where the trees
  show no panel; one it calls a screen is a screen where the trees show
  a panel; and with no model, the trees' panel is an overlay.

### Step 3 part 4c design: the explorer asks the host (2026-12-16)

Written before the code, from a read of every call site and a replay
measurement.

#### Measurement first

The replay scored the resolver's tree channel alone, with no model,
against the ground truth of the three recordings: 673 right, 0 wrong,
32 undecided, and for all 32 the tree channel's own best choice was
right. It found all 53 true places, none merged and none split
(measurement). The explorer's own claims in the same recordings, from
the graph's shape rules, had 28 to 37 wrong in each run, with 5 or 6
places split and 14 to 19 merged (measurement; a rough comparison, as
a route's claim names where it was going). So with no model the tree
channel is the fallback, and the graph's shape rules stop deciding
where the phone is.

#### The parts

1. **`AndroidExplorerPlaces`, one for each run.** It holds the host,
   the graph, and a node for each place: home is bound to the first
   place at the start, and each new screen or overlay place makes its
   node then, so a node and its place always match. Another app keeps
   today's node for each package.
   - `FindAsync(snapshot)` is a check: the node of the known place,
     or null. It replaces `graph.Find`.
   - `ArriveAsync(snapshot)` learns: the node of the known place, or a
     new node for a new place. It replaces `graph.Arrive`.
   - Each placement writes its `Line` as one marker, and the model's
     reply in full as JSON, as understanding answers are written.
2. **The live senses.**
   - The model: `PlaceScreensWith(ask)`, set by the app as
     `UnderstandScreensWith` is, building the request with
     `AndroidPlacementVision`. Not set (as in tests), the tree channel
     decides.
   - Settle: reads the tree and picture through the settle wait, then
     judges them with `AndroidSettle.Settled` and
     `AndroidPictureArea.Still`.
   - Again: waits the settle wait and reads again.
   - Understand: the explorer's own naming (stage 3b) is asked for the
     new node as soon as it is made and recorded, so the next question
     already has its name and description. The name and description are
     kept on the node and the place alike. A place the model could not
     name at once is asked about again on its first visit, as before.
3. **Every call site.**
   - `LocateAsync`, the route follower's check before each step, the
     check after an undone setup window and the three slide checks call
     `FindAsync`.
   - Every arrival calls `ArriveAsync`: a window that appeared without
     input, a return, the tap outside a panel, the launcher entry, the
     change of home, the tester's return and each route step.
   - After a dialog closed, the host decides. `ArriveAfterDialog`'s
     window rule is kept only as evidence: when the host places the
     tree on the screen below, the report says how it differed, as
     before; when Android's window says it is the screen below and the
     host says otherwise, the marker says so.
   - `ScrolledLike` and `MovedLike` stay as reasons to scroll or move
     content back; the host then decides.
   - The investigation's return check keeps Android's window checks.
     During exploration, its same-window shape test becomes a placement:
     the return is confirmed when the host places the phone on the
     screen's place with the same tabs selected as at the start. With no
     exploration, as for one screen's investigation, the shape test
     stays.
4. **Relations from the model's kind.** A new place the model calls an
   overlay is an overlay node over the screen it was opened from, with
   the panel from `AndroidInWindowArrival` when the trees show one, and
   the whole window otherwise. A new place the model calls a screen is a
   screen even when the trees looked like a panel; the marker gives
   both. With no model answer, `AndroidInWindowArrival` decides as
   today.
5. **Tabs until part 4d.** The tree channel holds the selected tab as a
   state fact, so another tab is the same place, and a tab tap would no
   longer open a tab node to investigate. Until part 4d makes tab panels
   states with their own visits, a tab node is kept: when a tap
   `AndroidInWindowArrival` judges as another tab is placed on the
   screen's place, a tab node is made for that selected tab, bound to the
   place and the selected tab, and a later placement on that place with
   that tab selected is that node. This keeps tab panels investigated
   while 4c lands; 4d replaces the tab nodes.
6. **Async.** Every caller already runs in async code; the calls become
   awaited.

#### Known limits of 4c

- A replay of a 4c recording does not yet read the model's placement
  answers back from its markers; the stored answers stay outside the
  repo as now.
- Naming at creation sees the screen as first shown, not its stitched
  mapped picture, for places the model names at once.

### As built: step 3 part 4b, the placement host (2026-12-16)

`AndroidPlacementHost.cs` holds the host. Nothing in the explorer calls
it yet; part 4c switches the callers.

- `AndroidPlacementObservation` is what is read at one decision: the
  tree channel's evidence, read as not settled, the tree's content as
  the settle rule compares it, the app window in front, Android's
  windows, the whole picture, the app's part of it and the time.
  `Of` reads it from a tree snapshot as TalkBack's scope finds the app
  window.
- `IAndroidPlacementSenses` is what the host needs from outside: the
  model's answer, whether the tree settled and the picture stayed
  still, the tree and picture read again after the settle wait, and
  step 2's understanding of a new place. The live explorer will wait
  and read; the replay reads them from the recording and stored
  answers. With no model wired, the tree channel decides.
- `PlaceAsync(observation, arrive, reason)` places, asks, decides and
  learns. A check (not an arrival) learns only from a known place and
  makes no new one. `AndroidPlacementOutcome.On(place)` answers "is the
  phone on this place, in any state", and `Line` is the placement in
  words for one marker.
- The same question as the last one (the same tree brief, windows,
  titles, picture and places, by a hash) has the last answer.
- Still loading or unclear: read again and ask again, until no
  progress as design 4 now says, or the cap when one is set. Then
  `AndroidPlacementResolver.NoProgress` lets the tree channel decide.
- Settling and stillness are judged only when
  `AndroidPlacementResolver.Keeps` says the decision could keep
  something that depends on them: a new place, a state its place does
  not hold settled, or a still picture for a settled reference with
  none.
- The learn step now adds a still picture to a reference only once the
  decision is final, as it already did for references. This had not
  happened in the replays.
- What was kept now says "the place already holds this state" before
  "the tree was not settled" when both are true, as the first is why
  nothing was kept.

The replay calls the host. Over the three recordings every decision,
place, reference and question hash is the same as before, and the score
is the same: 697 right, 0 wrong, 8 loading (measurement). No new model
calls were needed; 234 decisions asked the same question as the one
before. Only the words of what was kept changed, on 9 decisions, for
the reason above. The recording holds no tree read again after a wait
the explorer did not make, so in the replay a decision still loading
stays open as before. Asking again is proven by tests with a scripted
phone and model, including a spinner the host stops asking about.

### As built: step 3 part 4a, a tree the model overrules is not learnt (2026-12-16)

`AndroidPlacementResolver.Learn` is the one learn step for the replay
now, and for the explorer from part 4b. It takes the place the
decision chose (known or another app take the decision's place, new
makes one, an undecided decision takes the tree channel's choice) and
the model's kind for a new place.

- `Overrules` is true when the model named a known or new place, the
  tree channel had decided a known or new place, and the two differ.
  Then the tree is not added to the model's place.
- A new place the model makes over the tree's verdict is made with the
  tree marked as not settled, so its reference is provisional and the
  first settled tree replaces it.
- The replay writes what each decision kept, in words.

Replay of the three recordings: 697 right, 0 wrong, 8 loading, the same
as before, with no new model calls. No decided tree was overruled in
this run, as all 8 disagreements were loading answers. What was kept:
no reference 572, a new place 50, the picture was not still 47, a
reference 35, another app 9.

### Step 3 part 4 build plan: every caller uses the resolver (2026-12-16)

Part 4 makes the resolver the explorer's one answer to "where is the
phone". Until now it ran only in the replay. Step 4, the recovery
planner, is not part of it: the explorer is lost less often, but once
lost it still asks the tester.

#### Today (checked in the source)

- `graph.Find`, the first screen that passes one of four shape rules,
  answers "where is the phone" for `LocateAsync` (about ten callers),
  the route follower's check before each step, the check after an
  undone setup window, the start of a route and the three slide
  checks.
- `graph.Arrive`, `Find` or else a new node, is called for a window
  that appeared without input, a return that went elsewhere, the tap
  outside a panel, the launcher entry after Back left the app, the
  change of home, the tester's return and each route step.
  `ArriveAfterDialog` has its own window rule after a dialog closed.
- `ScrolledLike` and `MovedLike` choose a screen to scroll or move
  content back for, and the words said to the tester.
- The investigation's return check (`ReturnMismatch`) compares the
  window and, in the same window, the shape outside the moving areas.
  It never consults the graph.
- A tap that keeps the window is judged by `AndroidInWindowArrival`
  as a panel over the screen (an overlay node), another tab (a tab
  node) or neither (a new screen).

#### Design

1. **One placement host for each run.** It holds the resolver and a
   node of the graph for each screen and overlay place, made together
   so a node and its place always match, and other apps as today. It
   reads the evidence from the snapshot the explorer already holds:
   the app window in front, Android's window list and the live
   picture.
2. **One question, two uses.** `PlaceAsync(snapshot)` places the phone
   and returns the decision, the node of a known place, the state facts
   and the overlays the model saw. A caller that asked "is the phone
   on this screen" (today `Find`) is answered yes when the decision is
   a known place with that node, in any state. A caller that arrives
   (today `Arrive`) also learns a new place, which makes its node.
   `ArriveAfterDialog`'s window rule becomes evidence the host records
   with the placement. It no longer decides alone.
3. **The model at every decision, as in the replay.** The question is
   the replay's. When the question's hash is the same as the last
   question's (the same tree, picture and known places), the last
   decision stands, as the same question has the same answer. This is
   not a limit on asking: it is the same evidence.
4. **Loading and unclear.** The host waits the settle wait, reads the
   tree and picture again and asks again. Asking again makes no
   progress when the model repeats an answer while the tree channel's
   verdict and place are the same as at an earlier ask for the same
   decision. Then the tree channel's own verdict decides, with that
   reason recorded. A changed picture alone is not progress, as a
   spinner changes it for ever. As the answers, verdicts and places are
   few, asking again always ends. Any cap is a setting
   (`AskAgainCap`), with none by default. (Revised in part 4b from "while
   the tree or picture changes", which a spinner would never end.)
5. **Settled and still, live.** A tree becomes a reference only when it
   settled and the picture stayed still. When a decision would add a
   reference (a new place, or a state its place does not hold), the
   host reads trees and frames for the settle wait, then judges both
   with `AndroidSettle` and `AndroidPictureArea.Still` before
   learning. Other decisions do not wait.
6. **The item 2 rule:** a tree the model overrules is not learnt as the
   model's place (`AndroidPlacementResolver.Overrules`).
7. **Kinds from the model.** A new overlay is an overlay node over the
   node of the place the model gives, or the screen it was opened from.
   The panel's bounds come from `AndroidInWindowArrival` where the
   trees show one, so its investigation stays on the panel. A
   full-screen overlay is an overlay node over its screen, with the
   whole window as its area. A dialog window is an overlay. Android's
   keyboard is an overlay fact of the placement, never a node. A
   full-screen overlay later seen to lead somewhere other than its
   screen becomes a screen, with the change and its evidence recorded.
8. **Tab panels are states.** A tap that the host places on the same
   screen in another tab state is recorded as a state visit of that
   screen: its panel's content is investigated as a visit of the
   screen's node, routes to it are the screen's route and then the
   tab, and the report shows it under its screen. The tab node goes.
9. **Every call site.**
   - `LocateAsync`, the route follower's checks, the setup-window check
     and the slide checks ask the host, "is the placement the expected
     screen, in any state".
   - Every arrival, including after a dialog, asks the host and learns.
   - `ScrolledLike` and `MovedLike` remain only as reasons to try a
     scroll or move back. After it, the host decides, and the move aims
     at the reference it compares with first.
   - `ReturnMismatch` keeps its window checks as Android's own
     evidence. Its same-window shape test becomes a placement through
     the host.
   - The prompt to the tester names the placed screen and state.
10. **Markers.** Each placement writes one line, as the replay's row:
    the place, its node, state facts and overlays, the tree channel's
    verdict and top scores, the model's answer, the agreement, what
    was kept and the reason.

#### Cost

The replay asked the model at 713 decisions, about 4 seconds each, so
a run of that size takes about 45 minutes more. This follows the
owner's choice of accuracy over speed.

#### Tests

- Explorer tests run without a model, so the tree channel decides,
  with "no model answer" recorded. New tests give the host a scripted
  model.
- Tests that pin behaviour part 4 changes on purpose, a tab panel as
  its own screen and an in-window panel judged without the resolver,
  are listed in the commit with the reason before they change.

#### Build order

Each sub-part ends with the full suite passing, a local commit and a
replay report.

1. The item 2 rule in the resolver, with the replay calling the same
   learn step. Built.
2. The placement host, and the replay calling the host instead of the
   resolver, so the replay and the explorer share one code path. Proof:
   the replay scores as before. Built.
3. The explorer's call sites switched to the host (design 9), the model
   wired in the app, markers, and the tests changed or added. Built.
4. Tab panels as states, with state visits and the report showing
   states under their screen. Built.
5. As built, CHANGELOG and wiki, and a phone test of at most 5 steps
   with on-screen checks, when the owner chooses.

### As built: step 3 part 3, the model at every decision, matching by descriptions (2026-12-16)

No recorder change: nothing in the explorer calls the resolver yet.
`AndroidPlacementModel.cs` holds the question, the answer and the
picture's app part, `AndroidPlacementVision.cs` builds the model
request, and the replay's shadow mode asks the model at every
decision.

- **The question.** The project description; every known place with
  its number, how the recorder holds it (a screen, or an overlay over
  a place), its model-given name and its step 2 description, without
  boxes or picture numbers; reference pictures of the places the tree
  channel ranks highest (a setting, 4), each with the state the
  recorder read in it; the app's part of the picture now; Android's
  windows, front first; and the app window's tree. The rules are the
  owner's: an overlay that opens over content is never a screen, a
  full-screen view that can only go back is a full-screen overlay, a
  place keeps its identity in every state, and a different state is
  never a new place. Template `live-placement`, version 1.
- **The answer.** Known with the place's number and the screen
  beneath, new with its kind (screen, overlay or full-screen overlay)
  and the screen beneath, another app, loading, or unclear, with the
  overlays open, the state as named facts, how the screen differs
  from the reference and why that is state, the runner-up, a
  confidence and the cues. Each text has a limit. An answer that does
  not parse or breaks a limit is unusable; nothing is repaired. A
  known answer that names no known place counts as unclear.
- **The decision.** The model's usable answer decides. Android's
  evidence of another app's package in front decides over any answer;
  an answer of another app while the app's own package is in front is
  left undecided, as the channels disagree. With no usable answer the
  tree channel's own verdict stands, with the model's problem as the
  reason. Each decision records which channel decided and whether the
  tree channel agreed, differed or was undecided. A new place takes
  the kind the model gave it.
- **The picture.** The app's part of the screen, cut free of Android's
  status and navigation bars by the bounds of their windows. Its
  pixels never choose a place. It is still when no picture taken
  within the settle wait after it differs in more than a share of its
  pixels (a setting, 0.2 percent) by more than a tolerance (a setting,
  24 in any colour). A reference keeps its picture only when the tree
  settled and the picture was still. A pixel prototype that chose
  places by masked comparison was set aside: at a strict accept (0.7)
  it was never wrong but sent 204 of about 700 decisions to the model,
  172 of them doubts on right tree answers, and at a looser accept
  (0.5) it made 2 wrong choices, both where the true place was new
  (measurement). Mid-transition frames, transparent containers, sheet
  positions, scrolls of a few pixels and TalkBack's focus ring caused
  them.
- **Stored answers.** The replay stores each answer under a hash of
  its question that does not depend on the model's provider, writes
  out each question it has no answer for with its pictures, and waits
  for the answer. Each new place is also understood and named by step
  2's question. A later replay reuses the stored answers and repeats
  its results.

#### Proof by replay

Measurement, on the 3 runs with screenshots, against the frozen
labels (made without an owner check, partly from the tree). The model
was called directly, one fresh call per question, with no agent in
between.

| Channel | Right | Wrong | Loading or undecided |
| --- | --- | --- | --- |
| Tree only (part 2) | 673 | 0 | 32 |
| Model at every decision (part 3) | 687 | 9 | 9 |

- 508 model calls (458 placement, 50 understanding), all of them
  finished normally and all usable, at 4 to 8 seconds each, about 39
  minutes of model time over 3 runs. Identical questions within a run
  were asked once: 704 placements took 458 calls.
- A second replay from the stored answers wrote the same output, byte
  for byte, with no model call.
- The tree channel was undecided on 117 rows that the model placed
  right, and differed on 11 rows.
- The 9 wrong rows are one fault, in every run. The replay paired a
  decision with the last screenshot taken while the tree's screen key
  stayed the same. An opening drawer did not change the key until the
  tree was read again, so the picture was taken 16 seconds after the
  decision, with the drawer half open (measurement). The model saw a
  half-open drawer over a tree without one and placed the phone on
  the drawer (inference). The replay's pictures came more than 3
  seconds after their decision on 226 of 713 rows, up to 2 minutes;
  most were still right because the screen had not changed. This is
  old pairing code with a new effect: the decisions mode was not built
  to feed the model. Live, the picture is taken at the decision.
- At 6 of the 9 Loading answers, the model saw the same mismatch from
  a late picture and answered loading, with medium confidence
  (inference from its stated cues). The other 3 were a page still
  loading and a screen sliding away.
- One wrong answer spread. Its decision was learnt as a reference of
  the drawer, so the tree channel tied the main screen and the drawer
  on 33 to 37 later rows per run. The model placed all of them right,
  but the tree channel lost its independent check for the rest of the
  run.
- Kinds: 39 of 53 places right, against 41 in part 2. A sign-in prompt
  that came out as a screen in part 2 is now a full-screen overlay. 9
  full-screen overlays are still screens, 3 per run: pages reached
  from a menu with no close control of their own, which the model
  called screens, saying they might be full-screen views. 5 places
  labelled screens are now overlays: a search with only a Back
  control, which the owner's rule calls a full-screen overlay, and a
  details view in an inset sheet over its list. Those labels may be
  wrong (inference, not checked).

#### Rerun with the screenshot nearest each decision (2026-12-16)

At the owner's direction the shadow mode now gives the model the
screenshot taken nearest the moment the decision's tree was read,
before or after it, the earlier when two are as near. The tree's read
time is used, not the marker's, as some markers are written after the
explorer has moved on. Each row records the gap. Stored answers were
reused where a question was unchanged.

| Pairing | Right | Wrong | Loading or undecided |
| --- | --- | --- | --- |
| Last screenshot while the screen key stayed the same | 687 | 9 | 9 |
| Screenshot nearest the decision's tree | 695 | 1 | 9 |

- The gap between tree and picture: median about 0.46 seconds, 9 in
  10 within 0.52 seconds, 3 of 713 over 1 second and 2 over 3 seconds,
  the longest 8.4 seconds (measurement).
- The tree channel was undecided on 14 rows, against 117: no wrong
  answer was learnt as a reference, so it kept its own check.
- The one wrong row: a full-screen search was open when its tree was
  read, the explorer pressed Back within a second, and the nearest
  screenshot, 1.3 seconds after the tree, came after the next tree
  read and shows the screen beneath. The model placed it on that
  screen with high confidence (inference from its cues); the tree
  channel said a new place. The tree was not learnt as a reference.
  Nearest in time can cross the next tree read.
- The 9 Loading answers: at 7, the nearest picture was taken 0.4 to
  0.5 seconds before the tree, while the menu drawer (4) or a list (3)
  was still sliding, and the model said so; at 2, a page was still
  loading. None is wrong.
- 478 new calls (456 placement, 22 understanding), all finished
  normally and usable, about 32 minutes of model time. Two calls failed
  with a server error (HTTP 502), wrote no answer and were asked again.
- Kinds are unchanged: 39 of 53.

#### Rerun with the screenshot taken before the next tree read (2026-12-16)

At the owner's direction the nearest screenshot is now chosen only
from those taken before the next tree read, so a picture can no
longer show the place the explorer reached after the decision. The
rest is as in the previous rerun. Stored answers were reused where a
question was unchanged.

| Pairing | Right | Wrong | Loading or undecided |
| --- | --- | --- | --- |
| Last screenshot while the screen key stayed the same | 687 | 9 | 9 |
| Screenshot nearest the decision's tree | 695 | 1 | 9 |
| Nearest, taken before the next tree read | 697 | 0 | 8 |

- 4 of 713 decisions got a different picture: in each the old one
  came after the next tree read (measurement). All 713 still have a
  picture.
- The wrong row of the previous rerun is now right: given the
  screenshot of the full-screen search, 2.4 seconds before its tree,
  the model found a new place with high confidence and the tree
  channel agreed.
- The gap: median about 0.46 seconds, 9 in 10 within 0.51 seconds, 6
  of 713 over 1 second and 2 over 3 seconds, the longest 8.4 seconds
  (measurement). The longer gaps are where the explorer moved on
  within a second of the tree, so the only earlier picture is older.
- The 8 Loading answers are 8 of the previous 9, with the same
  pictures: the menu drawer or a list still sliding 0.4 to 0.5
  seconds before the tree, or a page still loading. The ninth was
  asked again with the same picture, because the place numbers in its
  question changed after the search became its own place, and the
  model answered the known place this time (measurement): an answer
  near the line between loading and settled can change when asked
  again.
- The model and the tree channel differ on 8 rows, all of them the
  Loading answers. In every row where the tree had decided, the model
  either agreed or said loading.
- 164 new calls, all in the run where the search became its own
  place, as its later questions changed; about 14 minutes, with no
  failed calls.
- Kinds are unchanged: 39 of 53.

#### Limits

- The screenshots are JPEG copies at a third of the size, not live
  pictures, and only 3 runs have them.
- Stillness is weak in the replay, which keeps screenshots, not the
  phone's frame stream.
- The replay does not record how a place was reached, which the "can
  only go back" rule needs, and a repeated name is not asked again.
- In the replay only, another app in front is not asked about, since
  Android's package decides.
- The live wiring is part 4.

#### Tests

`AndroidPlacementTests` (model part), on synthetic trees and answers:
parsing without repair, a limit broken, the decision rule for each
answer, Android's other-app evidence over the model, the tree deciding
with no usable answer, the kind of a new place from the model, the
question's reference chosen in the tree's own state first, every place
in words and only the best ranked in pictures, the project's protected
password never in the request, the picture's app part cut by the
system windows, stillness, a reference's picture only when still, an
understanding's description without its boxes, the windows front
first, and the question's hash staying the same for the same question
and changing with any picture.

### As built: step 3 part 2, the place model, the settle rule and the tree channel, in shadow (2026-12-16)

No recorder change: nothing in the explorer calls the resolver yet.
`AndroidPlacement.cs` holds the place model, the settle rule and the
tree channel. `ExploreReplay shadow RECORDING_FILE OUTPUT_FILE` runs
the resolver at every decision the decisions mode reads, with its own
set of places built from nothing, and writes one line per decision and
one per place.

- **Places.** A place is a screen, an overlay over a screen, or
  another app. It keeps its references, its kind and why, and, for an
  overlay, the place it opened over. A new place is an overlay when
  its window is a dialog, when its tree has a modal panel (a node
  Android reports as dismissable, smaller than the window, beside a
  wordless node that covers the window and takes a tap), or when its
  tree holds at least the behind share (a setting, 0.6) of the screen
  before it, marked not important for accessibility, as apps mark the
  screen behind an open panel. Otherwise it is a screen.
- **State facts.** Each tree carries facts, each with its evidence:
  the tab shown, a text field's state (focused, filled or empty),
  Android's keyboard, and loading (a progress bar shown). A tab row is
  two or more children of one class, each taking a tap or a check or
  marked chosen, each with words, and one alone chosen. The chosen tab
  is found by the first of Android's marks that singles one out:
  checked, then selected as a collection item, then selected, because
  apps mark every tab selected while checking one, or mark only one
  selected. A row that is also a list still counts, because tab strips
  report collection information.
- **What the score leaves out.** The tab panel (from the row upward,
  the biggest view beside the row's branch that does not overlap it
  and is more than twice its size), an editable field's words, the
  area the keyboard covers, nodes drawn on a surface such as a map,
  and the words of a list's items. Parts Android reports as not
  visible never add to a score.
- **The settle rule.** Only a settled tree becomes a reference: no
  keyboard window in front, nothing missing from the tree, and every
  tree read within the settle wait (a setting, 1.5 seconds) showing
  the same content, with a tree, or the present moment for a live
  call, at or past the end of the wait. Content is a hash of each
  visible node's part of the shape, words and bounds. A place first
  seen in an unsettled tree keeps it as a provisional reference until
  the first settled tree replaces it. A decided, settled tree adds a
  reference when its state facts are new for the place.
- **The tree channel.** The gate needs the same package, window kind,
  window type and window title. The score is the mean of two weighted
  overlaps (Dice), of the visible shape and of the visible words, or
  the shape alone when neither tree has words. A part visible in one
  tree and hidden in the other is left out of both, as a state
  difference, such as a sheet pulled over a map. Each part and word
  weighs ln(1 + places / places holding it), so a frame every screen
  shares says little about which screen it is. A state fact that
  differs is given as a reason but never lowers the bar.
- **The verdict.** Every place is scored against every reference and
  ranked by its best. Known when the top score is at least Accept
  (0.8) and ahead of the next by at least Margin (0.1); new when no
  place scores Low (0.5); another app when another package is in
  front; otherwise undecided, for the picture and model channels of
  parts 3 and 4. All four values are settings. The shadow replay
  learns an undecided tree with the tree channel's own choice: the top
  place when it scores at least halfway from Low to Accept, else a new
  place.

#### Proof by replay

Measurement, on 14 past runs against the frozen labels (ground truth
outside the repository, made without an owner check). Resolver places
are mapped to labelled places by majority.

| Runs | Right | Wrong | Undecided (tree-only choice right) | Places split |
| --- | --- | --- | --- | --- |
| 3 runs with picture labels | 673 | 0 | 32 (32) | 0 |
| 11 older runs | 1784 | 0 | 37 (37) | 2 |
| All 14 | 2457 | 0 | 69 (69) | 2 |

- On the same rows the explorer's own placements were 491 right and
  93 wrong with 23 split places on the 3 runs, and 1290 right and 200
  wrong with 56 split places on the 11.
- 122 rows labelled from a screenshot (observed) or checked by hand
  are all right. The tab fact agreed with every tab label, but those
  labels were read from the tree's chosen tab, so that agreement is
  not independent.
- The settings were tuned on the 3 runs and held for the 11, and the
  result did not change for Accept 0.7 to 0.9, Margin 0.05 to 0.2 and
  settle wait 0.5 to 3 seconds.
- The C# resolver gives the same numbers as the prototype the rules
  were found with, run by run.
- Kinds on the 3 runs: 41 of 53 places right, with in-window menus
  and search panels as overlays over their screen and a dialog drawn
  as its own full-size window as an overlay, by the modal rule. The
  12 others are full-screen overlays that came out as screens: "can
  only go back" is not in the tree, so this is left to the model and
  to navigation in step 5.
- The 2 splits are one place in two older runs, made twice when its
  tree held a focused text field. The label may be disputable; it was
  not checked.

#### Limits

- The picture is not in the settle rule: in the replay, screenshots
  are too sparse to tell stillness. It comes with part 3.
- The words-only labels were made with a word measure close to the
  tree channel's word overlap, so rows labelled from the picture are
  the stronger test.
- The live placement marker (design item 3) is not wired. No phone run
  happens before step 4's proof, and the live settle rule needs the
  picture channel, so the marker is written when the callers switch
  in step 5.

#### Tests

`AndroidPlacementTests`, on synthetic trees: the chosen tab by the
first mark that singles one out, and no tab row with none or several
chosen; another tab panel as a state of the same screen; screens
sharing a frame told apart by their sheet's header; a part visible in
one tree and hidden in the other as a state; a list's item words and a
field's words not deciding; the gate; shared parts weighing less; the
keyboard's area left out and the keyboard as a state; the settle rule
(a change within the wait, the keyboard, a partial tree, the end of
the readings, the present moment); a provisional reference replaced by
a settled one; a new state fact adding a reference; an in-window
overlay by the screen behind marked not important; a modal panel; a
dialog window; undecided when two places are too close; and another
app.

### As built: step 3 part 1, the replay's decisions mode (2026-12-16)

No recorder change. `ExploreReplay decisions RECORDING_FILE
OUTPUT_FILE` reads the recording's trees, session markers and
screenshot records in log time order, publishes each tree to the same
live tree the explorer uses, and at each explorer or investigation
marker that records where the phone was writes one JSON line: the
decision's type, the place it claims, the place it came from or
expected, the place under investigation, the tree index, the app's
window, package and screen key, and a screenshot of that screen: the
last one taken while its tree's screen key was in front, from the
first tree of an unbroken run with that key to the next tree with
another key; else the first taken within 3 seconds after the tree,
else the last one before. The screenshot follows the tree, not the
marker, because some markers, such as a tap that led to a place found
now, are written only after the explorer has gone back. It is not the
first screenshot after the tree, because when the explorer acts soon
after a tree, that screenshot shows the place it went to (observed in
replay: a search panel's screenshot showed the screen under it). It also writes one line
per place with the name the model gave it, the decision that found it
and its first tree.

- **Reading markers:** `ExploreDecisions` knows only the recorder's own
  marker wording and numbered places, and allows the model's name
  after a place, as newer markers write it. Earlier patterns win, so a
  placement made at the end of a move back or scroll back is told
  apart from any other placement, and a failed tester return from a
  confirmed one.
- **Decision types:** started, investigating, going, found, arrived,
  a route that went elsewhere or to an unreadable screen, a route
  control not found again, home moved after a start dialog closed, a
  failed tester return, placements after a move back (placed, by
  shape, or not found before), the window of, the shape of, placed,
  not found before, the investigation's return confirmed or not, the
  tree matched again, a tap that left for a place Back cannot return
  from, the tester asked, the tester's return confirmed, the launcher
  entry, a window that appeared without input, and a dialog that
  closed onto a screen.
- **Checked (replay):** every place number in each of 14 past runs is
  found, and every decision has a tree and a screenshot. Places found
  but never visited have no name, as names are given on a place's
  first visit.

#### Tests

`ExploreDecisionsTests`, on made-up markers with numbered places only:
each decision type, the name after a place, markers with no decision
and notes that are not the recorder's, the model's name, the places a
marker names, a marker payload's note, and the screenshot chosen for a
decision.

### As built: the screen as first seen, a reference for the panel check (2026-12-16)

A fix to mapping's panel check (stage 3a), found in a phone run after
step 2. It is not one of the steps above, and it changes no matching,
routing or recovery.

- **What went wrong (observed in a recording).** A screen had a layer
  of its own over the whole window, holding a search bar at its top. A
  step that pulled the screen's sheet over the whole window left the
  layer in the tree, but shrunk and reported as not visible. The next
  step brought the screen back almost exactly as first seen, and the
  layer was visible again at its first size. Against the screen just
  before that step, the layer was new, so the check found a panel the
  step had opened, mapping stopped, and the screen was not tested.
- **The rule.** A panel found after a step is also judged against the
  screen as mapping first saw it. When the panel's key node, every new
  node visible in its area and every new node holding the key node
  were visible in the first tree with the same class, view id, text,
  description and bounds, the step brought back part of the screen;
  it did not open a panel, and mapping goes on. Anything in the area
  the first tree did not show makes it a panel, as before. The check
  holds after each step and when the screen is read once more after
  the scrolling has ended.
- **When the first tree does not count.** When it was cut short, had
  missing children, was read after a missing update without the window
  being sent whole, or was of another window or app, the panel check
  is as before.
- **Not changed.** What makes a panel, how a panel is closed, and the
  stop after a real one.

#### Tests

- A layer the screen showed when first seen, hidden while the list is
  scrolled and shown again when it returns, does not stop mapping, and
  mapping ends back at the start.
- The same layer coming back holding a control the first tree did not
  have still stops mapping as a panel.

### As built: step 2, screen understanding with names (2026-12-16)

Step 2 of the order of work. It changes no matching, routing or
recovery; the name never decides which place is which.

- **When it asks.** Once per place, on its first visit, right after
  mapping and before mapping's early ends, so a place whose mapping
  stopped is named too. Another app's window, a slide and an overlay
  found again over another screen are not asked about: the slide is
  named from its screen, and the overlay keeps the first one's name.
  Nothing is asked once exploration is stopped.
- **What the model is given.** The project's description (purpose,
  example content and instructions, never the test account's
  password); the screenshot; when mapping joined more than one
  segment, each screen-long part of the stitched picture, in order;
  every node Android reports visible, with class, view id, text,
  content, state and hint words, flags and bounds; the place's own
  titles; how it was reached; and the names already given. A password
  field's text and hint are never given. The prompt carries the rules
  agreed on 2026-12-16: a menu or panel over content is an overlay; a
  full-screen view that can only go back is a full-screen overlay; a
  place keeps its identity in every state; the same layout with other
  content is one place; Android's status and navigation bars are not
  the app's.
- **What it answers.** A name, a kind (screen, overlay, full-screen
  overlay, another app's window, loading, unclear), what an overlay is
  over, a purpose, the parts with boxes and whether the tree has them,
  the facts that can change without the place changing, the controls
  that likely open overlays, and the controls it sees that the tree
  does not have. The answer is held to a JSON schema and to limits the
  model is told; an answer of any other form, or past a limit, is not
  used and nothing is repaired.
- **Names.** A place is "Screen 12, name"; an overlay with a name is
  "Overlay 4, name, over" its screen. With no name, the number alone,
  as before. A name already given to another place, compared without
  case and spacing, is asked for once more with that place's
  understanding. If the second name is still taken, the first is kept,
  the number tells them apart, and the report says so.
- **Failure.** Any failure leaves the place with its number and the
  recorder's label, and the report gives the reason. The question has
  no time limit of its own; Stop ends it.
- **Recording.** Each answer is written in full as one line of JSON,
  with the model, the hash of the request as sent and the problem, so
  a replay can use it again. The project description given is
  recorded once at the start, without the password. A marker records
  each name given, said to be inference.
- **Report.** Headings and summary lines use the names. A note says
  the names are inference and the number is the identifier, followed
  by the description as given. Each section opens with what the model
  judged the place to be, a note where its kind differs from how the
  recorder told the place apart, the parts, the changeable facts, and
  the controls it saw that the tree does not have, each outlined on
  the picture it was seen on and called a model observation.
- **Tests.** The answer reader and its limits; the tree brief, with no
  password text; the request, with the description, the pictures, the
  limits and no password; the explorer with a scripted model, asking
  once per place, the names in the graph and markers, the rename, the
  failure fallback and no question without a model; the box scaling.
  The report's layout is compile-checked only.
- **Not checked:** on a phone. Whether the names are meaningful and
  unique on a real app is for the owner to read in the first run's
  report.

### Open points

- **Not checked:** how often the resolver needs the model on a real
  app, and its cost. Measured by the resolver replay; the owner has
  chosen accuracy over speed, so the cost is reported, not capped.
- **Not checked:** whether the model's answers repeat with a fixed
  seed. Settled by running the understanding twice on the same runs.
- **Not checked:** how well picture comparison with masked state parts
  tells similar screens apart. Settled by the resolver replay.

### Done when

On replay, every recorded decision is placed as the ground truth says,
every recorded stop has a first recovery step other than asking the
tester, and every screen and overlay has an understanding and a
meaningful, unique name the owner has read.

## Stage 4: project description and screen understanding

### As built: the project description (2026-12-16)

Built 2026-12-16, not yet checked on the development PC. The owner moved
the description ahead of the rest of stage 4, as the basis of the screen
understanding that the screen-and-state redesign needs (owner,
2026-12-16: "Start building the project description in project
settings"). See `projects.md`, "The project's description".

- **Built.** Item 1 below, in project settings: the purpose, example
  content and instructions for the recorder, each in its own nullable
  column (migration 0051), and the test account password, protected for
  the Windows user before it is written and never shown again. The
  models and the description are saved in one transaction.
- **Not yet built.** Passing the description to model prompts, stating
  it in reports, sending the password to the phone, and items 2 to 5.
- **Tests.** `ProjectCatalogTests`: a new project has no description; the
  parts are saved trimmed, with empty as none, together with the models;
  saving the models alone keeps the description; a save for no project
  saves nothing; and a description the database refuses undoes the
  models' change too.

### Today

- **Checked** (`0001_core.sql` and later migrations): a project has a
  name and model settings, and no description.

### Changes

1. **Project description.** Project settings gains wrapped, copyable
   text boxes, each stored in a nullable column on projects:
   - **Purpose**: what the app or website is for and who uses it.
   - **Example content**: the test data to type, such as names,
     addresses, search terms, dates and the test account's user name.
   - **Instructions for the recorder**: what it may do without asking,
     for example "deleting items in the list is fine".
   - **Test account password**: protected for the Windows user with the
     Windows Data Protection API before it is written, like the
     project's API key, and never shown again. It is never written to
     markers, reports or model prompts, and is sent only to the phone.

   The purpose, example content and instructions are passed to every
   model prompt for the project. Each report states the text used, so a
   run can be repeated.
2. **Screen names.** Moved to stage 3b, change 3. Every screen and
   overlay is named by the model, with Android's titles as evidence,
   because a window title can be the same on every screen (owner,
   2026-12-16).
3. **Screen purpose.** Moved to stage 3b, change 2, as part of each
   screen's and overlay's understanding.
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
   out, delete, buy, send or call. The tester is asked before any of
   them is tapped, unless the project's instructions explicitly allow
   it (owner, 2026-11-30: "definitely ask unless explicit instructions
   in the project description"). Whether an instruction covers a
   target is a model judgement, so it is marked as inference, and any
   doubt means the tester is asked.

### Done when

On the fixtures, the description is shown in the report, every screen
and overlay has a name and a purpose (stage 3b), and every target has a prediction that
matches or is listed.

## Stage 5: form fields and sign-in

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
   app. Targets it covers are planned again after it closes. The owner
   left the method to the recorder (2026-11-30: "What every you feel
   works"):
   - The field is focused with the keyboard allowed, so that the
     keyboard window appearing is seen as evidence. Typing happens with
     the keyboard showing.
   - **On app screens other than home**, Back closes the keyboard, as a
     user would. **Checked** on the owner's phone (owner, 2026-11-30:
     "the back key definitely closes the keyboard for me"). Back is
     sent only while the keyboard window is in the tree, and is checked
     like every other Back: the keyboard window must have gone and the
     screen must be the one under test. A Back that arrives anywhere
     else is reported as a caught Back.
   - **On home**, Back is never sent, because the keyboard could close
     by itself just before it and Back would then reach the app. The
     phone app hides the keyboard through Android's soft keyboard
     controller for accessibility services instead, and the recorder
     checks that the keyboard window has gone. The keyboard's normal
     behaviour is restored when the investigation ends or stops, and a
     failed restore is reported, as for TalkBack.
   - **Not checked**: that the soft keyboard controller hides the
     keyboard on the owner's phone. A phone test chosen by the owner
     settles it.
3. **Labels, as separate items:**
   - the name comes only from a hint, which goes when text is typed;
   - a visible label is not linked to its field;
   - the field is marked required on screen but not in the tree;
   - error text is shown but not linked to the field.

   What the screen shows comes from model proposals matched to the
   tree, and is marked as inference.
4. **Submitting and typing, in this order, each only after asking**
   (owner, 2026-11-30: "submit with no data if possible and see what we
   get before populating fields. Again we should ask before doing
   that"). One question per form covers the three steps, and the
   tester can allow any of them:
   1. **Submit empty.** Tap the form's submit control with no data.
      The report gives what came back, as separate items:
      - which fields gained error text or were marked invalid;
      - whether the error is linked to its field;
      - where TalkBack and input focus went;
      - what TalkBack said, and whether an announcement event was sent;
      - whether the screen changed instead.
   2. **Fill.** Type into each field from the project's example
      content, matched to the field by its input type and label. A
      field with no matching example content is left empty and
      reported. Each entry is checked for a text-change event, and the
      field's error and invalid states are read again.
   3. **Submit filled.** Tap submit again and report the outcome as for
      an empty submit. A submit that leaves the screen is followed like
      any other navigation.

   Fields are cleared afterwards when the screen is still showing. A
   form with no submit control gets only the fill step.
5. **Other inputs.**
   - Switches, checkboxes, sliders, spinners and pickers: see stage 3a,
     whose rules hold for them in forms too.
   - Tab order through the fields, and the keyboard's Next and Done
     keys.

6. **Sign-in.**
   - **Recognising it:** a screen with a password field and a submit
     control is a sign-in screen (from the tree). The screen's purpose
     from stage 4 can support this, marked as inference. Arriving at a
     sign-in screen when it was not the expected destination means
     the session has ended.
   - **Testing it:** a sign-in screen is investigated like any other
     screen, including the empty submit when the tester allows it.
   - **Signing in, after asking.** The tester chooses one of:
     - Sign in for me: the recorder types the user name from the
       example content and the protected password, then submits.
     - I'll sign in: the tester signs in on the phone, and the recorder
       waits without input.
     - Skip: the screens behind sign-in are reported as not reached.
   - **Checking it:** in each case the recorder checks that the app
     reached a screen other than the sign-in screen before going on,
     then routes back to where it was through the graph, checking each
     arrival.
   - **Always the tester:** two-step codes, CAPTCHA and similar checks
     are always left to the tester.
   - **Signing out:** sign-out controls are risky controls, so the
     tester is asked first.
   - **The recording:** the screen video and touch record show the
     keyboard while the password is typed. That is acceptable for test
     accounts, and is stated in the report. Android does not give a
     password field's text in the tree (inference, checked on the
     fixture).

### Fixture

A Form Fixture screen with:

- a field named only by its hint;
- a field with a linked label;
- a field with an unlinked label;
- a required field;
- a field that shows an error;
- a password field;
- a switch, a checkbox, a slider and a spinner.

And a sign-in screen for a fixed fixture account, whose details are
constants of the fixture and of no real service. It signs the account
out after a delay, so the end of a session in stage 1 is tested too.

### Done when

Every field and input has its expected outcome, and each label item is
reported once. The empty submit, fill and filled submit each happen
only after the tester allows them. Sign-in works by both of the
tester's choices, and the fixture's sign-out is followed by sign-in and
a return to the screen under test.

## Decisions of 2026-11-30

1. **Typing:** ask the tester first ("Typing: ask, but we should
   probably expand the description to give example content to use").
   The project description gains example content (stage 4).
2. **Forms:** submit empty first, then fill, asking before each ("With
   forms, I would generally want to submit with no data if possible and
   see what we get before populating fields. Again we should ask before
   doing that"), and handle sign-in ("We should probably extend this in
   the plan to specifically handle login when necessary"). See stage 5.
3. **Closing the keyboard:** left to the recorder ("What every you feel
   works"). The owner then confirmed that Back closes the keyboard on
   their phone ("the back key definitely closes the keyboard for me"),
   so a checked Back closes it on app screens other than home, and the
   phone app hides it on home (stage 5).
4. **Risky controls:** "definitely ask unless explicit instructions in
   the project description" (stages 4 and 5).
5. **Quiet watch:** "let's try 5 seconds" (stage 1).
6. **Slide shows** (2026-12-01): recognise them, wait for each slide to
   settle and compare, and wait for more slides with a timeout (stage 1
   extension). The settle time is longer than first proposed: "that may
   be too fast for some slide transitions, we may need a longer
   timeout".
7. **Slides as child screens** (2026-12-01): "Any slide can contain
   interactive content, not good practice but they often contain calls
   to actions even when they are also built without controls" and "All
   slides are child screens" (stage 2). The slide's tree shape does not
   decide whether it is a child.

Mapping has no page limit (2026-12-06), as a run has had no count
limits since 2026-12-04. The use of the accessibility scroll action for
mapping is set in this plan and can be changed by the owner.

### Run on a real transit app at 6559755 (2026-12-07)

The first run on a real app, a transit app whose first screen is a map
with a panel over its lower part that slides up and down. The main
container Android reported was a ScrollView holding both the map and
the panel. What the recording showed (observation from Android's
events, trees and pictures unless marked):

- **The panel moved, not the content.** Mapping's first step, a scroll
  action backward, closed the panel to a strip at the bottom; the
  second, forward, opened it to full screen. In the tree, every item
  the step moved shifted by one amount, and the map's bounds grew and
  shrank only at the edge of the container, exactly as items scrolled
  part way off the edge would; all three trees fit one scroll offset.
  Android gives each node's bounds clipped to what is in view, so the
  tree cannot tell a view that grows from one scrolled into view.
  Android sent no scroll event during either step, only content-change
  events; in the earlier fixture run its list sent 97. Android's view
  system sends this event itself when a view scrolls, from
  `View.onScrollChanged` (Android's `AccessibilityEvent` reference). In
  the pictures, about 14% of the detailed points in view before and
  after the first step, outside the parts that stayed put, were not
  where the tree's shift put them, as the map was drawn again rather
  than moved; on the fixture's real list scrolls 16% to 27% were not
  either, as pictures and trees are not taken at quite the same time,
  so the picture cannot tell the two apart (measured from frames 25
  and 56 of this run, and frames 602, 670 and 763 of the fixture run).
- **The container was lost.** After the second step Android listed the
  container's parent's children in the other order, so its child
  position led to a different node, and mapping stopped with the
  container not found and the step reported as moving nothing.
- **The first-seen screen was not restored.** Testing started with the
  panel closed, though it was first seen half open, and the first step
  was reported as moving the content but bringing nothing new, as in a
  list that comes round.

One fix was built as a general rule (2026-12-07):

- **A container listed in another place is found again.** When the
  node at the container's child position is not the container, the
  container is the one node in the window with its class and view id,
  with the same bounds where exact bounds are asked for; with no view
  id, the one node with its class at the same depth and the same
  bounds. It is then named by its new path, so the phone app is sent
  the path it has now. When more than one node matches, or none, the
  container is lost as before (`AndroidScrollContainers.cs`).
- **Limits.** A container with no view id that moved or changed size
  in the same step as it was listed in another place is still lost.
  Not yet tested on a phone.
- **Tests.** A unit test lists a container after a sibling it was
  before and checks it is found by its view id and named by its new
  path, that a view id used twice names neither, and that one with no
  view id is found only at its depth and bounds. A mapping test has
  Android list the list after the heading once it has moved, and checks
  the list is mapped to its end and back to its start. Both fail with
  the rule turned off, the mapping one ending with the container lost
  as in the run (observation from mutation runs).

A second fix was built as a general rule (2026-12-07):

- **A step that moves items without a scroll event is a change of
  layout.** Android's view system sends a scroll event whenever a view
  scrolls, so when a mapping step moved the container's items in the
  tree, Android's events kept arriving during it with none missed, and
  none of them was a scroll event that could be the container's (from
  a view of its class whose bounds meet its bounds before or after the
  step, or with no source), the step is taken as a change of layout,
  such as a panel that slides or changes size, not a scroll. The step
  is marked so in the report, with how many events came, and mapping
  stops with the end "layout changed". The map is then not a mapped
  list: testing does not treat input that moves it as scrolling a
  mapped list (`AndroidScreenMapping.cs`).
- **The screen is brought back to how it was first seen.** The test is
  the same one mapping uses for its start: the items first seen back
  where they were, by the tree and the picture. Where items first seen
  are in view, measured slow drags move them by the distance the tree
  shows, as on the way back to a start, since steps may not stop where
  the screen was first seen (in the run, a step forward from closed
  opened the panel fully). Otherwise, or when the drags do not reach
  it, steps are sent the other way from the one that changed the
  layout, then the same way, each followed by the drags again. Each way
  ends when a step moves nothing, leaves none of the items first seen
  in view, or brings back a layout already seen during the return,
  judged by the container's bounds and the place and words of what is
  in it; that is a no-progress guard, not a count. Steps sent while
  returning are not judged for a change of layout. The report says how
  many inputs were sent and whether testing starts from the screen as
  first seen, or why not and that it starts where they ended.
- **Limits.** Not judged when no event had come before the step and
  events were missed before the first one observed, since events
  missed during it could then not be told from their indices (before
  slice 17, never judged with no event before it); when no events came
  during it, as when the event feed is not
  running; when events were missed; or when the tree shows no items
  moving, as in a canvas. Mapping then goes on as before. A container drawn by a framework that sends no scroll event
  when it scrolls would be taken as a change of layout: mapping would
  stop and the screen be brought back, so testing covers its first
  screen only. A scroll event that reached the recorder only after the
  tree was read would be missed in the same way. The return cannot
  reach a place that neither drags nor steps can, as with drags not
  sent while TalkBack's touch exploration is on and steps that skip
  past it; the report says so. Since slice 18 the same return is also
  used after testing, when the app is left on such a screen with the
  container's content elsewhere. Not yet tested on a phone.
- **Tests.** A panel over a map that steps slide between closed, half
  open and fully open, with content-change events but no scroll event,
  first seen half open: it is taken as a change of layout at the first
  step and dragged back to half open where steps skip past it, stepped
  back where drags are not sent, and reported as not brought back, with
  the guard that ended the return, where neither can reach it. The same
  panel with scroll events, with no events at all, and with events
  missed during the step is not taken as a change of layout; with no
  event before mapping, its first step is not judged and its second
  is. Each part
  of the rule fails a test when turned off (observation from mutation
  runs).

