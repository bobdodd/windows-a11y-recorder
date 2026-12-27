# Android exploration rule register and conflict review

This register lists the rules the Android Explore app follows when it walks an
app and investigates each screen, groups them by the job they do, and records
where rules overlap or contradict each other. It is step 1 of the revised
development process: before more rules are added, the existing ones are listed,
their conflicts named, and each proposed merge tied to a fixture that will prove
it.

## How this register was made

- Every commit that touched the Android collectors since 8 November, 255 in all,
  was read in full. Each rule a commit message states was noted with the commit
  that added it and any later commit that changed it.
- The conflicts listed in "Conflicts and overlaps" were then checked against the
  code on `main` at f7326b1. A conflict is only listed as checked by reading code
  when the code was read; the rest say they come from commit text.
- Behaviour on the phone is quoted from the recorded exploration reports. No new
  test was written or run for this register.

Each entry states its evidence status in one of these terms:

- Checked in code: the rule, or the conflict, was read in the code at f7326b1,
  with the file named.
- Commit text: the rule is taken from the commit message that added it, and the
  code was not read for it here.
- Observed: the effect was seen in a recorded exploration report.
- Inferred: a conclusion drawn from the above, not seen directly.

## Scale

The following were observed on `main` at f7326b1:

- About 29,400 lines of exploration logic in the Android collector. The largest
  files are `AndroidScreenInvestigation.cs` (5,808 lines),
  `AndroidScreenMapping.cs` (3,021), `AndroidAppExploration.cs` (2,641) and
  `AndroidNavigationGraph.cs` (1,635).
- 58 Android commits since 15 December. Most add or refine a rule for one
  situation seen in a recording.
- The plan document `android-screen-understanding-plan.md` is 9,897 lines long.
  It records each slice as built, but it has no single list of the rules in
  force.
- The fixture apps under `android/` (`fixtures`, `dynamic-fixture`,
  `motion-fixture`, `failure-fixture`, `long-screen-fixture`,
  `navigation-fixture`, `apk-fixtures`) contain none of the screen patterns that
  produced the recent faults: a drawer of unlabelled rows, a full-screen prompt
  in its own window with its own close control, a card drawn over a map, a map
  with floating buttons, or a tab bar whose tabs change state rather than
  screen.

## Ground rule

Decided by the project owner on 25 December 2026, and over every rule below:
the accessibility tree is never used alone. Badly written and buggy apps have
content that is not in the tree, or is described wrongly in it: views that take
touches with no click flag, containers that refuse touches, wrong bounds,
missing nodes. What is at a point, and what is on top, comes from the model's
reading of the screen picture. The tree adds precise bounds, names and actions
where it agrees with the picture. Where the two disagree, the picture reading is
used and the disagreement is reported as a finding. Rules below that decide from
the tree alone, such as H5 to H7, the close-control part of J17 and the step
naming in conflict 2, are to be changed to this (see the
[fixture hazard review](android-explore-fixture-hazard-review.md) and the
[plan before the next phone test](android-exploration-pre-retest-plan.md)).

## Rules by job

Each table gives the rule, the commit that added it (and later changes), where it
lives when read, and its evidence status. "Superseded" marks a rule a later
commit replaced.

### A. Stop guards: is the screen still the one under test

| ID | Rule | Origin | Where | Status |
|----|------|--------|-------|--------|
| A1 | A tree refresh that changes nothing a person can perceive is not a stop. | 28ddbd2 | AndroidScreenInvestigation | Commit text |
| A2 | Picture tiles that change at least 3 times over at least 1 second are ongoing motion and are left out, up to half the picture. Learning goes on during the investigation, except in the focus band and the tapped target. | def8bc0, 16d1fb7, afe8522 | AndroidPreviewMotion (Changes = 3, MaximumPercent = 50) | Checked in code |
| A3 | A stop for moved controls needs visible evidence, not the tree alone. | 97da78f | AndroidScreenInvestigation | Commit text |
| A4 | Focus highlights are left out of the picture check: the TalkBack focus band, an input-focus node up to half the window, and areas focused in the starting tree. | f3ca934, 4b395ba, d6dc157 | AndroidScreenInvestigation | Commit text |
| A5 | Tiles that change within 0.6 seconds after speech starts are left out as a speech output box. Tiles outside motion that changed are TalkBack's speech output box too when TalkBack began speaking since the last passing check, all lie in the lower half of the app's window and reach its lowest quarter; once taken as the box they stay the box for the investigation (F3 fix for L45). Since the F4 fix for L45, TalkBack began speaking within those 0.6 seconds before the picture, whatever checks passed between, as the box is drawn a little after its speech begins; and a part that grows the box upward needs only the box with it to reach the lowest quarter. | a3e6158; F3 fix, 7765479; F4 fix | AndroidInvestigationPicture.Check and SpeechBox | Checked by test |
| A6 | Tiles that change within 1 second after an input, and never for more than 1 second at a time, are left out as press feedback. | 654f68f | AndroidScreenInvestigation | Commit text |
| A7 | Watched items and their tiles are left out. | ccdc63b, 0c11c54 | AndroidScreenInvestigation | Commit text |
| A8 | A scrollbar strip at the edge of a scrolled list is left out. | 78d4480 | AndroidScreenInvestigation | Commit text |
| A9 | Strips belonging to a modal window are left out. | 04e99dc | AndroidScreenInvestigation | Commit text |
| A10 | The area of the mapped list is left out while it is scrolled. | 0344689 | AndroidScreenInvestigation | Commit text |
| A11 | A windows-changed event that only moves focus is not a stop. | 9cba0c4 | AndroidScreenInvestigation | Commit text |
| A12 | A status-bar chip window is not a stop. | 9d0fc3f | AndroidScreenInvestigation | Commit text |
| A13 | An unlisted window event from another app is held as a note, not a stop. | 8c98397 | AndroidScreenInvestigation | Commit text |
| A14 | A pane-title state change is not a window change. | eb1a9c9 | AndroidScreenInvestigation | Commit text |
| A15 | A window that came without input is found whichever check stops first. | d8beb2a (removed e37fbe7) | AndroidScreenInvestigation | Commit text |
| A16 | After a focus input, content that moved inside a scroll container with no scroll event is a layout change and a stop. The mapped list, containers inside or holding it, areas the quiet watch saw moving, and the followed container are left out. Not checked right after a tap; checked at the next check. | 52f1d9a | AndroidScreenInvestigation.LayoutMoved, called at lines 1966, 2162 and 2484 (`!afterTap`) | Checked in code |
| A17 | Content that focus moved is followed, not a stop (see M8 to M12). | 4f0d73e and later | AndroidScreenInvestigation | Commit text |
| A18 | A tap's result is judged by the words on screen; when the tree says the screen stayed, the placement host is asked too, in some cases. | 6f94863 | AndroidScreenInvestigation | Commit text |
| A19 | When the first read after a tap shows no change, the tree is read again after it settles, and a "stayed" record is withdrawn if it changed. | fa491f5 | AndroidScreenInvestigation | Commit text |
| A20 | A fresh tree is read before a point is skipped, and before matching the model's reading when the tree is older than the picture. | 9cdfbd6, 1dda262 | AndroidScreenInvestigation | Commit text |

### B. Place identity: which screen, overlay or state is this

