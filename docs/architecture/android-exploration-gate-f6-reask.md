# Gate F6: the replay corpus re-asked in the cached order

Run on 26 Dec, with the replay tool built at `7ad1d22`. This is the plan's one
paid step before the phone (see the
[plan before the next phone test](android-exploration-pre-retest-plan.md),
"Phase P" and "The gates"). Evidence terms are those of the
[issue ledger](android-exploration-issue-ledger.md).

## What was asked

The shadow replay was run on each recording of the corpus with
`--cached-order`, so every placement and naming question was asked again in
the order the live Explore app uses, with its cache points. Claude Opus 5.5
answered every question, as on the phone. The recordings were the 25 Dec
fixture recording, the fixture rounds F1 to F5 and the real-app round R9, with
each recording's own screenshots and trees (observed).

The 16 Dec real-app corpus with frozen labels is not in this workspace, so its
labelled score was not run again (not checked). The answers were scored instead
against the earlier model replay of the 25 Dec recording, the fixture's answer
key, the tree channel and the screenshots.

## Cost and cache share

The costs are computed from the service's token counts at list prices: US$4
per million input tokens, US$5 for cache writes, US$0.20 for cache reads and
US$20 for output. They are not the bill.

| Recording | Decisions | Places | Asks | Input read from the cache | Cost | With no cache |
|-----------|-----------|--------|------|---------------------------|------|---------------|
| 25 Dec fixture | 11 | 4 | 13 | 27.4% | US$0.58 | US$0.72 |
| F1 | 11 | 3 | 10 | 29.6% | US$0.48 | US$0.61 |
| R9 | 44 | 10 | 47 | 29.0% | US$2.98 | US$3.86 |
| F2 | 100 | 12 | 68 | 36.9% | US$3.04 | US$4.34 |
| F3 | 113 | 13 | 72 | 38.2% | US$3.14 | US$4.55 |
| F4 | 115 | 13 | 73 | 37.9% | US$3.14 | US$4.52 |
| F5 | 119 | 12 | 73 | 39.7% | US$3.06 | US$4.51 |
| All | 513 | | 356 | 36.1% | US$16.42 | US$23.12 |

- In all: 5,009,642 input tokens, 1,809,940 read from the cache and 173,465
  written to it, and 154,037 output tokens (observed in the usage counts).
- The prompt cache made the run about 29% cheaper. Placement, 289 asks, was
  about 30% less (US$14.58 against US$20.72). Naming, 67 asks, was about 23%
  less (US$1.84 against US$2.40).
- The cost was about US$16.42 against the US$45 to 60 stated before the run.
  The replay asked 356 questions for 513 decisions, using a stored answer
  again where a decision's question was one already answered (observed in the
  replay's counts). Why the estimate was this high is not checked.
- The longer recordings read more from the cache, as more asks follow an
  unchanged list of known places (inferred from the shares by length).

## Scoring

### Against the earlier model replay

