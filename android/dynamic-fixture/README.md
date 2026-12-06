# Android dynamic fixture

A small installable **Dynamic Fixture** app for the quiet watch of stage 1, its slide show extension, and the slide child screens of stage 2 in [Live Android investigation: complete screens and screen understanding](../../docs/architecture/android-screen-understanding-plan.md). Its one screen changes without input in known ways: a status line that is announced, one that is not, two carousels that move on by themselves, and a dialog that appears by itself after a delay. Its buttons give responses that do come from input, so the report can tell the two apart. It contains synthetic data only and is separate from the other fixture apps, so their committed test inputs and expected results are unchanged.

## Build

From a Windows checkout, build it with the existing pinned Android toolchain:

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
& "$env:USERPROFILE\windows-a11y-recorder\scripts\Build-CompanionApp.ps1" -App dynamic-fixture
```

The output is `artifacts\dynamic-fixture-app\output\a11yrecorder-dynamic-fixture.apk` in the checkout, signed with its own key in `%LOCALAPPDATA%\Windows A11y Recorder Build\dynamic-fixture-signing`. The app requests no permissions and makes no network requests.

## Screen

One native Views screen, portrait only, with no scrolling. The timers run only while the screen is in front, and each period is shorter than the 5 second quiet watch, so every status line and both carousels change at least once during it. From top to bottom:

| Item | What it is | How it changes |
| --- | --- | --- |
| **Dynamic fixture** | Heading | Never. |
| **Download progress: N%** | Text in a polite live region | Goes up by 10% every 4 seconds, from 0% to 100% and round again. Android sends each change to TalkBack as a live region change, so TalkBack announces it. |
| **New messages: N** | Text with no live region | Goes up by one every 3 seconds. Nothing announces it. |
| **Show notice** | Button | Each tap shows the toast "Notice shown". The toast is its only response. |
| **Slide N of 4** | A coloured card with white text, not a control | Moves to the next of Morning offers, Weekend events, New arrivals and Members save 20%, changing colour, every 4 seconds. Each change fades the card out and in again over about 0.8 seconds, so the recorder's settle time is tested against a transition rather than an instant change; with the phone's animations turned off the change is instant. The fourth slide is only a picture: its words are drawn on the card and its text view is empty. The interval is Android's recommended accessibility timeout for a 4 second base, so it is longer if the phone's "Time to take action" setting is longer. The card does not stop while TalkBack's focus is on it. Slide 2 holds a real **See events** button, shown only on that slide, whose tap shows the toast "Events shown". Slide 4 also has a **Join now** button that is only drawn: it has no node, and a direct tap on its drawn area shows the toast "Joined". |
| **Previous slide**, **Pause slides**, **Next slide** | Three buttons in a row | Previous slide and Next slide step the carousel at once, without the fade; a moving carousel then waits its full interval again. Pause slides stops the carousel and becomes **Play slides**; a second tap starts it again. |
| **Offer N of 3** | A pager of three coloured pages, not a control | Free delivery, Gift cards and Student discount, each with its own button: **See delivery**, **See gift cards** and **See discount**, whose taps show the toasts "Free delivery shown", "Gift cards shown" and "Student discount shown". One page is shown; the other two are moved off to either side of the pager, clipped from the picture but kept in the tree with their buttons, as a pager keeps its neighbouring pages. It slides to its next page over half a second at the same interval as the carousel, and it cannot be paused. |
| **Previous offer**, **Next offer** | Two buttons in a row | Slide the pager to its previous or next page; it then waits its full interval again. |
| **Session ending** | Dialog with a **Continue** button | Appears by itself once per opening of the screen, 25 seconds after the screen first came to the front, counting only time in front. Continue, Back or a tap outside it closes it, and it does not come back until the app is opened again. |

## Expected results

### With the quiet watch (stage 1, built)

These are what stage 1 of the plan should produce. They are read from the plan, the fixture's code and the stage 1 unit tests, not from a phone run with the stage 1 build, which the owner chooses.

| Item | Quiet watch, 5 seconds | During testing |
| --- | --- | --- |
| Download progress | Changed by itself once or twice. Declared a live region; TalkBack spoke the new text (observation from its log). | Each later change is reported as changing by itself and is never credited to an input. |
| New messages | Changed by itself once or twice. No live region, and TalkBack did not speak it. Listed for review as a change without input that was not announced. | As for Download progress. |
| Slide card | Changed by itself once or twice, about every 4 seconds, with its moving region. A pause control is proposed by the model and matched to Pause slides, marked as inference. | Its changes are not credited to taps. If the model proposes the card as a control, a tap on it gives no response of its own, so it may appear in the **Looks like a control, but isn't** group. |
| Show notice | Did not change. | Its tap is credited: an Android click on the button, and the toast arriving after it. |
| Pause slides | Did not change. | Its tap is credited: an Android click, the button's new text, and the carousel no longer changing. |
| Session ending | Not yet shown, because 25 seconds have not passed. | Appears without input about 25 seconds after arrival, during testing. It becomes its own node, "appeared without input", with its time since arrival and since the last input. The pass in progress ends and says it was interrupted. The dialog is investigated where it is; its Continue is the way back to the screen. The screen is then investigated again from the start, once, with the model's first proposals; the dialog does not come back, because it appears once per opening. |

### Slide show, stage 1 extension

With the slide show extension in [the plan](../../docs/architecture/android-screen-understanding-plan.md), the slide card is expected to be reported as follows. This is **inference** from the code and the unit tests until a phone run shows it.

- **Recognised as a slide show of 4 slides**, the cycle closing when slide 1 is shown again, with the order and a slide change about every 4 seconds. Each slide is pictured in the report.
- **Settle time.** The longest transition is about 0.8 seconds, so the settle time used is between 1 and about 1.6 seconds, twice the longest gap between changes during a fade.
- **Slide 4 has no words in the tree.** Its text view is empty, and Android may send no text change for it, in which case the tree still holds slide 3's words when slide 4 is taken. Slide 4 is then listed for review either as having no text in the Android tree or as looking different from slide 3 with the same text.
- **TalkBack's focus.** If the swipe or Explore by Touch pass puts TalkBack's focus on the card for longer than a slide, it is expected to move on while focused and be listed for review.
- **Pause check.** After the direct tap on Pause slides, the card is expected not to change for 9 seconds, twice its period plus 1, so it is reported as stopped by that control. The recorder then taps Play slides to start it again, and the card is expected to move again within about 4 seconds.
- **WCAG 2.2.2 Pause, Stop, Hide** is not expected to be listed, because the Pause slides tap stopped it.
- **End wait.** After the taps, the recorder follows the card for up to 30 seconds to see the cycle close; it does not stop by itself, so the wait ends when the cycle is seen or at its limit.

With the Previous slide, Next slide and pager added for stage 2, the recorder as built at 97c0022 is also expected to show the following. This is **inference** from the code, not from a phone run:

- **The pager is a second slide show** of 3 pages, with its own slides and period. The Pause slides tap does not stop it, so its pause check says so, and it is listed for review against WCAG 2.2.2, which is correct for a pager with no pause control.
- **The slide count can be too low.** The recorder takes a slide shown again as the end of the cycle (`AndroidSlideShow.Describe`). A tap on Previous slide or Previous offer that goes back to a slide already seen, before the cycle has gone round, closes the cycle early, so the number of slides is reported as fewer than there are. Stepping slides by input is the work of stage 2.
- **Slide controls are tested only as the first picture shows them.** See events, Join now and the pager buttons are tested only if the model proposes them from the screen's first picture, and a tap on one lands on whatever is shown at the time.
- **The pager's hidden pages** are in the tree. Whether the swipe and Tab passes reach their buttons is not known until a phone run.

### Phone run at 4e1a4eb

The run of the fixture with the recorder at 4e1a4eb showed (**observed**):

- **Screen identity worked.** One screen, found again showing other content in its slide shows. There were no dialogs, because Session ending appears once per opening and the app was not reopened, so the return by Continue was not tested.
- **The carousel was counted as 3 slides**, although its pictures showed 4: Weekend events was missed in the first round. **The pager was counted as 5**: one was a page with TalkBack's green outline, one a page with a darker See delivery.
- **The pause check said the tap did not stop it**, with a change 0.8 seconds later, although the label became Play slides. WCAG 2.2.2 was wrongly listed and no restarting tap was sent.
- **Not reached:** the swipe pass ended at swipe 10 with no new verified stop, before Show notice; Tab ended after Next slide, before See discount and the offer buttons (**inference**: the pager's hidden pages took the stops). The slide card's Explore by Touch and direct tap were skipped because its starting match could not be uniquely found again.

The slide comparison now leaves out points on or near the buttons beside a slide show, takes a small change in a settled slide as an outline or ripple, counts a slide first seen after the cycle closed, and checks the pause only against a transition started after the tap. With these changes the carousel is expected to be counted as 4 slides, the pager as 3, and Pause slides reported as stopping the carousel and its second tap as starting it again. This is **inference** from a unit test reproduction of the run's layout until a phone run shows it. To see the Session ending dialog again, close the fixture from Recents and open it again before the run. The items not reached above are not yet changed.

### Phone run at aca4aa9

The run of the fixture with the recorder at aca4aa9 showed (**observed**):

- **Slide count and pause check worked.** The carousel was counted as 4 slides, Pause slides stopped it, and its second tap started it again 1.3 seconds later. The pager was counted as 3 pages, not stopped, and listed against WCAG 2.2.2. Session ending appeared after about 14 seconds, and Continue led back to the fixture's screen.
- **Slide text was wrong.** Every carousel slide was reported with the same text, because Android sent no change event for the words and the words at the end of the watch were used.
- **A strip at the pager's edge**, 2 px wide in the rig and about 54 px on the phone, was followed as a slide show of one slide and reported as stopped by Pause slides.
- **The dialog's top edge** showed the carousel below and was reported as a moving region of the dialog.
- **Slides 5 and 6** of the dialog were taken after Continue had left it.
- **Swipe reached 2 of 7 and Tab 4 of 7** (**inference**: the stops fell on the pager's pages that are not shown on screen).

Each fault is fixed and reproduced in the unit tests with this run's layout scaled to the test picture (`AndroidInteractionExplorationTests.FixtureRun.cs`). Each reproduction fails at aca4aa9 and passes with the fixes (**Checked**). That the phone shows the same is **inference** until the next phone run.

### Phone run at 48e0382

The recorder asked the tester to return the app to "Session ending" (Dialog 1) while the app was on the fixture's screen, Screen 2 (**observed** in a screenshot of the request). Node 1 is always the window the exploration started on, so Explore app started with the dialog in front and took it as home (**Checked** against the exploration code). Continue closed the dialog, which appears once per opening, so it could not be brought back. Since fixed: when exploration starts on a dialog, the screen it closes onto is taken as home, and the tester is only ever asked for a screen of the app (**Checked** by unit tests that fail without the fix). To test the fixture's screen as home, start Explore app before the dialog appears, which is after the fixture's screen has been in front for 25 seconds, or after closing the dialog. To test the starting-dialog case, start Explore app while the dialog is shown.

### Phone run at 3a8445f

The run started on the fixture's screen, Screen 1 (**observed** in its report). Each carousel slide now had its own words, matching its picture, and no strip at the pager's edge was reported, so fixes 1 and 2 of the aca4aa9 run held on the phone (**observed**). Session ending appeared 7.4 s after the recorder arrived, during the switch to TalkBack on, and became Dialog 2.

- **Back closed the app.** Continue closed the dialog onto the fixture's screen, which was not matched to Screen 1 and became Screen 3. Back was sent there, as on a screen a tap had opened, and the launcher came to the front (**observed**). Since fixed: once the window of a dialog that appeared without input is gone, Back is not sent, and the report says how the screen it closed onto differed from the screen below (**Checked** by a unit test that fails without the fix).
- **The launcher reopen did not happen**, and the tester was asked to bring the app back. The exploration's own phone controls had not verified the active Android user (**inference** from the code). Since fixed, and the report now gives the reason when a reopen fails (**Checked** by unit tests).
- **Still open, needing this run's trees:** why Screen 3 did not match Screen 1 with the carousel and pager left out; why the dialog's top edge was still reported as a slide show of 4 slides (region 27,985 to 1026,1051, its crops showing the carousel); and why the swipe pass reached only 2 of 8. Tab reached 7 of 8, and its 2 stops on hidden pager pages were listed under "Reached but not shown on screen" (**observed**).
- **Causes, from this run's recording,** each fixed as a general rule:
  - **The dialog's edge.** While Session ending showed, Android listed only the system bars and the dialog, not the fixture's window, and the dialog's window was 39 px larger than its content all round, with the carousel changing in that edge (**observed**). Taking an edge as the screen below needed a listed window behind it. Now a window that, with the windows above it, does not cover the display shows what is beneath it wherever it has no node.
  - **Screen 3.** Its trees differed from Screen 1's only inside the carousel and pager (**observed**). The first watch reported the pager's page text and the picture below it as separate items, and neither area held the pager, so its off-screen pages stayed in the shape (**inference** from the code). Now moving items whose changed tiles touch and that change at the same moments are one area for matching.
  - **Swipe 2 of 8.** A left swipe reached See delivery, but the pager moved it between the focus event and the tree read, 401 then 334 px from the left (**observed**), so the stop was not verified. Now the focused node is the stop wherever it moved when it is the only node with the event's window, class, resource name and text, and the evidence says so.

  The modal window and moving-focus cases fail at 2935ac9 and pass with the fixes in the unit tests (**Checked**). That the phone shows the same is **inference** until the next run.

### Phone run at ff7d842

The run started on the fixture's screen, Screen 1, and no dialog appeared, so the modal edge rule was not exercised (**observed** in its report). The build being ff7d842 is **inference**: the swipe pass went past See delivery, which the earlier build did not. Swipe reached 5 of 8, Explore by Touch 6, Tab 7 and touch 7. See events is a real button on slide 2 only, so Tab and Explore missing it is expected.

- **Causes, from this run's recording,** each fixed as a general rule:
  - **See delivery credited to See discount.** The picture showed the pager's See delivery page from about 3.5 s before a tree did (**observed**). The pager slides with a view animation, which sends no accessibility events, and the companion read through Android's node cache, which only events update (**inference**). Now the companion reads past the cache, and a proposal whose words the tree gives only to a node off the screen is ambiguous, with a note that the tree and the picture disagree.
  - **Swipe 5 of 8.** The last left swipe reached the carousel's slide, which changed from slide 1 to slide 2 before the tree read (**observed**), so the stop was not verified and the pass ended before Show notice and See events. Now a focused node at the same place, with the same class and resource name, is the stop, and the evidence says its words changed.

  Both recorder cases fail at ff7d842 and pass with the fixes in the unit tests (**Checked**). The companion change needs the updated companion on the phone; that it reads fresh nodes is **inference** until the next run.

### Phone run at c5381e0

The companion's version code matched the c5381e0 build, and the trees followed the pager and the carousel as the picture did (**observed** in the recording). The run started on carousel slide 3, New arrivals. Swipe reached 7 of 8, Explore by Touch 6, Tab 7 and touch 6. The recorder's slide 2 is the fixture's picture-only slide, Members save 20%, so its having no words in the tree is a real finding. Tab reaching See delivery and See gift cards on pager pages that were not shown is also a real finding.

- **Causes, from this run's recording,** each fixed as a general rule:
  - **Pager with 4 slides.** Its fourth slide was page 3 with TalkBack's outline round Offer 3 of 3. The outline's top and bottom lines lay on two rows of the points the tracker samples, so 40 of the pager's 80 tiles differed (**observed**). A tile now counts as repainted only when its changed points span more than one row and more than one column.
  - **See events and See discount skipped by Explore by Touch and the tap.** Each was on a slide or page that was not shown when the pass came to it, and was shown again seconds later (**observed** from the frames). Both passes now wait, with no input, for the slide to be shown again, then test the target.

  Both cases fail at c5381e0 and pass with the fixes in the unit tests (**Checked**). The swipe and Tab passes still missed See events because slide 2 was not shown when they reached the carousel; slide child screens (stage 2, below) address that.

### Second phone run at c5381e0

The companion's version code was still the c5381e0 build's, so the fixes from the first c5381e0 run were not on the phone (**observed** in the recording). The pager happened to be reported with 3 slides. The Session ending dialog interrupted Screen 1 about 15 s in, as designed; the dialog was investigated and then Screen 1 again from the start. Swipe reached 2 of 7, Explore by Touch 6, Tab 6 and touch 6. Real findings: Tab reached See delivery, See gift cards and See discount on pager pages not shown, a swipe reached Offer 3 of 3 off the screen, New messages was not announced, carousel slide 3 has no words in the tree, and the pager moved while focused.

- **Causes, from this run's recording,** each fixed as a general rule:
  - **Swipe 2 of 7.** A left swipe reached Offer 3 of 3, the pager turned its page, and Android then reported the focused text as not visible. The next swipe moved focus nowhere, with no focus event (**observed**), and the pass ended. Now the pass puts TalkBack's focus back on the latest stop still shown, by Explore by Touch, and goes on swiping.
  - **See discount with no match.** Screen 1 was matched again while the pager showed another page (**observed**). Matching by place no longer takes another page's button at the place, and the recorder waits, with no input, for the page with the model's button before starting.
  - **Dialog testing stopped.** The pager showed through the dialog's 39 px transparent right edge, whose picture tiles are centred outside the window (**observed** from the frames), so the change there stopped testing. The strips round a modal window's content are now left out of its picture checks.

  All three fail at c5381e0 and pass with the fixes in the unit tests (**Checked**).

### Phone runs at 04e99dc

The first run stopped right after TalkBack was turned on, because physical phone input was detected (**observed** in the report). It was not reproduced in the rerun, and its cause is not known; it may have been a real touch. In the rerun, Screen 1 and the Session ending dialog were investigated, and Screen 1 again from the start after the dialog, as designed. Swipe reached 6 of 8 and Tab 1 of 8.

- **Causes, from the rerun's recording,** each fixed as a general rule:
  - **Tab 1 of 8.** Tab reached Show notice, then See events on carousel slide 2. The slide moved on, and Android put input focus back on Show notice (**observed**), so the pass ended as if the traversal had come round. Now, when the stop the key before reached is no longer shown, the keys go on.
  - **Pager with 8 slides.** The offer pager has 3 pages. A page sliding in a column of tiles at a time was taken frame by frame into the slide being shown (**inference** from the code and the slide pictures). A frame is now taken in only while it stays close to the slide as first taken.
  - **Join now tapped on another slide.** It has no node, and the wait for a target's slide applied only to targets in the tree. A target only the picture shows now waits for its slide when the picture there no longer looks as the model saw it.
  - **See delivery not reached by swipe.** Its page was not shown when the swipes passed (**inference**; Explore by Touch and the tap reached it after waiting for its page). After the pass, such targets are now swiped to again once shown: focus by touch, one swipe left, then one swipe right back to it.

  All four fail at 04e99dc and pass with the fixes in the unit tests (**Checked**).

### Phone run at 3fc99ab

Screen 1 was investigated, then the Session ending dialog, then Screen 1 again from the start after the dialog, as designed. The pager was counted with its 3 pages. Swipe reached 6 of 7, Explore by Touch 6 of 7, the direct tap 6 of 7 and Tab 1 of 7 (**observed** in the report).

- **Causes, from the run's recording,** each fixed as a general rule:
  - **Tab 1 of 7.** Tab 2 moved input focus to See events (**observed**, focus event), but its slide moved on and the button was gone from the tree read after it (**inference** from the event and the result), so the stop before stayed the latest and Tab 3, back on Show notice, ended the pass. Such a node is now taken as the latest stop, not counted as verified.
  - **See discount not tested.** The start tree caught its page still sliding in (bounds **observed** in the report, sliding **inference** from the model's box), and the target's identity included its exact place, so it never matched its settled self (**inference** from the code). On moving content, the only node with its identity apart from position is now taken as it.

  Both fail at 3fc99ab and pass with the fixes in the unit tests (**Checked**).

### Phone run at 49d9bf5

Testing of Screen 1 stopped after the first input, Explore by Touch on Show notice, with about 7% of the app picture changed outside the areas left out, within (47, 1230) to (1033, 2282) (**observed** in the report). The Session ending dialog came about 5 s later (**observed** in the recording), so it was not the cause.

- **Cause, fixed as a general rule:** the pager's page text changed during the quiet watch and took the picture tiles it overlaps, but only its 59 px box was left out of the picture check; the page colour round it, from y 1202, changed when the page turned (**observed** in the screenshots; the cause is **inference** from the code). Each watched item is now left out with the tiles it changed in. This fails at 49d9bf5 and passes with the fix in the unit tests (**Checked**).
- **Also seen, not changed:** TalkBack drew its speech as a caption over the bottom of the app and the navigation bar, "TalkBack on" and then the focused button's words (**observed** in the screenshots). Android listed no window for it (**observed**). It added to the changed share here (**inference**).

### Phone run at ccdc63b

The Session ending dialog came about 7 s after exploration started on Screen 1, while the model was still looking at Screen 1 and before any input (**observed** in the recording). The recorder investigated the dialog and tapped CONTINUE, which closed it, and the app's window came back (**observed**). The recorder then asked the tester to return the app to Screen 1, naming the screen it was on as one not found before (**observed** on screen).

- **Cause, fixed as a general rule:** the dialog closed onto Screen 1's own Android window showing another slide of the carousel, and the screen was matched by its tree's shape only, so it was taken for a new screen (**inference** from the code and the recording). A dialog that closes onto the window the screen below it was last read from is now that screen. e37fbe7 first tried keeping the quiet watch's moving areas instead; a matrix test showed that changed nothing, and it was removed (**Checked**).
- **Not a cause:** moving the phone by hand at the start changes neither the picture nor the tree unless the screen rotates (**inference**).

### Phone run at e37fbe7

The Session ending dialog came about 19 s after exploration started, during Explore by Touch on Screen 1 (**observed** in the recording's markers). The tree read just then listed the app's window as inactive with no nodes and did not list the dialog's window yet (**observed** in the recorded tree). Testing stopped with "No active app window with a live Android tree was available" and the tester was asked to return the app to Screen 1 (**observed**).

- **Cause, fixed as a general rule:** the check for no active app window ran before the check for a new window, and stopped first. Any scope check that stops for a cause inside the app with no input in flight now looks for a window of the app that came by itself, by Android's window events and the tree, and reads the tree again for about 2 s when there is none yet (**Checked** in the matrix test).
- **Older than the last four changes:** the same matrix test fails in the same cases at 3fc99ab, where the phone run passed (**Checked**). That run passed because of when the dialog came (**inference**).

### Phone run at d8beb2a

Exploration walked the whole fixture, and the Session ending dialog was handled without a request to the tester (**observed** in the report). On the second investigation of Screen 1, Explore by Touch left TalkBack's focus on Next offer, and 17 swipes followed (**observed** in the recording's markers). The right swipes went from Next offer to the app bar's title, which TalkBack reads last, and then reached the end. Three left runs each went Next offer, Previous offer, a page's button and the page's text, and then moved nowhere, because the pager had turned and taken the focused text off the screen (**observed**). Each time the focus was put back by touch on the app bar's title. The heading, Download progress, New messages, Show notice, the carousel and Previous slide, Pause slides and Next slide were never reached by swipe (**observed**), though the report listed them as not reached.

- **Cause, fixed as general rules:** the watched pager area ended at y 1502 and the page buttons began at y 1497, so a 5 px overlap kept them from being used to put the focus back, and the title, where the left run began, was used both times (**observed** and **inference** from the code). An item now counts as moving only when at least half of it is in a watched area. Putting the focus back now ends the run when it would only start it again from its first stop or an earlier touch's stop, and the pass then swipes toward the moving content from the other end of the screen until it meets a stop already reached. A target the swipes still could not get to is reported as not tested by swipe, with the reason, not as not reached (**Checked** in unit tests).
- **Expected next run (inference):** the left swipes put the focus back once on Previous offer, then end; the sweep starts on the Dynamic fixture heading and swipes right through the status lines, Show notice and the carousel until it reaches the pager's text.

### Phone run at 0d34ea0

Exploration walked the whole fixture, and the Session ending dialog was handled without a request to the tester (**observed** in the report). On Screen 1, 6 of the 7 targets were reached by swipe, Explore by Touch, Tab and touch. Recovery put the focus back on Previous offer, not the title (**observed** in the recording).

- **Sweep went round the screen.** A page turned under the focus and TalkBack logged "Reach edge"; after the touch on the heading, the next left swipe went to the app bar's title, which TalkBack reads last, and the sweep went on left round the whole screen, through the pager, to the heading (**observed** in TalkBack's log and the events). TalkBack goes on to the other end of its order when swiped past an end it has just reported (**inference** from the log). Fixed as a general rule: the leg away from the moving content ends at a stop already reached, and the sweep starts again from the item touched. The touched item now counts as reached when a swipe went to it, so the 3 extra swipes back to the heading are not sent (**Checked** in unit tests).
- **See discount had no tree match.** The recorder waited for its page and matched a tree read with the button still sliding in, at x 475, 80 px from where it stopped 0.1 s later (**observed** in the recording's trees). The wait now ends only when the button is at the same place in two reads in a row (**Checked** in unit tests).
- **Expected next run (inference):** See discount is matched and tested by every method; the sweep turns back after its first left swipe and takes about 10 swipes, not 22.

### Phone run at aa515b3

Exploration walked the whole fixture, and both changes from aa515b3 held: the sweep turned back after reaching a stop already reached, and See discount was matched (**observed** in the report). On Screen 1, 6 of the 7 targets were reached by swipe and Tab, and all 7 by Explore by Touch and touch. See discount was the only target that failed, by swipe and Tab, and both failures were the recorder's (**observed** in the recording).

- **Swipe.** The check after the pass put the focus on See discount by touch at 124.06 s, and a left swipe at 125.49 s moved it to the page's text (**observed** in the focus event and the tree read at 125.55 s). The page turned at about 125.95 s, and the tree read after the fixed 1.1 s settle had the text hidden, so the report said the focus moved to no other item (**observed**). Fixed as general rules: each input of the check is read when its focus event arrives; the check starts when the page is still, waits for it to come round when too little time is left, and is tried once more; a page that moves on again gives not tested by swipe, with the reason (**Checked** in unit tests).
- **Tab.** Tab 9 reached See discount while its page was not shown (**observed** in the event and tree). It was listed among the items reached but not shown, but its row said not reached. Fixed as a general rule: a target reached only while Android reports it as not visible gets "Reached only while not shown", with the key, event and tree, and still counts as a failure (**Checked** in unit tests).
- **Real findings, unchanged:** New messages changes without being announced; carousel slide 2 has no text in the tree; both slide shows moved while TalkBack's focus was on them; Pause slides does not stop the pager; Tab and swipe reach the hidden pages' buttons (**observed**).
- **Expected next run (inference):** See discount is reported as reached by swipe, or as not tested by swipe because its page moved on, and as reached only while not shown by Tab unless Tab also reaches it while shown.

### Phone run at e51b415

Exploration walked the whole fixture, and the Session ending dialog, which came about 16 s in during Explore by Touch, was handled without a request to the tester (**observed** in the report). On Screen 1 all 7 targets were reached by swipe, Explore by Touch and Tab, and every tap gave an Android click on the matched control (**observed**).

- **Swipe fix confirmed.** The check by swipe after the pass waited 4.8 s for See discount's page, put the focus on it by touch, swiped left to the page's text (event 395) and right back to See discount (event 397, tree 224), so it was reached by swipe (**observed**).
- **Tab fix not exercised.** Tab 8 reached See discount while its page was shown, so no target was reached only while not shown (**observed**).
- **Sweep.** It started on the heading, swiped left until TalkBack went on to the app bar's title, a stop already reached, and swiped right from the heading to the pager: 12 swipes (**observed**).
- **Real findings, unchanged:** New messages changes without being announced; carousel slide 2 has no text in the tree; the pager moved on while TalkBack's focus was on it and Pause slides does not stop it; swipe and Tab reached the hidden pages' buttons (**observed**). TalkBack's focus stayed on the carousel for at most 1.4 s, so whether it stops under the focus was not known in this run (**observed**).
- **Wording, since changed:** the check's swipe line read as if the pass reached See discount; the dialog's summary read "All 1 vision target were reached"; and hidden buttons' bounds, such as 1403,1370 to 1041,1487, were given without saying they mark no place on the screen.

### Slide child screens, stage 2 (built, phone run below)

Change 5 is built (`AndroidSlideChildren.cs`). After the fixture's screen is investigated, every slide the recorder kept of each carousel is expected to be a child screen of it, named "Screen 1, slide show S, slide K", with K in the order the recorder first saw the slides, not the fixture's own order. This is **inference** from the code and the unit tests until a phone run shows it:

- **Carousel, case 1.** The pause check finds that Pause slides stops it, so the recorder taps Pause slides, checks the card stays still, and shows each of the 4 slides with Previous slide or Next slide, whose direct taps on the screen were each followed within 1 s by a slide change. Each slide is told by its picture. Only the model's targets inside the card are investigated on a slide. Slides 1 and 3 are expected to have none, unless the model proposes the card itself. See events, on Weekend events, is tested by every method there. Join now, on Members save 20%, is expected to be reported as having no node, with the direct tap's toast. At the end the recorder taps Play slides and checks the card moves again.
- **Pager, case 2.** It has no pause control, so each page is shown with Previous offer or Next offer and investigated while the pager is free to move on; the waits for a target's slide used on every screen apply. Each page's own button is tested there.
- **Hidden pages.** The buttons of the pages not shown are not reported apart on each page; the screen's own Tab and swipe results for them, such as reached only while not shown, still stand.
- **Hierarchy.** The navigation section lists the 4 slides and 3 pages under Screen 1. The screen's line names the controls taken to step each show, with the screen's TalkBack swipe and Tab results for each, the pause and restart taps, and any slide not shown with the reason. Slides are not counted as screens.
- **Not built.** Swiping across a slide to step it is not tried, because the recorder has no swipe input. If the Session ending dialog interrupts a slide, the slides after it are listed as not investigated, with the reason, and are not tried again.

The run is expected to finish on the screen with every control tested. The only items for review are the unannounced New messages line, any proposed look-alike card, and the Session ending dialog as a change without input.

### Phone run with change 5, before its fixes

The build was change 5 at 886dcc4, without the six fixes in 5e194e0 (**inference**: the report gives no build). All 7 slides, 4 of the carousel and 3 of the pager, were child screens of Screen 1 (**observed** in the report). See events was not tested by every method: swipe was unavailable and Tab did not reach it (**observed**), as fixes 4 and 5 address. Two faults were new:

- **Show notice and Join now taken as leaving the screen.** Show notice's only response is its toast, yet its tap was reported as opening another screen, the return was not confirmed and testing of Screen 1 stopped there, before Pause slides was tapped (**observed**). Join now's toast on its slide was reported the same way. The offer pager turned during each tap (**observed** in the trees). Its two hidden pages are kept in the tree, not visible, with bounds of no width at the pager's left and right edges, and which page sits at which edge depends on the page shown (**observed**). The quiet watch had found the page text and the picture round its button as two moving areas, and neither held the hidden pages, so the shape outside the moving areas changed as the pager turned: 213 of the window's 943 trees matched the starting shape (**Checked** by replaying the recording's trees). Fixed as a general rule: a container that holds a node inside a moving area and a node Android reports as not visible, with nothing visible outside the areas, is left out whole when shapes are compared. With it all 943 trees match (**Checked** the same way), and unit tests of a pager built that way fail without the fix and pass with it (**Checked**).
- **The carousel "stopped changing" when it had not.** After the unconfirmed return, watching stayed paused to the end, and the report said the carousel stopped changing after the Show notice tap, while Android's change events show it going on every 4 s (**observed**). Fixed as a general rule: time away from the screen under test is not counted as quiet, and when watching did not start again, the report says the changes were not watched after that tap (**Checked** in unit tests).

Expected next run, with the six fixes and these two (**inference**): Show notice's tap is App message only and testing of Screen 1 goes on to Pause slides, so the carousel's pause check runs and its slides are shown with it paused; the slides inherit the screen's quiet watch and WCAG 2.2.2 is reported once, for the pager.

### Phone run at e4f3e9e

Run 115204 on 2026-12-05 had the six fixes and the two above. Six faults showed, each fixed since as a general rule:

- **The carousel's pause check failed though the show held.** Android reported the Pause slides click with the control's new words, Play slides, and bounds that hold the model's box but do not equal it, so the click was taken as another control's (**observed** in the recording). Now the click's source counts when its bounds, clipped to the window, hold the control with a matching class, or its words match; a click tied to another view still counts as a pause when the picture shows the show held; and the control is found again by the innermost node of its class and view id that holds its box (**Checked** in unit tests that fail without the fix; that the phone's restart needed the last part is **inference** from the code and the observed boxes).
- **See discount was taken as a step control.** The carousel moved soon after its tap, when its own timing was due to move it (**observed**). A change now counts as a tap's only when it came soon after the tap and sooner after the show's last move than its own rhythm allows, learned from gaps with no input near them (**Checked** by replaying the run: rhythm 4.01 s; Next slide and Previous slide credited, See discount not; Previous offer and Next offer credited on the pager).
- **Two page turns close together were one.** The tracker took a second turn that started soon after the first as the same motion, so a tap's step was missed (motion **observed**; the cause is **inference**). Each start of motion after 0.3 s still is now recorded (**Checked** in unit tests).
- **A slide's discovery used the page before.** A pager turn sends one content change as it starts and none when it ends, so the companion's tree kept the page before: the model's screenshot of pager slide 2 was matched to slide 1's tree (**observed**: the turn ended at 308.948 s, the last tree was read at 308.437 s and the model's frame was shown at 309.254 s).
- **Touches on a slide hit the old page's buttons.** On pager slides 2 and 3, Explore by Touch and a tap reached See discount and See delivery, from the trees read just before each turn (**observed**). For this and the fault above, the recorder now asks the companion to read every window again before a slide is investigated and before input inside an area that moves by itself, and uses the read only when it started after the picture and the area stayed still until a later picture (**Checked** in a unit test whose pager sends no tree at a turn's end, which fails without the fix).
- **The restart line credited a tap.** After Pause slides was tapped again, the report said the carousel moved again when Next slide stepped it (**observed**). It now uses the show's first own move (**Checked** by replaying the run: it moved again 5.2 s after the restart).

On pager slide 3 there was no single starting TalkBack focus; that is **not diagnosed**.

Expected next run (**inference**): the carousel's pause check passes and its slides are shown held; Next slide and Previous slide step it and See discount does not; each pager slide is discovered and touched from its own page's tree; and the restart line names the show's own move.

### Phone run at de510ad

Run 130522 on 2026-12-05 met the expected results above. Four faults showed, each fixed since as a general rule:

- **No starting focus for the swipe pass.** The model took about 7 s to look at a pager slide, so the pager had moved off the slide's only target when the swipe pass began, and the pass was given up with no reason (**observed** in the trees; the code path is **checked**). The run at e4f3e9e showed the same outcome on pager slide 3, not diagnosed then; that it had the same cause is **inference**. The recorder now waits with no input for the target's slide or page, touches the target and swipes from there, and says why when it is not shown again (**Checked** in a unit test that fails without the fix).
- **Slide targets not waited for.** On two pager slides the Explore pass did not wait for the target's page (**observed**). The slide's watch, taken from Screen 1's, counted the pager as still since Screen 1's last look, so it was taken as stopped (**inference** from the code and the timings). Each item's quiet now counts from the slide's start, except for a show the recorder's tap holds still (**Checked** in a unit test that fails without the fix).
- **A touched slide button read off the point.** Explore by Touch put the focus on See discount, and the trees showed it focused at the point, but the pager slid within a second and the read after the usual settle time found it off the point (**observed**). Inside an area that moves by itself, the result is now read as soon as a tree shows it (**Checked** in a unit test that fails without the fix).
- **The Tab check ended on the wrong stop.** The pass found its order while the carousel showed no button; during the check the first key reached See events, then focus went back to Show notice as the slide moved on (**observed**; that no key moved it is **inference**), and the fixed key count ended on Pause slides. The check now sends one key at a time and reads focus after each (**Checked** in a unit test that fails without the fix).

Expected next run (**inference**): the swipe pass starts on every slide that has a target, after a wait when needed; the Explore pass waits for each pager slide's page and reaches its button; and the Tab check reaches the pager's buttons once shown.

### Phone run at ccdc14e

Run 111122 on 2026-12-06. Show notice was no longer taken to step the offer pager (**observed** in the report). The pager's Pause, Stop, Hide item said "the tap on "PAUSE SLIDES" did not stop it", as in runs 145522 and 211916, although the pager has no pause control (**observed** in the reports). This is how the pause check works, not a fault of the check: after a tap on a control whose label suggests pausing, every moving item on the screen is watched, as a label does not say which content a control pauses, and the same tap stopped the carousel (**Checked** in `PauseCheckAsync`). The wording was the fault. The item now says the tap stopped the other moving content, named as in the report, but not this one, and that no other control was seen to stop it (**Checked** in unit and exploration tests).

Expected next run (**inference**): the pager's item reads "the tap on "PAUSE SLIDES" stopped other moving content on the screen (Text last read as "Slide N of 4: ...") but not this one, and no other control was seen to stop it".

The report also said whether PREVIOUS OFFER and NEXT OFFER step the offer pager "was not confirmed by a tap of the recorder's while its slides were shown" (**observed** in the report). No step tap was sent in the pager's slide run (**observed** in the recording). Each time, the slide wanted was already shown when the recorder looked: for slide 1, Offer 1 was shown at 368.63 s and the tree was asked for at 369.21 s; for slide 2, Offer 2 at 456.66 s and the tree at 458.38 s; for slide 3, Offer 3 at 556.71 s and the tree at 558.11 s (**observed** in the recording). Before each slide the recorder turns TalkBack off and waits for the screen to settle, up to 2.3 s for each of three attempts, and slides are tested in the pager's own order, each slide's testing ending with that slide shown, so the pager's own move brought the next slide round (code **Checked**; that this is why is **inference** from the timing). Now each step control that no tap has yet been seen to step the show with is tapped once its slides are investigated, just after the pager's own move for a show free to move (**Checked** in an exploration test of a show with no pause control that comes round by itself to each slide, which fails without the fix).

Expected next run (**inference**): the offer pager's notes say the recorder tapped PREVIOUS OFFER and NEXT OFFER once its slides were investigated, and its step controls line says a tap on each moved it to another slide. If the pager's 4 s timing makes a tap's result unclear twice, the control is still said not to be confirmed, with a note giving the timing.

### Phone run at 7bc210d

Run 211916 on 2026-12-05. The report said Show notice stepped the offer pager and that the recorder showed its slides with it, then that a tap on Show notice changed nothing in its area (**observed** in the report). Three faults caused this, each fixed since as a general rule:

- **A focus highlight was taken as the pager moving.** On Screen 1, See delivery's keyboard focus highlight, drawn inside the pager's area, appeared at 138.67 s, and the Show notice tap at 139.72 s cleared it (**observed** in the recording). Each repainted 10 of the area's 40 tiles and each was counted as a start of the pager's motion; 1.2 s apart is too soon for its 4 s timing, so the change was credited to the tap (**observed** by replaying the recording's pictures; that this is why the tap was credited is **inference** from the code). The tracker now counts a motion as a start only when the area then shows a different picture from before it, by its own same-slide test (most tiles repainted), so a highlight, a press or its clearing is neither a start nor part of the show's timing (**Checked** in a unit test that fails without the fix).
- **The pager's own move was credited to a tap in the slide run.** After the Show notice tap at 334.728 s, the area was unchanged until 336.59 s, the pager's own move. The recorder had not yet seen when the pager last moved, so the timing guard was skipped and the tap was credited; the pager has no pause control. A later tap at 417.574 s changed nothing, and the control was dropped (**observed** in the recording). A tap now steps a show only when the area starts to change within 1 s of the tap, timed from the tap as on Screen 1, the show's own timing does not explain the change, and the area ends on a different kept slide. When the show's last move has not been seen, the result is unclear and the control is tried again with no credit (**Checked** in exploration tests of a show that cannot be paused and of a tap that only tints the area, which fail without the fix).
- **The report line was not corrected.** The step controls line was built from Screen 1's suggestion and the taps made by then, and was not written again after the drop or after later taps (**observed** in the report and the code). It is now written when the exploration ends, from the run's final state, including taps on later routes back to a slide; a control Screen 1 suggested but the slide run dropped gets one line with both observations (**Checked** in the same tests).

Expected next run (**inference**): Show notice is not taken to step the offer pager, and the report lists as stepping each show only the controls whose taps moved it to another slide. Polling every 250 ms may miss a tap's change first seen just after 1 s; such a control is then dropped, with the note saying so.

The button was first labelled Show message. "Message" is one of the words that mark a consequential action (`SensitiveAction` in `AndroidScreenInvestigation.cs`, **Checked**), so the recorder did not tap it, and it was renamed Show notice on 2026-12-01 so its tap and toast are tested.

First phone run with the stage 1 build, Explore app at 0c11c54 on 2026-12-01 (**observed** in its report): the quiet watch found both status lines and the slide, and testing went on past them. The dialog appeared about 16 seconds after the recorder arrived, during the swipe pass, became its own node and was investigated, and the screen was investigated again from the start. Show message, as the button was then labelled, was not tapped, as above. Four faults showed, each since fixed and checked by unit tests: the slide lost its tree match on the second investigation because its words had changed; TalkBack reading New messages when its focus reached it was counted as speech of the change, so the line was not listed for review; the dialog was not listed as a change without input on the second investigation; and the dialog's run status read as a stop after its Continue tap, its last planned tap.

First Explore app run with the fixture at d1c7fd1 and the recorder at 97c0022 (**observed** on the phone): after the Session ending dialog's Continue tap, the fixture's screen was named Screen 2, not the starting screen, and the recorder asked the tester to return the app to the dialog. The screen had come back on a different slide. The See events button is in the tree only on slide 2, so the tree's shape, which identifies a screen, was different. The cause is **inference** from `AndroidScreenSignature.cs`. Since fixed: a screen keeps the areas its quiet watch found moving, and is found again with the nodes inside them left out, so the fixture's screen is expected to be found again on any slide (**Checked** by unit tests, not yet on a phone).

### With the recorder as built today

At 329cfd4 the recorder has no quiet watch. This is **inference** from the screen investigation code, for comparison only:

- The status lines and the slide card change the picture during input. Depending on how much of the app picture changes outside detected motion, the picture check may stop input on the screen early.
- The Session ending dialog is a change of window. If it arrives during testing, input stops with "The active Android app or window changed."
- A status line change that lands during a tap's wait is not told apart from a response to the tap.

First phone run, Explore app with the 1401696 recorder build: the first point happened. Discovery stopped before any input was sent, with "The app picture changed substantially during discovery. About 15% of sampled app points changed outside detected motion, within (47, 460) to (1033, 1118) in picture pixels." That area runs from the status lines to the bottom of the slide card. Every target was reported Not tested, and the screen was the only node, partly investigated. The Session ending dialog never appeared, because the run ended before 25 seconds. The model proposed Show message, Pause slides and the slide card, as the card row above allows, and did not propose the status lines. The cause is **inference** from `AndroidPreviewMotion.cs` and the recording's timing. A point counts as motion when it changed 3 times within the last 2.2 seconds, or 3 times over at least 1 second for ongoing motion. Discovery took about 2.9 seconds and testing 1.1 seconds, so each item changed only once, and neither rule fired. Each change was taken as a change outside motion.

### APK evidence

The app calls Android's recommended accessibility timeout once, for the carousel. The APK check is expected to list that call site as an APK-wide declaration. That it is found is **inference** until the APK check is run on this build.

## What it tests

- **A change without input is not a response.** Taps are credited only for their own clicks and toasts, never for the status lines, the carousel or the dialog.
- **Announced and unannounced changes are told apart**, with the live region declaration, TalkBack's speech and announcement events kept as separate items.
- **Periodic motion is described**, with its period and the pause control.
- **A slide show is recognised and counted**, each slide pictured with its tree text, a picture-only slide flagged, the settle time tested against a fade, and the pause control checked by its effect and tapped again.
- **Each slide is a child screen** (stage 2): a real button on one slide, a drawn button with no node on another, a slide show that can be paused and stepped, and a pager that can only be stepped and keeps its hidden pages in the tree.
- **A window that appears by itself is its own node**, not a result of the last input, and the pass it interrupts says so.