| ID | Rule | Origin | Where | Status |
|----|------|--------|-------|--------|
| B1 | A screen's signature is its window kind, type and title plus the tree's shape, with runs of same-shaped items counted once. | 79073d4 | AndroidScreenSignature | Commit text |
| B2 | Moving areas are left out of the shape when no exact match is found. | 4e1a4eb | AndroidScreenSignature | Commit text |
| B3 | A pager with hidden pages is left out of the shape whole. | e4f3e9e | AndroidScreenSignature | Commit text |
| B4 | Nodes not important for accessibility are marked in the shape; nodes not visible do not change a matching visible shape. | 122064d, 22b35e9 | AndroidScreenSignature | Commit text |
| B5 | Nodes below a drawing surface are left out of the shape. A drawing surface is a node whose class ends in TextureView or SurfaceView. | 7410c08 | AndroidScreenSignature.Surface and WithoutDrawn | Checked in code |
| B6 | Empty lists are left out of the shape. | 07e678e | AndroidScreenSignature | Commit text |
| B7 | A screen with a mapped list is found again by the whole item set the mapping saw, and the frame round the list is compared. | 0344689, c55c80e, d022744 | AndroidScreenMapping | Commit text |
| B8 | The placement model decides at every placement; another app's package overrides; the tree channels are the fallback. | fee0a31, bf03d7d | AndroidPlacement | Commit text |
| B9 | A tree judgement the model overruled is not learnt. | 4b4d909 | AndroidPlacement | Commit text |
| B10 | The same question gets the same answer from the host; a loading or unclear answer is asked again until it repeats, up to a setting. | f11c871 | AndroidPlacement | Commit text |
| B11 | With no model answer, the trees before and after decide: a panel becomes an overlay and a tab becomes a state. | 7dccd3b | AndroidPlacement | Commit text |
| B12 | The model's "screen" stands where the trees showed a panel. | 7dccd3b | AndroidPlacement | Commit text |
| B13 | Tab states are found by the tab's label alone. | a1e9948, 3b9a9b0 | AndroidNavigationGraph | Commit text |
| B14 | Loading and transition states are waited out, with no cap by default. | 1b44369 | AndroidPlacement | Commit text |
| B15 | A malformed model answer is asked again with the fault named. Since the F4 fix for L50, every model question held to a form does the same, through one rule: screen understanding, picker, moving content, route control, focus, target proposals and the list question. It is asked again with the last answer and the rule it broke, with the exact fault, until the answer is in form or breaks a rule it broke before, which is no progress; then the caller's disclosed fallback holds. Nothing in an answer is repaired. | 0f7e838; F4 fix | AndroidPlacement, AndroidAnswerForm and each question's reader | Checked by test |
| B16 | After mapping, the place is checked to still be on screen. | 46cc194 | AndroidAppExploration | Commit text |

### C. Panels, overlays, tabs and pickers (tree rules)

| ID | Rule | Origin | Where | Status |
|----|------|--------|-------|--------|
| C1 | A panel is told by a pane title, a dismiss action, a covering layer, a small added area or a darkened outside. | 6adbd9b, e7de46e | AndroidInWindow.Classify | Commit text |
| C2 | A window state change plus a new branch over content that stayed is a panel. | e7de46e | AndroidInWindow.Classify | Commit text |
| C3 | A lone new node over content that stayed is a changed control, not a panel. | 2b281ac | AndroidInWindow.Classify | Commit text |
| C4 | A new branch wholly covering an actionable control that stayed is a panel, even without a state change. | c026755 | AndroidInWindow.Classify | Commit text |
| C5 | A panel is also judged against the screen as first seen. | 841bbd6 | AndroidInWindow.Classify | Commit text |
| C6 | A panel with the same shape as one seen before is the same overlay over another screen and is not investigated again. | 7410c08 | AndroidNavigationGraph | Commit text |
| C7 | A place in its own window the model judges an overlay is an overlay over the screen beneath. | 52fdb12 | AndroidPlacement | Commit text |
| C8 | A full-screen place with its own close control is an overlay; one closed only by Back is a screen (model instruction). Android decides first where it can: a new window of the app's resumed activity that is a screen layer is a screen, and a new window of another class over the resumed activity is an overlay; the model's answer is used otherwise (F3 fix for L47). | b84a4c2; F3 fix, 7765479 | Placement prompt; AndroidPlacementResolver.AsksWindow and WithWindow | Checked by test |
| C9 | A picker is told by class rules under 90% of the display, else by the model; a picker is not explored and is cancelled. | 5b962ea, 1600784 | AndroidExplorationPickers | Commit text |
| C10 | A tab is a newly selected tab; checked rows count as tabs. | 6adbd9b, 7410c08 | AndroidInWindow | Commit text |
| C11 | The drawn-content test for panels uses the same drawing-surface definition as B5. | 8df9921 | AndroidInWindow.Drawn and DrawnAbove | Checked in code |

### D. Which node is the control

| ID | Rule | Origin | Where | Status |
|----|------|--------|-------|--------|
| D1 | A proposal is matched to the starting tree; when two candidates are close, the match is ambiguous and the target is skipped, unless they are one line of nodes, each holding the next: then the proposal matches the one a tap at its centre reaches (AndroidControlIdentity.OneControl, 149f8c4). A node a person cannot reach on its own, a holder with no action, focus or words of its own, or words inside a control that is focused or tapped as one item, is never the match: the proposal is the control a tap at its centre reaches, or the node TalkBack reads there, when that node has the proposal's words, and has no clear match otherwise (F4 fix for L38). | b7d9703, 149f8c4; F4 fix | AndroidProposalTreeMatching.Compare, AndroidProposalTreeMatching.ReachedOnItsOwn | Checked by test |
| D2 | Duplicate proposals are merged. | 6cb7b4a | AndroidProposalTreeMatching | Commit text |
| D3 | A switch's track box is matched to its checkable node. | 440e9a6 | AndroidProposalTreeMatching | Commit text |
| D4 | On a later visit a single node of the same class is matched by place. | f0fbd55 | AndroidScreenInvestigation | Commit text |
| D5 | A target on a sliding page is matched by identity apart from position; look-alike nodes by place in the tree; list items by Android's positions; after a scroll, not by bounds or place. | 49d9bf5, eb1a9c9, d0474a7, cc17309, c266768, 1c665ec | Several | Commit text |
| D6 | Focus credit for swipe, Tab and Explore by Touch goes to the stop that holds the node: itself and nodes under it down to the next focusable or touchable node. | 0c9eb38, 149f8c4 | AndroidControlIdentity.Holds, called through AndroidFocusReach.Holds | Checked in code |
| D7 | A route control is saved as the node matched, or, when that node does not respond to a touch and cannot be told apart, as its nearest touchable ancestor that can be. | 9d0fc3f, 149f8c4 | AndroidAppExploration.ControlOf, using AndroidControlIdentity.Touched | Checked in code |
| D8 | A direct-touch click is credited when the click event's source is found uniquely by node key, then by place, and is the expected node or the control holding it, the one a tap on it reaches (AndroidControlIdentity.IsControlOf). When the starting tree has no such node, the source is looked for in the tree read just before the tap. A click on any other node counts as a click elsewhere. A click with no source is tied by window, class and text, and a node with no text of its own matches by its children's text joined in the tree's order (F3 fix for L5). A source whose bounds are no node's in the tree read before the tap, though it covers the point, as when its control is moving, is tied the same way to the one node that covers the point (F4 fix for L5). | 440e9a6, 91220a9, 8524a53, 149f8c4; F3 fix, 7765479; F4 fix | AndroidScreenInvestigation.AttributeClick, AndroidInteractionExploration.ChildText | Checked by test |

### E. Swipe pass

| ID | Rule | Origin | Where | Status |
|----|------|--------|-------|--------|
| E1 | Swipe right until no new stop, then left; then swipe right back to the starting focus. | aad0468 | AndroidSwipeInvestigation | Commit text |
| E2 | Lost focus is recovered by Explore by Touch, at most twice a pass. | 04e99dc | FocusRecoveryLimit = 2 | Checked in code |
| E3 | The pass sweeps from the other end and handles wrap-round. | 0d34ea0, aa515b3 | AndroidSwipeInvestigation | Commit text |
| E4 | Starting focus is placed by Explore by Touch on up to 3 targets. | 5e194e0, 601c852 | StartFocusTries = 3 | Checked in code |
| E5 | Slides not reached are swiped to again, on up to 3 targets. | 3fc99ab | AndroidSwipeInvestigation | Commit text |
| E6 | A swipe the app undid is noted as such. | 728b003 | AndroidSwipeInvestigation | Commit text |
| E7 | One swipe right is sent from the first left stop. | 27814bf, ccc2964 | AndroidSwipeInvestigation | Commit text |
| E8 | 6 hidden swipes in a row end the pass. | 48e0382 | HiddenRunLimit = 6, AndroidScreenInvestigation line 228, used in AndroidSwipeInvestigation line 256 | Checked in code |
| E9 | A swipe's own scroll is named in the result. | 68d86e2 | AndroidSwipeInvestigation | Commit text |
| E10 | Content after a list the swipes ended in is reached by swiping on from it. | Before the register; given an id in Phase 1 step 3 | AndroidAfterListChecks.SwipeCheckAsync | Checked in code |

