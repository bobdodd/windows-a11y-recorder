# Android long screen fixture

A small installable **Long Screen Fixture** app for stage 3, scrolling, of [Live Android investigation: complete screens and screen understanding](../../docs/architecture/android-screen-understanding-plan.md). Its first screen is a page several screens long that scrolls under fixed bars, with a row of cards that scrolls sideways and a slide show that starts low on the first screen. Three more screens hold a recycling list, a list that loads more without end and a list that comes round to its start. It contains synthetic data only and is separate from the other fixture apps, so their committed test inputs and expected results are unchanged.

It was built before any stage 3 recorder code, so the recorder can be developed against it.

## Build

From a Windows checkout, build it with the existing pinned Android toolchain:

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
& "$env:USERPROFILE\windows-a11y-recorder\scripts\Build-CompanionApp.ps1" -App long-screen-fixture
```

The output is `artifacts\long-screen-fixture-app\output\a11yrecorder-long-screen-fixture.apk` in the checkout, signed with its own key in `%LOCALAPPDATA%\Windows A11y Recorder Build\long-screen-fixture-signing`. The app requests no permissions and makes no network requests.

All four screens are native Views, portrait only, with no androidx libraries, because the build has none. The lists are the framework's `ListView`, which recycles its rows; a `RecyclerView` or Compose list would need libraries this build does not have.

## Fixed bars

Every screen has a dark fixed bar along the top with its heading, and most have one along the bottom with buttons. Both are drawn over the scrolling content, which passes behind them as it scrolls: the content is padded clear of the bars only at its two ends. A focused item can therefore be inside its scrolling container, and so count as on screen to Android, while a bar covers it. This is the case the plan's "focus hidden behind a bar" check is for.

## Long page

The first screen. From top to bottom, under the **Long page** heading and its **Help** button in the top bar:

| Item | What it is | Response |
| --- | --- | --- |
| **Account** | Heading | None. |
| **Edit profile** | Button | Toast "Profile shown". |
| **Email updates** | Check box | Checks and unchecks. |
| **Dark theme** | Switch | Turns on and off; the page does not change colour. |
| **Welcome back...** | Text | None. Its height is set when the screen is laid out, so the slide show below starts at about 70% of the space between the bars on any phone. |
| **Highlights** | Heading | None. |
| **Highlight N of 4** | A coloured card with white text, not a control | Moves to the next of Winter coats, New in store, Gift ideas and Last chance every 4 seconds, fading out and in over about 0.8 seconds. The interval is Android's recommended accessibility timeout for a 4 second base. The card's height is 45% of the space between the bars, so the first screen shows only its top, and the whole show, card and controls, fits between the bars once it is scrolled into view. Slide 2 holds a real **See new items** button, shown only on that slide, whose tap shows the toast "New items shown". |
| **Previous highlight**, **Pause highlights**, **Next highlight** | Three buttons in a row, below the first screen | Previous and Next step the show at once; a moving show then waits its full interval again. Pause highlights stops it and becomes **Play highlights**; a second tap starts it again. |
| **Browse cards** | Heading | None. |
| **Card N of 8** | Eight cards in a row that scrolls sideways, each with an **Open card N** button | Toast "Card N opened". The cards beyond the screen's edge are in the tree, outside the screen. |
| **Recent orders** | Heading | None. |
| **Order 1001** to **Order 1005** | Five clickable rows | Toast "Order N shown". |
| **Delivery** | Heading | None. |
| **Standard delivery**, **Express delivery**, **Collect in store** | Radio buttons in one group | Standard delivery is chosen at the start. |
| **Text size** | Text, then a slider with the same description | Five steps, the middle one set. |
| **Refresh orders** | Image button with a description | Toast "Orders refreshed". |
| **Terms** | Heading | None. |
| Terms box | A grey box 140 dp tall that scrolls by touch, holding eight clauses and a **Read full terms** button at its end | The button shows the toast "Full terms shown". |
| **I have read the terms** | Check box | Checks and unchecks. |
| **More** | Heading | None. |
| **Tap for tips** | A drawn dark button | Toast "Tips shown". |
| **Contact support** | Button | Toast "Support details shown". |
| **Back to top** | Button | Scrolls the page back to its top. |
| **End of page** | Text | None. |

The bottom bar holds **List**, **Feed** and **Loop**, which open the other three screens. Back returns to the long page.

With the bars, that is 34 controls: Help, List, Feed and Loop; Edit profile, Email updates and Dark theme; the slide button and the three show controls; the eight card buttons; the five order rows; the three radio buttons; the slider; Refresh orders; Read full terms and I have read the terms; Tap for tips, Contact support and Back to top.

### Deliberate faults

| Fault | Where | What makes it |
| --- | --- | --- |
| Reached by touch, never by swipe or Tab | **Tap for tips** | The view answers a tap but is hidden from accessibility services and from keyboard focus, so it has no node and no focus stop. |
| A box that scrolls with no scroll actions | Terms box | It scrolls by touch, but its node is not marked scrollable, has no scroll actions, refuses scroll requests and does not scroll when focus moves inside it, so **Read full terms** is out of reach without a finger. |
| A list with no collection information | **Recent orders** | Plain rows in the page's column, with no list or collection information, so TalkBack cannot say a row's place in the list. |
| Focus hidden behind a bar | The top and bottom bars | See Fixed bars. Which items end up covered depends on the phone and on how TalkBack scrolls the page. |
| A slide show that moves by itself, cut by the first screen | **Highlights** | Not a fault in itself while it can be paused, but the first screen shows only the top of the card and none of its controls. |

## Products

Opened by **List**. A recycling list of 50 rows, **Product N of 50: Desk lamp 1** and so on through five kinds, each a clickable row whose tap shows a toast of its words followed by "shown". The bottom bar holds **Sort** and **Filter**, which show toasts. The list has the collection information `ListView` gives it.

## Feed

Opened by **Feed**. A list that never ends. Its items come in three kinds in a repeating order, story, photo, story, tip, with new words each time:

- **Story N: The topic of place**, with a **Read story** button (toast "Story N opened");
- a coloured block described as **Photo of topic in place**, the words **Photo N: place topic** and an **Open photo** button (toast "Photo N opened");
- **Tip N: Visit place early to see its topic.**, text only.

It starts with 12 items. When the list is scrolled to within three items of its end, a **Loading more stories** row with a spinner shows for 1.5 seconds and then 10 more items arrive, without limit. After the items is a footer, **About this feed**, with **Feed help**, **Contact us** and **Privacy** buttons that show toasts; each load pushes it further away, so it can be reached only by scrolling faster than the feed loads or not at all. The bottom bar's **Newest** button returns to the first item.

## Colour cards

Opened by **Loop**. A list that comes round to its start: the same seven cards, **Red card** to **Violet card**, repeat in the same order without end, each a clickable row whose tap shows a toast such as "Red card chosen". The list says it has 2,147,483,647 rows, though only seven are different. It has no bottom bar.

## Expected results

The recorder at 5cfab24 has no scrolling: no stage 3 code is built. The following is **inference** from the plan and the recorder's code, not from a phone run:

- **Only the first screen is planned for.** The model proposes targets from the screen's first picture, so on the long page only what shows between the bars at the start is proposed and tested: Help, Edit profile, Email updates, Dark theme, the top of the slide show and the bars' buttons.
- **TalkBack may scroll the page by itself.** A swipe that moves TalkBack's focus past the last item on screen makes TalkBack scroll the page. The recorder does not yet expect this, so later picture checks may be made against a moved page.
- **The slide show's controls are below the first screen.** They are not in the first picture, so the show's pause, previous and next controls are expected not to be matched, and the show may be listed against WCAG 2.2.2 as having no pause control, wrongly.
- **The three list screens** are each one screen of whatever rows show first.

Once stage 3 is built, the plan's **Done when** for this fixture is the expected result: every target found, each method's result given for every target, focus hidden behind a bar reported, the feed reported as a list that loads more with its footer listed for review, the colour cards mapped once, and the slide show scrolled whole into view before it is watched and tested.