The 25 Dec recording had been replayed with the model before, in the old
question order. All 11 decisions have the same verdict and place, and the
sheet over the map is listed in every reading where it shows, so L69's fix
holds (checked against the earlier replay's output). Only 2 of the 13
questions have the same hash as before, as the cached order changes the
question's bytes (observed). No other recording had an earlier model replay,
so there is nothing else to score "as before" against.

### Model channel against tree channel

At every decision, the replay also gives the tree channel's verdict.

| Recording | Agree | Differ | Tree undecided |
|-----------|-------|--------|----------------|
| 25 Dec fixture | 9 | 0 | 2 |
| F1 | 9 | 0 | 2 |
| R9 | 41 | 1 | 2 |
| F2 | 93 | 5 | 2 |
| F3 | 106 | 5 | 2 |
| F4 | 108 | 6 | 1 |
| F5 | 107 | 10 | 2 |

Each of the 27 differences was checked against its screenshot:

- 25 are later visits to the stop page or the line page, showing another stop
  or line. The model called each the known page, with high confidence; the
  tree channel called each a new place, with no candidate above its
  threshold. The screenshots show the same layout with other words, and the
  answer key lists Stop 1 to Stop 8 as one page and Line 1 to Line 8 as
  another. The model is right (observed and checked against the answer key).
  The tree channel matches by the words in the tree, so a page that shows
  other data looks new to it (inferred).
- 1, in F4, is the layers card opening over home. The model called it a new
  overlay; the tree channel called it home, with a score of 0.826. The
  screenshot shows the card open, and the answer key lists it as an overlay.
  The model is right (observed).
- 1, in R9 at decision 13, is the real app's Train page, opened after its Bus
  page. The model called it a new screen with medium confidence; the tree
  channel called it the Bus page, with a score of 0.966. The screenshot shows
  the same layout as the Bus page with train lines. Either reading can be
  argued: it is a separate destination of the menu, but its layout is the
  Bus page's, and the model took the stop pages' other data as the same page.
  Not decided here; a labelled real-app recording would settle it.

The resolver kept the model's verdict at every difference (observed), so the
places the replay gives come from the model's answers.

### Against the fixture's answer key

The answer key lists 14 places: home, its Lines tab state, the layers card,
the drawer and the account prompt as overlays, and 9 pages as screens.

- No name appears twice in any recording's places, and each place is one of
  the answer key's (observed in the place lists; at decisions where the model
  and the tree agree, the place was not checked against a screenshot). F1
  stopped before the drawer's pages, and F2 did not reach the Search page; the
  live runs listed the same number of places (inferred from the live claims).
  F5's default switches make Add favourite place open the account prompt, so
  it has no favourite page (checked against the answer key's switches).
- Kinds: the 25 Dec recording, F1, F2 and F4 have every kind as in the answer
  key (observed). In F3, 7 pages, and in F5, 8 pages, were called full-screen
  overlays, each with medium confidence (observed). This is L47: a full-window
  page with a Return button and no app bar can go either way for the model.
  The live explorer has read Android's activity class first since 7765479, and
  on the phone F4 gave every page as a screen (observed, ledger L47) and F5's live run named the stop and line pages screens (observed in the live claims);
  the replay has no activity-manager reading, so it shows the model's call
  alone (checked in code).
- The About page has no name in F2 to F5, as every answer about it broke the
  120-character limit on a state value, at 129 to 162 characters, listing the
  fixture's switches (observed in the answers). This is L50. The live explorer
  asks again with the broken rule named since dd51857; the replay's naming
  question does not ask again, so the replay shows the first answer only
  (checked in code; ledger L76).

### The scoring tool's limits

The run's scoring script counted answer problems only in placement rows, so
the About page's refused naming answers were found by looking at the unnamed
places, not by the count (observed). It also compares the live run's place
labels with the replay's places, which measures nothing useful, as a live
claim names the place a step aims for, not where it arrived. Neither was used
for the verdict.

## Gate F6 verdict

- **The corpus re-asked once in the cached order, with the cache share:** met.
  36.1% of input was read from the cache, at US$16.42 against US$23.12 with
  no cache. "Scoring as before" is met where an earlier model replay exists
  (the 25 Dec recording, 11 of 11 the same). For the other recordings, the
  model's places and verdicts meet the answer key and the screenshots, with
  the two known differences above (L47 kinds and L50 naming), both explained
  by the replay asking without the live explorer's two later fixes. R9's
  decision 13 is not decided.
- **On the F5 replay, the held tap on "Add favourite place", the drawer's
  put-back drags not sent, and a tap outside the drawer on the backdrop:** not
  met as written. The replay tool runs the placement resolver at each recorded
  decision and lists the decisions the explorer recorded; it does not decide
  inputs again, so it cannot show what Rule A would send (checked in code).
  The three are checked by test on the fixture's test-side twin:
  `AHeldTapWithANodeIsPlacedAgainWhereItsControlIsAfterTheSheetMoved`,
  `ADragNeverStartsOnAnOpenDrawerOrItsBackdrop` and
  `TheTapOutsideTheDrawerIsPlacedOnItsBackdropFromTheModelsReading`, with
  their neighbours (checked by test at Phase 2). They are not checked on a
  recording.
- The gate's common items were last run at `7ad1d22`, before this re-ask, and
  are not run again here. No code changed.

The phone round F6 can be read with the first item met. The second item needs
either the phone round itself or a replay that decides inputs again, which is
not built.