### F. Tab pass

| ID | Rule | Origin | Where | Status |
|----|------|--------|-------|--------|
| F1 | A list selection counts as a Tab stop. | 91220a9, aad0468 | AndroidTabInvestigation | Commit text |
| F2 | Keys go on when a stop is gone, at most twice. | 3fc99ab, 49d9bf5 | AndroidTabInvestigation | Commit text |
| F3 | The Tab check runs for at most two rounds. | 601c852 | TabCheckTries = 2 | Checked in code |
| F4 | The pass ends when the order goes round on a scrolled list, when two keys hold focus, and Shift+Tab is used after an endless list. | 5e05ec9, ff0d30d, e2d38bb | AndroidTabInvestigation | Commit text |
| F5 | The on-screen keyboard is hidden for the pass through the companion app. | e9a4cd0 | AndroidKeyboard | Commit text |
| F6 | The Tab pass presses Tab to move input focus through the screen's stops. | Before the register; given an id in Phase 1 step 3 | AndroidScreenInvestigation, Tab pass | Checked in code |
| F7 | Slides the Tab pass did not reach are reached by Tab again. | Before the register; given an id in Phase 1 step 3 | AndroidTabRecheck | Checked in code |

### G. Explore by Touch

| ID | Rule | Origin | Where | Status |
|----|------|--------|-------|--------|
| G1 | A missing focus event is told apart from a hover over the whole window. | 3d7096b | AndroidScreenInvestigation | Commit text |
| G2 | Inside a moving area, the stop is read as soon as the tree shows focus. | 601c852 | AndroidScreenInvestigation | Commit text |
| G3 | Drawn points are still touched by Explore by Touch, unlike direct touch. | 8df9921 | AndroidScreenInvestigation | Commit text |
| G4 | Points are moved with content that moved. | f7326b1 | AndroidScreenInvestigation | Commit text |
| G5 | Each target is touched with Explore by Touch for TalkBack to read it. | Before the register; given an id in Phase 1 step 3 | AndroidScreenInvestigation, Explore by Touch pass | Checked in code |

### H. Direct touch

| ID | Rule | Origin | Where | Status |
|----|------|--------|-------|--------|
| H1 | A tap that opens another screen is recorded as "Opened another screen", and the return is by Back (originally by launcher, Back never used). | 3b3cf37, superseded by 9f317b9 | AndroidAppExploration | Commit text |
| H2 | Groups that look like controls are tapped. | 260aeef | AndroidScreenInvestigation | Commit text |
| H3 | Toasts and app messages are waited for and read. | 16849ce, 6559755, 5e194e0 | AndroidScreenInvestigation | Commit text |
| H4 | Value controls are put back after a tap; pickers are cancelled. | 5b962ea | AndroidExplorationPickers | Commit text |
| H5 | One tap outside a panel is tried; the point must not fall on a later-drawn sibling, and the panel's own node and its ancestors count as the panel. | 5c36cdf | AndroidInWindowArrival | Commit text |
| H6 | The panel's own node is found to within 1 pixel at each edge; the point is never on a drawing surface. | a644da9 | AndroidInWindowArrival, lines 586 to 613 | Checked in code |
| H7 | No tap is sent where the item on top is drawn content, in direct touch, the tap outside, or a route step. | 8df9921 | AndroidExplorerSteps line 256 and others | Checked in code |
| H8 | A proposed target outside the panel is on the screen behind and is not tapped. | 6adbd9b | AndroidScreenInvestigation | Commit text |
| H9 | Targets are skipped when the match is ambiguous (D1), the label holds a risky word in any of its forms (AndroidRiskyWords), or the target is covered by motion. In an exploration a target skipped for a risky word is held back for the tester's permission (J18). The nodes at a tap point that decide the risky-word hold and whether a touch was declared are those a tap there reaches: a node the tree shows drawn under the top item, in the same parent with a lower drawing order, does not (F4 fix for L53). The word is looked for first in the words a person sees and is given as the label spells it (F4 fix for L51). | several; word forms in fix 4 (1eb3a07); F4 fixes | AndroidScreenInvestigation, AndroidRiskyWords, AndroidInteractionExploration.MayReachAt | Checked by test |
| H10 | A tap that removes its own panel is "Closed its panel" and is counted by where it went. | 122064d, 3c6681b | AndroidScreenInvestigation | Commit text |
| H11 | Direct touch taps a place's close control last: a target whose label names closing, cancelling or dismissing, or whose node the close-control rule (J17) takes as the place's close control, comes after links and text fields, which come after other controls (F3 fix for L49). | F3 fix, 7765479 | AndroidScreenInvestigation.TapPriority, AndroidCloseControl.NamesWords | Checked by test |
| H12 | Direct touch taps each target; groups that look like controls are among them (H2). | Before the register; given an id in Phase 1 step 3 | AndroidScreenInvestigation, direct-touch pass | Checked in code |
| H13 | A candidate the tester asks to probe is tapped once by direct touch. | Before the register; given an id in Phase 1 step 3 | AndroidInteractionExploration.TapAsync | Checked in code |

### J. Leaving and returning

| ID | Rule | Origin | Where | Status |
|----|------|--------|-------|--------|
| J1 | The return to the place under test is by Back, never through the launcher's home, and arrival is checked. | 9f317b9 | AndroidAppExploration.ReturnAsync, line 2498 | Checked in code |
| J2 | When Back closes the app, it is reopened once from the launcher. The launcher entry and a restart are also ways off a place with no known way off (J17). | 68c7cf9 | AndroidAppExploration | Commit text |
| J3 | Another app's screen inside the app's task is left by one Back per page. | 3b7f665 | AndroidAppExploration.LeaveOtherAppAsync, line 1720 | Checked in code |
| J4 | A tab change is undone by tapping the previous tab, never by Back. This holds for a tab a tap moved, and for a tab Back moved under the panel it was sent on, found from the trees before and after Back (L14). Only a tab a person can see and tap is tapped: found once in the tree, enabled, in the app's window under no other window, outside the panel, not drawn under another item, not on a drawing surface, with a control there that declares a touch and no tap restriction (H9). | 6adbd9b, 2b281ac, cc89abe | AndroidAppExploration, ReturnAsync and TabBackAsync; AndroidInWindow.TabLeft | Commit text; checked by test for the L14 part |
| J5 | A Back that opens a dialog is a route to that dialog. | eb1a9c9 | AndroidAppExploration | Commit text |
| J6 | A place is left by a known tap further down, or Back to a screen further down. | 5e71f88, 54a693c | AndroidAppExploration | Commit text |
| J7 | Landing on a known screen off the way goes on by known steps. | 22b35e9 | AndroidAppExploration | Commit text |
| J8 | A new place after a test tap is left by one Back and placed again. | 6f94863 | AndroidAppExploration.LeftByTestAsync, line 1646 | Checked in code |
| J9 | Back to the screen below a closed drawer is accepted, and the drawer is reopened by its route. | 3c6681b | AndroidAppExploration | Commit text |
| J10 | Back from another window to an overlay that was placed is accepted. | d0988f9 | AndroidAppExploration | Commit text |
| J11 | When Back changed only a state, Back is sent again while the state keeps changing. A tab Back moved is tapped back first (J4), and Back is not sent again for it; Back again is sent for a moved tab only when the tab cannot be tapped, or its tap left it moved. | 0feffcc, cc89abe | AndroidAppExploration.BackAgainAsync and TabStillMovedAsync | Checked in code; checked by test for the tab |
| J12 | A picker's Back is repeated only after a Back that closed another window. | 5b962ea | AndroidExplorationPickers.CancelPickerAsync, line 82 | Checked in code |
| J13 | A window that mapping opened is closed by Back or by a tap outside. | 6ca4ca5, a72d318 | AndroidAppExploration.UndoSetupWindowAsync, lines 1159 and 1205; OutsideTapAsync, line 1005 | Checked in code |
| J14 | A keyboard that testing raised is closed by Back. | 3d9c738 | AndroidKeyboard.CloseKeyboardAsync, line 257 | Checked in code |
| J15 | The tester is asked to bring the phone home, up to 3 times, only after the ways off of J17. | 9f317b9 | TesterAttempts = 3, AndroidAppExploration line 206 | Checked in code |
| J16 | Content is moved back once per placement before the tester is asked. | c07814e, 52f1d9a, d022744 | AndroidAppExploration | Commit text |
| J17 | Before the tester is asked, the ways off the place not yet known to fail there are tried in order: its own close control (a part the model named close, cancel or X, matched to one visible node inside the place that is named Close or Cancel or is an image button with no words in its top right corner, never the opener and never a control that already stayed), then the launcher entry, then a restart (force-stop, then the launcher entry). Each arrival is checked; landing home or on a known screen with a route from home is a way off. A way that failed on a place is not tried there again, nor the launcher entry on a place it has just opened the app on. | fe0ab82 | AndroidWaysOff.WayOffAsync, AndroidCloseControl, AndroidInvestigationModes.RestartAsync | Checked by test |
| J18 | In an exploration, a target skipped for a risky word is held back on its screen with its label and word. When no screen is left to route to, the tester is asked once about every held target not asked about before, each listed with its label, word and screen, all unchecked. An allowed target becomes a pending tap of its screen and is tapped on a visit that sends only its pending taps, where every target at the point must be allowed; what it opens is explored as usual, and a later request lists only targets not asked about before. A refused target is never tapped, and its result says so. Held targets and answers are kept in the saved state. Stop exploration on the request ends the exploration. Since the F4 fix for L51, a held target is listed by the model's name, with the tree's words added when they differ, and the tree's view id only when there is no other name. | Fix 4 (1eb3a07); F4 fix | AndroidAppExploration.AskHeldAsync, AndroidNavigationGraph.Hold and Answer, AndroidInteractionWindow.AskPermissionAsync | Checked by test, except the window's prompt, which is checked by build only |
| J19 | Outside an exploration, a tap that left the screen under test is returned from by the app's launcher entry, not Back. | Before the register; given an id in Phase 1 step 3 | AndroidScreenInvestigation, direct-touch pass | Checked in code |
| J20 | Another app's screen that Android does not list inside the app's task, or whose task cannot be read, is left by the app's launcher entry (J3 covers the screen inside the task). | Before the register; given an id in Phase 1 step 3 | AndroidAppExploration.LeaveOtherAppAsync | Checked in code |

### K. Routes

| ID | Rule | Origin | Where | Status |
|----|------|--------|-------|--------|
| K1 | Route taps are sent with TalkBack off, to a single matching node. | 9f317b9 | AndroidAppExploration.FollowAsync | Commit text |
| K2 | A route control not found twice is lost; a lost way forward gives up the screens behind it. | 9d0fc3f | LostAfter = 2, AndroidNavigationGraph line 488 | Checked in code |
| K3 | State is restored before a control counts as not found, and the model is asked to locate it. | 52fdb12 | AndroidAppExploration | Commit text |
| K4 | Two route failures give up a target screen. | 9f317b9 and later | RouteFailureLimit = 2, AndroidAppExploration lines 201 and 2098 | Checked in code |
| K5 | A route step on drawn content gives up the route. | 8df9921 | AndroidAppExploration | Commit text |
| K6 | A route step that lands somewhere else is left by Back. | 9f317b9 | AndroidAppExploration.FollowAsync, line 1964 | Checked in code |
| K7 | The route planner never plans a step known to be unusable: no Back on a place whose Back already went somewhere other than the step expects, and taps only on controls tapped on that same place, as visible targets, and not lost there. A place left with no such way off gets no route; the ways off of J17 are tried, then the tester is asked. | 90a5650 | AndroidNavigationGraph.NextRoute, AndroidAppExploration route loop | Checked by test |

### L. Scroll mapping and stitching

| ID | Rule | Origin | Where | Status |
|----|------|--------|-------|--------|
| L1 | A screen's scroll containers are mapped before testing. | bba50d5 | AndroidScreenMapping | Commit text |
| L2 | Drags are measured and kept to at most two thirds of the container. | 3b33666 | AndroidScreenMapping | Commit text |
| L3 | Endless lists are told and mapped to a point. | f5aac07, a8d7bfc | AndroidScreenMapping | Commit text |
| L4 | Items cut at the edge are handled apart. | 872862d | AndroidScreenStitch | Commit text |
| L5 | Mapping ends when a panel opens. | a72d318 | AndroidScreenMapping | Commit text |
| L6 | Value controls are not scrolled; inside a panel only the panel's own containers are mapped. | 6ca4ca5, 3d9c738 | AndroidScreenMapping | Commit text |
| L7 | Drags start off controls and cards, and on an item that moved. | e0c7246, 9d0fc3f, 6db8ce9, 1076061 | AndroidScreenMapping | Commit text |
| L8 | Stitched views match items within 1 pixel, and spans within 2 pixels. | a6e3877, 7099384, cf8e34b | AndroidScreenStitch, lines 491 and 616 to 631 | Checked in code |

### M. Content position: putting content back and following it

| ID | Rule | Origin | Where | Status |
|----|------|--------|-------|--------|
| M1 | The overshoot of each drag is learnt, per direction; a drag cut short teaches nothing. | d8a8546, b26ce98, a01a9bc | AndroidScreenMapping.DragLearning | Commit text |
| M2 | A put-back stops as close as drags land when it cannot be exact. | 707d210, f5da0c4 | AndroidScreenMapping | Commit text |
| M3 | Where the screen first showed the list at its start, the way back ends against that edge, so items are exactly where they were. | d03e7b9, 9cdfbd6 | AndroidScreenMapping, line 971 | Checked in code |
| M4 | A return counts as at the start only when items are where they were. | 30f6c39 | AndroidScreenMapping | Commit text |
| M5 | The list is stepped back to its start before each Explore by Touch point, before TalkBack is turned off, before each tap and at the end. | 0344689 | AndroidScreenInvestigation | Commit text |
| M6 | Followed content is moved back before the next method. | 4f0d73e | AndroidScreenInvestigation | Commit text |
| M7 | The layout is rebased: after a confirmed return with no pixel tolerance; after a put-back 1 pixel off; after a put-back that stops a few pixels off, using 2 pixels for every edge. | 6a4b191, e854af1, f7326b1 | AndroidScreenInvestigation | Commit text |
| M8 | Content moved by focus is followed. | 4f0d73e | AndroidScreenInvestigation.Follow | Commit text |
| M9 | After TalkBack scrolls, the tester waits for TalkBack's focus. | 9d2f8ef | AndroidScreenInvestigation | Commit text |
| M10 | A swipe that scrolled without moving focus is a result, not a stop. | 801f69b | AndroidSwipeInvestigation | Commit text |
| M11 | A container inside the followed one counts only if its own box stayed, within 2 pixels. | 6cae998 | AndroidScreenInvestigation, line 3818 | Checked in code |
| M12 | A scroll event of zero distance carried by an outer move is not a stop. | ddcc3fd, 165499f | AndroidScreenInvestigation | Commit text |
| M13 | Movements agree when every moved item's shift agrees within 2 pixels; an item stayed when it moved at most 1 pixel. | several | AndroidScrollContainers, lines 465 to 547 | Checked in code |
| M14 | Content a tab state moved is moved back when placed on the screen or its states. | 3b9a9b0, 7dccd3b | AndroidAppExploration | Commit text |

### N. Visits and carrying on

| ID | Rule | Origin | Where | Status |
|----|------|--------|-------|--------|
| N1 | Taps left after a place was reached on the way run on a touch-only later visit. | 9f317b9 | AndroidAppExploration | Commit text |
| N2 | The last planned tap reached on the way finishes the screen. | f0fbd55 | AndroidAppExploration | Commit text |
| N3 | Methods left over run on a later visit; a visit of taps only leaves no method. | 38de20d, e0c7246 | AndroidAppExploration | Commit text |
| N4 | Return visits end when one sends none of the remaining taps. | 122064d | AndroidAppExploration | Commit text |
| N5 | A screen whose investigation was interrupted is investigated again once. | 0c11c54 | AndroidAppExploration | Commit text |
| N6 | A manual stop keeps what was found; an error retests; a screen can be partly tested. | ce98c56, bef7f9b, ebdb9db | AndroidAppExploration | Commit text |
| N7 | A visit is not kept when mapping left the place. | 46cc194 | AndroidAppExploration | Commit text |

### O. Slide shows and moving content

| ID | Rule | Origin | Where | Status |
|----|------|--------|-------|--------|
| O1 | The model decides whether moving content is a slide show. | ad42200 | AndroidSlideShow | Commit text |
| O2 | Moving content is a drawing inside one view with no child nodes. | ad42200 and earlier | AndroidSlideShow and AndroidMovingContent | Checked in code |
| O3 | Up to 12 slides are kept. | b4a4652 | SlideLimit = 12, AndroidSlideTracker line 85 | Checked in code |
| O4 | A slide is shown by tapping the slide show's control that steps it. | Before the register; given an id in Phase 1 step 3 | AndroidSlideChildren.ShowSlideAsync | Checked in code |
| O5 | The slide show is stopped by its pause control while its slides are investigated. | Before the register; given an id in Phase 1 step 3 | AndroidSlideChildren | Checked in code |
| O6 | The slide show is started again by its control. | Before the register; given an id in Phase 1 step 3 | AndroidSlideChildren, AndroidSlideShowInvestigation | Checked in code |
| O7 | Whether a control of the slide show steps its slides is checked by tapping it. | Before the register; given an id in Phase 1 step 3 | AndroidSlideChildren.ConfirmStepsAsync | Checked in code |

### P. Report wording

| ID | Rule | Origin | Where | Status |
|----|------|--------|-------|--------|
| P1 | A return that was not by Back is labelled "from the launcher entry". | 9f317b9 and later | AndroidScreenInvestigation, lines 1075 to 1077 | Checked in code |
| P2 | Up to 3 alternatives are shown for an ambiguous match. | b7d9703 | ShownAlternatives = 3 | Checked in code |

### Q. Accessibility modes

The phone's accessibility settings the explorer changes for its own inputs.
Route taps with TalkBack off are K1.

| ID | Rule | Origin | Where | Status |
|----|------|--------|-------|--------|
| Q1 | TalkBack is on for the TalkBack passes and off for Tab and direct touch. | Before the register; given an id in Phase 1 step 3 | AndroidScreenInvestigation, AndroidSegmentRuns | Checked in code |
| Q2 | The phone's accessibility modes are put back as they were when testing is over. | Before the register; given an id in Phase 1 step 3 | AndroidScreenInvestigation, AndroidAppExploration | Checked in code |

## Conflicts and overlaps

Each conflict names the rules involved, what goes wrong, its evidence status, the
proposal, and the fixture screen that would prove the proposal.

### 1. Three rules decide which node is the control

Rules D1, D6, D7 and D8 answer the same question, "which node is this control",
in four different ways. Matching treats a holder and its inner node as two close
candidates and gives up (D1). Focus credit walks down from the stop that holds
the node (D6). Route saving walks up to the nearest touchable ancestor (D7). Click
credit needs a unique node key or place equal to the expected node, and counts a
click on the holder as a click elsewhere (D8).

- Evidence: checked in code (AndroidProposalTreeMatching lines 125 to 135,
  AndroidFocusReach.Holds, AndroidAppExploration.ControlOf, AndroidScreenInvestigation
  lines 3411 to 3440). In the fifth report, observed: the rows of a drawer of
  unlabelled rows were tapped but the clicks were not credited ("not uniquely
  identified"), and a full-screen prompt's controls were skipped as ambiguous
  between a holder and its inner node.
- Proposal: replace D1, D6, D7 and D8's own node choice with one shared rule
  that maps any node to the control a person would reach, the stop that holds
  it, used for matching, focus credit, click credit and routes.
- Fixture: a drawer of unlabelled clickable rows with text children, and a
  prompt whose buttons are clickable holders round a text node.
- Built in 149f8c4, not yet tried on the fixture or the real app. One class,
  AndroidControlIdentity, holds the rule: a node that does not respond to a
  touch belongs to the nearest node at or above it that does, which is where
  Android sends a tap on it, and a stop holds the nodes under it down to the
  next stop. Matching (D1), focus credit (D6), route saving (D7) and click
  credit (D8) all ask it. Checked by test: fixture tests for L38, L6, L43 and
  L5 fail without the change and pass with it.

### 2. Two classifiers of where a tap went

The tree rules in AndroidInWindow.Classify (C1 to C5) and the placement host (B8
to B12) both decide whether a tap opened a panel, an overlay, a tab state or a
new screen. The navigator lets the placement host's answer stand. The
investigation's tap check uses the tree rules and asks the placement host only
in some cases (A18). Rules keep being added on the tree side (6adbd9b, e7de46e,
2b281ac, c026755, 841bbd6, 7410c08) to catch cases the model already decides
(b84a4c2, 52fdb12, 7dccd3b), and B12 says the model's "screen" overrules a tree
"panel". The two can disagree about the same tap, which fa491f5 worked round.

- Evidence: checked in code. AndroidInWindow.Classify is called in
  AndroidAppExploration line 2338 and AndroidScreenInvestigation line 1735; the
  placement host decides in the navigator.
- Proposal: make the placement host the single authority on where a tap went,
  with the tree rules kept as evidence it weighs and as the fallback when the
  model gives no answer (B11). The investigation's tap check then asks the same
  host.
- Fixture: a screen whose tap opens a sheet the tree rules call a panel and the
  model calls an overlay, with a switch for each answer.
- Since F5: a held tap was sent at the point stored on its target's first
  visit, after the content had moved, and reached another control (L54). The
  report then credited the planned target with the tap (L55). Neither
  classifier is told that the tap reached another control, as each step names
  the item on top at its point, not the planned target (observed in the step
  records). Rules A and B of the [F5 review](android-exploration-failure-review-f5.md)
  address this. Rule A part A1 is built (26 Dec): on the visit that sends the
  pending taps, each control is found again in the current picture and tapped
  where it is now, and a control with a node is tapped only where the tree's
  match there is the same control; otherwise nothing is sent and the reason is
  recorded (checked by test on the twin; not run on the phone). Rule B is not
  built.
- Since the hazard review: the step-naming rule must change (HR2). A step now
  names the item on top at its point by the tree's drawing order, so a holder
  with an empty label is named by that empty label (L61). A step is to be named
  from what the model sees at the point, using the tree's words where they
  agree; where the model reads words the tree does not give, the model's words
  are used and the missing label is reported. Not built.

### 3. Back is sent from eight places, each with its own success test

Back is sent by the picker cancel (J12), the mapping window undo (J13), the
leave after a test tap (J8), the leave from another app (J3), the route step
(K6), the navigator's return (J1), Back again (J11) and the keyboard close
(J14). Each has its own idea of when Back worked and when to send it again: the
picker repeats only after a Back that closed another window, Back again repeats
while the state keeps changing, another app's pages get one Back each, and the
keyboard gets one. A keyboard Back can also close a drawer, which F5 fixed for
the Tab pass only.

- Evidence: checked in code at the eight call sites named in the table.
- Proposal: one "get back to this place" job with one success test (the
  placement host says the place under test is shown) and one rule for trying
  again: go on while each step makes progress, stop on no progress. All eight
  callers use it.
- Fixture: a screen with a drawer, a picker, a keyboard field and a tab bar,
  where each way of leaving is switchable.

### 4. An overlay is defined by its close control but left by Back

C8 tells the model a full-screen place with its own close control is an overlay.
No return path uses that close control: J1 sends Back, and only OutsideTapAsync
and a known tap further down (J6) leave any other way. When the app ignores
Back on such an overlay, the return fails.

- Evidence: checked in code (no return path taps a close control). Observed in
  the fifth report, where the return from a full-screen prompt in its own window
  stopped.
- Proposal: as part of conflict 3, the return tries the overlay's own close
  control when the place is an overlay that has one, and Back otherwise or when
  that fails.
- Decided: Decision 1 sets the order of every way out, with the close control
  after Back. Built as fix 3 (J17); checked by test, not on the phone.
- Fixture: a full-screen prompt in its own window with a close control, with a
  switch for whether Back closes it.
- Since F3: whether a full-window page is a screen or an overlay is no longer
  only the model's call. Android decides first where it can, by the class of
  the new window and the activity its activity manager lists as resumed in
  front (C8); the model decides the rest. A page judged a screen is left by
  Back as before; a dialog of another class stays an overlay, so its close
  control is still a way out. Checked by test and by a replay of the recorded
  decisions, not on the phone (L47).

### 5. A tab change is undone by tapping the tab, and also by Back again

J4 says a tab change is undone by tapping the previous tab, never by Back. J11
sends Back again when Back changed only a state, such as the selected tab, and
does not tap the tab back afterwards.

- Evidence: commit text for J4; checked in code for J11. The known limit was
  noted when J11 was built.
- Proposal: in the shared return job (conflict 3), a state change is undone by
  the step that undoes that state (the tab tap), and Back is not sent again for
  it.
- Fixture: a tab bar whose tabs change state rather than screen, with a switch
  for whether Back changes the tab.

Status: built in cc89abe (L14). When Back leaves the phone on the place it was
sent on with the selected tab moved, as the trees before and after Back show,
the tab selected before is tapped, and Back is not sent again for the change.
The Back is recorded as staying on the place, and the tab tap is the return to
confirm, so a tab tap that also closes the panel is recorded as the tap's way
back, not Back's. A tab a person cannot see or tap is never tapped. Then, or
when the tap leaves the tab still moved, the change is treated as any other
state Back only changed, and J11 sends Back again, as Decision 1 step 1
allows. Checked by tests on the fixture twin with Back moving the tab one way,
with Back toggling it, with the card over the tab bar, and with a tab tap that
closes the card, and by the Back-again tests, whose tab row ignores taps. Not
checked on the phone. Not built at the other places Back is sent: the mapping
undo, the return after a test tap, a route's Back step and the picker's Back
(checked in code), where Back that moves a tab is not looked for.

### 6. Different tolerances for "the content is back where it was"

The same question is answered with different tolerances in different places:
exactly, against the edge (M3); within 1 pixel (H6, L8, M13 for an item that
stayed); within 2 pixels (L8 spans, M11, M13 agreement, M7 third case); as close
as drags land, with no pixel bound (M2); and with no tolerance at all for a
confirmed return (M7 first case). The numbers 1 and 2 are written as literals in
at least five files with no shared name. In the reports, observed, put-backs
stopped several pixels off, and the stop-near rule accepted them while the
layout check then saw the difference as a layout change, which led to the three
rebase rules in M7.

- Evidence: checked in code (AndroidScreenStitch lines 491 and 616 to 631,
  AndroidInWindowArrival lines 586 to 613, AndroidScreenInvestigation line 3818,
  AndroidScrollContainers lines 465 to 547, AndroidScreenMapping line 971).
- Proposal: one content-position job that holds the reference layout for the
  place under test, puts content back, decides "back" with one named tolerance,
  and rebases in one place. M2, M3, M7 and M11 become cases of it.
- Fixture: a list whose fling overshoots by a switchable amount, with an edge
  and a header that collapses.
- Since F5: three more faults of this job (observed in the F5 trees, causes
  checked in code for L57 and L58). The test after a scroll step is exact, so a
  put-back 4 pixels off went on (L57). A failed put-back kept its last layout,
  not its closest (L58). A put-back after an investigation measured against
  the place's first-seen layout, not the investigation's start, and moved
  content already back (L60; cause inferred). Rule C of the
  [F5 review](android-exploration-failure-review-f5.md) is this proposal's
  one measure and one allowance, with the investigation's start as the
  reference; not built.

### 7. Layered exceptions to the layout-change stop

A16 makes a layout change a stop. A17, M8 to M12 and the three rebases in M7
each add an exception for one recorded case. The order in which they are
checked matters, and each new case adds another exception rather than changing
the rule.

- Evidence: checked in code for A16 and M11; commit text for the rest.
- Proposal: with conflict 6's content-position job, the stop asks one question,
  "did content move that no input of ours and no followed content explains",
  and the exceptions become parts of the job's record of what moved and why.
- Fixture: the same list fixture, plus a page that moves to bring a focused view
  on screen and a header that collapses.

### 8. Two definitions of drawn content

B5, C11 and H7 share one definition: a node whose class ends in TextureView or
SurfaceView, or a node below one. O2 uses another: a drawing inside one view
with no child nodes. G3 still touches drawn points while H7 never taps them.

- Evidence: checked in code (AndroidScreenSignature.Surface is shared by the
  signature, AndroidPlacement.Drawn, AndroidInWindow.Drawn and DrawnAbove,
  AndroidExplorerSteps line 256, AndroidScrollContainers line 484 and
  AndroidScreenInvestigation line 5659; AndroidSlideShow and AndroidMovingContent
  use the other).
- Proposal: one drawn-content rule with both tests, used by all. G3 and H7 are
  not in conflict, since Explore by Touch does not activate, but the register
  should say so.
- Since Rule A part A1 (26 Dec): H7's check for a target's tap in direct touch,
  the tap outside and a route step also uses the latest reading. Where the tree
  shows a drawing surface at the point but the model reads a layer on top
  there, at least 12 pixels inside its box, with no drawing area on that layer
  and a drawing area under it at the point, the tap is not refused, as a map's
  surface reaches under a raised sheet in the tree. Where the model read no
  drawing area there, the tree's refusal stands, so the rule only relaxes
  where the tree and the picture agree (checked in code). The other users of
  the definition are unchanged.
- Fixture: a map drawing surface with floating buttons and a card over it, and a
  custom view that draws a carousel with no child nodes.
- Since F5: drags have no rule of what is on top at their start. Put-back drags
  started on a drawer's backdrop drawn in the app's window (L56, found in F2 to
  F5 by the corpus checks), and on the map above a sheet's panel inside the
  sheet's container (L40, F1 to F5). Drag starts leave out other windows only
  (checked in code in part). Rule A of the
  [F5 review](android-exploration-failure-review-f5.md) places every tap, Explore
  by Touch point, Tab start and drag from what is on top now, by the tree and
  the picture. Part A2 is built for taps (26 Dec): a target, a route step's
  control or the tap outside a panel is checked against the model's latest
  reading of the place, and a target whose tap point is under a layer it does
  not lie on is never chosen; under a backdrop, only the backdrop itself is a
  target. The skip reason names the layer. Part A1, held taps found again in
  the current picture, is built (26 Dec). Part A3 is built for drags (26 Dec):
  before each drag the latest reading is followed to where its layers are now,
  by the picture and, where it cannot tell, by the tree's words. Since Phase 2b
  (26 Dec) the rule is positive: a drag starts only where the followed reading
  has the dragged content's own layer on top, at least 12 pixels inside every
  layer edge near the point and off every drawing area, and every other point
  is refused with its reason. The content's layer is found from what the drag
  moves, not from the container's box, and is the screen itself where no layer
  holds it; where most of it lies on a drawing area under every layer, the
  reading has no layer for it and no drag starts. The earlier exception for
  non-modal layers is removed, so a card or bar of any modality over the
  content refuses the start. A refused drag is moved along its line to a start
  the reading allows (checked by test on the twin; not run on the phone). Explore by Touch points and Tab starts are not built.
- Decided 25 Dec (Decision 3): a drawing area and a map drawn on one are not
  the same. A map is likely to take taps and drags, so no input lands on a map
  for now, and map handling is left for later work. Whether a drawing area
  shows a map is decided by the model's reading of the picture, not by the
  tree's class names (HR22, L65). A drawing area that is not a map, such as a
  chart, may take a tap outside (Decision 4). Not built.

### 9. Two paths for tapping outside a panel

H5 and H6 pick a point outside a panel for the recorder's own tap outside. H8
skips a target the model proposed outside the panel, such as a dimmed area, as
being on the screen behind. Both are about the same act, closing a panel by
tapping outside it, and they do not share their point rules.

- Evidence: commit text for H5 and H8; checked in code for H6.
- Proposal: a model-proposed target outside the panel is passed to the tap
  outside rule, which decides whether its point is safe.
- Decided: where no point outside is safe, Decision 1 gives the next ways out,
  built as fix 3 (J17).
- Fixture: a drawer with a dimmed backdrop that has no node, and one that has a
  node. The fixture's drawer backdrop does have a node, `drawer_scrim`, which
  is not important for accessibility but is in the recorder's tree (checked in
  the fixture source). The case with no node is still to be added.
- Since the hazard review: L28's cause is checked in code. H5 lets through only
  the panel's node and its ancestors, so the backdrop, the panel's sibling,
  counts as a later-drawn control and covers the window, and the map under it
  counts as drawn content, so no point qualifies. Decision 4 replaces H5 and H6
  with a point the model chooses (HR13, HR14). Built in part by Rule A part
  A2 for a panel with a backdrop in the model's reading (see Decision 4). H8's
  skip of a target outside the panel no longer applies to the backdrop's own
  target, which the model's reading shows on top at its point (checked by
  test).

### 10. Two "Back again" rules and a keyboard Back

J11 and J12 both decide whether to send a second Back, with different tests.
J14 closes a keyboard with Back, which F5 avoided for the Tab pass because Back
can close the drawer behind the keyboard.

- Evidence: checked in code for J11, J12 and J14.
- Proposal: covered by conflict 3. The keyboard is hidden through the companion
  app in every pass, and Back is used for it only as a fallback through the
  shared return job.
- Fixture: a drawer with a text field.

### 11. Ending a visit on the way and going on from off the way

N1 and N2 end or shorten a visit when the return lands on a screen on the way to
the place under test. J7 goes on by known steps when the return lands on a known
screen off the way. The easier case, landing on the way, stops; the harder one
goes on. In the fifth report, observed, each drawer row got its own visit.

- Evidence: commit text for N1, N2 and J7; observed effect in the fifth report;
  the link between them is inferred and was not checked in code.
- Proposal: after any landing on a known place, the shared return job carries on
  by known steps, and a visit ends only when the place under test is reached or
  no progress is made.
- Fixture: a drawer whose rows open screens that return to the screen under the
  drawer.

### 12. Fixed counts against the standing rule

The user's rule is that runs have no fixed count, visit or time limits, only
no-progress guards, a manual stop and caps as settings. These are written as
constants:

| Constant | Value | Where | Kind |
|----------|-------|-------|------|
| HiddenRunLimit | 6 | AndroidScreenInvestigation line 228 | Fixed count |
| SlideLimit | 12 | AndroidSlideTracker line 85 | Fixed count |
| StartFocusTries | 3 | Swipe pass | Fixed count |
| TesterAttempts | 3 | AndroidAppExploration line 206 | Fixed count |
| FocusRecoveryLimit | 2 | Swipe and Tab passes | Fixed count |
| TabCheckTries | 2 | AndroidTabRecheck | Fixed count |
| RouteFailureLimit | 2 | AndroidAppExploration lines 201 and 2098 | No-progress guard in effect |
| LostAfter | 2 | AndroidNavigationGraph line 488 | No-progress guard in effect |
| FreshTreeRounds, FreshTreeTries | 8, 3 | Tree reads | Fixed count |
| ShownAlternatives | 3 | Report only | Report wording |

The TalkBack pass in AndroidTalkBackExploration has 60 gestures and 45 seconds;
it belongs to the live preview's pass, and whether Explore uses it was not
checked. Commit text also describes "up to 3 targets" (E5) and "at most two
rounds" (F3); waits of 30 seconds for slides were described in commits but not
found as constants.

- Evidence: checked in code for the constants listed with a line; the others
  are commit text.
- Proposal: replace each fixed count with a no-progress test (stop when a try
  learns nothing new) or make it a setting with the current value as default.
- Fixture: none needed for the change itself; existing tests cover the values.

### 13. Report counts and details from separate logic

P1 labels every return that was not by Back as "from the launcher entry", even
when the return was by tapping a tab. The counts and the details in the report
are worked out separately, so they can disagree.

- Evidence: checked in code (AndroidScreenInvestigation lines 1075 to 1077);
  observed in the fifth report.
- Proposal: the report states how each return was made from the recorded step,
  from one template.
- Fixture: the tab bar fixture of conflict 5.

### 14. Picture checks: left out as feedback, read as a response

A6 leaves out tiles that change within 1 second after an input as press
feedback. Direct touch reads a picture change after a tap as evidence of a
response. Whether the response check uses the same exclusion was not checked. In
the fifth report, observed, "motion at the sampled region prevented
verification" was reported for a prompt's controls.

- Evidence: commit text for A6; the interaction was not checked in code.
- Proposal: check the code before any change. If they differ, one picture-change
  job records each change with its cause (motion, feedback, speech, response),
  and both checks read it.
- Fixture: a button with a ripple and a button with no visible feedback.
- Since F3: TalkBack's speech output box was found to cause the stop in L45.
  A5 now also leaves out a still change low on the screen that came as
  TalkBack began speaking, and reports it as speech output (checked by test).
  The left-out area is not checked for the app's own changes while it is the
  speech box, so an app change drawn there at the same time is missed by the
  picture check; the tree checks still apply (inferred from the design).
- Since F4: the box was drawn 40 ms after its speech began, with a passing
  check between, so the speech box is now judged by speech within 0.6 seconds before the picture, whatever
  checks passed between, and a box that grows upward stays the box (A5,
  checked by test).

### 15. An input's purpose is taken from the work around it

Each input takes its activity, and so its evidence flag and intent, from the
work in progress, set once where that work starts and held for the code it
calls. An input sent by other work inside it, such as a return inside a
direct-touch test, inherits that label (L59: the Back again of 0feffcc since
F1, and the tab tap of cc89abe in F5, recorded as tests). Input sent before
any work sets its activity has none (L52).

- Evidence: checked in code (`AsyncLocal` activity); observed in the F1, F4 and
  F5 step records, found by the corpus checks.
- Proposal: Rule D of the [F5 review](android-exploration-failure-review-f5.md).
  Each send states its activity and its planned target as required arguments,
  so a send that states none fails to build.
- Fixture: none needed. The test-side twin can check that no input is recorded
  as evidence while returning, as the corpus checks do for recordings (not
  built in the twin).
- Since Phase 1 step 3 (not yet on the phone): resolved in code. The held
  activity is gone. Every send takes an `AndroidInputDecision` with its
  activity, purpose, rule and planned target, so a send with none does not
  build (checked by test). Returns state Returning themselves: Back, Back
  again, the tab tap back, the leave from another app and the launcher
  reopen (checked by test, including a whole exploration of the test-side
  twin, where no return is recorded as evidence). Each step also records the
  rule by its register id, the latest model reading of what is on top at its
  point, and for a put-back its reference and closest layout; an outcome
  record follows the step where the explorer judges one (checked by test).
  Fourteen rules the code already followed had no id; they were given ids
  in this step (E10, F6, F7, G5, H12, H13, J19, J20, O4 to O7, Q1 and Q2),
  and a test checks that every rule a step records is in this register.

## Decisions

Decisions 1 and 2 were made by the project owner on 23 December 2026, and 3
and 4 on 25 December 2026, for open issues in the [issue ledger](android-exploration-issue-ledger.md). They
were rules to build. Decision 1 is built as fix 3 (J17) and Decision 2 as
fix 4 (1eb3a07; J18, H9), each checked by fixture tests, not yet on the phone. Each is built only
from a fixture screen that shows it failing, as the ledger requires.

### Decision 1. Every way out is tried before the tester is asked (L39)

Exploration is to be as automated as possible. When the recorder has to leave
a place and Back does not do it, it tries every way out it has, in this order,
and checks the arrival after each:

1. Back, and for a state that Back only changes, Back again (J11), except a
   tab Back moved, which is tapped back where a person can see and tap it (J4).
2. The place's own close control, where it has one. It is a part the model
   named on the place whose name or role says close or cancel, or an X, and
   it must match exactly one node of the tree, taken as the control that
   node's tap reaches (fix 2), shown inside the place's panel or window. The
   node must also be named Close or Cancel, by its own words or by words held
   by a node below it, or be an image button with no words in the top right
   corner of the place, as close buttons are placed in left-to-right
   languages. The top left corner for right-to-left languages is inferred,
   not built, as the tree gives no layout direction. A control already
   tapped on the place that stayed on it is not tapped again for this.
   Tapping the control that opened the place again is never a way out:
   openers are not toggles. A part that is hidden, unnamed or not in the
   tree is never chosen.
3. A tap outside the panel, at a point clear of controls and of drawn content
   (H5, H6, H7).
4. The app's launcher entry, then the known route back to the place.
5. A restart of the app, closing it fully and opening it again, then the known
   route. This loses whatever the app was holding, such as half-filled fields.
6. Only then, the tester is asked to bring the phone back (J15).

Every way out belongs in the choice of route, not in a refusal when the route
is sent: a step known not to work is never chosen (K7). A way out that has
already failed on a place is not tried there again, so the sequence cannot go
round without end. An overlay is transient, so a way out that lands on the
screen below it, or on any known screen with a route from home, has worked:
the exploration goes on from there by the known routes. Steps 2, 4 and 5 run
before the tester is asked whenever the app is in front and home is a screen.
Step 3 is the tap outside the panel tried on every overlay visit (H5), whose
result the route planner already uses. The launcher entry is not tried on a
place it has just opened the app on, as it would bring the same place back.

This changes J1 and J2, which allow the launcher only when Back has closed the
app, and settles conflict 4 and the way out in conflict 9. On the explore
fixture's layers card with its default switches, step 2 does not apply, as the
card has no close control, and step 3 finds no clear point, so step 4 or 5 is
the one expected to get out.

Status: built as fix 3 (J17). Checked by fixture tests: a prompt left by its
close control, a card left by a restart, the tester asked only after the
launcher entry and a restart, and a hidden close control or a part that does not
say close never chosen. Not checked on the phone.

### Decision 2. Controls with risky words are tapped last, with the tester's permission (L44)

- The project's instructions alone never allow a direct tap on a target whose
  label holds a word from the list of consequential words (H9).
- Such targets wait until nothing else is left to explore. The recorder then
  asks the tester once, listing them, and taps only the ones the tester
  allows. A target left without permission stays skipped, and the report says
  why.
- The list is matched by word form, not one spelling: "favourite" is caught as
  "favorite" is, and "saves" as "save" is.

How it is built. A listed word is caught with a regular ending (s, es, ed, d or
ing, with the doubled consonant or dropped e those endings bring), in British
spelling (our for or), and as paid, sent or bought. A word that only holds a
listed word inside it, such as "postcode" or "callback", is not caught. The
same matcher serves the screen investigation on its own, which has no end of
an exploration to ask at, so there a risky target stays skipped. In an
exploration the skip holds the target back on its screen (J18). When no screen
is left to route to, the tester is asked once, with every held target not
asked about before listed by its label, its word and its screen, each with a
check box, unchecked at first. An allowed target is tapped on a later visit
that sends only that screen's pending taps, and what it opens is explored as
any other screen; at the end again, a new request lists only targets not asked
about before. The report gives each held target's outcome: tapped with the
tester's permission, not allowed, allowed but not sent before the exploration
ended, or not asked because the exploration ended first. The project's
instructions play no part in the skip (checked in code).

Two limits, inferred from the design, not yet seen on the phone. A target on a
segment further down a long screen, or on a slide of a slide show, is tested
by its own pass and is not held back: it stays skipped, as before. A held
target on a place that does not come back, such as a prompt shown once, can be
allowed but not reached again; the report then says the tap was not sent.

The replay check of the matcher, over every label in the three fixture
recordings and the tour recording, and the quoted labels of 21 explore
reports, found these newly caught: "Add favourite place", "Saved places",
"Favorites" (a tab of the real app, a radio button), "Messages notification:",
"Automatically activate alerts when a vehicle is blocked." and "Points can be
spent when paying." (checked by replay). In an exploration a tab such as
"Favorites" is now held back until the end and needs the tester's permission.

Status: built as fix 4, 1eb3a07 (J18, H9). Checked by fixture tests: a held target
waits until nothing else is left and the tester is asked once; an allowed one
is tapped last and what it opens is explored; each target is asked about once,
with a later request listing only new ones; Stop exploration on the request
ends the run; a held target is kept across recordings and asked about only
once. The word forms are checked by a test of caught and not caught labels.
The window's prompt is checked by build only. Not checked on the phone.

### Decision 3. A drawing area is not a map; no input on a map for now (25 Dec)

A drawing area is a view the app draws itself, with no child nodes for what it
shows. A map drawn on one, from any map provider, is likely to take direct
taps and drags, and map handling is wanted, but later. So for now no input of
any kind lands on a map: no tap, Explore by Touch point, drag start or tap
outside. Whether a drawing area shows a map is decided by the model's reading
of the picture, not by the tree, since a map may have no surface node at all
(L65) and a surface may show something else. The fixture is to gain a drawing
area that is not a map, such as a chart, with a switch, so both cases are
tested (HR23).

Status: decided, not built.

### Decision 4. A tap outside lands on plain screen or a drawing area that is not a map (25 Dec)

When a panel is closed by tapping outside it, the point is chosen from the
model's reading: the model marks the panel and any backdrop it sees, such as a
dimmed area, and the point is on the backdrop, or on plain screen or a drawing
area it judges is not a map, far from anything it sees as a control. The tree
is used only to refuse a point where it shows a control the model also sees
there. The tap is judged by its outcome: the panel closed and nothing else
opened. If something else opened, it is recorded and put back. Never onto a
map, so a panel with only a map around it keeps its other ways off (Decision 1).
This replaces H5 and H6 and is meant to fix L28 and L29 (HR13, HR14).

Status: partly built, by Rule A part A2 (26 Dec). Where the model's reading
has a backdrop, the point is on it, at least 48 pixels from the panel, off any
drawing area the model read on the backdrop or a layer above it, and off any
drawing surface the tree shows on top there; a point clear of every drawing
area is preferred, then the point deepest inside the backdrop's visible part.
A map under the backdrop is taken as covered by it, as the backdrop takes the
touch: this is the reading of "on the backdrop" chosen here, and it rests on
the model reading the backdrop correctly (inferred). Where the reading has no
backdrop, or there is no reading, the point is still chosen by H5 and H6 from
the tree. The tap is judged by its outcome as before (checked by test on the
twin, with the backdrop as a node and with none; not run on the phone).

## Superseded rules still described in the plan

These rules were replaced by later commits. The plan document still describes
some of them in its slices as built:

- 3b3cf37 "Back is never used" was replaced by 9f317b9, which returns by Back.
- e37fbe7's quiet watch change was removed by d8beb2a.
- The rule for where a moved drag starts was corrected by 9d0fc3f, which keeps it off controls and cards.
- The exploration's fixed counts of investigations and resumes were removed by 122064d.
- "Continue from a recording" (ebdb9db) was removed by ce98c56.
- 3d9c738's keyboard Back for the Tab pass was replaced by e9a4cd0.

## Proposed order of work

1. Conflicts 1, 3 and 6 first: control identity, the shared return job and
   content position. Conflicts 4, 5, 7, 10 and 11 are parts of them.
2. Conflict 2, the single placement authority.
3. Conflicts 8, 9, 13 and 14.
4. Conflict 12, the fixed counts.
5. Since F5: Rules A to D of the [F5 review](android-exploration-failure-review-f5.md),
   in its build order, which take in parts of conflicts 2, 6, 8 and 15.

Each change starts from a failing fixture screen and ends with the fixture
passing and the recorded explorations replayed with no new difference.
