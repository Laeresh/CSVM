# Career logbook: the career's out-of-mission screens in the chart-table design

**ACTIVE PLAN** (written 2026-11-28). It sits in `docs/`, which by this repo's convention makes it
a live plan. The career branch's "Current status" in PROJECT_CONTEXT.md names it once its first item starts. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan redraws the career's out-of-mission screens in the design the prototype calls D,
"Logbook on the chart". The strategic map lies on a table on every career screen, a brass tab rail
runs across the top, and each tab lays the flight log over the map as a two-page spread. The screens
are authored at 16:9 and use art made for this project, none of the original game's images. The
prototype is `analysis/career-ui-prototype/index.html` (design D of
four); it is the primary source for placement, and its content is placeholder.

The sortie's screens are part of it. Flying a contract rolls a sortie chart out over the strategic
chart with the objectives pinned on it, and the briefing, the flight check with its pilot, plane
and ammunition choices, and the debrief each put one working document beside that chart (the
prototype's "D only" screens). REFIT rolls the plane's blueprint out the same way, with the
mechanic's work order on the clipboard.

The plan builds on the career page split of #429, which is on the career branch
`ccr-8016035e-a2d0lf`, and its work branches from there and stays on the career branch like
all career work. The plan is not only a redraw: the port's four sub-pages dissolve into the Market,
Aircraft and Zeppelin tabs, the market sells fitted aircraft, a plane sells whole, and a Timeline
page is new. Out of scope: Instant Action's custom-plane hangar, which keeps the original 4:3
screen; the Legends acts' briefings, which career phase 6 plays through these sortie screens
(PLAN-career-legends-coop item C22); rolled aircraft fits and worn offers; any economy retune. No item is
drawn from a `backlog` issue. #429 is a prerequisite, not a source, and its state was read in this
session only through its body and the `split-pages` branch at 891a847f3.

## Milestone goal

- The CAREER door opens a 16:9 table: a logbook per gang, then the chart with the chosen gang's log
  in its corner.
- Ten tabs (Chart, Contracts, Hangar, Crew, Market, Aircraft, Zeppelin, Standing, Ledger, Timeline)
  reach every career page by pointer, by cursor and by a previous-tab and next-tab command.
- Every picture on these screens is this project's own art, committed in the repository.
- The log flies in and opens, a leaf turns between tabs, and the chart carries its ambient motion.
- Flying a contract stays on the table: the sortie chart unrolls over the strategic chart, and the
  briefing, the flight check clipboard with its pick sheets and armourer's chit, and the debrief
  are 16:9 screens in own art, over a chapter's world and over a generated one.
- The scrapbook drawing of the career pages is gone, and the career suites pass on the new screens.

No career screen keeps an original 4:3 board: REFIT is the plane's blueprint on the table with the
mechanic's work order beside it (decision 17).

## Decisions (2026-11-28)

| # | Question | Decision |
|---|---|---|
| 1 | Which of the four prototype designs? | **D, "Logbook on the chart"**, with pocket stopwatches for heat and fame whose rim carries a four-colour band, one colour per 25 step. |
| 2 | Which screen shape? | **A wide authored space for the career screens**, so they fill a 16:9 monitor as the prototype does. |
| 3 | What does a window that is not 16:9 show? | **A fixed 1067x600 authored space, letterboxed elsewhere**, as the 800x600 board is today. One layout to design and test. |
| 4 | How do the briefing, flight check, ammunition and debrief appear? | **At 16:9 on the table, in own art, as the prototype's sortie screens.** Every career screen is 16:9, the REFIT hangar included (decision 17). |
| 5 | Whose art? | **Our own, none of the original game's images.** Placeholders rendered from the prototype first, then a Blender scene for the final set, which also renders the opening and the page turn as frame strips. The one picture of the original game's on these screens is the chapter's sheet inside the sortie chart's map window (decision 16). |
| 6 | Which tabs? | **The prototype's ten.** Ammunition and parts go to Market. The market's aircraft go to Aircraft. Selling splits between Market and Aircraft. The zeppelin gets its own tab. Timeline is new. |
| 7 | Where does stripping a plane happen? | **In the Hangar.** A sale on the Aircraft tab sells the plane whole. |
| 8 | Which fit does an aircraft on offer carry? | **The type's stock fit for now.** A rolled fit with worn condition comes later, as a follow-up issue. |
| 9 | How do the scrapbook pages give way? | **Build beside, switch at the end.** The new screens grow behind a launch flag, the CAREER door switches once all tabs and flow pages are in, and the scrapbook drawing is deleted in one commit. |
| 10 | How does the gang roster look? | **A logbook per gang on the table**, plus a blank one for a new gang. Picking one slides the chart in and sets the book in its corner. |
| 11 | How does a pad or keyboard change tab? | **A previous-tab and next-tab command** (LB and RB, Page Up and Page Down) from anywhere on a career screen, and the tabs are also rows the cursor can walk to. The step wraps round: RB on Timeline goes to the Chart, LB on the Chart to Timeline (the user's call, landed with B14). |
| 12 | How does a sortie brief? | **A sortie chart unrolls over the strategic chart**, held by the two stopwatches, with the objectives and known threats pinned on it and one working document beside it. The rail shows the sortie's steps: Chart, Briefing, Flight check, Launch. |
| 13 | How does the flight check choose pilots and planes? | **On a clipboard.** The top sheet is the four seats with LAUNCH under it, so an unchanged flight launches from the first sheet. A seat's pilot or plane lifts that sheet to a pick list, and a pilot or plane that already has a seat swaps places. |
| 14 | Where is ammunition chosen? | **On the armourer's chit, a sheet of the same clipboard**, reached from a seat's load. One row per mount, whose only choice is its load. The list under the rows shows what the hold has for the focused mount; left and right, or a picked line, change the load, and one action puts a rocket on every hardpoint. |
| 15 | How does the debrief look? | **The same sortie chart, stamped** met or missed at each objective, with the after-action report beside it. |
| 16 | What does the sortie chart's map window show? | **The sortie's own map picture inside our paper frame**: a chapter's original sheet picture, loaded from the game's data at run time as today's briefing loads it, a generated world's rendered map, and in career phase 6 a campaign mission's sheet with its original briefing text. The pins are drawn by the page through the window's world rectangle. |
| 17 | How does REFIT look? | **The plane's blueprint unrolls over the chart**, a top view with a pin on the engine, each gun slot, the armour, the hardpoints and the paint. The clipboard's top sheet is the mechanic's work order: each slot, what is fitted, the change, its hours and cost, and the plane's weight after the work, with READY TO PURCHASE and CANCEL PURCHASE. A slot lifts that sheet to the parts the hold has for it, to the armour and hardpoint presses, or to the paint. |
| 18 | Where do the blueprint's plane and pins come from? | **From the plane's own model**, the one the original hangar already shows as a turnable 3D model under Enhanced, seen from above. The pins are the model's markers put through the same camera: firepoints for gun slots, pylons for hardpoints. The engine's pin comes from a small per-airframe table, since some planes carry the engine at the back. No layout file per plane. |

## Ground rules

- **Original-game data drives everything.** Read the reader/compiled JSON before writing a handler;
  never guess a value. Inventing content is the mistake this project makes most often.
- **Evidence is a lead to verify, not a finding to implement.** Confirm every claim against the
  data/code before building on it; **a correct disproof that lands no code is a success here**, not a
  failure. Mark each item's Evidence with its confidence (traced-to-code / direction-sound-magnitude-
  TUNE / lead-only).
- **`PROJECT_CONTEXT.md` + the module's entry in `docs/architecture/<Namespace>.md` (plus its index
  bullet in `docs/architecture.md`) / `docs/formats/` are updated in the same turn** as each landed
  item; a landed item gets its record in the landing commit's message and its issue is **closed**. New decodes land with their `docs/formats/` page.
- **Read `docs/verification.md` before measuring anything**, the instruments here mislead; cite the
  rule that bites per item.
- **Verify against a full 8-chapter `--freecam --chapter=<X>` regression** (zero errors, same
  mesh/node counts unless the change is meant to add coverage) plus a targeted capture at the
  location the report came from.
- **Read the module's entry in `docs/architecture/<Namespace>.md` (found through the index in
  `docs/architecture.md`) before modifying it,** then the comments on the members you touch; dead
  ends are in the landing commits (`git log --grep=<ID>`), so search those before re-chasing one.

## Checklist

Statuses: ☐ open · ◐ in progress · ☑ done · ❌ closed/disproven. **Keep this in sync as items land.**

### Wave A, the board's groundwork

1. ☑ Size the wide authored space
2. ☑ A board carries its authored width
3. ☑ The open log draws over the chart's notes
4. ☑ Previous-tab and next-tab commands

### Wave B, placeholder art and the first frame

11. ☑ Placeholder art rendered from the prototype
12. ☑ The logbook chrome and the launch flag
13. ☑ The chart at 16:9
14. ☑ The chart hub
15. ☑ Contracts spread and the first look check

### Wave C, the pages

21. ☑ Hangar spread, with stripping
22. ☑ Crew spread
23. ☑ Market tab: ammunition and parts
24. ☑ Aircraft rules: stock fit on offer, whole-plane sale
25. ☑ Aircraft tab
26. ☑ Zeppelin tab
27. ☑ Standing spread
28. ☑ Ledger spread
29. ☑ Timeline spread
30. ☑ Salvage spread
31. ☑ Gang roster: a logbook per gang
32. ☑ The sortie frame: the sortie chart on the table
33. ☑ Briefing on the sortie chart
34. ☑ Flight check: the roster clipboard and its pick sheets
35. ☑ The armourer's chit: ammunition types
36. ☑ Debrief on the stamped chart
37. ☑ Refit: the blueprint and the work order
38. ☑ Market economy: packages, no salvage mark
39. ☑ The Market spread redrawn on the prototype's table

### Wave D, the changeover

41. ☑ Switch the CAREER door and delete the scrapbook drawing
42. ☑ File the follow-up issue

### Wave E, final art and motion

51. ☑ The Blender scene and the final stills
52. ☐ Flat motion: the log's flight, the notes, the hands, the chart
53. ☐ The opening and the page turn as frame strips
54. ☐ At-the-controls batch

### Wave F, the first E54 run's fixes

61. ☑ The new-gang logbook's frame rate
62. ☑ The Chart on a pad, and the travel pin
63. ☑ The port tag: skulls, a crane, day or days
64. ☑ Region and nation names on the chart
65. ☑ The moored note: FLY, standing orders, an ambush's raid
66. ☑ Smoother strips: more frames
67. ☑ CREW: crashes in the statistics, a tooltip on traits
68. ☑ Refit: the leave dialog and the paint page
69. ☑ B or Esc on the Chart asks, then returns to the roster shelf
70. ☑ The pad rule: A on a list focuses the page's action, B returns
71. ☑ STANDING without tooltips, LEDGER summed and plain
72. ☑ The briefing names its objectives, employer and target

### Wave G, the second E54 run's fixes

81. ☑ Skulls for threat on CONTRACTS and the briefing
82. ☑ Use rockets turns off again
83. ☑ The relaunch pick: the countdown, the cursor, A, one relaunch
84. ☑ Salvage rarer: munitions first, airframes seldom
85. ☑ No questions only on jobs that raise heat
86. ☑ Morale reworked
87. ☑ The glidebomb's model, its fall and a target marker
88. ☑ STANDING trimmed
89. ☑ CONTRACTS' focus: the offer, its terms, ACCEPT, FLY
90. ☑ A pin on every recon checkpoint
91. ☑ The loading and pause screens name the sortie
92. ☑ Recon flyable: the enemy farther, a leash, a warning, checks at the ground
93. ☑ The client escort: the hull in danger, either win, "No gasbag lost"
94. ☑ THE JOB's lines do not overlap

## Dependency and parallelism notes

#429's page split is on the career branch. A1 blocks A2, and A2 blocks
B12 and everything after it. A3 and A4 are independent of A2 and of each other. B11 needs only the
prototype and can run first or beside wave A. B12 → B13 → B14 → B15 is a chain, and B15's look check
gates wave C. The wave C pages each need B12 and A3; C24 blocks C25. C32 also needs B14, whose
stopwatches it moves, and blocks C33 to C36; C34 blocks C35, whose chit is a sheet of C34's
clipboard; C36 blocks C30; C37 needs C32's frame and C34's clipboard; C38 blocks C39. Wave D needs all of wave C. E51
needs B11's slot list and can run beside wave C; E52 and E53 need B14 and at least one landed page;
E54 is last.

File contention: every page registers with the new screen module, so one owner holds that file while
pages run in parallel and each page agent owns its own page and content files. C24 edits
`Session/Career/Market.cs` and no page; C23 and C25 both read the market's content and must not run
before C24's interface is settled. B11 and E51 write the same art slots and never run together.

---

# Wave A, the board's groundwork

## A1 ☑ Size the wide authored space

**Landed.** A board carries its own authored width: 800 by default, 1067 for a career screen.
Three readers take it: the view that draws the board, the Original presentation that maps the
pointer into it, and the theater screen that sizes its quad around it. Every other use of the 800
space is the 4:3 space by definition and stays. A board that leaves the width at 800 goes through
exactly today's arithmetic, so no 4:3 board moves.

*Uses that follow the board's own size, changed by A2:*
- `UI/Boards/ComposedBoardView.cs:433-438`, the draw's fit and, under a stereo root, the grounded
  board rect; `:807`, the moving layer's fit; `:1107-1108`, the hint band's width. Of the other 18
  `BoardFit` lines in the file, 17 are helper parameters that take the draw's fit and `:15` is the
  class comment; none changes.
- `UI/Menu/Original/OriginalPresentation.cs:972-973` with `:1010-1020`, the pointer of every
  Original menu screen, the career's included, mapped into authored pixels; `:1286-1287`, the hangar
  plane preview's render size (scale only).
- `UI/Boards/ComposedBoard.cs:514-541`, the board, which gains the width;
  `UI/Menu/Original/BoardLayers.cs:12-37` and `OriginalShell.cs:1252-1253` with `:1287-1288`, where
  a screen module composes into the layers and the shell builds the board from them.
- `Display/TheaterLayout.cs:50` (`SurfaceScale`), `:53-57` (`SurfaceSize`), `:61-62` (`SizeM`), and
  through `SizeM` `Hit` (`:99`) and `PointAt` (`:109`); `Display/TheaterScreen.cs:120-121` (`Build`),
  `:189-190` (`Hit`), `:222-229` (the resize trigger in `Refresh`) and `:444-462` (`Resize`).

*Uses that follow the board's size but belong to later items (no 4:3 board reaches them wide):*
- `UI/Menu/Original/CareerChrome.cs:176`, the scrapbook's corner plaques, replaced by B12's chrome and
  deleted by D41.
- `UI/Menu/Original/OriginalSeats.cs:136`, the seat strip at the top right, drawn on the seat plane
  picker, Instant Action and the wrap-up, not on a career page.
- `UI/Menu/Original/OriginalWidgets.cs:78-80`, a pane centred in the 800 space, called only by the
  hangar and Instant Action.
- The shell's messagebox (`OriginalShellDialog.cs`) stands where the campaign layout's dialog chrome
  puts it in the 800 space, so over a wide board it sits 133 px left of centre. B12 decides it.
- `Launch/MenuAudioService.cs:229-232`, the briefing's caption area, C33's.

*Uses that are the 4:3 space by definition, left alone:*
- `Display/BoardFit.cs:16` and `:20`, the two constants, which keep their meaning;
  `Display/ChromeType.cs:11` and `:19`, height only.
- `Display/TheaterLayout.cs:25-26` (`CutsceneSize`), `:66-76` (`CutsceneRect`) and `:79`
  (`RowsPerDegree`, height only): a cutscene is a 4:3 film and never plays over a career board.
- `UI/Boards/AuthoredPointer.cs:32-35`. Its only callers are the race and pause boards
  (`OriginalRaceBoard.cs:336`, `OriginalPauseBoard.cs:217`); the career's pointer is the Original
  presentation's, above.
- `UI/Screens/CinemaScreen.cs:249-251`, `LoadBoard.cs:413`, `LoadScreens.cs:492`,
  `PausePreferences.cs:197-198`, `PauseScreens.cs:358`, `BootSequence.cs:163` and `:165`;
  `UI/Menu/Original/OriginalCredits.cs:173-174`, `OriginalGameOptionsPage.cs:940` and
  `OriginalWrapupScreen.cs:117`.
- Comments only: `UI/Boards/SeatStrip.cs:10`, `UI/Menu/MenuCommands.cs:27`.
- The 123 suite lines (21 files under `CSVM/src/Testing/`) and the 44 unit-test lines (5 files under
  `CSVM.Tests/`) place pointers and expectations through the 800 fit of 4:3 boards and stay valid
  with the default.

*The mechanism.* `BoardFit` gains `WideWidth = 1067` and a `For(width, height, authoredWidth)`
overload whose default is `AuthoredWidth`. `ComposedBoard` gains `AuthoredWidth { get; init; }`,
default 800, so none of the eleven `new ComposedBoard(` sites changes. `ComposedBoardView` gains one
`Fit` member, the window's fit for the board it shows, which its draw, its moving layer and its hint
band read, and which `OriginalPresentation` reads for the pointer and the plane preview in place of
its own `BoardFit.For`. The pointer then maps through the board drawn last frame; on the frame a
screen changes shape one pointer reading maps through the old board, which the next frame corrects.

*The fit rule (A2's trap).* A fit on 1067 is wrong. 1067 is wider than 16:9 at 600 rows
(1066.67), so `min(w / 1067, h / 600)` is limited by the width at every 16:9 window: 1.79944 instead
of 1.8 at 1920x1080, 1.19963 instead of 1.2 at 1280x720, which samples the art on a different grid
from the 4:3 board and leaves a bar of 0.11 to 0.34 px. The wide fit scales on the exact 16:9 of
the board's 600 rows, `min(w * 9 / 9600, h / 600)`, and centres a 1066.67-wide rect. Computed this
way the scale equals the 4:3 board's bit for bit at 1280x720, 1600x900, 1920x1080, 2560x1440,
3200x1800, 3840x2160, 5120x2880 and 7680x4320 (checked in single precision), and also at 1366x768,
whose window is a hair wider than 16:9. Dividing by a rounded 1066.6666f instead gives 1.8000001 at
1920x1200, a different scale. The 1067th column overhangs by a third of an authored pixel and the
window clips it, so the career art keeps its content left of x = 1066.

*The VR theater needs a wider quad.* A stereo layout is one eye's render target, narrower than 4:3
(the stand-in eye is 640x720 and a headset eye 3072x3264, `CSVM.Tests/TheaterLayoutTests.cs:16-17`),
so a board fits it by width. At today's quad, sized for the 800 board (`TheaterLayout.cs:61-62`), a
1067 board draws at three quarters of the 4:3 board's scale: 1.15 m tall instead of 1.53 m (about
26 degrees instead of 34), 2.04 m wide, and 900 surface rows for its 600, 1.5 texels per authored
pixel, which puts nearest-sampled art on fractional texels. `SurfaceScale`, `SurfaceSize` and `SizeM`
therefore take the board's width (default 800). With 1067 the board stands 1.53 m tall and 2.72 m
wide, 57 degrees across at 2.5 m, every authored pixel two texels (surface 2133x2267 on the headset
eye, 2133x2400 on the stand-in). `TheaterScreen.Build` takes a `Func<int>? boardWidth` beside
`cutscene` and `interocular`, `Refresh` resizes when the layout or the width changes, and
`Launch/Launcher.cs:821-827` passes the Original presentation's board width through
`_menu.Host?.Active is OriginalPresentation`, the reach `Launcher.cs:861` already uses. Display
names no UI type. The surface is reallocated when the menu changes between a wide screen and a 4:3
one, which is at a screen change.

*How the career reaches the wide path.* `BoardLayers` gains a settable `AuthoredWidth`, default
800, and `OriginalShell.cs:1287` hands it to the board. A screen module sets it in its `Compose`
(`OriginalShell.cs:1253`), so B12's logbook router sets 1067 and every campaign, Instant Action,
options, hangar and scrapbook career screen leaves it at 800.

**Verified.** A grep for `BoardFit` over `CSVM/` on lb-a1 (the career branch at 7c305c09e) counts
186 lines in 43 files, the plan's count: 63 lines in 22 files outside `CSVM/src/Testing/` and 123
lines in 21 suite files; `CSVM.Tests/` adds 44 lines in 5 files. Every one of the 63 non-test lines
was read and sorted above, and a grep for the literals 800 and 600 under `UI/`, `Display/` and
`Launch/` finds no second copy of the space. The callers of `AuthoredPointer.Of`,
`TheaterLayout.SurfaceScale`, `SurfaceSize`, `SizeM` and `CutsceneRect`, and the eleven
`new ComposedBoard(` sites were grepped too. The fit numbers were computed in single precision for
the window sizes named.

**Original approach (kept for reference).**

**Goal.** A written answer, in this item's Landed text, to how a career board gets a 1067x600
authored space while every other board keeps 800x600: the mechanism, the list of code that changes,
and what the VR theater does with a wide board.

**Evidence (confidence: traced).** The fit is one fixed rectangle. `CSVM/src/Display/BoardFit.cs:16`
and `:20` hold `AuthoredWidth = 800` and `AuthoredHeight = 600` as constants, and `For` at `:24`
centres that rectangle in the viewport. `BoardFit` is named 186 times across 43 files (a grep count
on `split-pages` at 891a847f3), 22 of them in `UI/Boards/ComposedBoardView.cs`, 8 in
`Display/TheaterLayout.cs` and 2 in `UI/Boards/AuthoredPointer.cs`; most of the rest are suites. The
cost of the change was not sized in the session.

**Approach.** Read every non-test use of the two constants and of `BoardFit.For`, and sort them into
"follows the board's own size" and "is the 4:3 space by definition". Propose the smallest mechanism,
expected to be an authored width on `ComposedBoard` that the view, the pointer and the theater read.
Write nothing but the finding.

**Model recommendation.** Opus: the finding reads the renderer, the pointer and the VR theater
together and has to catch a sub-pixel fault in the fit.

**Verify.** The finding names each changed file and each file left alone, and A2 can be estimated
from it. The theater does not show a 16:9 board well at its current quad: the board fits a stereo
layout by width, so it draws at three quarters of the 4:3 board's height and on 1.5 texels per
authored pixel. It needs a quad sized from the board's width (the Landed text, "The VR theater").

**⚠ Traps.** The constants' own comments say every campaign background is exactly 800 wide and that
the plaques only sit on the bottom edge at 4:3, so a global change to the constants is wrong. Keep
the height at 600 so authored text and art sizes carry over (decision 3).

## A2 ☑ A board carries its authored width

**Landed.** A board carries its authored width, 800 by default and 1067 for a career screen, and
the view, the Original presentation's pointer and the VR theater read it. Every 4:3 board goes
through today's arithmetic. By file:
- `Display/BoardFit.cs`: `WideWidth = 1067` and `For(w, h, authoredWidth)`. 800 returns the
  two-argument fit unchanged; 1067 scales on `min(w * 9 / 9600, h / 600)` and centres a
  `scale * 9600 / 9` wide rect; any other width throws.
- `UI/Boards/ComposedBoard.cs`: `AuthoredWidth { get; init; }`, default 800, so no
  `new ComposedBoard(` site changes.
- `UI/Boards/ComposedBoardView.cs`: `BoardWidth` (the shown board's, 800 with none) and `Fit`, read
  by the draw (with the grounded stereo rect), the moving layer and the hint band.
- `UI/Menu/Original/BoardLayers.cs`: a settable `AuthoredWidth`, default 800, which
  `OriginalShell.Compose` hands to the board. No screen module sets it yet; B12's router will.
- `UI/Menu/Original/OriginalPresentation.cs`: the pointer and the hangar plane preview read
  `_view.Fit`; `BoardWidth` for the launcher; `DebugWideBoard`, which rebuilds the composed board at
  1067 with a frame overlay (magenta top and bottom, green sides, 4 authored px).
- `Display/TheaterLayout.cs`: `SurfaceScale`, `SurfaceSize`, `SizeM`, `Hit` and `PointAt` take a
  board width, default 800. `Display/TheaterScreen.cs`: `Build(..., Func<int>? boardWidth)`,
  `BoardWidth`, a resize when the width changes, the width into `Hit`, and a `PointAt(uv)` that
  `UI/Boards/TheaterPointer.cs` now draws its beam end through. `Launch/Launcher.cs` passes the
  Original presentation's `BoardWidth` while no flight is live and 800 in flight, so a pause or
  results board raised in flight never takes the size of a career board the menu last showed.
- `Spec/LabSpec.cs` parses `--debug-wide-board`, `Launch/ProcessMenu.cs` hands it to the
  presentation, and `docs/cli.md` has its bullet and index token.
- Tests: `CSVM.Tests/BoardFitTests.cs` (the wide scale equals the 4:3 scale with `Assert.Equal` on
  the floats at the nine 16:9 sizes A1 lists, 1366x768 included, origin 0 at the exact ones and
  under half a pixel at 1366x768; 60 px bars at 1920x1200 and 150 px at 1600x1200; the 800 overload
  unchanged; 1:1 with no area; another width refused) and two wide cases in
  `CSVM.Tests/TheaterLayoutTests.cs` (two texels a pixel, surfaces 2133x2400 and 2133x2267, 1.53 m
  tall, 2.72 m wide, a hand ray through `PointAt` returning its point).
- Docs: the `BoardFit`, `TheaterScreen` and `TheaterLayout` entries in
  `docs/architecture/Display.md`, the `ComposedBoard` and `ComposedBoardView` entries in
  `docs/architecture/UI.md`.

*The goldens.* `menu-original-flag` and `menu-original-xr-sim`, captured alone through
`RunProbe.ps1` with each shot's manifest arguments plus `--frames=120 --screenshot=`, print
`71b76771dfccbedf890f62b496c66d57` and `a7c752703699b0cce5170bf3a0a95b57`. Neither is the manifest's
pin (`a08b627a5213e1b21b348982e3b05e00`, `a848f72435d1dec06106bd80cee6c21a`), but the same two runs on the career branch's tree without A2 (the
diff reverse-applied, rebuilt, then re-applied) print the same two hashes, on the manifest's GPU
(RTX 5080 / 1.4.357). A2 moves neither shot; the release-tier pins were already stale on the
career branch. With `--debug-wide-board` added the two shots print `3e48a23bcde10024501afe829cec0c11` and `39444899094fa6e7b88e347b83109d19`, so
the wide path can move them.

*The wide captures* (`--menu --presentation=original --debug-wide-board --det --mute
--frames=120`): at 1920x1080 the frame's magenta runs from row 0 to row 1079 and its green from
column 0 to column 1919, no bars; at 1920x1200 the board spans rows 60 to 1139 under 60 black rows
each side, columns 0 to 1919; at 1600x1200 rows 150 to 1049 under 150-row bars, columns 0 to 1599.
The 800-wide backdrop film ends at x = 800, and right of it is the view's black ground, since no
4:3 screen carries art there. Under
`--xr-sim` the theater logs `layout 640x720 drawn at 2133x2400, screen 2.72x3.06 m` against the 4:3
board's `1600x1800, screen 2.04x2.295 m`. The captures are in the orchestrator's
`.scratch/logbook/captures/A2/`, with the xr-sim one.

**Verified.** The complete battery on the career branch at 373bd3240, which holds every item from A2 to B15, passed in 295.7 s: units 9676 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** A board composed at 1067x600 fills a 16:9 window edge to edge, letterboxes on other
shapes, and maps the pointer correctly; every existing board draws exactly as before.

**Evidence (confidence: traced).** Rests on A1's finding, which traces every use with its line.

**Approach.** Implement A1's mechanism. Default every existing board to 800x600 so no caller
changes. The files and the rough lines:
- `Display/BoardFit.cs`: `WideWidth = 1067` and `For(w, h, authoredWidth = AuthoredWidth)`, the wide
  fit on the exact 16:9, `min(w * 9 / 9600, h / 600)`, centring a 1066.67-wide rect; the 800 path
  is today's arithmetic, untouched (about 15 lines).
- `UI/Boards/ComposedBoard.cs`: `AuthoredWidth { get; init; } = BoardFit.AuthoredWidth` (4).
- `UI/Boards/ComposedBoardView.cs`: a `Fit` member read at `:434`, `:437`, `:807` and `:1108` (10).
- `UI/Menu/Original/BoardLayers.cs`: a settable `AuthoredWidth`, default 800 (3);
  `OriginalShell.cs:1287`: hand it to the board (2).
- `UI/Menu/Original/OriginalPresentation.cs`: `_view.Fit` at `:973` and `:1286`, and a `BoardWidth`
  the launcher reads (6).
- `Display/TheaterLayout.cs`: a board-width parameter, default 800, on `SurfaceScale`,
  `SurfaceSize`, `SizeM`, `Hit` and `PointAt` (12); `Display/TheaterScreen.cs`: `Func<int>?
  boardWidth` on `Build`, resize on a width change, the width into `Hit` and `PointAt` (15);
  `Launch/Launcher.cs:821`: pass `_menu.Host?.Active is OriginalPresentation o ? o.BoardWidth :
  BoardFit.AuthoredWidth` (2).
- A capture aid, `--debug-wide-board`: the Original presentation's screens compose at 1067 with a
  coloured frame of fills on the board's four edges, so a capture shows where the board ends. It is
  parsed beside the other `--debug-*` capture aids, with its `docs/cli.md` bullet (about 25).
- Tests: a new `CSVM.Tests/BoardFitTests.cs` (the wide scale equals the 4:3 scale exactly at the
  16:9 sizes A1 lists, origin 0 there; 60 px bars at 1920x1200 and 150 px at 1600x1200; the 800
  default is unchanged), and wide cases in `CSVM.Tests/TheaterLayoutTests.cs` (two texels per
  authored pixel, 1.53 m tall, 2.72 m wide; the 800 cases untouched). About 80 lines.
- Docs: the `BoardFit`, `TheaterLayout` and `TheaterScreen` entries in `docs/architecture/Display.md`
  and the `ComposedBoard`/`ComposedBoardView` entries in `docs/architecture/UI.md`.

In all about 12 code files and 100 lines of code, 80 of tests, and four doc entries. The theater
part (three files, about 30 lines) can split into its own item if A2 runs long; the flat screen
does not depend on it.

**Model recommendation.** Opus: the change is bounded and traced, but it touches the shared board
renderer and the VR theater, and its proof rests on judging goldens and an exact float rule.

**Verify.** The menu goldens of the 4:3 boards are unchanged. A test board at 1067x600 is captured
at a 16:9, a 16:10 and a 4:3 window size and shows no bars, thin top and bottom bars, and larger top
and bottom bars. The menu goldens are not suites: they are the release-tier shots
`menu-original-flag` and `menu-original-xr-sim` in `analysis/goldens/manifest.json`, both captured
at 1280x720, frame 120. Each is reproduced alone with the shot's own arguments through
`RunProbe.ps1` (`--frames=120 --screenshot=` is what `RunTests.ps1:1784` adds), and its
`shot pixmd5=` line must match the manifest's hash; `RunTests.ps1 -Release -SkipUnits -SkipEngine`
runs every golden when the orchestrator wants them all. The same two shots with
`--debug-wide-board` added must move, which shows the wide path can change them. The captures, with
`$env:CSVM_DATA_ROOT = "Z:\CSVM"` set in the same call:
`foreach ($r in '1920x1080','1920x1200','1600x1200') { & <worktree>\scripts\RunProbe.ps1 -Resolution $r --menu --presentation=original --debug-wide-board --det --mute --frames=120 --screenshot=<worktree>\.scratch\wide-$r.png }`
Expected: no bars at 1920x1080, 60 px bars top and bottom at 1920x1200, 150 px at 1600x1200, and
the frame's right edge at the window's last column. Targeted suites: `-Filter menu-original`,
`-Suite theater-screen`, `-Suite theater-cutscene`, `-Filter xr-pointer`, `-Filter pause` and
`-Filter career`, and the units `BoardFitTests`, `TheaterLayoutTests` and `ComposedBoardTests`.

**⚠ Traps.** `ComposedBoardView` samples nearest (`ComposedBoardView.cs:134`), so the wide board's
scale at a 16:9 window must stay what the 4:3 board's is at the same window height. An unchanged
golden is not evidence unless the wide path was seen able to change one.

## A3 ☑ The open log draws over the chart's notes

**Landed.** Both approaches in one: `BoardPanel` carries every layer a board does, and
`BoardLayers.AddPage` wraps a page's own `BoardLayers` as one panel. A page laid over a screen
covers all of the screen's layers, its text included, and a dialog or open list added after it
covers the page. No career screen uses it yet; B12's router and C32's sortie sheet will. By file:
- `UI/Boards/ComposedBoard.cs`: `BoardPanel` gains `Backdrop`, `Strokes`, `Notes` and `Plaques` as
  init properties defaulting to empty, so none of the existing `new BoardPanel(fills, pictures,
  lines)` sites changes. `BoardPanel.InDrawOrder` yields its shapes in the board's layer order
  (backdrop, fills, pictures, strokes, lines, notes, plaques), and `ComposedBoard.InDrawOrder` yields
  the board's own layers as one panel, then each overlay's.
- `UI/Boards/ComposedBoardView.cs`: `_Draw` draws shape by shape through `InDrawOrder`, replacing the
  ten per-layer loops, so the renderer and the tested order cannot disagree. For an existing board
  the order is the one it had: the board's seven layers, then each overlay's fills, pictures and
  lines. `HasCaret` and `ForgetHeld` read the same sequence, so a held picture on a laid page keeps
  its texture between shows.
- `UI/Menu/Original/BoardLayers.cs`: `AddPage(page, dim)` adds a full-board black fill at `dim`
  opacity when `dim` is over 0, then the page as one panel, then the page's own overlays.
- `UI/Menu/Original/OriginalShell.cs`: `OriginalRow.Cover(key, x, y, w, h)`, a disabled row marked
  `Covers`, and `OriginalRow.HitTest`, the shell's hit test moved onto the row type unchanged except
  that a hit on a cover answers -1. A page lists the cover after the screen's rows and before its
  own, so a press on the page that misses its rows stops there. A cover is never a cursor stop,
  since it is disabled, and a click on it still closes an open drop-down as a click off the list
  does.
- `UI/Menu/Original/PageOverlayProbe.cs` (new, with its `.uid`): the test board. Five paper notes on
  the 1067-wide table, one wholly under the log and one across its left edge, the log laid over
  them with dim 0.6, its own lines, list note and plaque, and a dialog panel over both. `Rows` lists
  the notes, the log's cover and the log's plaque.
- `Spec/LabSpec.cs`, `Launch/ProcessMenu.cs`, `UI/Menu/Original/OriginalPresentation.cs`:
  `--debug-page-overlay` shows the probe board in place of every screen, with the paper palette and
  the plaque strip the scrapbook career uses (`FlightCheck`'s `FC_B_CHANGEPLANE`). `docs/cli.md` has
  its bullet and index token.
- Tests: `CSVM.Tests/PageOverlayTests.cs`. A board with no page draws its seven layers and then its
  overlays in today's order; on the probe board every note's title, list and plaque comes before
  the log's paper and the dialog after the log's title; `AddPage` dims the whole wide board, then
  lays the page's backdrop and plaques, then the page's own overlay; a press under the log at the
  half-covered note's hidden part, or on the wholly covered note, answers -1, its visible part
  answers that note, and the log's plaque answers itself.
- Docs: the `ComposedBoard`, `ComposedBoardView`, `OriginalShell` and `BoardLayers` entries and a new
  `PageOverlayProbe` entry in `docs/architecture/UI.md`, and its index bullet in
  `docs/architecture.md`.

*Constraints for the pages that use it.* The wheel over a list window (`OriginalShell.WheelList`)
and a slider's grab (`SliderControl`) read their own areas and see no cover, so a page leaves a
screen list or slider under it out of its rows; the hub's note rows are the router's choice. A
marquee line on a laid page scrolls, but its clock restarts only on the board's own lines
(`ComposedBoardView.MarqueeText` was left alone, so no existing board's marquee timing moves). A
suite that finds text by reading `ComposedBoard.Lines` sees none of a laid page's lines; it reads
`InDrawOrder()` instead.

*The capture* (`.scratch/logbook/captures/A3/page-overlay-1920x1080.png` in the orchestrator's
worktree): the four side notes show their titles, text and NOTE plaques dimmed; the half-covered
note's text stops at the log's edge; nothing of the covered note's title, list or plaque shows on
the log's pages; the log's headings, list and ON THE PAGE plaque draw over clean paper; and the
dialog draws over the log and its spine.

**Verified.** The complete battery on the career branch at 373bd3240, which holds every item from A2 to B15, passed in 295.7 s: units 9676 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

*The chart under every spread.* The user asked: "did we not decide that the chart stays visible behind
the logbook other elements openened above ?" The spreads had drawn bare table under the log. Now
`OriginalLogbookScreen.Compose` lays `CareerChartPage.ComposeUnder` under every spread before the log:
the map sheet with its nations, cities and the moored zeppelin, then the telegram, the notes, the
stopwatches, the moored note and the closed log, all dimmed by the log's veil, their text under the
log covered by its pages. The picked port is neither ringed nor tagged there, since TRAVEL cannot be
pressed through the log. No row of the chart is listed on a spread, so its paper takes no press or
focus. The Chart tab, the refit, the sortie frame and the roster shelf draw as before. Tests in
`OriginalLogbookTests`: `ASpread_LaysTheChartsSheetUnderTheLog_DimmedByItsVeil`,
`ASpread_LaysTheChartsNotesAroundTheLog_AndNoneOfTheirTextOverIt`,
`ASpread_ListsNoRowOfTheChart_SoItsPaperTakesNoPress`; the page-line helper reads from the log's
paper on. Captures in `.scratch/logbook/captures/chart-behind/`.

**Verified.** On the branch: `-Filter career` passed (units 9736, 27 engine suites, 14 goldens hash-identical), `-Filter menu-original` 36 and `-Filter menu` 46 engine suites; the captures show the dimmed chart around the log with no chart text on its pages. The complete battery on the career branch at a5bcce222 passed in 391.0 s: units 9736 passed (6 skipped), engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

*A click beside the log closes the spread.* The user asked: "What does clicking beside the logbook above the
chart do? Does it close it and goes back to the chart?" The user's call: "Close to the chart". A click on no
row reaches the router's `CloseDropdown`, which still first lets the page put an open sheet away (`ClickOff`:
the Crew spread's personnel file, the Aircraft spread's full-deck question). When the page closed nothing, a
click on a spread (a tab past the Chart whose `Spread` holds, so not a refit) outside the log's leather closes
the spread onto the Chart, as Back does. The shell hands `CloseDropdown` no point, so the router reads the
host's `Pointer`, the pointer's authored position the shell set that frame, against `LogCover`'s rectangle. A
click on the log's bare paper is a cover hit, which the shell reads as no row, and stays on the spread. On the
Chart a click off leaves nothing, and the sortie screens and the roster keep their own rule. Tests in
`OriginalLogbookTests`: `ASpread_ListsNoRowOfTheChart_SoAPressBesideTheLogClosesTheSpreadOntoTheChart` (a
press on the telegram left of the log, or on the closed log's part right of it, presses nothing of the chart's
and lands on the Chart) and `AClickOffTheLog_PutsASheetAwayFirst_ThenClosesTheSpread_ButOnItsPaperOrOnTheChartLeavesNothing`
(a click on no row of the Chart keeps the career open; a click on the paper keeps the Crew spread; with a
personnel file open, the first click off the log puts it away and the second closes the spread).
**Verified.** On the branch `-Filter menu-original` passed (units 9738, 36 engine suites, 14 goldens hash-identical) and `-Filter career` 27 engine suites, engine errors clean; the logbook units passed 121 after the last change. The complete battery on the career branch at 262699e48 passed in 275.9 s: units 9747 passed (6 skipped), engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** With the log open, the chart's paper notes and their text stay visible, dimmed, around
the log, and none of their text shows through the log's pages.

**Evidence (confidence: traced).** A board draws its layers in a fixed order with all text over all
pictures (`CSVM/src/UI/Menu/Original/BoardLayers.cs`, the eight lists). The one thing drawn over a
finished screen is a `BoardPanel`, which carries fills, pictures and lines
(`CSVM/src/UI/Boards/ComposedBoard.cs:509-512`) and no plaques, strokes or list notes.

**Approach.** Compose an open log as an overlay over the hub: either widen `BoardPanel` to the
layers a page needs, or have the shell wrap a page's own `BoardLayers` as a panel. Pick whichever
leaves dialogs and open drop-downs drawing over the log. If neither is cheap, the fallback is to
hide the notes while the log is open, which changes the look the prototype showed.

**Model recommendation.** Opus: the change is small, but it runs through the renderer every board
draws with and the shell's pointer, and its proof is an order argument over every existing board.

**Verify.** A capture of the chart with the log open shows the notes at the log's sides and clean
pages; a dialog raised on a log page draws over the log. Until B12 has a log, the capture is the
test board, with `$env:CSVM_DATA_ROOT = "Z:\CSVM"` set in the same call:
`& <worktree>\scripts\RunProbe.ps1 -Resolution 1920x1080 --menu --presentation=original --debug-page-overlay --det --mute --frames=120 --screenshot=<worktree>\.scratch\page-overlay-1920x1080.png`.
Expected: the side notes dimmed with their text, no note text or plaque on the log's pages, the
dialog over the log. The units are `PageOverlayTests` and `ComposedBoardTests`; the suites
`-Filter menu-original`, `-Filter pause`, `-Filter campaign` and `-Filter career` show every
existing board unchanged.

**⚠ Traps.** Pointer hits must follow the same order as the drawing: a press on the log must not
reach a note under it. The fallback is a look change and needs the user's call before it is taken.

## A4 ☑ Previous-tab and next-tab commands

**Landed.** `MenuCommands` carries `PreviousTab` and `NextTab` edges
(`CSVM/src/UI/Menu/MenuCommands.cs`). They come from two new menu actions, `MenuPreviousTab` and
`MenuNextTab`, appended to `InputAction` (`Bindings/InputAction.cs`) and shipped on Page Up and the
left shoulder, Page Down and the right shoulder (`Bindings/DefaultBindings.cs`, `BuildMenu`).
`MenuInput` reads them as edges like Loadout and Presets, and holds both silent while `TextEntry`
is set. The edge is still tracked under text entry, so a button held as a field lets go does not
fire then. `MenuInputSeat` copies them into the frame, `PointerSeat` passes them through, and
`MenuIdleSource` has no device to raise them. Being menu actions, they are rebindable: the KEYS AND
BUTTONS page's Other tab and the Controls feature's Menu tab list them as "Menu Previous Tab" and
"Menu Next Tab", and a stick profile can bind them (`docs/stick-profiles.md`). No stick default
binds them, as none binds Loadout or Presets; a stick reaches a tab as a cursor row (decision 11).
No screen reads the edges yet; B12 does. `docs/controls.md` ("Any mode") and the `MenuInput` and
`MenuCommands` entries in `docs/architecture/UI.md` name them.

Bindings LB, RB, Page Up and Page Down already have (the TODO, traced to code):
- **Menu context: none.** `DefaultBindings.BuildMenu` bound no menu action to any of the four, and no
  menu screen reads them raw: the only `Key.Pageup`/`Key.Pagedown` read under `CSVM/src/UI/` is
  `Screens/SelectionService.cs:172-175`, the `--freecam`/anim-lab ancestor ladder, which is not a
  menu screen. Instant Action's `IA_B_UP`/`IA_B_DOWN` (`OriginalInstantActionScreen.cs:65-68`) are
  board rows reached by cursor or pointer, not keys.
- **Flight context:** LB and RB are Yaw Left and Yaw Right (`DefaultBindings.cs:103-104`). **Camera
  context:** LB and RB are the free camera's descend and ascend (`DefaultBindings.cs:293-294`).
  Bindings are per context, a menu seat reads only the `Menu` map (`MenuInput.cs`,
  `DefaultBindings.MapFor(InputContext.Menu, ...)`), and the steal rule works within one context, so
  neither collides.
- **Join board:** reads A, B and Start raw (`MenuSeatDevices.cs:351,375`); LB and RB mean nothing
  there. `ReportButton` (`MenuSeatDevices.cs:505`) only logs the first button a pad sends.
- **Install picker:** the left shoulder goes up a folder (`Screens/InstallPicker.cs:17`), inside
  Godot's own `FileDialog` on the source screen, which reads no `MenuInput`. Kept as is.
- **Hangar, campaign cabin, drop-downs and lists:** no shoulder or page key read; their lists take
  the wheel and the scrollbar thumb.
- **VR theater pointer:** reads only the two triggers (`Boards/TheaterPointer.cs:121,222`), and the
  hand controllers carry no menu binding (`DefaultBindings.cs:243-245` are flight rows).
- **Flight sticks:** the generic default's menu rows are the hat, button 0, the second button and
  the skip (`Sticks/GenericStickDefault.cs:100-107`); the shipped VKB profile's are buttons 0, 2 and
  5 to 8 (`data/stick_profiles/231D-0200.json`). Neither binds the new actions.
- **Text fields:** no text field reads Page Up or Page Down; typed text arrives as characters off
  `TypedText`, and neither key types one. Both keys stay in the text-entry map (they are not
  typeable), and `MenuInput` itself holds the tab edges while a seat captures text.

No conflict was found, so nothing needed keeping apart. A player's saved menu keymap that already
put another menu action on one of the four gets the new action's default on it too, since a file
falls back to the defaults per action it does not name; the steal rule then applies on the next
rebind.

**Verified.** The complete battery on the career branch at 373bd3240, which holds every item from A2 to B15, passed in 295.7 s: units 9676 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** LB and RB on a pad and Page Up and Page Down on the keyboard reach a presentation as a
previous-tab and a next-tab command.

**Evidence (confidence: traced).** `MenuCommands` (`CSVM/src/UI/Menu/MenuCommands.cs:42-92`) has
cursor steps, accept, back, join, loadout, contents, text and unbind, and no tab command.

**Approach.** Add the pair to `MenuCommands` as edges and fill it in every `IMenuInputSource`. No
screen reads it until B12.

**Model recommendation.** <TODO: not settled in the session.>

**Verify.** A unit test per input source: the buttons and keys raise the edges, and neither fires
while a seat captures text. <TODO: which bindings the menu already gives LB, RB, Page Up and Page
Down on any existing screen.>

**⚠ Traps.** A text field must swallow Page Up and Page Down only if it does so today. Check the
flight-stick menu bindings as well as pad and keyboard.

# Wave B, placeholder art and the first frame

## B11 ☑ Placeholder art rendered from the prototype

**Landed.** `scripts/RenderLogbookPlaceholders.ps1` renders 33 slots into `CSVM/data/logbook/`,
each `<slot>.png.bin`, 3.33 MB in all (the table is 0.93 MB of it), and writes the slot list `CSVM/data/logbook/slots.json`
beside them, which E51 reads. The script sits in `scripts/` beside `CropCareerMapGround.ps1` and
`MakeVegetationModel.ps1`, the other generators of committed art, and names the prototype as its
input. For each slot it loads the prototype in headless Edge (or Chrome, `-Browser`), lets the
prototype's own script run, replaces the page with the one object drawn by the prototype's own
classes (and, for the zeppelin, its own `airship()` drawing), and screenshots it on a transparent
ground at a device scale of 2. The object is zoomed by 1/1.2, or by 0.75 for what lies in the open
log, which the prototype draws a further 0.9 smaller, so a file is twice its authored size.
Objects are drawn unrotated (a page turns a picture with its `Revs`) and with their drop shadows in
a margin; no page text is baked in, only a stamp's word and the fixed markings of the stopwatch dial
and the sortie chart's grid and compass. A slot with states holds them as frames left to right in
one file. A contact sheet of the set goes to `.scratch/logbook-placeholders/contact.png`.

*The slot list.* Each entry of `slots.json` gives the name, the file, the authored width and height
of one frame, the frame count (and frame names), `body` (the object's own rectangle inside a frame;
outside it is margin and shadow) and the rectangles a page places text or other pictures by:

| Slot | Authored frame | Frames | Placement rectangles |
|---|---|---|---|
| `table` | 1067x600 | 1 | |
| `log_board_left`, `log_board_right` | 493x578 | 1 | `page` |
| `page_left`, `page_right` | 392x462 | 1 | |
| `cover` | 173x211 | 1 | `label` (the blank brass plate) |
| `leaf` | 420x490 | 1 | |
| `rail` | 1067x49 | 1 | `gang`, `tabs`, `cash` |
| `tab_plate` | 71x38 | 2 (off, on) | |
| `note`, `telegram`, `string_tag`, `plaque` | 206x166, 213x108, 235x157, 130x36 | 1 | |
| `watch_case`, `watch_face`, `watch_hand` | 112x144, 70x70, 4x38 | 1 | `pivot`, the case's `face` |
| `port_pin` | 13x13 | 4 (away, here, each picked) | `pivot` |
| `sortie_sheet` | 616x466 | 1 | `window` (transparent), `title` |
| `sortie_roll` | 47x469 | 1 | `onSheet` |
| `pin_objective`, `pin_threat` | 38x38 | 1 | `pivot` |
| `stamp_met`, `stamp_missed` | 52x24, 76x24 | 1 | |
| `orders_slip` | 408x483 | 1 | |
| `clipboard`, `clipboard_clip` | 443x517, 120x50 | 1 | the board's `sheet` and `clip` |
| `sheet_blank`, `sheet_chit` | 392x450 | 1 | |
| `blueprint` | 616x466 | 1 | `titles`, `weightBar` |
| `slot_pin` | 40x40 | 2 (off, on) | `pivot` |
| `swatch_frame` | 37x28 | 1 | |
| `zeppelin_cutaway`, `zeppelin_highlight` | 357x135 | 1, 9 (one per module) | `ship` |

The clip is its own slot because the prototype draws it over the clipboard's sheets. The clipping
is left out (B14's trap: it has no content source). The zeppelin cutaway (C26) is in the set: the
prototype's design D draws one on its Zeppelin spread, the blue card with `airship()`, so the base
is every module at the prototype's dimmed fill and each highlight frame is one module at full fill
with the wide outline, in the prototype's module order (`frameNames`); C26 maps them onto the
game's nine modules. Left out as not on the list: the log's ribbon bookmark, the lamp's light, the
chart's zeppelin marker and the picked port's pulse ring, and the planes' top views (C37's TODO).

*Loose art can be a PNG with its own alpha (B11's TODO).* `ComposedBoardView` reads a `res://`
loose file through Godot and decodes it by the name with `.bin` dropped
(`CSVM/src/UI/Boards/ComposedBoardView.cs:1166`, `:1176`); `DecodeArt` loads a `.png` with
`LoadPngFromBuffer`, which keeps the alpha (`:285`). The mask is applied only to a `.jpg.bin`
(`:1178-1182`), because a JPEG has none. A `.png.bin` passes the gAMA step untouched, its
extension being `.bin` (`:1189`), and the browser writes no gAMA chunk anyway (IHDR, IDAT, IEND
only, colour type 6). The JPEG-plus-mask pair stays the map sheets' choice for a large opaque
picture.

*The check.* `CSVM.Tests/LogbookArtTests.cs` reads `slots.json` and asserts that every listed file
exists, is an RGBA PNG (colour type 6, or 2 for the wholly opaque table), decodes through
`PngImage`, is twice its authored frame size, frames side by side, and has alpha 0 at each frame's
top-left pixel wherever the slot's `body` leaves that corner.

*The grounds are clear.* The script wraps each frame in a positioned div, and that div was
classed `cell`, which the prototype styles as the flight check's roster cell (`.vD .cell`, a
`#ffffff59` fill and a `#1e171138` border). Every frame was therefore laid on white at alpha 89,
which B12's chrome showed as a pale band round the log and a doubled strip at its spine. The frame
class is now `slotframe`, which the prototype does not style. Pixel (2,2) of `log_board_left` goes
from ARGB 89,255,255,255 to 0,0,0,0, and the shadows keep their own alpha. The set is 3.33 MB.

**Verified.** The complete battery on the career branch at 373bd3240, which holds every item from A2 to B15, passed in 295.7 s: units 9676 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** A committed set of this project's own pictures, one per slot the design needs, rendered
from the prototype, so no screen item waits for the Blender scene.

**Evidence (confidence: traced).** Own art is already committed and loaded as loose art: the map's
mainland sheet is `CSVM/data/career_map_mainland.jpg.bin` at 1576x1140 for a 788x570 authored slot
(`CareerMapPage.cs:99`, plus the 10 pixel margin), twice the authored size, with its shape in a
sibling `.mask.png.bin` that the view applies (`ComposedBoardView.cs:1179`). The prototype draws
every object in CSS at a 1280x720 stage, which is 1.2 times the 1067x600 authored space.

**Approach.** A script renders each object from `analysis/career-ui-prototype/index.html` in a
headless browser on a transparent ground and writes it at twice authored size under the loose-art
naming. Slots: the table, the open log's two boards and blank pages, the closed cover, a leaf, the
rail and a tab plate in its two states, the paper note, the telegram slip, the clipping, the string
tag, the plaque strip, the stopwatch's case, face and hand as three pictures, and the port pins.
For the sortie screens: the sortie sheet's paper with its margin, grid and title block around an
empty map window, the roll, the objective and threat pins, the two stamps, the orders slip, the
clipboard with its clip, a blank sheet and the chit's yellow sheet. For the refit: the blueprint's
blue paper with its frame and title blocks, the slot pin in its two states and a paint swatch
frame. The planes on the blueprint are no art slot: they are rendered from the models (decision 18).
Record the slot list (name, authored size, frames) where E51 will read it.

**Model recommendation.** <TODO: not settled in the session.>

**Verify.** Each slot loads on a test board and draws at its authored size. <TODO: whether loose art
can be a PNG with its own alpha, or needs the JPEG plus mask pair the map sheets use.>

**⚠ Traps.** No original-game image may enter this set, not even as a base layer. Committed art
takes the `.bin` suffix so the editor does not import it, as the map sheets do.

## B12 ☑ The logbook chrome and the launch flag

**Landed.** `--career-logbook` builds a second career router, `OriginalLogbookScreen`, which the shell
lists ahead of the scrapbook's `OriginalCareerScreen`. It draws the table at 1067x600 with the brass
rail (gang, day, week and the cash odometer) and ten tab plates, and every tab but the Chart opens an
empty spread: the veil below the rail, the log's two leather halves and two blank pages, laid with
A3's `BoardLayers.AddPage` and covered by an `OriginalRow.Cover`. Without the flag the logbook is not
built and nothing changes. By file:
- `UI/Menu/Original/OriginalLogbookScreen.cs` (new, with its `.uid`): the router. *It takes over the
  career screens whose content its tabs replace* rather than minting ten new ones: the Chart is
  `CareerBridge`, Contracts, Hangar, Crew and Ledger their namesakes, Market `CareerPort`, Standing
  `CareerReputation`. Every existing door into them (the roster's START and gang rows, the sortie
  boards' RETURN and Back, the debrief's CONTINUE through `OpenBridgeOrSalvage`, an event box raised
  by `OpenBridge`, the pose aid's pages) then lands on the logbook with no scrapbook file edited. The
  roster, the map, salvage, the plane picker and the four sortie boards stay the scrapbook router's,
  and `OpenSortie` hands a draft to it, so the sortie screens are the original 4:3 boards until C32 to
  C36. Rows: the ten tabs (`TabKey(i)`, `LB_TAB_CHART` to `LB_TAB_TIMELINE`, TextButton rows the cursor
  walks), then on a spread `LB_LOG`'s cover, then the page's. A click or Accept on a tab and
  `StepTab` open the tab with the cursor on its plate; the step wraps round from either end (B14 changed it from stopping there, the user's call in Decision 11). Back
  closes a spread onto the Chart, and on the Chart closes the career to the top level as the bridge's
  BACK does. The CAREER door still opens the scrapbook roster (C31 draws a logbook per gang), and a
  started or opened gang lands on the Chart.
- `UI/Menu/Original/CareerLogbookChrome.cs` (new): the wide layout from the prototype's design D at
  1/1.2. The rail is 48 high; tabs at x = 148.5 + 73.5 i, y 7.5, 71x38; the open log's leather at
  (124.5, 79), two halves of 409x494; pages at x 141.5 and 533.5, y 95, 392x462 (the bookwrap's
  translate(41,22) scale(.9) about (599,370) worked through). Pictures are the B11 slots drawn at their
  authored size. A slot's frames run left to right while `ComposedBoardView.FrameRect` stacks a strip's
  frames top to bottom, so a frame is drawn as a `BoardCrop` of the file. No plaque or tag helper yet:
  a `BoardPlaque` draws its art at its pixel size, so B15's plaques need a size on `BoardPlaque` or a
  picture under a line.
- `UI/Menu/Original/CareerLogbookPage.cs` (new): the page base, a concrete class whose virtual rows,
  lists, press, Back and compose do nothing, so as it stands it is the blank spread every tab uses; a
  page derives from it, and `Spread` false keeps the Chart's log closed.
- `UI/Menu/Original/OriginalShell.cs`: three screens appended (`CareerAircraft`, `CareerZeppelin`,
  `CareerTimeline`), the `logbook` constructor flag and `Logbook` accessor, and A4's `PreviousTab` and
  `NextTab` edges to `StepTab` while no box stands; a step that moves plays the click cue and takes the
  place of that frame's Accept and Back.
- *The messagebox over a wide board (A1's open point), settled:* `OriginalShellDialog.Shift`, half the
  board's extra width (133.5 at 1067), moves the box's pictures, lines and answer rows right; the
  shell sets it from the board it just composed, the board the pointer maps through, so hits and
  drawing agree on the same frame. 4:3 boards keep 0.
- `UI/Menu/Original/OriginalPresentation.cs`: `CareerLogbook`, handed to the shell; the logbook's
  screens take the scrapbook's palette. `Launch/ProcessMenu.cs` sets it from `cli.Kind.CareerLogbook`.
- `Spec/ModeSpec.cs`: `--career-logbook` beside `--presentation=` (the record that holds the menu and
  presentation flags after the SessionSpec split); `docs/cli.md` has its index token and bullet.
- Tests: `CSVM.Tests/OriginalLogbookTests.cs` (eight: a started gang lands on the Chart of a 1067 board
  with the ten tabs in order; the Chart has no cover and a tab opens an empty spread; a click changes
  the lit tab; `NextTab` walks all ten with the cursor following, and since B14 wraps from Timeline to Chart and
  `PreviousTab` from Chart to Timeline; the tabs are cursor rows by `MoveX` and Accept; Back closes a spread then the career;
  without the flag the bridge is the scrapbook's at 800 and a tab edge does nothing; a notice over the
  wide board stands 133.5 right of its 4:3 place and answers there). `OriginalCoverageTests` gains a
  `Logbook` journey flag and journeys to the three new screens by all three input families, left by
  Back.
- Docs: the `OriginalShell` and `OriginalShellDialog` entries and new `OriginalLogbookScreen`,
  `CareerLogbookPage` and `CareerLogbookChrome` entries in `docs/architecture/UI.md`, with index
  bullets in `docs/architecture.md`.

*Runs on lb-b12:* units `OriginalLogbookTests`, `OriginalCoverageTests`, `OriginalCareerTests`,
`PageOverlayTests` and `LogbookArtTests`, 67 passed; `-Filter career` 26 engine suites passed;
`-Filter menu-original` 36 passed.

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:<page> --career-logbook
--presentation=original --det --mute --frames=120`), in the orchestrator's
`.scratch/logbook/captures/B12/`: `contracts` shows the rail with CONTRACTS lit and an empty spread,
`bridge` the Chart with the log closed, `event` the stowaway box centred over the Chart, and a
1920x1200 `contracts` with A2's 60-row bars.

*Found in B11's art, not fixed here:* every slot's transparent ground is white at alpha 89 (pixel
(2,2) of `log_board_left`, `page_left` and `tab_plate` reads ARGB 89,255,255,255), so the log boards'
margins draw as a pale translucent band over the table and the rail's foot, doubled where the two
halves' margins overlap at the spine. B11's re-render on a clear ground removes it (B11, "The
grounds are clear").

**Verified.** The complete battery on the career branch at 373bd3240, which holds every item from A2 to B15, passed in 295.7 s: units 9676 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** Behind a launch flag, the career opens a new screen module that draws an empty log over a
table at 1067x600 with a working tab rail; without the flag the scrapbook career is untouched.

**Evidence (confidence: traced).** After #429's first wave a career page owns its keys, rows and
actions and draws through `CareerChrome` and the `CareerScrapbookPage` base
(`CSVM/src/UI/Menu/Original/CareerScrapbookPage.cs:14-58`, `CareerChrome.cs:18-57`), whose own
comment says a later design keeps the content and replaces the drawing. The split is at wave 1 at
891a847f3; how far content and drawing are apart per page when it lands is not known.

**Approach.** A second chrome beside `CareerChrome` holds the wide layout: the table, the rail, the
log's spread metrics, plaques, rows and tags. A second page base beside `CareerScrapbookPage` draws
with it. A second router owns the new screens, the tab order, the tab commands of A4 and the doors
to the sortie screens, which are the original 4:3 boards until C32 to C36 land. A launch flag picks which router the CAREER door opens. The flag is
`--career-logbook`, parsed in `Spec/ModeSpec.cs` (`Take`, beside `--presentation=`) as
`ModeSpec.CareerLogbook`, read by `Launch/ProcessMenu.cs` as `cli.Kind.CareerLogbook`.

**Model recommendation.** Opus: the router sits on the shell's module seam beside a live router, and
the choice of which screens it owns decides where every later page and the sortie returns land.

**Verify.** With the flag, a capture shows the table, the rail with ten tabs and an empty spread;
LB, RB and a click change the highlighted tab. Without it, the career suites and poses are
unchanged.

**⚠ Traps.** Keep the existing row keys on pages that keep their rows, so the career suites follow
them to the new screens (#429 counts 52 key constants with 326 test references). Do not edit the
scrapbook pages; they stay as they are until D41.

## B13 ☑ The chart at 16:9

**Landed.** The Chart tab draws the strategic map on the table below the rail, with the log closed:
one wide sheet, the nations, a city per port and the gang's zeppelin above its mooring, as the 4:3
map page draws them. The 4:3 page is unchanged. By file:
- `UI/Menu/Original/CareerMapPage.cs`: the drawing moves into `MapSheets`, one board shape's window
  set, each window with its sheet's art and paper margin: `WindowOf` (the first window holding the
  port, else the last), `PinAt`, `PinBox`, `Compose` (the former `ComposeSheets`), `Voyage`,
  `Tooltip` (kept on the first window) and the nation rows. *Each set keeps its own cache* (the
  plan's trap), built once per polygon set as before. `CareerMapPage.Sheets` is the 4:3 page's
  (`Mainland`, `Hawaii`, unchanged), and the page calls through it; `PinAt` and `WindowOf` stay as
  static wrappers over it. `Chart` and `ChartSheets` are the wide placement beside it.
- `UI/Menu/Original/CareerChartPage.cs` (new, with its `.uid`): the Chart tab, a `CareerLogbookPage`
  with `Spread` false whose `Compose` draws `ChartSheets`. No rows: picking a port, the tags and
  TRAVEL are B14's. `OriginalLogbookScreen` builds it for the `CareerBridge` tab.
- `scripts/CropCareerMapGround.ps1`: a third window, `chart`, 2060x1036 map pixels, margin 20, bite
  12, seed 1937. Run with `-OutDir` in scratch: the mainland and Hawaii sheets and masks it wrote are
  byte-identical to the committed ones, so only `CSVM/data/career_map_chart.jpg.bin` (2100x1076,
  247 KB), its `.mask.png.bin` (21 KB) and the `career_map_ground.json` header were copied in. The
  sheet is a Natural Earth crop like the other two; no game image is in it.
- Tests: `CSVM.Tests/OriginalLogbookTests.cs` gains one: the Chart's one sheet lies below the rail
  and inside 1066, its nation rows lie inside `Chart` and differ in count from the 4:3 set's, every
  port stands in `Chart` at least 40 px from each edge with 250 px on one side for a tag, a city
  stands at each pin, and the degree ratio is within 0.745 to 0.755.
  `OriginalCareerTests.TheMapWindows_MatchTheCommittedGroundsHeader` checks the chart's window
  against the header too.
- Docs: the `CareerMapPage` entry and a new `CareerChartPage` entry in `docs/architecture/UI.md` with
  its index bullet, and the map section of `docs/career-mode.md`.

*The window (the TODO).* `Chart` = 179 W to 57 W, 9 N to 55 N, drawn 1030x518 at (18, 65); the
sheet with its 10 px paper is (8, 55) to (1058, 593), so the table shows 6 to 8 px round it and the
rail's foot (48) is clear. A degree of longitude is 8.443 px and one of latitude 11.261 px, a ratio
of 0.7497 (the mainland's is 0.7505). *Hawaii sits in its true place on the one sheet, not on an
inset.* An inset needs the mainland window to stay east of the Kingdom of Hawaii's polygon (177.7 W
to 152.8 W, 13.0 N to 30.6 N in `career_nations.json`), since the nations' fills draw over every
backdrop, and the design D hub wants the open Pacific west of the coast for its notes; a window
wide enough for that holds Hawaii anyway, and 179 W takes the whole kingdom, its north-western tail
included. The pins, in authored pixels: Neah Bay (477, 140), La Push (477, 145), Astoria (484, 164),
Hollywood (531, 300), Catalina (530, 309), Barstow (541, 291), Sky Haven (618, 258), Manhattan
(904, 225), Kapuai (175, 539). The nearest edge is Kapuai's, 44 px above the bottom, with 855 px to
its right; Manhattan has 144 px to the east and its tag stands left. They match the prototype's
placement: its hub puts the coast near x 432 and Kapuai at (89, 556) with no inset. Its notes,
stopwatches, moored column and closed log, placed where it places them, lie on the Pacific, the Gulf
and the Caribbean, none on a pin. The figures note's place (28 to 198, 377 to 465) lies over the kingdom's
fill, which B14 sees.

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:bridge --career-logbook
--presentation=original --det --mute --frames=120`), in the orchestrator's
`.scratch/logbook/captures/B13/`: `chart-1920x1080.png` shows the sheet under the rail with all
nine cities on it, the zeppelin over Kapuai, and the nations' outlines on the coasts (Baja,
Florida, the Gulf, Cuba, the Hawaiian islands inside the kingdom). `--menu=career:map` without the
flag at 1920x1080 prints `pixmd5=cbb9393b6d1b933aeae0ecbd01cff9b8` both with B13 and with B13's code
reverse-applied and rebuilt (d854abe72's drawing), so the 4:3 page did not move.

*Runs on lb-b13:* units `OriginalLogbookTests`, `OriginalCareerTests`, `OriginalCoverageTests`,
`PageOverlayTests` and `LogbookArtTests`, 68 passed; `-Filter career` 26 engine suites passed;
`-Filter menu-original` 36 passed.

*Not done here:* B12 draws no closed log on the Chart (its capture shows the bare table), so there
is no cover in the corner yet; the `cover` slot exists and B14, whose goal names the closed log that
opens the last page, places it.

**Verified.** The complete battery on the career branch at 373bd3240, which holds every item from A2 to B15, passed in 295.7 s: units 9676 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** The mainland and Hawaii sheets, the nations and the pins fill the wide table below the
rail.

**Evidence (confidence: traced).** The two map windows are placed for the 4:3 frame:
`CareerMapPage.Mainland` is 768x550 at (16, 34) and `Hawaii` 144x116 at (28, 446)
(`CareerMapPage.cs:99`, `:103`). Its header says the windows match
`CSVM/data/career_map_ground.json` and that `scripts/CropCareerMapGround.ps1` cuts the sheets to
them, so a new window means new sheets.

**Approach.** Choose the wide windows, recut the sheets with the script, and give the map page a
wide placement beside the 4:3 one, which the scrapbook career keeps until D41. <TODO: the
latitude and longitude window that fills 16:9 without leaving the eight ports near an edge; the
prototype's map is a schematic and is no source for it.>

**Model recommendation.** Opus: the window is a placement judgement against the hub's notes and
the nations' polygons, and the change moves the map drawing the 4:3 page keeps.

**Verify.** A capture shows every port's pin inside the sheet with room for a tag beside it, and
the nations' outlines meeting the ground. The 4:3 map page's golden is unchanged.

**⚠ Traps.** The nations are filled with one-pixel rows per window and cached once
(`CareerMapPage.cs`, `Nations`); a second window set must not share that cache. A degree of
longitude is drawn three quarters as long as one of latitude, and the wide window keeps that.

## B14 ☑ The chart hub

**Landed.** The Chart tab is the career's hub: the wide map, a port's pin that picks it, the picked
port's string tag with TRAVEL, the moored note over WAIT A DAY, the skip, the event sortie and
SCUTTLE, the standing-orders telegram, the note of coming events, the figures note, the heat and fame
stopwatches and the closed log, which opens the last spread shown. LB and RB now wrap round the rail
(Decision 11). By file:
- `UI/Menu/Original/CareerChartPage.cs`: the hub. The map goes on the table (`ComposeTable`) and the
  paper over it. A pin is its port's row (`CareerMapPage.PortRowPrefix`, `MapSheets.PinBox` on
  `ChartSheets`); a press picks the port and hangs its tag (`TagAt`, the `string_tag` slot) with
  `CareerMapContent.PortTag`'s lines and TRAVEL (`CareerMapPage.TravelKey`), live while the trip has
  no refusal. TRAVEL makes the trip at once, drops the pick so the moored note
  (`CareerMapContent.StatusLines`) tells of it, and raises the event the trip or the arrival rolled.
  It plays no run across the chart: that is motion, E52's. The bridge's own rows keep their keys
  (`CB_WAIT`, `CB_SKIP`, `CB_EVENT_SORTIE`, `CB_SCUTTLE`) and their enabled rules, and a press on one
  goes to the scrapbook's bridge page through the router, so the hub and the 4:3 bridge share one set
  of actions. The page keeps its pick and trip for the open career only (`Follow`).
- `UI/Menu/Original/CareerChartContent.cs` (new, with its `.uid`): the paper's words, pure over the
  state. `Orders` is the telegram, `Coming` the coming events (raiders closing in, an event waiting,
  the next payday, the shop's front job, a hurt captain, the shipyard's work, each on its day, the
  events `CareerState.NextEvent` chooses from), `Figures` the debt and each plane's state. Every line
  is the career's state in the bridge's or the contract board's words; nothing comes from the
  prototype's invented content, and the clipping stays out.
- `UI/Menu/Original/CareerBridgeContent.cs`: `OfferHead`, `OfferTerms` and `PlaneStatus` are
  internal, so the hub writes the bridge's own lines. No drawing changed.
- `UI/Menu/Original/CareerLogbookChrome.cs`: `ComposePlaque` (B12's open point: a plaque is the
  `plaque` slot stretched round the row, a picture under a line, greyed by tint while off, a long word
  scrolling), `ComposeStopwatch` (the case, the face with the rim's four-colour band baked in, the word
  and figure, and the hand turned about the face's pivot once for 0 to 100; fame is open and keeps
  turning), placed by the case's top left so C32 places the same call on the sortie sheet,
  `ComposeClosedLog`, and a focus mark drawn as four strokes, since a board draws strokes over its
  pictures and a fill under them. The tab plates take the same mark, which B12's fill left hidden
  under the plate art. `Picture` can stretch a slot to a drawn size.
- `UI/Menu/Original/CareerLogbookPage.cs`: `ComposeTable`, what a page lays on the table under its
  paper. `UI/Menu/Original/OriginalLogbookScreen.cs`: every page now composes into its own layers laid
  with `BoardLayers.AddPage`, so no nation outline or line of the map shows through the paper;
  `StepTab` wraps; `ClosedLogKey` and `OpenLast` (the last spread shown, Contracts before any);
  `AskEvent`, raised on opening the Chart as arriving at the bridge does; `BridgeAction`; and `Pose`
  for `--menu=career:chart`, the map aid's gang on the Chart with Hollywood's tag and TRAVEL showing.
  `UI/Menu/Original/OriginalPresentation.cs` asks the logbook's pose first; `docs/cli.md` names it.
- Tests in `CSVM.Tests/OriginalLogbookTests.cs`: B12's tab test now wraps both ways; new cases pick a
  port on its pin, refuse TRAVEL at the mooring, travel from the tag and read the arrival back from
  the store; wait, skip, answer a waiting event, show the event sortie's plaque and raise the box on
  coming back to the Chart; scuttle after asking; write the telegram, coming events and figures from
  the state; keep every paper off every pin and every port's tag, each tag on the chart and off the
  other pins; turn the stopwatch hands (heat 30 at 0.3 turns, fame 125 at 0.25) about the face's
  pivot; and open the last spread from the closed log.
- Docs: the `OriginalLogbookScreen`, `CareerLogbookPage`, `CareerChartPage`, `CareerLogbookChrome` and
  `CareerBridgeContent` entries and a new `CareerChartContent` entry in `docs/architecture/UI.md`,
  with index bullets in `docs/architecture.md`; the `--career-logbook` bullet in `docs/cli.md`.

*SCUTTLE and BACK (the TODO).* Today's bridge closes the career to the main menu on MAIN MENU and on
Back (`CareerBridgePage.Back`, `Career.Close` then `OriginalScreen.TopLevel`), so the proposal's return
to the roster does not match it. Back on the Chart keeps B12's behaviour, and MAIN MENU has no plaque:
the Back command (Escape, B, the right mouse button) is the way out. SCUTTLE is the last plaque of the
moored column until C28 puts it at the Ledger spread's foot.

*The paper with no contract and no event (the TODO).* The telegram heads STANDING ORDERS over the
taken contract's two bridge lines (`Contract: <job, threat, fee>`, then `<employer>, until day N`), or
with none over "No contract taken" (the bridge's line) and "Pick a job from the board, then ACCEPT
it." (the contract board's prompt), then the camera plane's line while it waits; a finished career
shows the bridge's two closing lines. The coming events always hold the next payday, so the note is
never empty; an event waiting adds "An event waits on the bridge." (the contract board's words) and
raiders "Raiders are closing in!" (the map's).

*Placement.* The prototype's spots at 1/1.2, moved where a pin or a tag needs the room. The telegram
(28, 72) and the note of coming events (28, 172) stay in the open Pacific. The prototype's figures note
over the Kingdom of Hawaii would cover Kapuai's tag, which can only hang above and right of its pin,
so the stopwatches take that place (cases at (22, 278) and (122, 278), over the kingdom's tint) and the
figures note moves to the open Pacific off Mexico (400, 442). The moored column stands in the Gulf at
x 755 from y 392, below Manhattan's tag, and the closed log at (930, 410), unrotated so its plate's
words stay on the plate. `TagAt` tries left-below, right-below, left-above and right-above and takes
the first spot on the chart that covers no other pin and no paper: Kapuai's tag hangs above right,
Sky Haven's and Barstow's right-below (their left spots cover the Californian pins), every other port's
left-below. The `port_pin` slot is not used: B13's city per port, which the user accepted, marks the
ports and a pin over it would hide it.

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:<pose> --career-logbook
--presentation=original --det --mute --frames=120`), in the orchestrator's
`.scratch/logbook/captures/B14/`: `hub-bridge` (the bridge aid: a contract taken, the telegram
naming it), `hub-event` (the stowaway's box over the hub, WAIT A DAY greyed, the skip reading ANSWER
THE EVENT, the coming events naming the waiting event) and `hub-chart` (Hollywood picked, its tag
with the trip and TRAVEL focused).

*Runs on lb-b14:* units `OriginalLogbookTests`, `OriginalCoverageTests`, `OriginalCareerTests`,
`PageOverlayTests` and `LogbookArtTests`, 75 passed (the scrapbook bridge's and map's own travel, wait,
skip, event and scuttle cases among them, unchanged); `-Filter career` 26 engine suites passed;
`-Filter menu-original` 36 passed. The career engine suites drive flights and the debrief, not the
bridge's rows, so the hub's travel, wait and skip cases are the unit tests above.

*The tag's thread (after C27).* Asked "what happened to the thread? can you create a small pin
without a number that holds both ends and is connected by a thread", the port's tag lost the
prototype's fixed curl and eyelet (`string_tag` re-rendered without them, the only slot changed).
`CareerLogbookChrome.ComposeTag` pins it: a small `pin_objective` without its number (20 square) on
the port's city, another on the tag's corner nearest it, and a sagging thread between them, all at
the card's tilt, the anchor unturned into the card's frame so its pin lands on the city. The pin
covers part of the city it labels. Capture `tags/chart-tag`.

*The needle.* Shown that capture, the user said "we could make the pin so that we still can see the
needle so it is more accurate." Each pin is now a pushpin seen at an angle: the same head without a
number, stood up and aside of a thin needle (a 1.4-wide antialiased stroke, no new art slot), whose
tip is the spot: the centre of the port's city here, a row's edge on the spreads, just inside the
tag's corner for the other pin. The anchor's head leans toward the tag, the corner's out from it,
and the thread runs head to head, so the head no longer hides what it marks. The port's tag keeps
its full height, since TRAVEL stands on it. Captures `tags/chart-tag-2` and the zoomed
`tags/chart-pin-crop`.

**Verified.** The complete battery on the career branch at 373bd3240, which holds every item from A2 to B15, passed in 295.7 s: units 9676 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

*Hint lines.* The user does not want faded sentences that explain a control (they removed the flight check's swap hint and said of the refit's paint sheet "Again no description text "APPLY TO GANG...""): the telegram drops "Pick a job from the board, then ACCEPT it." (`CareerChartContent.Orders`), and the moored note drops "Pick a port to see the trip" (`CareerMapContent.StatusLines` with `prompt: false`; the scrapbook map keeps it).

**Original approach (kept for reference).**
**Goal.** The Chart tab is the career's hub: the map with pins, the picked port's tag with TRAVEL,
the moored tag, WAIT A DAY and SKIP, the standing-orders telegram, the week's note, the figures
note, the heat and fame stopwatches, and the closed log in its corner, which opens the last page.

**Evidence (confidence: lead-only).** Placement comes from the prototype's design D hub. The bridge
page's rows today are CONTRACTS, HANGAR, LEDGER, PORT, CREW, MAP, WAIT, SKIP, SCUTTLE and BACK (the
key constants at the head of `OriginalCareerScreen.cs`). The tabs replace the first six.

**Approach.** One page over the content of today's bridge and map pages. The stopwatch hand is its
own picture turned by the value, one full turn for 0 to 100. SCUTTLE and BACK (filled from the code): BACK is the Back
command on the chart and closes the career to the main menu, as today's bridge's MAIN MENU and Back
do (`CareerBridgePage.Back`), not to the roster; SCUTTLE stays a plaque on the hub until C28 moves it
to the Ledger spread's foot. The week's note and the telegram with no contract and no
event (filled from the code): the telegram reads "No contract taken", the bridge's line, over "Pick a
job from the board, then ACCEPT it.", the contract board's prompt; the note of coming events always
holds the next payday ("Next payday: day 7"), the bridge's line.

**Model recommendation.** Opus: the page reuses the bridge's actions through the scrapbook router
and lays paper over the map against every port's tag, both easy to get subtly wrong.

**Verify.** A posed capture of the chart, and the career suites' travel, wait and skip cases driven
through the new page.

**⚠ Traps.** The prototype's hub content is invented. Every line on the notes must come from the
career's own state and words. The clipping in the prototype has no source in the game and stays out
unless a content source for it exists.

## B15 ☑ Contracts spread and the first look check

**Landed.** The Contracts tab is the contract board as a spread: the offers down the left page, THE
JOB on the right with the pick's points and terms, and ACCEPT, FLY and ABANDON along the right page's
foot. The spread's metrics live in the chrome, so the wave C pages set their writing the same way. By
file:
- `UI/Menu/Original/CareerContractsSpread.cs` (new, with its `.uid`): the page. CONTRACT BOARD heads
  the offers, each a list row covering its block, its head (`BoardHead`) in the row's size and the
  sides and terms lines (`OfferSides`, `BoardTerms`, a generated world's "Over the Mojave desert"
  among them) faded under it, 50 apart; five show, and a board that neighbour offers lengthen
  scrolls (C27's `Scroll`, which replaced closing the rows up). The picked
  offer is washed, the focused other offer wears a string tag with what the radio reveals, only
  while it reveals something. THE JOB is the taken contract, else the pick: its head, then
  `JobLines` (sides, terms, standing terms, support, reveals, negotiated terms, the hurt captain or
  no fit plane), the points line and the four terms' minus and plus rows at a fixed top, and
  ACCEPT's refusal in red over the plaques. With nothing picked it reads "Pick a job from the board,
  then ACCEPT it." Every line is `CareerContractsContent`'s.
- *One set of actions.* Every row keeps `CareerContractsPage`'s key (`CC_OFFER_n`, `CC_LESS_t`,
  `CC_MORE_t`, `CC_ACCEPT`, `CC_FLY`, `CC_ABANDON`) and its enabled rule, and a press goes through
  the router to the scrapbook's contract page, as B14 sent the bridge's. That page keeps the pick,
  and `CareerContractsPage.Bargain` (one read-only property) hands it and its points to the spread,
  which `OriginalCareerScreen.Contracts` reaches. The scrapbook's `:contracts` aids therefore pose
  the spread too, its pick and focus included. `OriginalLogbookScreen.BridgeAction` became
  `ScrapbookAction`, the door every wave C page's kept rows take until D41.
- `UI/Menu/Original/CareerLogbookChrome.cs`, *the spread's metrics:* the writing's inset from the
  paper (`PageInset` 24, `TextWidth` 344, `TextX`), `HeadingTop` 113 and `BodyTop` 147, `PageFoot`
  541, foot plaques 26 high sharing the writing width (`FootPlaque`, slot of count), the type
  (`HeadingSize` the Title rung 22, `RowSize` the Text rung 15, `DetailSize` the Caption rung 13) and
  the inks (`Ink`, `Faded`, `Alarm`), the prototype's page padding at its 0.75 scale. Beside them
  `ComposeHeading`, `ComposeListRow` (a picked row's wash, its words, the focus mark), and `Write`,
  `Block` and `ComposeTag` moved here from the Chart, which now draws its port tag through
  `ComposeTag` (its capture is byte-identical to B14's `hub-chart`).
- `UI/Menu/Original/OriginalLogbookScreen.cs`: the open log is laid as its own page, the page's
  layers as a second over it, so a page's fills draw over the paper (a fill drew under the log's
  pictures before, which is why B14's focus mark is strokes). `Pose` takes `career:contracts-taken`:
  the bridge aid's taken contract, opened on the spread.
- Tests in `CSVM.Tests/OriginalLogbookTests.cs`: the spread lists the board's offers by key and head
  on the left page with the plaques on the right; a pick washes its row, shows THE JOB and the
  points, a plus spends one; ACCEPT takes the offer on its terms and saves it, greying the offers;
  ABANDON drops it; FLY on a taken contract opens the briefing and its button the flight check; a
  focused other offer with reveals wears the tag on the left page. B12's empty-spread case now uses
  the Hangar tab.
- Docs: a new `CareerContractsSpread` entry with its index bullet; the `OriginalLogbookScreen`,
  `CareerLogbookChrome`, `CareerChartPage` and `CareerContractsPage` entries; the `--career-logbook`
  bullet in `docs/cli.md`.

*Runs on lb-b15:* units `OriginalLogbookTests`, `OriginalCareerTests`, `OriginalCoverageTests`,
`PageOverlayTests` and `LogbookArtTests`, 78 passed; `-Filter career` 26 engine suites passed;
`-Filter menu-original` 36 passed.

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:<pose> --career-logbook
--presentation=original --det --mute --frames=120`), in the orchestrator's
`.scratch/logbook/captures/B15/`: `chart` (B14's `career:chart` pose), `contracts-picked`
(`career:contracts`: La Push at night, an offer picked with a fee point and its employer disliked,
the other offer hiding the most focused with its tag), `contracts-taken`
(`career:contracts-taken`) and `contracts-barstow` (Barstow's generated offers, the place on each
terms line).

**Look check.** The user judged the captures (the chart, an offer picked, a contract taken, Barstow's board): the text size (heading 22, row 15, detail 13), the open log's size against the chart and the tab rail all stay as they are. Wave C reuses the spread metrics unchanged.

*The board fills its page (after C27).* "What is below the contracts? there is a lot of empty space."
and "the tag can move up or down so it does not cover the focused contract." The offers now run to
the page's foot, seven at the B15 pitch, and a longer board scrolls (C27's `Scroll` and bar). The
reveals tag has no reserved room: it hangs over the list beside the focused offer
(`CareerLogbookChrome.TagTop`), 22 below it while it fits on the page, else 22 above, never on it,
laid as a page of its own over the other offers' words. Its thread is pinned to the row's end (the
bottom edge under a tag below, the top over one above) and to the tag's nearest corner (see B14).
Poses `career:contracts-tag-first` and `contracts-tag-last`: Hollywood's six offers with a full
radio room, the first picked, the second or the last focused. Captures `tags/contracts-tag-below`
and `tags/contracts-tag-above`. *Runs on lb-tags (the tags, the thread and C28's plain entries):*
units `OriginalLogbookTests`, `OriginalCareerTests`, `OriginalCoverageTests`, `PageOverlayTests`,
`LogbookArtTests` and `ComposedBoard*`, 105 passed; `-Filter career` 26 passed; `-Filter
menu-original` 36 passed, engine errors clean.

*The tag fits its text.* On those captures the title read "GROUND DEFENC", cut for its pin, and the
tag stood far taller than its lines; the user agreed both are flaws. A tag now sizes to its lines
(`TagHeightFor`, at least 48), its title is never shortened or cut (one line the renderer shrinks
to fit), and the corner pin stands outside the text. `TagTop` keeps its rule with the fitted
height, so a short tag hangs below even the sixth offer. `contracts-tag-last` therefore lets days
pass until Hollywood's board is full at seven and the seventh reveals something (day 36), and
focuses that seventh, whose tag hangs above it. Captures `tags/contracts-tag-below-2` and
`tags/contracts-tag-above-2`. *Runs on lb-tags2:* the same units, 105 passed; `-Filter career` 26
passed; `-Filter menu-original` 36 passed, engine errors clean.

**Verified.** The complete battery on the career branch at 373bd3240, which holds every item from A2 to B15, passed in 295.7 s: units 9676 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

*Hint lines.* The user does not want faded sentences that explain a control (they removed the flight check's swap hint and said of the refit's paint sheet "Again no description text "APPLY TO GANG...""): THE JOB drops "Pick a job from the board, then ACCEPT it." and stays blank until a pick.

**Original approach (kept for reference).**

**Goal.** The Contracts tab shows the board on the left page and the picked job with its terms on
the right, and the user has judged the chart and this spread on real captures.

**Evidence (confidence: lead-only).** Placement from the prototype. The contract page's rows and
texts exist on the scrapbook page (offers, the tag, the terms' minus and plus rows, ACCEPT, FLY,
ABANDON).

**Approach.** The first page on the new page base, over the contract page's content. Then send two
captures, the chart and this spread, and ask for the verdict on text size, the log's size against
the map, and the rail.

**Model recommendation.** <TODO: not settled in the session.>

**Verify.** The contract suites pass through the new page. The look verdict is the user's, asked
with the captures in front of them, and its outcome is recorded in this item's Landed text.

**⚠ Traps.** Wave C does not start before the verdict; a change to the spread's metrics after ten
pages are drawn costs ten pages.

# Wave C, the pages

## C21 ☑ Hangar spread, with stripping

**Landed.** The Hangar tab is the hangar deck as a spread, in the prototype's design D at its
artifact version 10. The planes stand down the left page over the hold. The right page shows the
picked plane's condition and one line with its damage and its work's hours and price. The shop queue
stands at the page's foot as numbered job tickets, over QUEUE REPAIR, QUEUE ALL, REFIT and STRIP ALL.
Stripping one part is REFIT's existing take-off flow. Asked whether that was enough, the user answered
"Add STRIP ALL": one press takes every gun and the engine off into the hold through the same take-off
and queues the work as READY does. No save change and no dice draw.

*The job tickets.* A plane has one work order, so one ticket: `Workshop` keys the queue by build
name (`ShopIndex`, `Workshop.cs:686`), `QueueRepair` on a plane with a queued refit sets `Repair` on
that job (`:114`), and `AddRefit` adds a refit's hours to the plane's job when it has one (`:668-678`),
the repair's fixes worked first (`ShopJob`, `PlaneInstance.cs:36`). The ticket reads "repair", "refit"
or "repair and refit". Each ticket gives its number in work order, the plane, the job, its hours left
and its done day. `Workshop.WorkOrders` is the one source of those (`Workshop.cs:494`): each job's
hours left, and the day it is done at the moored rate after the jobs ahead, the day after at the
soonest. `NextDone`, which the hub's coming events read, now reads it too, and the Timeline (C29)
reads it. The queue's tickets stand above the planes whose repair is not queued, which a line names
with their repair's hours, price and why it cannot join. A short queue sits down on that line and
grows upward as jobs join, four tickets a window, then a bar scrolls them (`CareerLogbookChrome.Scroll`).
The picked plane's ticket is framed and carries UP, FIRST and DROP; a press on a ticket picks its
plane. The tickets are plain board fills, a card with a shadow and a blue numbered badge, since the
prototype's ticket is a plain card.

By file:
- `Session/Career/Workshop.cs`: `Strip` takes each gun and the engine off through `FitGun` (empty) and
  `FitEngine(null)`, so a damaged part lands damaged, then queues `RefitHours` from a copy of the plane
  as it stood (`QueueRefit`): `RefitRemoveShare` of each part's fix hours. Armour and hardpoints stay.
  `CanStrip`: the plane has a gun or an engine. `CareerFeature.StripPlane` calls it and saves.
  `Market.SellOff` is untouched (C24). `WorkOrders` and its `WorkOrder` record (`PlaneInstance.cs`)
  give the queue with each job's hours left and done day, and `NextDone` reads them.
- `UI/Menu/Original/CareerHangarSpread.cs` (new, with its `.uid`): the page. HANGAR DECK, n OF cap
  heads the planes, each a list row (`LH_PLANE_n`, a press picks it) with its state line faded under
  it, closer on a full deck, over THE HOLD. The pick (the first plane until another is picked, held
  on the deck as planes leave) is washed. Its name heads the right page over its armour by zone,
  engine, guns with a damaged one marked and hardpoints, then the damage and work line. SHOP QUEUE
  with the hours a day moored here heads the tickets (`LH_TICKET_n`), and "The shop is idle." stands
  in an empty queue's place. Two rows of plaques make the foot: QUEUE REPAIR (`CH_QUEUE_n`, live while
  `CanQueueRepair`) and QUEUE ALL (`CH_ALL`), then REFIT (with a hangar feature, as on the scrapbook)
  and STRIP ALL (`CH_STRIP_n`, live with a hangar feature and something to take off). The picked
  ticket's UP and FIRST keep `CH_UP_n` and `CH_FIRST_n` with their rules, and DROP (`CH_DROP_n`) is
  live while the plane's repair is queued. Every press but a pick goes through `ScrapbookAction` to
  `CareerHangarPage`.
- `UI/Menu/Original/CareerHangarContent.cs`: `DeckHeading`, `FitLines` (the condition's five lines),
  `DamageLine` (each zone that lost armour and each damaged part; the repair's hours and price and a
  queued refit's hours), `Tickets` (over `Workshop.WorkOrders`), `NotQueued` and `RateLine`.
- `UI/Menu/Original/CareerHangarPage.cs`: `CanRefit`, one read-only property the spread asks, and
  `StripRowPrefix` and `DropRowPrefix`, which its `Activate` takes to `CareerFeature.StripPlane` (with a
  hangar feature) and `CareerFeature.UnqueueRepair`; the page draws no such rows.
  `OriginalCareerScreen.Hangar` hands the page to the logbook, as `Contracts` does.
- `UI/Menu/Original/OriginalLogbookScreen.cs`: the Hangar tab builds the spread; `Pose` takes
  `career:hangar-picked`, the hangar aid's fourth plane picked, `career:hangar-stripped`, its second
  plane picked and stripped, and `career:hangar-tickets`, both Devastators stripped with the first
  picked, so its repair and refit share a ticket. The scrapbook's `:hangar` aid already lands on the
  spread, with the first plane shown.
- Tests in `CSVM.Tests/OriginalLogbookTests.cs`: the spread lists the deck by name on the left page,
  shows the first plane's fit and damage line, the idle shop and the planes not queued, with the four
  plaques on the right, then a pick washes its row and turns the page to it. QUEUE REPAIR makes a
  picked ticket with UP and FIRST greyed at the front and DROP live; a second plane's ticket joins
  behind, UP and FIRST reorder them and a press on a ticket picks its plane, saved; DROP names the
  plane under the tickets, and QUEUE ALL queues both again. A queue holding a repair and a refit on
  one plane, a refit alone and a repair alone shows three tickets in work order reading "repair and
  refit", "refit" and "repair", each with its hours left and a done day that the queue, worked day
  by day, matches; the damage lines and the tickets' upward order on the planes left out are checked
  too. REFIT on the spread opens the plane's hangar, the gun list's none takes a .50 off
  into the hold, and READY lands back on the spread with the gun in the hold (saved, and named under
  THE HOLD) and the taking-off queued as refit work. STRIP ALL on a plane with a damaged twin, a
  single and an engine puts two damaged barrels, one whole and the engine into the hold (kept over a
  reload), leaves no gun and no engine with armour and hardpoints kept, queues the remove share's
  hours, and greys; it is greyed without a hangar feature. B12's empty-spread case now uses Timeline.
- Docs: a new `CareerHangarSpread` entry with its index bullet; the `CareerHangarPage`,
  `CareerHangarContent`, `OriginalLogbookScreen` and `Workshop` entries; the `--career-logbook`
  bullet in `docs/cli.md`.

*Runs on lb-c21t:* units `OriginalLogbookTests`, `OriginalCareerTests`, `OriginalCoverageTests`,
`PageOverlayTests`, `LogbookArtTests`, `CareerRefitTests` and the `CareerWorkshop`/`CareerHangar`
tests, 103 passed; `-Filter career` 26 engine suites passed; `-Filter menu-original` 36 passed.

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:<pose> --career-logbook
--presentation=original --det --mute --frames=120`), in the orchestrator's
`.scratch/logbook/captures/C21/`: `hangar` (the four-plane aid, the first plane picked and queued
second, DROP, UP and FIRST live) and `hangar-picked` (the fourth plane picked, its engine damaged,
its repair past the cash in red, QUEUE, UP and FIRST greyed), both from before STRIP ALL;
`hangar-strip` (the `hangar` pose with STRIP ALL live beside REFIT) and `hangar-stripped` (the second
plane stripped: no engine, no guns, armour and hardpoints kept, its refit no. 3 in the queue, THE
HOLD listing 2 x .30, 2 x .40, 2 x .50 guns and the medium engine, STRIP ALL greyed); those four are
from before the tickets. `hangar-tickets` (`career:hangar-tickets`): Devastator 1 picked, its line
"Damaged: nose armour, tail armour, left wing armour, right wing armour; repair 9 h, $103 and refit
10 h.", then SHOP QUEUE at 15 h a day over three tickets, 1 Spare 1 "repair, 8 h, done day 1", 2
Devastator 1 framed with UP, FIRST and DROP "repair and refit, 19 h, done day 2", 3 Devastator 2
"refit, 10 h, done day 3", and "Not queued: Devastator 2, repair 8 h, $92; Spare 2, repair 8 h, $638."
over the plaques, QUEUE REPAIR and STRIP ALL greyed. `hangar-unqueued` (`career:hangar-picked`): Spare
2 picked and out of the queue, "Damaged: engine; repair 8 h, $638.", two tickets sitting low on the
not-queued line, which names Spare 2 "(not enough cash)", QUEUE REPAIR greyed.

**Verified.** The complete battery on the career branch at ed1ed5a11, which holds C21's job tickets, C31's shelf, the needle-pinned tags and main through bd2ff1004, passed in 326.9 s: units 9701 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

*Earlier, before the tickets:* the complete battery on the career branch at 73600b9a0, which holds C21, C27, C28, C32 and C33 with the genworld biome merge, passed in 541.6 s: units 9696 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** The Hangar tab lists the deck's planes on the left and the picked plane's condition on
the right, with a line saying what is damaged and what its work costs in hours and money. At the
foot of the right page, above the plaques, sits the shop queue as numbered job tickets in work order, each
with its plane, its job, its hours and the day it is done; the picked ticket has UP, FIRST and
DROP, the planes with work that is not queued are named below the tickets, and QUEUE REPAIR and
QUEUE ALL sit with REFIT at the foot. A plane's parts can be stripped into the hold from here.

**Evidence (confidence: traced-to-code).** Decision 7 puts stripping in the Hangar. REFIT opens the
original hangar over the gang's plane today, and C37 redraws it. The refit hangar already takes a
part off into the hold: its engine list offers None after the plane's own engine and its gun lists
the empty slot after the mounted gun (`Workshop.EngineChoices`, `Workshop.cs:263-275`;
`GunChoices`, `Workshop.cs:312-341`; listed by `OriginalHangarScreen.cs:1554-1566` and `:1610-1621`).
Picking it calls `Workshop.FitEngine(index, null)` or `FitGun(index, slot, empty)`, which put the
part into the hold at once as it was, damaged or whole (`Workshop.cs:295-298`, `:366`). READY keeps
the visit and queues its hours (`OriginalHangarScreen.cs:1805-1810`, `CareerFeature.CommitRefit`,
`CareerFeature.cs:182-183`), a part taken off costing `RefitRemoveShare` of its fix hours
(`Workshop.cs:128-153`); CANCEL restores the career as it stood on entry. So stripping is that flow
and needs no new action. Armour and hardpoints taken off refund nothing and go nowhere
(`Workshop.cs:376-379`). The other way parts reach the hold from a plane is a sale's
`Market.SellOff` (`Market.cs:244-261`), which C24 changes.

*The job tickets (from the prototype, added after the spread landed).* The career's hangar page
already has the queue's actions: QUEUE, which reads DROP while the repair is in, UP, FIRST, a word
giving the plane's place and hours left, and QUEUE ALL, over `CareerFeature`'s `QueueRepair`,
`MoveRepairUp`, `MoveRepairFirst` and `QueueAllRepairs`, with `ShopQuote` for a job's price and
hours and `Workshop.QueueRepairRefusal` for a worn plane that cannot queue
(`docs/architecture/UI.md`, the career hangar page's entry). Repairs and refits share one work
queue, a refit's hours join the plane's place after any repair queued there, and dropping the
repair keeps a queued refit (`docs/career-mode.md`). The tickets are the prototype's Hangar spread
in design D. Decision 7 puts stripping in the Hangar. A part taken off in the refit already goes
back to the hold, damaged or whole as it was (`docs/career-mode.md`), and C37 redraws the refit.
Stripping is answered above: the refit pick, and STRIP ALL as the user asked.

**Approach.** The spread over the hangar page's content, with the queue drawn from the same work
orders the page's place-and-hours word reads today; stripping per the TODO's answer. A plane with a
repair and a refit queued is one work order and so one ticket, "repair and refit": the queue holds
one `ShopJob` per plane by build name (`Workshop.cs:686`), and a refit's hours join the plane's job
(`:668-678`) as a repair joins a refit's (`:114`).

**Model recommendation.** A mid-tier model: one page on B15's pattern, and the stripping question
is answered by reading `Workshop` and the refit hangar.

**Verify.** The hangar suites' queue, order and refit cases through the new page, and a case that
strips a gun into the hold and finds it there.

**⚠ Traps.** A sale no longer strips a plane (C24), so the hold must not also receive the parts of
a sold plane. The prototype's jobs, hours, prices and its eight hours a day are invented; a
ticket's figures come from the work orders and the queue's hours a day moored here. The Timeline
(C29) shows the same done days, so both read one source.

## C22 ☑ Crew spread

**Landed.** The Crew tab is the crew page as a spread, in the prototype's design D. The crew stands
down the left page, scrolled, over the Articles with CHANGE. The right page lists the port's recruits
with HIRE, and picking a member lays their personnel file over it, with FIRE and a pilot's raises.
Every word and figure is the career's own (`CareerCrewContent`); the prototype's crew, wages, fees
and skill costs are not used. No save change and no dice draw.

*The personnel file (after the first captures).* The user: "picking one should hide the recruits.
Add a sheet above the page, like the personnel file. we need space for the image/bio and the 6
stats." Nobody is picked by default, so the right page heads RECRUITS (the captain is no longer shown
first). A press on a member lays a sheet over the right page, thrown at a slight tilt as the chart's
cards are (`CareerLogbookChrome.Card`), and the recruits and their HIRE rows go while it lies there.
The sheet, in plain fills (its pips and rules are strokes, which a turned card draws smooth), reads
PERSONNEL FILE with FIRE at its end (none for the captain), the name, the role with the morale cell,
an empty framed PHOTO box beside BIOGRAPHY's empty rules, then SKILLS on six ruled rows: a pilot's
Gun, Air, Nerve and Team, each with pips out of 9, its figure and a RAISE plaque at the row's end; a
ground hand's one skill; the captain none. The rows left over stay empty, room for the six stats.
The caption lines (wage, record, experience and point costs, traits, the injury in red) stand under
them. No art slot was added. Back, or a click on no row (the bare paper or the table), puts the file
away and brings the recruits back; another member's row turns to that member's file. The pick is held
by the member's id, so a member fired from the sheet closes it. FIRE and the raises keep
`CareerCrewPage`'s keys and rules through `ScrapbookAction`; the raise plaques now read RAISE, since
the row writes the skill and rating. A click off reaches the page through the router's
`CloseDropdown` and a new `CareerLogbookPage.ClickOff`, and a never-live row over the sheet's paper
(`LW_SHEET`) keeps a click on the sheet from closing it.

*The Articles (the TODO).* The user chose "Foot of the crew list": THE ARTICLES stand at the left
page's foot under the list, with the wage bill of the Articles in force at the heading's right end,
then the scrapbook's line naming those in force and those signed with the payday they take effect
from (`ArticlesLine`), then what those in force pay a hand (`ArticlesPay`, the words the choice's tag
already used). CHANGE under them opens the existing choice in its place: WAGES, SHARES and MIXED along
the foot, the cursor on the Articles signed (else in force), the focused one wearing its tag
(`ArticlesTip`) above the Articles block so the block stays readable. A choice signs through
`CareerCrewPage` and closes onto CHANGE; Back closes it unsigned.

*Where the scrapbook page's lines went.* Every line the crew page shows is on the spread: the name
and morale cell (red when leaving, angry or low) on each list row; under it one line, the injury in
red for a hurt member, else the first caption line (role, wage paid under the Articles in force,
sorties and kills; the captain's record). The picked member's personnel file repeats every caption
line (`CrewLines`: the pilot's experience and four point costs, traits, the injury in red), with FIRE
(none for the captain) and a pilot's four raises (live when the banked experience covers the point)
on it. RECRUITS lists the week's
candidates with the hire fee and HIRE at each name's end and the recruit's lines under it; "No one
left to hire until payday." stands for an empty pool, and HIRE's refusals ("Not enough cash.", "The
crew quarters are full.") foot the right page in red. The wage bill moved from under RECRUITS to the
Articles' heading. The heading adds the crew against the quarters' bunks ("THE CREW, 4 OF 6"), as the
hangar's heads its deck. The scrapbook page shows no traitor and no code line, so neither does the
spread; a Loyal pilot's code shows as its trait. MORE and the paging line are gone: the list is a
`CareerLogbookChrome.Scroll` with its count and bar.

By file:
- `UI/Menu/Original/CareerCrewSpread.cs` (new, with its `.uid`): the page. Members are list rows
  (`LW_MEMBER_n`, a press picks), seven a window at a 40 pitch, a new pick scrolled into view once.
  CHANGE is `LW_ARTICLES`. FIRE (`CW_FIRE_n`), the raises (`CW_RAISE_n`), HIRE (`CW_HIRE_n`) and the
  choices (`CW_ARTICLES_n`) keep `CareerCrewPage`'s keys and enabled rules, and a press goes through
  `ScrapbookAction` to that page, whose FIRE asks first. Nobody is picked until a press on a member,
  whose file then lies over the recruits (above); `SheetKey` is the file's never-live paper row.
- `UI/Menu/Original/CareerLogbookPage.cs`: `ClickOff`, a click on no row, false by default; the
  router's `CloseDropdown` passes it on.
- `UI/Menu/Original/CareerCrewContent.cs`: `CrewHeading`, `WageBillLine`, `ListLine`, `SkillWord`
  and `ArticlesPay` (split out of `ArticlesTip`, which reads it); the scrapbook page is unchanged.
- `UI/Menu/Original/OriginalLogbookScreen.cs`: the Crew tab builds the spread. The scrapbook's `:crew`
  aid lands on it with the recruits shown. `Pose` takes `career:crew-picked` (the `:crew` aid, its
  starting pilot picked with a raise live), `career:crew-hire` (the cash spent to one dollar under the
  dearest fee, so that HIRE greys with its refusal, the first live HIRE focused), `career:crew-scrolled`
  (the scrapbook aid's seven with two more pilots in quarters raised to hold them, the last picked)
  and `career:articles` (the scrapbook aid's day 3 with Shares signed and the morale marks, CHANGE
  opened on SHARES with its tag).
- Tests in `CSVM.Tests/OriginalLogbookTests.cs`: the spread lists the crew by name on the left page
  with CHANGE, the recruits with HIRE on the right and no FIRE or raise, each member's list line and
  the Articles' lines; a pick washes its row, hides the recruits and lays the turned sheet with the
  name, role, PHOTO, BIOGRAPHY and the four skill words, six stat rules with every caption line below
  them, FIRE and the raises, a skill at 9 greyed; a raise spends the experience, greys the rest and is
  saved; Back puts the file away and the recruits return; the mechanic's file has FIRE, its one Skill
  and no raises, and a click on the bare paper puts it away. HIRE rows match the pool on the right
  page with the recruit's name, lines and fee; HIRE takes the recruit and the fee and updates the
  wage bill; FIRE on the hire's file asks, Keep keeps and Fire removes them, saved, closing the file
  onto the recruits; with no cash every HIRE greys under "Not enough cash.". CHANGE opens the
  three choices on the left page's foot with the cursor on the Articles in force and its tag whole;
  Back closes it; on day 0 SHARES takes effect at once and the choice closes onto CHANGE with the
  wage bill at $0; a day on, CHANGE lands on SHARES, MIXED is signed for the payday, both saved. A
  crew with every seat filled and four badly hurt pilots more shows a count and bar, a walk off the last row brings the next into view, the last
  member's file shows whole, no row overlaps another, no list line runs into the Articles, nothing
  passes the page's foot, and the wheel returns the list to its top.
- Docs: a new `CareerCrewSpread` entry with its index bullet; the `CareerCrewContent` and
  `OriginalLogbookScreen` entries; the `--career-logbook` bullet in `docs/cli.md`.

*Runs on lb-c22:* units `OriginalLogbookTests`, `OriginalCareerTests`, `OriginalCoverageTests`,
`PageOverlayTests`, `LogbookArtTests`, `CareerCrewTests` and `CareerArticlesTests`, 136 passed;
`-Filter career` 26 engine suites passed; `-Filter menu-original` 36 passed, engine errors clean.

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:<pose> --career-logbook
--presentation=original --det --mute --frames=120`), in the orchestrator's
`.scratch/logbook/captures/C22/`: `crew-picked` (THE CREW, 4 OF 6: the captain, the starting pilot
picked and washed, the mechanic, a pilot "Badly hurt, 21 day(s) left" in red; the right page the
pilot's three file lines, Gun 3 and Team 3 live, Air 4 and Nerve 4 greyed, FIRE; four recruits with
fees and HIRE; THE ARTICLES "Wages in force. A choice takes effect now." over "The full asking wage,
no share", wage bill $1,138), `crew-hire` (cash $1,207, the $1,208 recruit's HIRE greyed, "Not enough
cash." at the foot, the first HIRE focused, the captain's file), `crew-scrolled` (THE CREW, 9 OF 16,
"3 to 9 of 9" with the bar, the last pilot picked, the wage bill $3,327) and `articles` (day 3:
"morale 18, angry", "morale 8, leaving", "morale 25, low" in red, the wounded pilot's injury line;
WAGES, SHARES and MIXED along the foot, SHARES focused with its tag above "Wages in force; Shares
from payday, day 7."). Those are from before the personnel file. After it: `crew-recruits` (the
scrapbook's `:crew` aid, nobody picked, RECRUITS heading the right page with four candidates, fees
and HIRE), `crew-file` (`career:crew-picked`: the starting pilot's sheet, PERSONNEL FILE with FIRE,
"Pilot" with "morale 60", the PHOTO box and BIOGRAPHY's five rules, Gun 3, Air 4, Nerve 4 and Team 3
in pips with RAISE live on Gun and Team, two empty ruled rows, then the three caption lines; no
recruit shows) and `crew-file-scrolled` (`career:crew-scrolled`: "3 to 9 of 9", the last pilot's
sheet, every RAISE greyed at no experience). *Runs on lb-c22b:* the same units, 140 passed;
`-Filter career` 26 engine suites passed; `-Filter menu-original` 36 passed, engine errors clean.

**Verified.** The complete battery on the career branch at a90d3d097, which holds C22's personnel file, C24's aircraft rules, C29's Timeline and C31's third roster round, passed in 306.1 s: units 9711 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

*The brig (round 3).* The user, on C23's captives: "Crew tab": a BRIG block on the Crew page under the
crew list; a captive opens a sheet like the personnel file with RANSOM, RECRUIT and RELEASE. THE BRIG
stands between the list and the Articles while it holds captives, headed with the captives against its
cells ("THE BRIG, 3 OF 8"), a list row a captive (`LW_CAPTIVE_n`) with its ransom at the row's end. An
empty brig is left off, so the list keeps its full run. The list's foot rises over the block
(`CareerLogbookChrome.Scroll.Cut`), so a full brig of eight leaves the list two members and its scroll.
A press on a captive lays its file on the personnel file's card, hiding the recruits: CAPTIVE with
RANSOM, RECRUIT and RELEASE at the title's end, the name and what it was (the content's tag), the ransom,
the PHOTO box and BIOGRAPHY's rules, SKILLS in pips, then the recruit's terms and the tag's recruit and
release lines (and a rival ace's grudge), and each refused control's words in red ("RECRUIT: The crew
quarters are full"). The skills and the wage line are those of the member RECRUIT would enlist:
`Captive.Recruit` is pure in the captive's seed, so the file reads it without enlisting (`Spoils.CapturedAce`
is internal for it). No figure is invented and no rule added. The three controls keep the sale page's
keys (`CS_TRADE_n` at `CareerPrizesContent.CaptiveTop` plus three a captive) and its refusals; a press
turns the port page to its sale table and goes through `ScrapbookAction`, which sends a `CS_TRADE_` key
to the port page from the Crew screen as it sends the Zeppelin's. The pick is held by the captive, so one
ransomed, recruited or released closes the file; a recruit stands in the crew list at once.

By file: `CareerCrewSpread.cs` (the brig rows, the captive file, `ComposeSheet` shared by both files,
the port page passed in); `CareerPrizesContent.cs` (`CaptiveLines` split out of `Lines`, which still
reads it, and `CaptiveTop`); `CareerPortContent.cs` (`MarketLines` takes the captives' start from
`CaptiveTop`; the Market's SELL still lists no captive); `CareerLogbookChrome.cs` (`Scroll.Cut`);
`Spoils.cs` (`CapturedAce` internal); `OriginalLogbookScreen.cs` (`ScrapbookAction`, and `Pose` takes
`career:crew-brig`: the scrapbook's brig aid, a corporation's pilot, a pirate gang's hand and a rival's
captured ace, the ace picked). Tests in `OriginalLogbookTests`: after a prize haul with the brig at its
top, the brig lists every captive by name with its ransom, between the list and the Articles, no row
over another; a pick hides the recruits and lays the file with the name, rank, ransom, PHOTO,
BIOGRAPHY, the four skill words, the recruit's terms and the tag's lines, and the three live controls;
RANSOM pays and removes the captive, closing the file; RECRUIT adds a crew member and removes it;
RELEASE removes it for the tag's fame; all saved. With full quarters RECRUIT greys under "RECRUIT: The
crew quarters are full" in red. The Market's SELL test still finds no captive. Docs: the
`CareerCrewSpread`, `CareerPrizesContent`, `CareerPortContent`, `CareerMarketSpread` and
`CareerLogbookChrome` entries; `crew-brig` in `docs/cli.md`'s bullet (the hangar group shortened to fit).

*Runs on lb-c22c:* units `OriginalLogbookTests`, `OriginalCareerTests`, `OriginalCoverageTests`,
`CareerCrew*`, `CareerCargo*`, `CareerMarket*`, `PageOverlayTests` and `LogbookArtTests`, 177 passed;
`-Filter menu-original` 36 passed and `-Filter career` 26 passed, engine errors clean.

*The capture* `crew-brig` (`career:crew-brig`, in `.scratch/logbook/captures/C22/`): THE CREW, 3 OF 6 over
THE BRIG, 3 OF 8 with 'Thunder' Brannigan ($4,000), 'Rusty' Brannigan ($1,000) and 'Wildcard' Okonkwo
($18,000) picked; the file CAPTIVE with RANSOM, RECRUIT and RELEASE live, "A rival's named ace", "ransom
$18,000", Gun 9, Air 8, Nerve 8, Team 7, then "Pilot, $817 a week, RivalAce", "Recruit: a pilot at morale
25", "Release: +5 standing, +1 fame" and "Grudge +10 on a recruit, -15 on a release".

**Verified.** The complete battery on the career branch at e055db576, which holds C22's brig, C23, C25, C26, C29's plaques, C31's START, C34, C36 with C30, C37's blueprint and genworld's island biome (a853cadd7), ran in 539.2 s: engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical, units 9756 passed (6 skipped) and 1 failed, `SuiteShardsTests.The_checked_in_weights_file_names_only_registered_suites`, because the new `career-blueprint` suite had no weight; its measured 0.81 s was added to `analysis/engine-suite-weights.json` and that test passed alone.

*Hint lines.* The user does not want faded sentences that explain a control (they removed the flight check's swap hint and said of the refit's paint sheet "Again no description text "APPLY TO GANG...""): the Articles line drops the first day's " A choice takes effect now." (`CareerCrewContent.ArticlesLine` with `hint: false`; the scrapbook crew page keeps it).

**Original approach (kept for reference).**

**Goal.** The Crew tab lists the crew on the left and shows the picked member's file, skills and
raises on the right, with the port's recruits and HIRE.

**Evidence (confidence: lead-only).** Placement from the prototype. The crew page pages its blocks
today because they run past one scrapbook page.

**Approach.** The spread over the crew page's content, with a scrolled list in place of the paging.
The Articles are answered above: the foot of the crew list, as the user chose.

**Model recommendation.** A mid-tier model: one page on B15's pattern over a content class that
already holds every line; the Articles' place was the user's call, and the choice reuses the
scrapbook page's rows through `ScrapbookAction`.

**Verify.** The crew suites' raise, hire and fire cases through the new page; a posed capture with
every kind of line.

**⚠ Traps.** None known.

## C23 ☑ Market tab: ammunition and parts

**Landed.** The Market tab is the port's ammunition, parts and cargo as a spread. Two paper tabs, BUY and
SELL, stand up from the left page's top edge, and each shows only its own table and price. BUY lists the
shelf's rounds and rockets, then the market's guns and engines; SELL lists the hold's crates (one and ALL),
then its guns, engines, round lots and rockets. The picked line stands on the right page with one BUY or
SELL plaque. Every quantity, refusal and price is the port page's: no economy rule, save change or dice
draw is added, and no art slot.

*Buy and sell (the first TODO).* The user chose "Two paper sub-tabs". The tabs are plain fills with their
word, the showing one pale, the other shaded; a press on one opens its table at the top with its first
line picked.

*The prizes (the second TODO).* The user chose "Aircraft tab, SELL side": the found planes list with the
gang's planes on the Aircraft tab (C25), marked PRIZE, sold or kept there, and the full-deck question
becomes a prompt there; a captured zeppelin goes to the Zeppelin tab (C26). So the Market tab lists no
airframe, gang plane, found plane, zeppelin prize or captive. Today's sale page keeps its aircraft, prize
and full-deck flow untouched for C25 and C26 to take over before D41 deletes it. The brig's captives are
neither ammunition, parts nor cargo; the user put them on the Crew tab ("Crew tab", C22's third round),
where they are settled now. The crates
are cargo, not prizes (`Spoils.PrizePending` counts only found planes and zeppelins), so they sell here.

*No room.* No non-aircraft buy has a room limit: `Market.BuyRounds`, `BuyRockets`, `BuyGuns` and
`BuyEngine` refuse only on the shelf's stock and the cash (`Session/Career/Market.cs:50-132`); the deck-full
refusal is the airframe's, C25's. The cash refusal ("Not enough cash.") greys the plaque and stands in red
over it.

By file:
- `UI/Menu/Original/CareerMarketSpread.cs` (new, with its `.uid`): the page. The tabs are `LM_BUY` and
  `LM_SELL`; the table lines are list rows (`LM_ITEM_n`, a press picks), three cells each under bold
  column heads (Shelf or Held, Item, Price), faded while refused, in a `CareerLogbookChrome.Scroll` with
  its count and bar. The right page: the pick's name, its count and price, what a press does (SELL's
  line is the sale page's `SalePays`), the port's line and on BUY the broker's, the refusal in red, and
  the plaque. The plaque keeps the line's `CareerPortPage` key (`CS_SHELF_n`, or `CS_TRADE_n` at its
  `TradeLines` index) and enabled rule; a press turns the port page to its market or sale table
  (`TurnTo`) and goes through `ScrapbookAction` to it.
- `UI/Menu/Original/CareerPortContent.cs`: `MarketLines(career, state, sell)`, the BUY or SELL table with
  each line's port key, cells and refusal: the shelf lines, then the trade rows past the airframes, or the
  sale's crate rows and hold rows, picked out of `TradeLines` by the prize rows' fixed counts (two a found
  plane, two a zeppelin, two a crate kind, three a captive, then the planes). The scrapbook page is
  unchanged.
- `UI/Menu/Original/OriginalCareerScreen.cs`: `Port`, the port page the spread presses through.
- `UI/Menu/Original/OriginalLogbookScreen.cs`: the Market tab (`CareerPort`) builds the spread in place of
  the blank page it was. The scrapbook's `:port` aid lands on it. `Pose` takes `career:market-buy` (the
  port aid, the cash left at the first lot's price, the first part picked so its BUY greys over "Not
  enough cash.") and `career:market-sell` (the port aid's hold given three .50 guns, an engine, four
  rockets and two Valuables crates, on SELL).
- Tests in `CSVM.Tests/OriginalLogbookTests.cs`: BUY lists the shelf's rounds and rockets and the market's
  guns and engines by name on the left page, no airframe, the first line picked with BUY on the right; a
  lot of rounds, a rocket, a gun and an engine each take their price and land in the hold, saved. SELL,
  after a capture with found planes, a zeppelin and captives, lists the hold's crates, guns, engine, round
  lot and rockets and no plane, prize or captive row; a gun, the engine, a lot, a rocket and a crate each
  leave the hold for the port's price, the found planes still waiting. With no cash every BUY line is
  refused, the plaque greys under the red "Not enough cash." and a press changes nothing. The sub-tabs
  stand above the page and switch the table, each at its top with its first line picked.
- Docs: a new `CareerMarketSpread` entry with its index bullet; the `CareerPortContent` and
  `OriginalLogbookScreen` entries; the `--career-logbook` bullet in `docs/cli.md`, trimmed back under its
  cap.

*Runs on lb-c23:* units `OriginalLogbookTests`, `OriginalCareerTests`, `OriginalCoverageTests`,
`CareerMarketTests`, `CareerCargoTests`, `PageOverlayTests`, `LogbookArtTests` and `CareerFeatureTests`,
145 passed; `-Filter career` 26 engine suites passed (the pinned `--career-seed=` suites among them);
`-Filter menu-original` 36 passed, engine errors clean.

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:<pose> --career-logbook
--presentation=original --det --mute --frames=120`), in the orchestrator's
`.scratch/logbook/captures/C23/`: `market-buy` (BUY on, THE MARKET "1 to 18 of 25" with its bar: Kapuai's
.30, .40 and .50 rounds, the rockets, then the .30 and .40 guns; cash $16, so only the $16 .30 Dum-dum lot
stays live; the .30 gun picked, "On the shelf: 3", "Price $240", "Not enough cash." in red over the greyed
BUY) and `market-sell` (SELL on, THE HOLD: Valuables crate and Valuables, ALL, the .50 gun, the medium
engine, the .30 Dum-dum lot and the Armor-piercing rockets; the crate picked, "In the hold: 2", "The port
pays $1,200", the sale page's 40 % line with the broker's, SELL live).

**Verified.** The complete battery on the career branch at e055db576, which holds C22's brig, C23, C25, C26, C29's plaques, C31's START, C34, C36 with C30, C37's blueprint and genworld's island biome (a853cadd7), ran in 539.2 s: engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical, units 9756 passed (6 skipped) and 1 failed, `SuiteShardsTests.The_checked_in_weights_file_names_only_registered_suites`, because the new `career-blueprint` suite had no weight; its measured 0.81 s was added to `analysis/engine-suite-weights.json` and that test passed alone.

*Hint lines.* The user does not want faded sentences that explain a control (they removed the flight check's swap hint and said of the refit's paint sheet "Again no description text "APPLY TO GANG...""): BUY's note drops "A press buys one lot of 100 rounds, or one rocket, gun or engine, into the hold." and "Gun rounds are for the calibres the gang's planes mount.", SELL's "A press sells one; a crate kind's ALL sells every crate."; SELL keeps `SalePays`. Capture: `.scratch/logbook/captures/hints/market-buy-1920x1080.png`.

**Original approach (kept for reference).**

**Goal.** The Market tab buys and sells ammunition, rockets, parts and cargo on one spread: a table
on the left, the picked item on the right.

**Evidence (confidence: traced).** The port has four sub-pages stepped by one plaque:
`PortPages = { "AMMUNITION", "MARKET", "SELL", "ZEPPELIN" }` (`OriginalCareerScreen.cs:198`).
Decision 6 moves ammunition and parts here and splits selling between this tab and Aircraft.

**Approach.** One page over the content of the port's ammunition page and the non-aircraft lines of
its market and sale pages. How buy and sell share the spread and where the prize and found-plane lines
go are answered above: two paper sub-tabs, and the Aircraft tab's SELL side (the zeppelin's prize on the
Zeppelin tab).

**Model recommendation.** A mid-tier model: one page on B15's pattern over the port's content, whose
rows and actions it keeps through `ScrapbookAction`; both open questions were the user's calls.

**Verify.** The port suites' buy and sell cases for rounds, rockets, parts and goods through the
new page.

**⚠ Traps.** Today's sale page also settles prizes and asks which plane to sell when the deck is
full; that flow must land somewhere before D41 deletes the page. The found planes' SELL IT and KEEP IT
and the full-deck question are on the Aircraft tab (C25); a captured zeppelin's SELL and RANSOM (C26)
and the brig's captives (C22 round 3) are still the sale page's only.

## C24 ☑ Aircraft rules: stock fit on offer, whole-plane sale

**Landed.** A plane bought at a port arrives in its type's stock fit and is charged as the airframe
plus those parts; a sold plane leaves whole, with everything fitted, and nothing reaches the hold.
The shelf still holds airframe counts, so the save format does not change. No dice draw is added
and no tune moves.

*The whole-plane value (the TODO).* The user chose "Minus the repair quote": a plane's value is its
catalogue value as built, the hangar's own bill for the build (`HangarEconomy.Price(build, null)`,
the same call `Workshop` prices a refit's weight with), which counts the armour at its zones'
capacity and every part whole. A sale pays that at the sell rate less the hangar's existing repair
quote for the plane (`Workshop.ShopQuote`'s cost), never below $0. Worn armour and damaged parts
therefore cost exactly what mending them would, counted once, and `DamagedSellShare` no longer
touches a plane (it still prices a damaged hold part). A wreck whose quote passes its value sells
for $0: the sale is still allowed, since it frees the deck place, and the ledger records it at $0.

*An example* (the start port, no quartermaster, standing factor 1.0): a Devastator's airframe is
$4,250, and its stock fit (three twin guns of .50, .40 and .30, two hardpoints a wing, five armour
presses a zone, the middle engine) brings its whole value to $9,930. It cost $4,250 bare before and
costs $9,930 fitted now. Sold undamaged it fetched $2,516 before (its bare value at 40 %, with the
engine and guns going to the hold to be sold apart) and fetches $3,972 now; with five nose armour
units lost and the engine damaged its repair quote is $657, so it fetches $3,315.

By file:
- `Session/Career/Market.cs`: `BuyAirframe(airframe, type, fit)` builds `CareerState.Starter(airframe,
  0, fit)`, the found plane's call (`Spoils.cs:336`), renames it with `FreeName` and charges
  `PlaneBuyPrice`, the build's `WholeValue` at `BuyPrice`, as one Market entry; gunless without a fit,
  as a found plane is. `PlaneSalePrice` takes an index or a plane and is `SellPrice(WholeValue)` less
  `Workshop.ShopQuote(plane).Cost`, floored at 0. `SellOff` no longer puts the engine and guns in the
  hold.
- `Session/Career/PlaneInstance.cs`: `BareValue` is gone; `WholeValue` is the hangar's bill for the
  build.
- `Session/Career/Workshop.cs`: `ShopQuote` also takes a `PlaneInstance`, so a found plane's sale
  reads it; the index form calls it.
- `Session/Career/Spoils.cs`: `FoundPlaneSalePrice` is `Market.PlaneSalePrice` of the found plane.
- `Session/Career/CareerState.cs`: `Bare`'s summary names salvage, its one caller now.
- `UI/Menu/CareerFeature.cs`: `StockFit(airframe)` is the stock loadout lookup that `Start`,
  `CompleteSortie` and `AirframeLabel` already made, and `BuyAirframe` passes it.
- `UI/Menu/Original/CareerPortContent.cs`: the market page's airframe line prices
  `PlaneBuyPrice(airframe, career.StockFit(airframe))`, so the price it shows is the price charged;
  its text is unchanged. The sale page's lines already read `PlaneSalePrice`.
- `UI/Menu/Original/CareerPoseAid.cs`: `FillSeats` credits the aid each plane's `PlaneBuyPrice` and
  no longer fits a hold engine, since the plane arrives with one; its planes now carry stock armour.
- Tests: `CareerMarketTests` (a bought plane's build equals `Starter`'s stock fit, guns, engine,
  armour and hardpoints, it flies, and the ledger entry is the airframe plus every part at the buy
  rate; a plane mended of its starting wear sells at its whole value, the same plane worn sells for
  exactly its quote less, the hold stays empty, the last flyer stays; a wreck whose quote passes its
  value sells for $0), `CareerCargoTests` (a found plane sells whole at its whole value, the hold
  empty), `CareerFeatureTests` and `OriginalCareerTests` (the bought plane flies, a sale leaves the
  hold empty, the last flyer's sale row greyed with the bought plane wrecked).
- Docs: `docs/career-mode.md` (the hangar section's purchase and sale, the economy's money table and
  the tunes' Market and Selling rows), the `Market`, `PlaneInstance`, `Workshop`, `Spoils`,
  `PortShelf` and `CareerFeature` entries.

*Runs on lb-c24:* units filtered `Career|Logbook`, 796 passed; units filtered
`Original|Overlay|Hangar|Campaign`, 1125 passed; `-Filter career` 26 engine suites passed (the
pinned `--career-seed=` suites among them); `-Filter menu-original` 36 passed, engine errors clean.

**Verified.** The complete battery on the career branch at a90d3d097, which holds C22's personnel file, C24's aircraft rules, C29's Timeline and C31's third roster round, passed in 306.1 s: units 9711 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** A plane bought at a port arrives with its type's stock guns, engine and armour at a price
that includes them, and a sold plane leaves with everything fitted to it, paid as a whole.

**Evidence (confidence: traced).** The market sells bare airframes: `Market.BuyPlane` pays the
airframe's cost and adds `CareerState.Bare(airframe, name)` (`CSVM/src/Session/Career/Market.cs:78-91`,
`CareerState.cs:197-200`, which cites the career design's decision 14). A sale pays the bare value:
`PlaneSalePrice` is `SellPrice(BareValue)` (`Market.cs:190`). A stock-fitted build already exists
for the starting plane and for a plane found in a transport (`Spoils.cs:298`, a
`CareerState.Starter` build of `stockFit`'s fit).

**Approach.** Buying builds the stock fit through the same call the found plane uses and charges
airframe plus parts at the buy rate. Selling pays the plane's whole value at the sell rate and moves
no part to the hold. The shelf still holds airframe counts, so the save format does not change.
Update `docs/career-mode.md` where it states decision 14. The whole-plane value's formula for worn
armour and damaged parts is answered above: the build's catalogue value at the sell rate, less the
hangar's repair quote.

**Model recommendation.** A mid-tier model: a rules change in `Market` over calls that already
exist (`CareerState.Starter`, `HangarEconomy.Price`, `Workshop.ShopQuote`), with the value's formula
the user's call.

**Verify.** Engine-free tests: a bought plane's build equals the stock fit and the ledger shows
airframe plus parts; a sold plane's price is its whole value and the hold is unchanged. The pinned
`--career-seed=` suites still pass.

**⚠ Traps.** No new dice: #429's draw-stability rule keys every stream by name, and a stock fit
needs none. This is an economy change on a branch whose retune waits for later phases; move no
tune. Rolled fits and worn offers are decision 8's follow-up, not this item.

## C25 ☑ Aircraft tab

**Landed.** The Aircraft tab is the port's planes as a spread, with BUY and SELL paper sub-tabs shaped as
the Market's. BUY lists the shelf's airframes (AIRCRAFT ON OFFER); SELL lists the found planes, marked
PRIZE, then the gang's planes (THE DECK). The right page is the picked plane's sheet: its type line, a
plain box in place of a picture, its condition report and damage with the repair quote, the price with
its sum, and BUY, SELL, or a prize's SELL and KEEP. No economy rule, save change, dice draw or art slot is
added.

*The sheet.* No plane picture of the project's own exists (the logbook's art slots hold none, and the
original's plane icons and blueprints are the game's images, which decision 5 keeps off these screens),
so a plain box holds the picture's place with the type's name in it. The figures are only the hangar's:
`CareerHangarContent.FitLines` (armour by zone against capacity, engine, guns, hardpoints) and the
damage with `Workshop.ShopQuote`; no speed, climb or turn. BUY's price is `Market.PlaneBuyPrice` of the
stock fit, with the line "Its value as fitted, $W, at the port's buy price."; SELL's is
`Market.PlaneSalePrice` (a found plane's `Spoils.FoundPlaneSalePrice`), with "Sold whole: its value $W
fetches $S here, less the repair quote of $Q." (C24's rules).

*The prizes.* The user's C23 call, "Aircraft tab, SELL side": a found plane lists with the gang's planes
marked PRIZE, and its sheet carries SELL (the sale page's SELL IT) and KEEP (KEEP IT), with a note: "KEEP
puts it on the deck." or "The deck is full: KEEP asks which plane to sell."

*The full-deck question.* Today's sale page asks through `CareerPrizesContent.Lines`: KEEP IT on a full
deck calls `ask(found)`, which sets `CareerPortPage._keeping`, and the sale table becomes one "SELL
<plane>" row a gang plane plus CANCEL (`CareerPrizesContent.cs:30-46`, `CareerPortPage.cs:249-257`). The
spread reads that state (`CareerPortPage.Keeping`) and lays a sheet over the right page headed THE DECK IS
FULL, "Sell a plane to keep <prize>.", with a plaque a gang plane ("SELL Devastator 1, $3,880") and
CANCEL, each keyed as the port page keys its question rows, so the sale for room, its refusal ("No other
plane could fly" unless the prize flies) and the keep are the sale page's own. CANCEL, Back, a click off
the rows and a sub-tab put it away.

*Refusals.* A full deck greys BUY under "The hangar deck is full." in red, no cash under "Not enough
cash."; the last plane able to fly greys its SELL under "No other plane could fly." The content gives
each (`CareerPortContent.TradeLines`).

By file:
- `UI/Menu/Original/CareerAircraftSpread.cs` (new, with its `.uid`): the page. Sub-tabs `LA_BUY` and
  `LA_SELL`, table lines `LA_ITEM_n` (count or PRIZE, name, price; a press picks), the sheet, the plaques
  on `CareerPortPage`'s `CS_TRADE_n` keys and enabled rules, the question. A press turns the port page to
  its market or sale table (`TurnTo`) unless the question is asking, then goes through `ScrapbookAction`.
- `UI/Menu/Original/CareerPortContent.cs`: `AircraftLines(career, state, sell)` and its `AircraftLine`
  record: BUY the shelf's airframes, each with the stock-fitted plane it sells as; SELL the found planes
  (keys `2i` and `2i+1` in `TradeLines`) then the gang's planes (after every prize row), each with its
  `TradeLines` refusal.
- `UI/Menu/Original/CareerHangarContent.cs`: `FitLines(PlaneInstance)`, which the index form calls, and
  `ConditionLine(state, plane)`, the damage and `ShopQuote(plane)`; the damage list is shared with
  `DamageLine`.
- `UI/Menu/Original/CareerPortPage.cs`: `Keeping`, the found plane the question asks about.
- `UI/Menu/Original/OriginalLogbookScreen.cs`: the Aircraft tab builds the spread; `ScrapbookAction`
  sends the Aircraft screen's presses to the port page; `Pose` takes `career:aircraft-buy` (the port aid,
  credited the first airframe's price), `career:aircraft-sell` (the prizes aid's capture on SELL, its
  waiting prize picked) and `career:aircraft-full` (that prize's KEEP pressed on the full deck).
- Tests in `CSVM.Tests/OriginalLogbookTests.cs`: BUY lists the shelf's airframes by type with the first's
  fit on the sheet; a buy into a free deck place takes `PlaneBuyPrice` of the stock fit and adds the
  stock-built plane, saved; on the full deck BUY greys under the red refusal and a press changes nothing.
  SELL lists the gang's planes; a worn starter sells for `SellPrice(WholeValue)` less its quote, the hold
  left empty; the last plane able to fly is refused in red and stays. Two found planes list first marked
  PRIZE with SELL and KEEP; one sells for its whole price, the other is kept onto the deck. After a
  capture on a full deck, KEEP shows THE DECK IS FULL with a priced SELL a gang plane and CANCEL; CANCEL
  and Back change nothing; a SELL sells that plane and keeps the prize.
- Docs: a new `CareerAircraftSpread` entry with its index bullet; the `CareerPortContent`,
  `CareerHangarContent`, `CareerPortPage`, `CareerMarketSpread` and `OriginalLogbookScreen` entries; the
  `--career-logbook` bullet in `docs/cli.md`, trimmed back under its cap.

*Runs on lb-c25:* units `OriginalLogbookTests`, `OriginalCareer*`, `OriginalCoverageTests`,
`CareerMarketTests`, `CareerCargoTests`, `PageOverlayTests`, `LogbookArtTests` and `CareerFeatureTests`,
161 passed; `-Filter career` 26 engine suites passed (the pinned `--career-seed=` suites among them);
`-Filter menu-original` 36 passed, engine errors clean.

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:<pose> --career-logbook
--presentation=original --det --mute --frames=120`), in the orchestrator's
`.scratch/logbook/captures/C25/`: `aircraft-buy` (BUY on, the Brigand at $9,863 and the Devastator at
$9,930; the Brigand's sheet with 25/25 armour, medium engine 2, twin .60, .30 and .30 guns, two
hardpoints a wing, "Nothing damaged; no repair owed.", BUY live), `aircraft-sell` (SELL on, Hellhound 1
marked PRIZE over Devastator 1, Devastator 2 and Warhawk 1; the Hellhound's sheet, "The port pays
$4,191", its sum with a $0 quote, the full-deck note, SELL and KEEP) and `aircraft-full` (THE DECK IS FULL
over the right page, "Sell a plane to keep Hellhound 1.", three priced SELL plaques and CANCEL).

**Verified.** The complete battery on the career branch at e055db576, which holds C22's brig, C23, C25, C26, C29's plaques, C31's START, C34, C36 with C30, C37's blueprint and genworld's island biome (a853cadd7), ran in 539.2 s: engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical, units 9756 passed (6 skipped) and 1 failed, `SuiteShardsTests.The_checked_in_weights_file_names_only_registered_suites`, because the new `career-blueprint` suite had no weight; its measured 0.81 s was added to `analysis/engine-suite-weights.json` and that test passed alone.

*Hint lines.* The user does not want faded sentences that explain a control (they removed the flight check's swap hint and said of the refit's paint sheet "Again no description text "APPLY TO GANG...""): a prize's sheet drops "KEEP puts it on the deck." and "The deck is full: KEEP asks which plane to sell.", and the full-deck sheet drops "It is sold whole at the price on its plaque." Captures: `.scratch/logbook/captures/hints/aircraft-sell-1920x1080.png`, `aircraft-full-1920x1080.png`.

**Original approach (kept for reference).**

**Goal.** The Aircraft tab lists the port's aircraft on offer and the gang's own planes for sale on
the left, and the picked plane's sheet (silhouette, fit, price) on the right, with BUY and SELL.

**Evidence (confidence: lead-only).** Placement from the prototype's Aircraft screen. Needs C24.

**Approach.** One page over the aircraft lines of today's market and sale content, after C24.

**Model recommendation.** A mid-tier model: one page on C23's pattern over the port's content, with the
full-deck question read from the port page's own state.

**Verify.** The port suites' plane cases through the new page: buy with a free deck place, refuse
on a full deck, sell with another plane able to fly.

**⚠ Traps.** The prototype's flight figures (speed, climb, turn) are invented; show only what the
hangar's data gives.

## C26 ☑ Zeppelin tab

**Landed.** The Zeppelin tab is the port's zeppelin page as a spread. The left page holds the modules'
table in the content's columns (Level, System, Days, Price), the wrecked cells' two repair rows under it,
the zeppelin's lines (the wrecked cells' line in red), and CAPTURED ZEPPELINS with each prize's SELL and
RANSOM. The right page shows the picked module on the cutaway, its tag, each control's refusal in red,
and UPGRADE (plus REPAIR AT YARD and REPAIR IN SHOP for the wrecked cells) along the foot. Every word,
figure, refusal and action is `CareerZeppelinContent`'s or the sale page's. No save change, no dice draw
and no new economy rule.

*The cutaway (the user's call: "Placeholder cutaway").* B11 had already rendered it: `zeppelin_cutaway`
(one frame, every module at the prototype's dimmed fill) and `zeppelin_highlight` (nine frames, one
module each at full fill), both 357x135 in `CSVM/data/logbook/slots.json:38-39`, from
`scripts/RenderLogbookPlaceholders.ps1`. Their `frameNames` (Hangar deck, Machine shop, Crew quarters,
Gun deck, Gas cells, Engines, Radio room, Cargo hold, Brig) are `CareerWords.Words` of
`ZeppelinModule` in enum order (`Session/Career/Zeppelin.cs`), so frame n is module n and no art was
re-rendered. No slot file changed. A new `LogbookArtTests` case pins that order.

*Refusals away from a shipyard (the trap).* The tab is reachable at any port. A row the content refuses
reads faded but stays pickable. The picked module's controls grey under the content's own words,
prefixed by the control: away from a yard, "UPGRADE: No shipyard at this port" and "REPAIR AT YARD: No
shipyard at this port" (`Zeppelin.YardRefusal`, `Zeppelin.cs:193-198`). REPAIR IN SHOP needs only a
mechanic and stays live there, as the content gives it (`CareerZeppelinContent.cs:48-51`).

*The captured zeppelin's prize (decision for C23/C25).* Today's sale page settles it as two separate rows,
SELL and RANSOM, each straight to `CareerFeature.SettleZeppelinPrize` with no refusal and no tie to the
found planes' KEEP IT flow (`CareerPrizesContent.cs:63-71` before this item). It is small and separate,
so it shows here. The two rows move into `CareerPrizesContent.ZeppelinLines`, which the sale page's
`Lines` still reads, so the scrapbook page is unchanged. C23 should leave these rows off the Market
(they are `ZeppelinLines`' rows inside `Lines`).

By file:
- `UI/Menu/Original/CareerZeppelinSpread.cs` (new, with its `.uid`): the page. Module rows
  (`LZ_MODULE_n`) and repair rows (`LZ_CELLS_0`, `_1`) pick; prize rows (`LZ_PRIZE_n`) settle through
  `ZeppelinLines`' actions. The controls keep `CareerPortPage`'s keys (`CZ_MODULE_n`, `CZ_CELLS_YARD`,
  `CZ_CELLS_QUEUE`) and the content's enabled rules, and a press goes through `ScrapbookAction`. The
  hangar deck is picked until another is. Prizes past the page's foot are left off (a `ponytail:`
  note; one prize fits under a wrecked, busy yard).
- `UI/Menu/Original/OriginalLogbookScreen.cs`: the Zeppelin tab builds the spread; `ScrapbookAction`
  sends the Zeppelin screen's presses to the port page, as it sends the Timeline's to the bridge. `Pose`
  takes `career:zeppelin` (the scrapbook's zeppelin aid: Hollywood's shipyard, $10,000, the hangar deck
  at its top, the gun deck too dear, the cells wrecked; the cells picked) and `career:zeppelin-away`
  (the bridge aid's start port with no shipyard, the cells wrecked and a captured zeppelin waiting; the
  cells picked).
- `UI/Menu/Original/OriginalCareerScreen.cs`: `Port`, the port page, beside `Bridge`.
- `UI/Menu/Original/CareerPrizesContent.cs`: `ZeppelinLines`, split out of `Lines`.
- Tests: `OriginalLogbookTests` (every module's row in the content's words on the left page with the
  zeppelin's lines, no cell rows while sound; the hangar deck's frame on the cutaway first, a pick turns
  the frame, heading, tag and UPGRADE key to that module; wrecked cells add both repair rows, which pick
  the cells and put both repairs at the foot; at Hollywood, short of the price UPGRADE greys under
  "Not enough cash", with cash it pays the quote, sets the yard and is saved, and the yard's refusal
  follows; REPAIR AT YARD pays the yard's price and greys the shop's repair under "The shipyard is
  mending them"; at the start port both yard controls grey under "No shipyard at this port", the shop's
  repair queues, and RANSOM pays the ransom and the prize rows go). The empty-spread test moves to the
  Aircraft tab. `OriginalCoverageTests`' zeppelin journey picks the hangar deck at a shipyard and
  upgrades it through `CZ_MODULE_0`. `LogbookArtTests`: the highlight frames follow the modules' order.
- Docs: a new `CareerZeppelinSpread` entry with its index bullet; the `OriginalLogbookScreen` and
  `CareerPrizesContent` entries; the `--career-logbook` bullet in `docs/cli.md` (its opening shortened
  to stay under the cap).

*Runs on lb-c26:* units `OriginalLogbookTests`, `LogbookArtTests`, `OriginalCoverageTests`,
`OriginalCareerTests`, `CareerZeppelin*`, `CareerCargoTests` and `PageOverlayTests`, 161 passed;
`-Filter menu-original` 36 passed, engine errors clean; `-Filter career` 26 engine suites passed.

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:<pose> --career-logbook
--presentation=original --det --mute --frames=120`), in the orchestrator's
`.scratch/logbook/captures/C26/`: `zeppelin` (Hollywood, $10,000: Hangar deck 3 with dashes and Gun
deck 2 at $20,000 faded, the other seven live at $8,000, Repair at yard 3 days $3,000, Repair in shop
24 h $2,250; "Gas cells wrecked, travel at half speed" in red, planes 2 of 8, crew 3 of 6, upkeep $950;
the right page Gas cells with its frame lit on the cutaway, its tag, UPGRADE, REPAIR AT YARD and REPAIR
IN SHOP all live) and `zeppelin-away` (the start port, $6,000: every module row faded, Repair at yard
faded, Repair in shop live; CAPTURED ZEPPELINS with "Zeppelin: SELL $45,000" and "Zeppelin: RANSOM
$27,000"; "UPGRADE: No shipyard at this port" and "REPAIR AT YARD: No shipyard at this port" in red over
the greyed plaques, REPAIR IN SHOP live).

**Verified.** The complete battery on the career branch at e055db576, which holds C22's brig, C23, C25, C26, C29's plaques, C31's START, C34, C36 with C30, C37's blueprint and genworld's island biome (a853cadd7), ran in 539.2 s: engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical, units 9756 passed (6 skipped) and 1 failed, `SuiteShardsTests.The_checked_in_weights_file_names_only_registered_suites`, because the new `career-blueprint` suite had no weight; its measured 0.81 s was added to `analysis/engine-suite-weights.json` and that test passed alone.

**Original approach (kept for reference).**

**Goal.** The Zeppelin tab shows the modules with their levels and upgrades and the hull's state,
with the picked module marked on a cutaway of the airship.

**Evidence (confidence: lead-only).** Today this is the port's fourth sub-page, a table of nine
modules and two cell rows. The cutaway is the prototype's idea and has no art yet.

**Approach.** One page over the zeppelin page's content. The cutaway is a B11 and E51 art slot with
one highlight picture per module.

**Model recommendation.** A mid-tier model: one page on B15's pattern over a content class that
already holds every row, with the art already in B11's set.

**Verify.** The zeppelin suites' upgrade and repair cases through the new page; a posed capture
with every kind of row.

**⚠ Traps.** The page is reachable away from a shipyard as a tab, which the port's sub-page was
too; keep each row's refusal as the content gives it.

## C27 ☑ Standing spread

**Landed.** The Standing tab is the reputation page as a spread: a gauge row per faction, the
factions that are not rivals down the left page, the rival gangs down the right page under RIVALS
with their strength, grudge and aces, each page's list scrolled once it runs past the page. Every
word, tier and threshold is the career's own: the tier words are `CareerReputationContent.TierWords`
(hated, disliked, neutral, liked, trusted) through `Standing.Tier`, and the gauge's ticks are
`CareerTunes.StandingTierFloors` (-60, -25, 25, 60) on `Standing.Min` to `Max`. None of the
prototype's tiers or its -10 and 25 colour lines are used. No save change and no dice draw.

*The user's answers on the first captures.* The rivals keep their own RIVALS page and the focus tag
hangs where it does. "Remove heat from the page. That's what we have the pocket watches for. Are
those lists scrollable?" So the heat, fame and hunt lines left the spread, and the lists scroll. On
the scrolled captures the user put the hunted region, the one line the stopwatches do not carry, on
the chart's COMING EVENTS note while a hunt is on, and asked "Add a scroll bar": each list that
scrolls has a slim bar, the count at the heading kept.

By file:
- `UI/Menu/Original/CareerStandingSpread.cs` (new, with its `.uid`): the page. A row
  (`CN_STANDING_n`, the scrapbook's key and index) writes the faction's name, its tier word and
  standing against the right edge (red below 0), and a gauge under it: a faint bed, the fill from 0
  to the standing (red below 0), a tick at each tier floor and a darker one at 0. The gauge is plain
  board fills and strokes; no art slot fitted and none was added. A rival's row is its `RivalRows`
  head ("BLACK HAT, Northwest"), its strength and grudge line faded under the gauge, then an ace a
  line ("Ldr Name, Airframe, active"); every gang's block takes the longest roster's height. The left
  page shows ten factions and the right four gangs of four aces before they scroll (keys
  `CareerScrapbookPage.ListKey` and `CareerReputationPage.RivalListKey`). The focused row wears a
  string tag with `Tip` (what its tier gives) on the other page, laid as an overlay of its own so
  that page's words stay under it. The rows do nothing on a press, as on the scrapbook, so no
  `ScrapbookAction`. `Reveal` scrolls a faction's row into view for a pose.
- `UI/Menu/Original/CareerLogbookChrome.cs`: `Scroll`, the logbook's scrolled list, which C22's crew
  list can take as well. Entries at one pitch between a top and a foot on one page; as many as fit
  show (`Shown`, `Y`), and the shell's own `OriginalList` machinery moves the rest (`List`): the
  wheel over the list, a walk off either end through `OriginalFocus.Move`, which scrolls a row and
  lands on the entry now where the focus stood (hence the one pitch), and a drag on the thumb, the
  shell's own thumb drag for any `ListWindow` with one. `Reveal` brings an entry into view,
  `ComposeCount` writes "1 to 5 of 7" at the heading's right end, faded, and `ComposeBar` draws the
  bar in the paper's margin right of the writing, in plain fills like the gauges: a faint track the
  window's height and a 4-wide thumb (12-wide grip) sized and placed by
  `ListWindow.ThumbHeightFor` and `ThumbYFor`. A list that fits has neither count nor bar. It reuses
  `CareerChrome.Shown`, the scrapbook tables' clamp.
- `UI/Menu/Original/CareerChartContent.cs`: `Coming` adds "Hunted region: Northwest" (the
  Reputation page's own words in `HeatLines`) after the defence and event lines while
  `Notoriety.HuntedRegion` stands, that is heat at the closed line with a heat region; the COMING
  EVENTS card keeps its tilt.
- `UI/Menu/Original/CareerContractsSpread.cs`: the board's offers are a `Scroll` ending above the
  reveals tag's room, so five show at the B15 pitch and a sixth or seventh scrolls instead of
  closing the rows up; the tag hangs under the last offer showing and covers none (its `ponytail:`
  note is gone). A new pick scrolls into view once, so the `contracts-hollywood` aid's desert offer
  shows without undoing a reader's own scroll.
- `UI/Menu/Original/CareerReputationContent.cs`: `Gang` (one rival's lines of `RivalRows`, which
  now joins them) and `Gauged`, `Met` then the rival gangs not met yet. A rival with standing 0 and
  no offer naming it is not in `Met`, so without `Gauged` the spread would mark no rival at all;
  `Met` itself is unchanged, so the scrapbook page and its keys are too.
- `UI/Menu/Original/OriginalLogbookScreen.cs`: the Standing tab builds the spread. The scrapbook's
  `:reputation` aid (factions at -70, -30, 30 and 65, the four rivals, aces captive, dead, defected
  and away, the hated nation focused) opens `CareerReputation`, which the logbook owns, so it lands on
  the spread as `:hangar` does. `Pose` takes `career:standing-rivals`: that aid with two of the
  crew's rolled pilots defected to the last rival (`Rivals.Join`), so the rivals run past their
  page, scrolled to that gang with its row focused. `career:chart-hunted` is `career:chart` with heat
  80 over the Northwest.
- Tests in `CSVM.Tests/OriginalLogbookTests.cs`: the spread writes no heat or fame line; every
  gauged faction is a row, keyed in `Met`'s order first; each rival's row is on the right page under
  its `Gang` head with its strength line and a captive ace's phrase; the hated nation's row is on the
  left page with "hated -70" and a red fill 70 of 200 of the gauge long; focusing it hangs the tag
  with the refused mooring and the port prices, over the right page's words; no two rows overlap.
  Each Standing page with a long list (all 13 other factions met; a rival with two defectors) shows
  its count, a walk down off its last row lands on the next entry now on the page, no row or line
  passes the page's foot, and the wheel takes it back to its top. A seven-offer board shows five
  with "1 to 5 of 7", the walk off the fifth brings the sixth into view, the tag hangs clear of the
  offers, and the wheel returns it to the top. Each scrolled list's bar thumb stands at its track's
  head, the board's 5/7 of the window tall, and moves down with the walk; the Standing spread whose
  lists fit draws no bar. COMING EVENTS names the hunted region at heat 80 and not at heat 60 with the
  same heat region.
- Docs: a new `CareerStandingSpread` entry with its index bullet; the `CareerReputationContent`,
  `CareerContractsSpread`, `CareerLogbookChrome` and `CareerChartContent` entries; the
  `--career-logbook` bullet in `docs/cli.md` names the `chart-hunted`, `reputation` and
  `standing-rivals` poses.

*Runs on lb-c27:* units `OriginalLogbookTests`, `OriginalCareerTests`, `OriginalCoverageTests`,
`PageOverlayTests` and `LogbookArtTests`, 89 passed; `-Filter career` 26 engine suites passed;
`-Filter menu-original` 36 passed, engine errors clean.

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:<pose> --career-logbook
--presentation=original --det --mute --frames=120`), in the orchestrator's
`.scratch/logbook/captures/C27/`: `standing` (`career:reputation`: Hollywood Knight trusted +65,
Blake Aviation liked +30, three neutral factions and Pacifica hated -70 in red on the left, no heat
lines; all four rivals on the right, an ace a line, Black Hat disliked -30; Pacifica focused, its tag
over Medusa's block), `standing-rivals` (`career:standing-rivals`: RIVALS "2 to 4 of 4", Broadway
Bomber, Medusa and Black Hat with its six aces, the last two the defectors, Black Hat focused with
its tag on the left page) and `contracts-hollywood` (`career:contracts-hollywood`: a six-offer board
at "2 to 6 of 6", scrolled to the picked desert escort, washed, THE JOB on the right), both from
before the bar; `standing-rivals-bar` and `contracts-bar` (the same poses with the bar: the rivals'
thumb in the lower three quarters of its track, the board's from its second fifth down) and
`chart-hunted` (`career:chart-hunted`: COMING EVENTS reads "Hunted region: Northwest" over "Next
payday: day 7", the heat watch at 80, Hollywood's tag saying the law has closed the port).

*The tag's thread.* After the user's "what happened to the thread?" (B14), the Standing tag is pinned
too: a small pin on the focused row's edge facing the tag, at the row's foot so the tier word stays
clear, another on the tag's nearest corner, the thread between them crossing the gutter. The tag
hangs on the other page, so it cannot cover its own row and keeps its place. Capture
`tags/standing-tag`.

**Verified.** The complete battery on the career branch at 73600b9a0, which holds C21, C27, C28, C32 and C33 with the genworld biome merge, passed in 541.6 s: units 9696 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** The Standing tab shows every faction's standing as a gauge row across both pages, rivals
marked.

**Evidence (confidence: lead-only).** `CareerReputationPage` is the scrapbook page today.

**Approach.** One page over the reputation page's content.

**Model recommendation.** A mid-tier model: one page on B15's pattern over a content class that
already holds every word; the only judgement is where the rivals go, read from `Rivals` and `Met`.

**Verify.** A posed capture, and the reputation page's suites through the new page.

**⚠ Traps.** The prototype's tier words and thresholds are invented; use the career's own.

## C28 ☑ Ledger spread

**Landed.** The Ledger tab is the ledger page as a spread: THIS WEEK on the left page, the week's cash
in and out and then each category's total for the week; THE LEDGER on the right, the ledger's cash
and debt and then every entry, newest first, scrolled once it runs past the page. Every line is the
ledger's own (`Ledger.Cash`, `Ledger.Debt` and its entries, `Ledger.cs:51-75`). No save change and no
dice draw.

*What stays out.* The prototype's right page holds four blocks the career's state does not keep as
ledger lines, so none is drawn: the worth block's Aircraft, Parts and ammunition, Cargo and Net
(a valuation of the planes and the hold, which no ledger line holds; only Cash and Debt are kept),
the record (Sorties flown, Contracts met, Enemies downed, Prizes taken, Planes lost: the career keeps
sorties and kills per plane and per crew member, `PlaneInstance.cs:59-62`, `CrewMember.cs:129-131`,
but no gang tally of contracts met or prizes taken), and the wage list (the crew's, C22's page). The
left page's "Due on payday" forecast stays out too: it is the next payday's bill computed from the
crew, the zeppelin and the debt, not a line the ledger keeps. Heat and fame stay on the chart's
stopwatches.

*SCUTTLE (the TODO).* B14's proposal was an open TODO whose BACK half B14 settled from the code (Back
closes the career, as the bridge does); its SCUTTLE half was never put to the user, so SCUTTLE stays
the moored column's last plaque on the Chart. The question is in this item's report.

By file:
- `UI/Menu/Original/CareerLedgerSpread.cs` (new, with its `.uid`): the page. The left page writes
  `Week`'s two lines in the row's size, then `WeekByKind`'s lines in the detail size at a 17 pitch,
  each amount against the writing's right edge, red where it cost the gang. The right page writes
  "Cash $n" and "Debt $n" (the bridge's word for the debt), then the entries as list rows
  (`EntryRowPrefix`, `CL_ENTRY_n`, the day and category as the label, the amount at the right) in a
  `CareerLogbookChrome.Scroll` keyed `CareerScrapbookPage.ListKey`, with its count and bar. The rows
  do nothing on a press, as Standing's; the scrapbook page's REPUTATION plaque is the Standing tab and
  its BACK the Back command, so the spread has no `ScrapbookAction`.
- `UI/Menu/Original/CareerLedgerContent.cs`: `Entries` (every entry newest first: head, amount,
  whether it cost) and `WeekByKind` (the week's entries totalled by category, money in, then money
  out, then debt with no cash). `Recent` is `Entries`' first fourteen joined as before. A bill charged
  with no cash left writes a $0 cash line before its arrears (`Ledger.Charge`), which read "debt $0"
  on both pages; it now reads "$0", the scrapbook page's one change.
- `UI/Menu/Original/OriginalLogbookScreen.cs`: the Ledger tab builds the spread. The scrapbook's
  `:ledger` aid (eight days in, past the first payday) lands on it. `Pose` takes
  `career:ledger-payday`: that aid with a contract fee earned, which pays the next three paydays in
  full, then a sale on day 29, so the week has money in and out and the entries run past the page.
- Tests in `CSVM.Tests/OriginalLogbookTests.cs`: after a payday with a fee, a repair and an event's
  debt, the left page heads THIS WEEK over `Week`'s lines and each kind (the fee first in ink, the
  repair red, the event's debt last), the right page writes the ledger's cash and debt and lists every
  entry newest first on its rows, no heat or fame line shows, and a press on an entry changes nothing;
  a week holding all twenty categories fits the left page above its foot, and the right page's
  entries show their count and bar, a walk off the last row brings the next into view, and the wheel
  returns the list to its top.
- Docs: a new `CareerLedgerSpread` entry with its index bullet; the `CareerLedgerContent` and
  `OriginalLogbookScreen` entries; the `--career-logbook` bullet in `docs/cli.md`.

*Runs on lb-c28:* units `OriginalLogbookTests`, `OriginalCareerTests`, `OriginalCoverageTests`,
`PageOverlayTests` and `LogbookArtTests`, 94 passed; `-Filter career` 26 engine suites passed;
`-Filter menu-original` 36 passed, engine errors clean.

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:<pose> --career-logbook
--presentation=original --det --mute --frames=120`), in the orchestrator's
`.scratch/logbook/captures/C28/`: `ledger` (the scrapbook's `:ledger` aid, day 8: THIS WEEK In $0,
Out $2,175 over day 7's Wages -$675, Upkeep -$500, Debt payment -$1,000 and Interest debt $500; THE
LEDGER Cash $3,825, Debt $24,500 over those four entries) and `ledger-payday`
(`career:ledger-payday`, day 29: In $1,240, Out $2,175, the Sale in ink over day 28's payday in red;
THE LEDGER Cash $5,240, Debt $22,939, "1 to 17 of 18" with the bar, from the day 29 sale down to day
7's upkeep, the day 8 contract fee among them).

*Plain entries.* The right page's entries read heavier than the left's; the user chose "Plain
entries": an entry's day and category are in the left page's plain detail type, not bold row type
(`CareerLogbookChrome.ComposeListRow` with `plain`), like its amount and the week's kinds. The
cash and debt lines keep the row type the week's In and Out have. Capture `tags/ledger`.

**Verified.** The complete battery on the career branch at 73600b9a0, which holds C21, C27, C28, C32 and C33 with the genworld biome merge, passed in 541.6 s: units 9696 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** The Ledger tab shows the week's income and spending on the left and the gang's worth and
record on the right.

**Evidence (confidence: lead-only).** The scrapbook ledger page exists.

**Approach.** One page over the ledger page's content. SCUTTLE lands here if B14's proposal is
confirmed.

**Model recommendation.** A mid-tier model: one page on B15's pattern over a content class that
holds every line; the judgement is which prototype blocks the ledger keeps, read from `Ledger`.

**Verify.** A posed capture after a payday, and the ledger suites through the new page.

**⚠ Traps.** Show only lines the ledger keeps; the prototype's net worth and record blocks are
invented.

## C29 ☑ Timeline spread

**Landed.** The Timeline tab shows the coming days with each known fact on its day, as the
prototype's design D Timeline lays them: this week from today down the left page under WEEK n (the
rail's numbering), the next week whole down the right under WEEK n+1. A day is a row, "Day n" in bold
(today's red), its facts beside it one under another, a faint rule under it; facts past the next week
follow the right page's days as "Later, day n: ..." lines, as the prototype's "Later: day 44" line.
The Chart's COMING EVENTS note opens it. No save change and no dice draw.

*Which facts (the TODO).* The user's call: besides the scheduled events, each board offer's and the
taken contract's last day and each injured pilot's return; not a trip's arrival and not a rival ace's
return. Every one is read from the state, none recomputed:
- the scheduled kinds as `CareerState.NextEvent` and the hub's `Coming` read them (`CareerState.cs:257-287`):
  "Raiders are closing in!" and "An event waits on the bridge." today, "Captain fit to fly" on
  `Hands.CaptainDaysToFit` (`Hands.cs:61`), "Payday" on `NextPayday`, "Shipyard done: Radio room to level
  2" (the zeppelin page's words) or "Shipyard done: gas cells mended" on `YardWork.DaysLeft`;
- each shop job "<plane> out of shop" on its `Workshop.WorkOrders` done day (`Workshop.cs:494-506`), the
  one source C21's tickets read; a job nobody works has no done day and is left out;
- each pilot with `CrewMember.InjuryDaysLeft` "<name> fit to fly" on the day it runs out (`Hands.Heal`,
  `Hands.cs:341-350`);
- "Offer ends: <job> for <employer>" on each moored board offer's `Contract.ExpiresOn`, the last day it
  can be taken (`ContractBoard.cs:84`, dropped the day after at `:157`), and "Contract ends: ..." on the
  taken contract's, which nothing enforces but the bridge names ("until day N",
  `CareerBridgeContent.cs:97`). A base defence or an event's sortie (id 0, expiring the day it is made,
  `Jobs.cs:93`, `:107`) has none. An offer is named by job and employer, not the board head, so no
  hidden threat shows.

By file:
- `UI/Menu/Original/CareerTimelineContent.cs` (new, with its `.uid`): `Entries` (every fact as a day and
  a line, in day order, a finished career's "No payday comes any more" alone) and `Weeks` (the two
  pages' headings and days).
- `UI/Menu/Original/CareerTimelineSpread.cs` (new, with its `.uid`): the page, its only rows the time
  plaques of the follow-up below. A page whose facts run past its foot closes its pitch to fit. Today
  with nothing due reads the map's "Moored at" line, faded.
- `UI/Menu/Original/CareerChartPage.cs`: the COMING EVENTS note is a row (`ComingKey`, `LB_COMING`)
  over its fitted paper, drawn only as its focus mark, whose press opens the Timeline (`OpenTab`).
  `Fitted` is the fitted paper's height, shared with `Paper`.
- `UI/Menu/Original/OriginalLogbookScreen.cs`: the Timeline tab builds the spread; `Pose` takes
  `career:timeline`.
- Tests in `CSVM.Tests/OriginalLogbookTests.cs`: a posed state with raiders, a waiting event, a queued
  repair, the captain and a pilot hurt, the radio room in the yard and a contract taken puts each fact on
  its day (the shop's from its work order, the pilot's later), every offer's and the contract's last day,
  in day order, with the weeks WEEK 1 (0 to 6) and WEEK 2 (7 to 13); the spread writes today's word in
  red with the raiders and the captain on the left, the payday, the yard and the pilot's later line on
  the right, nothing past the foot. COMING EVENTS covers its note and opens the Timeline, its plate lit.
  B12's empty-spread case now uses the Zeppelin tab.
- Docs: new `CareerTimelineContent` and `CareerTimelineSpread` entries with index bullets; the
  `CareerChartPage` and `OriginalLogbookScreen` entries; the `--career-logbook` bullet in `docs/cli.md`.

*Runs on lb-c29:* units `OriginalLogbookTests`, `OriginalCareerTests`, `OriginalCoverageTests`,
`PageOverlayTests` and `LogbookArtTests`, 106 passed; `-Filter career` 26 engine suites passed;
`-Filter menu-original` 36 passed, engine errors clean.

*The capture* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:timeline --career-logbook
--presentation=original --det --mute --frames=120`), in the orchestrator's
`.scratch/logbook/captures/C29/`: `timeline` (the hangar aid's queue, day 0: WEEK 1 with Day 0 in red
"Raiders are closing in!", Day 1 "Spare 1 out of shop", Day 2 "Devastator 1 out of shop", Day 3 an
offer's end, Day 4 "Captain fit to fly" and an offer's end, Days 5 and 6 empty; WEEK 2 with Day 7
"Payday", two offers' ends and "Contract ends: Client defence for Hollywood K..." (a marquee in game),
Day 9 a pilot fit to fly, Day 11 "Shipyard done: Radio room to level 2", and "Later, day 20: Gus
Haskins fit to fly" under Day 13).

**Verified.** The complete battery on the career branch at a90d3d097, which holds C22's personnel file, C24's aircraft rules, C29's Timeline and C31's third roster round, passed in 306.1 s: units 9711 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

*Follow-up: the time plaques.* The user's call: "keep the Timeline's 'Offer ends' / 'Contract ends'
wording, and add the bridge's two time actions, WAIT A DAY and SKIP TO <next event>, as plaques at the
foot of the Timeline's right page." The spread's rows are two `FootPlaque`s on the right page, WAIT A
DAY and the skip, with `CareerBridgePage.WaitKey`/`SkipKey`, the bridge's words
(`CareerBridgeContent.SkipLabel`, so FIGHT THE RAIDERS and ANSWER THE EVENT too) and its enabled rules
(`CanWait`, the skip live until the career ends). A press goes through `ScrapbookAction`, which on the
Timeline screen hands it to the bridge page (`OriginalCareerScreen.Bridge`), and the spread redraws from
the new day. The right page closes its pitch above the plaques. Tests: the Timeline test's right page
ends above the plaques; a new test puts both plaques on the right page's foot with their words, WAIT A
DAY moves today's red word to Day 1, SKIP TO goes to day 7's payday, and a waiting event greys WAIT and
names itself on the skip, as on the bridge. Runs on lb-c29b: the five units classes 108 passed;
`-Filter menu-original` 36 passed, `-Filter career` 26 passed, engine errors clean. Capture
`captures/C29/timeline-plaques.png` (the `career:timeline` pose: WAIT A DAY greyed under the raiders,
FIGHT THE RAIDERS live, Later line clear of both).

**Verified.** The complete battery on the career branch at e055db576, which holds C22's brig, C23, C25, C26, C29's plaques, C31's START, C34, C36 with C30, C37's blueprint and genworld's island biome (a853cadd7), ran in 539.2 s: engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical, units 9756 passed (6 skipped) and 1 failed, `SuiteShardsTests.The_checked_in_weights_file_names_only_registered_suites`, because the new `career-blueprint` suite had no weight; its measured 0.81 s was added to `analysis/engine-suite-weights.json` and that test passed alone.

**Original approach (kept for reference).**

**Goal.** The Timeline tab shows the coming days with each event on its day, and the chart's week
note opens it.

**Evidence (confidence: lead-only).** The career keeps the next events (`CareerEventKind`: shop
done, captain fit, payday, upgrade done, base defence), and SKIP names the next one today. There is
no page listing them.

**Approach.** A new content class lists the known events per day; the page draws one week per page
of the spread. Further dated facts (the user's call): each board offer's and the taken contract's
expiry and each injured pilot's return; not a trip's arrival, not a rival ace's return.

**Model recommendation.** A mid-tier model: one page on B15's pattern over a new content class whose
every fact is already a field or a method of the state; the judgement is which dates to trust, read
from `Workshop.WorkOrders`, the injuries and the contracts.

**Verify.** An engine-free test of the content against a posed state with one event of each kind; a
posed capture.

**⚠ Traps.** This is new content, so it gets its own content class and tests instead of drawing
straight from the state.

## C30 ☑ Salvage spread

**Landed.** Folded into C36 by the user's decision: "Do the debrief sheet in a clipboard too, similar to the flight roster.
First summary then salvage then back to the chart." The salvage is the debrief clipboard's second sheet, beside the stamped
sortie chart, on the `CareerSalvage` screen, which `CareerSortieDebrief` shows under `--career-logbook`; every door into it
(the debrief's CONTINUE, a gang reopened from the roster with a pool waiting) lands there. The sheet heads SALVAGE with the
picks left, then one band per listed item (today's ten, dearest first): the item's name in the port's words, a refused take's
reason in red, a TAKE cell and a SELL cell with the sale price, and "The employer takes the rest." at the foot, DONE under the
board. The keys and enabled rules are the salvage page's (`CV_TAKE_<n>`, `CV_SELL_<n>`, `CV_DONE`; TAKE refused for an airframe
on a full deck, `CareerSalvageContent.TakeRefusal`), and a pick goes through the same `CareerFeature.PickSalvage`. The pick that
ends the salvage, DONE and Back (after `EndSalvage`) leave onto the Chart, as today's page leaves onto the bridge. No new rule,
no dice draw, no save change. The file list is C36's.

*The TODO (salvage's place).* The user's decision above: a sheet of the debrief's clipboard, not a log spread. The scrapbook's
salvage page stays for the scrapbook router until D41.

**Verified.** The complete battery on the career branch at e055db576, which holds C22's brig, C23, C25, C26, C29's plaques, C31's START, C34, C36 with C30, C37's blueprint and genworld's island biome (a853cadd7), ran in 539.2 s: engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical, units 9756 passed (6 skipped) and 1 failed, `SuiteShardsTests.The_checked_in_weights_file_names_only_registered_suites`, because the new `career-blueprint` suite had no weight; its measured 0.81 s was added to `analysis/engine-suite-weights.json` and that test passed alone.

**Original approach (kept for reference).**

**Goal.** The salvage picks after a debrief show on the wide table.

**Evidence (confidence: lead-only).** `OriginalScreen.CareerSalvage` is a scrapbook-drawn career
screen with no tab, opened after the debrief. The prototype draws a SALVAGE plaque under the
after-action report and no salvage screen.

**Approach.** <TODO: whether salvage is a log spread without a tab or a sheet beside the stamped
sortie chart; the prototype does not draw it.> The plane picker is no longer a screen of its own:
C34's plane sheet replaces it.

**Model recommendation.** <TODO: not settled in the session.>

**Verify.** The sortie suites that walk debrief and salvage pass with the flag on.

**⚠ Traps.** `CareerPlanePickPage` returns to the flight check today
(`CSVM/src/UI/Menu/Original/CareerPlanePickPage.cs:79`, `:92`); D41 deletes it only once C34 has
landed.

## C31 ☑ Gang roster: a logbook per gang

**Landed.** The CAREER door under `--career-logbook` opens the bare table, no rail, with the saved gangs'
logs standing side by side spine out, each with its name down the spine, and the blank log for a new gang
last. A press on a spine picks that gang: its log comes off the shelf and lies open over it, the career
logbook's open log made smaller, showing when the gang was last saved, its day, cash, planes and crew, and
what's next, with OPEN and SCUTTLE at its foot. OPEN opens the gang onto the Chart, so opening takes two
presses. A press on the blank log opens it on the name box, and START at its foot, or Enter, starts the gang. A press anywhere off
the open log, or Back, puts it back. SCUTTLE moved here from the Chart's moored column. No save change and no
dice draw. By file:
- `UI/Menu/Original/CareerRosterShelf.cs` (new, with its `.uid`): the page, over `CareerRosterContent` and
  the scrapbook roster. Rows with no log open: per gang its spine (`CareerRosterPage.GangRowPrefix`,
  `GangLabel`, 84x400) and the blank log (`BlankKey`, `LB_BLANK`). Up to eight gangs (the scrapbook's
  `ListedGangs`) and the blank log: nine logs at a pitch of 100, the row centred (`SpineX`), the spines from
  y 70. A spine press picks (`Picked`) and reads the save through `CareerFeature.Peek`, never opening the
  career; the blank log's press opens it. The log's place on the shelf stands empty, and the log lies open
  over the shelf on the career log's veil, centred on the board. While it is open only its rows stand: its
  area as a dead row (`OpenLogKey`), then OPEN and SCUTTLE (`OpenKey` `LB_OPEN`, `ScuttleKey`
  `LB_SCUTTLE`), or on the blank log the name box (`CareerRosterPage.NameKey`, its label
  `OriginalCareerScreen.Draft`). A press on the log's paper hits the dead row and does nothing; a press off
  the log finds no row, and the shell's click-off-a-list call (`CloseDropdown`, the router's) puts the log
  back, as Back does, the cursor on its spine. OPEN goes through `OriginalLogbookScreen.ScrapbookAction` to
  `CareerRosterPage` as the picked gang's spine key, and Enter in the box, while `NameRefusal` passes, as
  `StartKey`, so opening (onto the Chart, or salvage while a pool waits), starting and the typed name (the
  shell's `TypeText` on `CareerRoster`, `CapturingText` on the box's key) are that page's.
- *The pick step (the user's call: "Pick step").* A first press on a spine pulls that log out, and OPEN
  and one SCUTTLE act on it. It replaces the shelf's first build, which opened a gang on one press and set a
  SCUTTLE plaque under every spine.
- *The open log's shape and closing (the user's words: "Keep the roosters logbook the same aspect ratio as
  the career logbook (story wise its the same book). not necessarily the same size. clicking anywhere
  outside or pressing b closes it.").* The log is `CareerLogbookChrome.ComposeOpenLog` at 0.62 of the career's
  open log (`OpenScale`: each half `LogHalf` x 0.62, `LogHeight` x 0.62, 507x306, the pages 243x286 in the
  career pages' proportions), so the boards and pages draw unstretched; the page text is the spreads' type.
- *The open log's figures (the user's words: "Open it and show some stats like last save, money, number of
  planes and crew. Or a \"what's next\" note.").* The left page heads the gang's name over
  `CareerRosterContent.Summary`: "Last saved <d MMM yyyy, HH:mm>", "Day N, week W", "Cash $n", "Planes n",
  "Crew n". The right page heads WHAT'S NEXT over `Next`, in the Chart's words (`CareerChartContent`): the
  taken contract's two telegram lines (or a finished career's two closing lines), else the first coming
  event, which is the next payday unless raiders, a waiting event or the hunted region come first. *Last
  saved is the save file's write time* (`CareerStore.SavedAt`, local): the save holds no time of its own,
  and the format is unchanged. `CareerFeature.Peek` is `CareerStore.Load` with that time, read once per pick;
  the roster's `Careers` list already loads every save each time it is read.
- *The blank log (the user's words: "I dont think we need the start button below the new gang. Selecting
  the book should be enough." and "yes, enter starts the gang").* No START plaque: the blank log's spine
  shows the name typed so far or "NAME THE GANG" faded, and opened, its left page heads A NEW GANG over the
  scrapbook roster's "Name the gang:" and the name box, ruled in ink with the caret while focused. Under the
  box stands the name's refusal in red.
- *START inside the log (the user's words: "Remove "enter starts the gang" and add a button but inside the
  logbook not on the shelf as before").* The faded hint is gone; a START plaque (`CareerRosterPage.StartKey`)
  stands at the right page's foot where a gang's SCUTTLE stands, greyed while `NameRefusal` refuses, and its
  press starts the gang as Enter in the box does.
- *SCUTTLE (the user's call: "move it to the screen where we choose the pirate gang, before entering
  career mode").* `CareerBridgePage.AskScuttle(name)` is the bridge's own box and deletion, internal and
  taking the gang's name, reached by `OriginalCareerScreen.AskScuttle`; the roster raises it for the picked
  gang without opening it, and Scuttle deletes the save and leaves the roster standing, the pick gone with
  it. The scrapbook bridge's SCUTTLE calls it with the open gang's name, unchanged. `CareerChartPage` drops
  the plaque from the moored column and its comment.
- `UI/Menu/Original/OriginalLogbookScreen.cs`: owns `CareerRoster` and routes it to the shelf; on the
  roster `Compose` lays only the table, no rail. Back there first puts an open log back, then is the
  router's Chart Back, which closes the career to the top level as the scrapbook roster's does.
  `CloseDropdown` puts the roster's open log back. `Pose` takes `career:roster-shelf` (the roster aid filled
  to eight gangs), `career:roster-blank` (its blank log open on the typed name), `career:roster-picked`
  (Hollywood Hellcats' log open, the cursor on OPEN), `career:roster-scuttle` (its scuttle box raised) and
  `career:roster-contract` (Rusty Gulls accept the board's first offer, saved, and their log lies open).
- `UI/Menu/Original/CareerLogbookChrome.cs`: `ComposeSpine` (the slot, the words on a card turned 90
  degrees so they run down the label, centred), `SpineLabel`, `ComposeOpenLog` and `OpenPages` (B12's
  boards and pages drawn at a smaller size, no veil) and `ComposeFocus`.
- `Session/Career/CareerStore.cs`: `SavedAt`. `UI/Menu/CareerFeature.cs`: `Peek`.
  `UI/Menu/Original/CareerRosterContent.cs`: `Summary` and `Next`.
- *Art.* B11 has a closed-log `cover` slot but no spine. `scripts/RenderLogbookPlaceholders.ps1` draws a
  `spine` slot (100x416, body 8, 6, 84x400, label 28, 66, 44x280; frames `gang`, the cover's leather
  with a brass label, and `blank`, paler leather with a paper label). Run with `-OutDir` in scratch,
  every other slot's file came out byte-identical, so only `spine.png.bin` and the new `slots.json` line
  were copied in. The open log reuses the log boards and pages.
- Tests in `CSVM.Tests/OriginalLogbookTests.cs`: B14's hub scuttle case becomes the roster's: the Chart
  has no `CB_SCUTTLE`, no OPEN or SCUTTLE stands before a pick, the picked second gang's SCUTTLE asks
  "Scuttle Black Kestrels? ...", Keep leaves both, Scuttle deletes only it with no gang opened and the
  roster's rows follow. The pick step: a press picks with no career opened and the log heads that gang
  with the cursor on OPEN; a press on its paper keeps it open; a press on the table, or on a spine behind
  the veil, puts it back, the cursor on its spine; Back puts it back and a second Back leaves the career;
  OPEN opens the picked gang on the Chart; coming back, no log lies open. The log's shape: its width over
  its height is the career log's within a pixel, it stands on the board, and its pages keep the career
  pages' proportions. The figures: after a day waited, the save's figures (last saved within the save's
  seconds, day 1, the cash, planes and crew) are `Summary`'s and written on the log, with WHAT'S NEXT and
  "Next payday: day 7"; a contract accepted and saved makes `Next` its two telegram lines, read without
  opening the gang. The blank log: the roster stands on the wide board without the rail and with no START
  row; the blank book opens on the name box, Enter with no name starts nothing, the box takes typing and an
  erase, and Enter starts the gang onto the Chart; a taken name writes the refusal in red and Enter starts
  nothing; Back puts the blank log back, its spine showing the typed name. Nine saved gangs shelve eight
  spines and the blank log inside the board, apart, with the prompt on the empty blank log, and the last
  gang's open log leaves only its own rows. Every logbook test that starts a gang (`Bridge`, `StartGang`)
  does so through the blank log and Enter. `OriginalCoverageTests`' logbook journeys reach the Chart by the
  spine and OPEN (`LogbookChart`).
- Docs: the `CareerRosterShelf`, `CareerRosterContent`, `CareerFeature`, `CareerStore`,
  `OriginalLogbookScreen`, `CareerChartPage`, `CareerBridgePage` and `CareerLogbookChrome` entries and the
  roster's and the Chart's index bullets; the `--career-logbook` bullet in `docs/cli.md`.

*The layout (the TODO, the user's call: "A row of spines").* The spines carry what the roster's content
shows per gang, its name and "(finished)" once over; the open log carries the rest.

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:<pose> --career-logbook
--presentation=original --det --mute --frames=120`), in the orchestrator's
`.scratch/logbook/captures/C31/`: `roster-shelf-2` (eight gangs and the blank log, no START),
`roster-open-log-2` (Hollywood Hellcats' place empty, its log open over the veiled shelf in the career
log's shape: last saved, Day 0, week 1, Cash $6,000, Planes 2, Crew 3, WHAT'S NEXT "Next payday: day 7",
OPEN focused) and `roster-blank-open` (the blank log open: A NEW GANG, "Name the gang:", the box with "New
Gang" and the caret, "Enter starts the gang.", taken at `--frames=150` where the caret's blink is lit). The
earlier `roster`, `roster-shelf`, `roster-open-log`, `roster-open-contract` and `roster-scuttle` show the
second build (the smaller stretched log in front of the shelf, START under the blank log); `bridge` shows
the Chart with no SCUTTLE under WAIT A DAY and the skip.
**Verified.** The complete battery on the career branch at a90d3d097, which holds C22's personnel file, C24's aircraft rules, C29's Timeline and C31's third roster round, passed in 306.1 s: units 9711 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical. The shelf's first build (one-press open, a SCUTTLE per spine)
passed the complete battery on the career branch at ed1ed5a11, which holds C21's job tickets, C31's shelf,
the needle-pinned tags and main through bd2ff1004, in 326.9 s: units 9701 passed (6 skipped), engine 614
passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

*The bookshelf and the ribbon (the user's words: "The gang selection could have a shelf background and the
last flown gang needs some highlight"; the user's call: "Ribbon bookmark").* The spines stand on a wooden
bookshelf instead of the bare table: `CareerRosterShelf.Compose` lays the new `shelf` slot (1007x516 at
`ShelfX` 40, `ShelfY` 24) under them, two sides and a top 40 px proud of what lies behind (so the lamp casts
their shadow into the opening), open at the back since E51's third round, and the shelf board
whose lit top edge is the spines' feet at y 470. The last flown gang, `CareerRosterContent.LastFlown`, is the
one saved most recently (`CareerFeature.SavedAt`, the save file's write time, the same time the open log's
"Last saved" reads). A sortie's return saves (`Launcher` calls `CareerFeature.CompleteSortie`, which saves),
but so does every other change at the hub, so a gang that only waited a day after another flew takes the
ribbon. Its log leans 2 degrees clockwise about its foot's right corner (`ComposeSpine`'s `lean`, picture and
words turned together), and the new `ribbon` slot, red silk with a swallowtail end, hangs from its foot over the
shelf board, drawn under the spine so its top tucks under the foot. The blank NEW GANG log never takes it. The
spine's row stays upright, and its focus mark leans with the log. Both slots are E51's pipeline: `logbook_scene.py` gains
`build_shelf` and `build_ribbon` (`wood` takes a shade and an upright grain, and a `silk` material), rendered
with `RenderLogbookArt.ps1 -Slots shelf,ribbon`; every other slot's file is hash-identical. E51's third round
hangs the shelf on a panelled wall (the `wall` slot) in place of the table. Tests in `OriginalLogbookTests`:
`TheShelf_HangsTheRibbonOnTheLastSavedGang_WhoseLogLeansOut_AndNeverOnTheBlankLog` (the blank log alone has
the shelf and no ribbon or lean; with two gangs whose save times are set either way round the ribbon and the
lean follow the later one). Captures in the career worktree's `.scratch/logbook/captures/roster5/`.
**Verified.** The user on the captures: "Tilt and ribbon work", and of the shelf "Keep it, move the props" (the table's compass and coffee ring move clear of it with the E51 rest). On the branch `-Filter menu-original` passed (units 9738, 36 engine suites, 14 goldens hash-identical) and `-Filter career` 27 engine suites; every existing art slot stayed hash-identical. The complete battery on the career branch at 262699e48 passed in 275.9 s: units 9747 passed (6 skipped), engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** The CAREER door shows the bare table with one closed log per saved gang and a blank one
for a new gang; picking one slides the chart in and sets the log in its corner.

**Evidence (confidence: lead-only).** Decision 10. The scrapbook roster lists up to eight gangs and
has a name box and START.

**Approach.** One page over the roster's content, with the name box on the blank log. The layout for
eight gangs plus the blank one (the user's call): a row of spines across the 16:9 board, each gang's
name on its spine, the blank log last with the name box and START.

**Model recommendation.** A mid-tier model: one page over a content class that holds every line and
action, on B15's pattern; the judgement is reading a saved gang's figures without opening it.

**Verify.** The roster suites' start, open and typed-name cases through the new page.

**⚠ Traps.** The slide to the chart is motion and belongs to E52; this item lands the static
states.

## C32 ☑ The sortie frame: the sortie chart on the table

**Landed.** A sortie page base, `CareerSortiePage`, beside the log's `CareerLogbookPage`: the strategic
chart dimmed on the table, the sortie sheet with its map window and roll laid over it as one page, its
title card and the hub's stopwatches thrown on it clear of its grid, the rail's four steps with LAUNCH,
and an empty document rectangle at the right. The papers on the charts lie as cards thrown there, each
at a small fixed tilt of its own, their words turning with them. The sortie flow is unchanged: the briefing, flight check, ammo and debrief stay
the scrapbook's 4:3 boards, and the frame stands on the briefing and flight check screens only while
the router's `SortieFrame` is set, which the `career:sortie-frame` pose and the tests do. C33 and C34
take those screens for good, deriving their pages from the base, and drop the switch. By file:
- `UI/Menu/Original/CareerSortiePage.cs` (new, with its `.uid`): the base. Placement is the prototype's
  sortie screens at 1/1.2 on B11's slots, the sheet raised to just under the rail: the sheet's body
  `Sheet` (30, 50, 584x434, the `sortie_sheet` frame at (14, 34)), its `MapWindow` (42, 62, 560x410,
  the slot's window), the `sortie_title` card at the slot's `title` rectangle tilted -1.5 degrees, the
  `Watches` (cases at (19, 472) and (119, 472)) side by side under the sheet's lower left, the
  `sortie_roll` at the slot's `onSheet` point, the `Document` column (637, 58, 403x534: the clipboard's
  body at the top, room for the plaques under it to the table's foot), and the veil below the rail at
  the prototype's 0.36. The window shows the step's `Map` (a picture stretched into the window and its
  world `EscapeRect`), and with none the bare paper; no step gives one yet (a `ponytail:` comment
  marks it for C33). The rail's steps are TabRow-height plates four to the ten tabs' span (pitch
  183.75, 181.25 wide), keys `LB_STEP_CHART`, `LB_STEP_BRIEFING`, `LB_STEP_FLIGHT_CHECK`,
  `LB_STEP_LAUNCH`. CHART opens the hub; BRIEFING and FLIGHT CHECK open their screens with the cursor
  on the plate; LAUNCH is an action, live only while `CareerSortieDraft.Order` stands, and leaves with
  the same `CareerSortieExit` FLY MISSION makes. `Step` walks Chart, Briefing and Flight check without
  wrapping and never steps onto LAUNCH. Back on the briefing opens the Contracts spread (as the
  briefing board's Back does), on the flight check the briefing. `DocumentRows`, `ActivateDocument`,
  `ComposeDocument` and `ComposeRow` are what C33 to C36 override.
- `UI/Menu/Original/OriginalLogbookScreen.cs`: two sortie pages (briefing, flight check), `SortieFrame`
  (a `ponytail:` switch), `Owns` taking those screens while it stands, one early call per module
  method into the sortie page, `StepTab` stepping the sortie's steps, `Draft` and `Launch`, and the
  `career:sortie-frame` pose: the scrapbook's `:briefing` aid with the frame standing and BRIEFING
  focused.
- `UI/Menu/Original/CareerChartPage.cs`: `ComposeWatches`, the hub's two `ComposeStopwatch` calls over
  the career's heat and fame, which the sortie sheet calls too, so the sortie's watches are the hub's
  and not a second pair with values of their own; each watch is a card, heat at -4 degrees and fame at
  3. The telegram (-2), the coming events (1.5), the figures (-1), the moored note (1.2) and the port's
  tag (-2.5) are cards too, so their words tilt with them. TRAVEL is drawn on the tag's card
  (`ComposeRow` skips it) and keeps its square hit box; WAIT A DAY, the skip, SCUTTLE, the closed log,
  the rail and the open log's spreads stay upright.
- `UI/Menu/Original/CareerLogbookChrome.cs`: `ComposeTab` stretches the plate art to its row
  (`drawnWidth`, so the ten tabs draw as before) and greys a row that is off, for LAUNCH. `Card(degrees,
  x, y)` makes the layers of one card turned about its middle.
- *Turned text and panels.* A board could already spin a picture (`Revs`) but not a line of text or a
  panel. `UI/Boards/ComposedBoard.cs`: `BoardPanel` gains `Revs` and `Pivot` (defaults 0, square), and
  `ComposedBoard.Panels` yields the board's own layers then each overlay, which `InDrawOrder` now walks.
  `UI/Boards/ComposedBoardView.cs` draws panel by panel; a turned panel sets its turn about its pivot
  as the canvas transform for every shape in it, text included, and a spun picture inside composes
  with it (`_turn`). A board with no turned panel issues the same draw commands as before (the spin's
  transform is the same matrix, reset to identity). `UI/Menu/Original/BoardLayers.cs`: `Revs` and
  `Pivot`, which `AddPage` hands to the panel.
- *Smoothing the turned panels* (the user's second verdict: "positions and rotation are good but very
  aliased", and "text is distorted too"). The cause is the view's nearest texture filter, which a Godot
  canvas item applies to every texture it draws, the font's glyph atlas included: under a turn, nearest
  sampling steps the cards' edges and lands each glyph's strokes on whole texels, so the letters come
  out misshapen, not only jagged. The glyphs are rasterised at the drawn size, so oversampling, hinting
  and MSDF are not the cause, and the art already has transparent margins for bilinear to soften. The
  filter is per canvas item, not per draw, so `ComposedBoardView.ShowParts` hands the panels from the
  first turned one on to part views, children of the view: a run of turned panels samples linear and a
  later square run (the pointer, a dialog) nearest. A turned panel's strokes (TRAVEL's focus mark) are
  drawn antialiased. A board with no turned panel makes no part, so every square board draws as before:
  `--menu=career:map` and `career:bridge` at 1920x1080 give byte-identical pixels before and after. A
  part draws no ground, hints or moving layer, and takes the caret and marquee steps from its view.
- *Art.* The sortie sheet's title block was baked into `sortie_sheet`, so it could not turn on its own.
  `scripts/RenderLogbookPlaceholders.ps1` draws the sheet without it and the block as its own slot,
  `sortie_title` (192x69, body 6, 6, 180x56.7, a light drop shadow). Run with `-OutDir` in scratch,
  every other slot's file came out byte-identical, so only `sortie_sheet.png.bin`,
  `sortie_title.png.bin` and the new `slots.json` line were copied in.
- `UI/Menu/Original/CareerSortieHost.cs`, `OriginalCareerScreen.cs`: `Launch` is internal, reached by
  `OriginalCareerScreen.LaunchSortie`, so the logbook's LAUNCH and FLY MISSION make one order.
- Tests in `CSVM.Tests/OriginalLogbookTests.cs`: the frame's rows are the four steps with BRIEFING lit
  and focused, the chart's sheet lies on the table, the overlay holds the sortie sheet, three cards
  follow it at three different tilts (the title and the two watches at `Watches`, below the grid's neat
  line, writing the career's heat and fame), and no picture reaches the document; the hub lays seven
  cards at seven tilts between 0.5 and 5 degrees, TRAVEL on the tag's; RB
  goes to the flight check, RB there stays and launches nothing, LB walks back to the briefing and the
  chart; Back on the briefing reaches the Contracts spread; LAUNCH is greyed and inert with the
  captain's plane grounded and leaves with the contract's `CareerSortieExit` once it flies.
- Docs: a new `CareerSortiePage` entry and index bullet; the `OriginalLogbookScreen`, `CareerChartPage`,
  `CareerLogbookChrome` and `CareerSortieHost` entries; the `--career-logbook` bullet in `docs/cli.md`.

*The user's answers on the first capture.* LB and RB at the ends of the steps stay as built: LB from
Briefing leaves for the Chart hub, RB on Flight check does nothing and never launches. The watches
move off the grid with a bit of rotation, and the cards on the charts tilt like notes thrown on them.

*The title card's name* (the user's call, "The chart's name", landed with C35). The `sortie_title` card names where the chart
is, like a map's cartouche: `CareerSortieDraft.ChartName`, a generated world's place (`CareerPorts.PlaceOf`, "the Mojave
desert", "... coast") or else the name of the port flying the chapter's world (the port table's one port per original world,
"Kapuai Islands" on C3). It is written in capitals on the card's layers, so it tilts with the card, on one line or on two for a
name longer than the card, and a chart with no name leaves the card blank. The debrief names its flown chart's. The chapter
sheets themselves carry no place name the game data gives; the menu's environment names ("Hawaii", "The Ocean") name the
worlds, not places on them. *The rail* (the user's call, "Only under the board", landed with C35): `Steps` is CHART, BRIEFING
and FLIGHT CHECK; LAUNCH is the flight check's plaque under the clipboard alone, so the rail's LAUNCH row, its greying and its
press are gone. Tests: the frame test reads three steps and the card's name, `TheTitleCard_NamesAGeneratedWorldsPlace_AndStaysBlankWithNoName`,
and the step test launches from the plaque.

**Verified.** The complete battery on the career branch at b842027f4, which holds C35's chit with live loads, C37's work order and round 3, and the hint-line removal, passed in 297.5 s: units 9772 passed (6 skipped), engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

*Placement.* No spot on the table beside the sheet holds an 84 px watch clear of the grid: the sheet
and the roll reach x 625 and the document starts at 637. So the sheet stands at y 50, just under the
rail, and the watches lie under its lower left; their bows rest on the sheet's foot margin below the
neat line (y 472), their faces on the table down to the board's foot. The
sheet is drawn square, not at the prototype's -1 degree, so the window and C33's pins stay
axis-aligned; only the cards on it turn. No `OriginalRow.Cover` is
listed: on the sortie screens no row lies under the sheet or the document, and `AddPage` alone hides
the chart's names and outlines under them.

*The capture* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:sortie-frame --career-logbook
--presentation=original --det --mute --frames=120`), in the orchestrator's
`.scratch/logbook/captures/C32/sortie-frame-1920x1080.png`: the rail reads CHART, BRIEFING (lit),
FLIGHT CHECK and LAUNCH over the gang, day and cash; the sheet with its A to G and 1 to 5 grid, the
compass and the empty title box covers the Pacific and the west coast, the roll at its right edge;
the heat watch on its top-left corner and the fame watch on its bottom-left, both at 0; right of the
roll the strategic chart shows dimmed (a sea pixel reads 83,105,115 against the hub's 115,156,176)
with nothing on it, the empty document.

*The tilted captures* (the same command, and `--menu=career:chart`), `sortie-frame-tilted.png` and
`chart-tilted.png` beside it: the sheet stands under the rail with its letters A to G and 1 to 5 and the
whole grid clear; the title card lies askew in cell A5 to C5; the heat and fame watches lie side by
side under the sheet, turned opposite ways, bows on its foot. On the chart the telegram, the coming
events, the figures and the moored note lie each at its own slant with their words; the stopwatches
lean apart; Hollywood's tag hangs askew with TRAVEL and its focus mark turned with it; WAIT A DAY, the
skip, SCUTTLE, the closed log and the rail stand square.

*The smooth captures*, `sortie-frame-smooth.png` and `chart-smooth.png` beside them, keep every place
and angle. Zoomed, the cards' edges, the tag's TRAVEL plaque and the watches' rims fade over a pixel
instead of stepping, and the turned words read as the square ones do. The before and after crops
(the telegram, the tag, the watches, the sortie's title card and watches) are in `crops/`.

*Runs on lb-c32* (after the merge of C21 and the tilt): units `OriginalLogbookTests`,
`OriginalCareerTests`, `OriginalCoverageTests`, `PageOverlayTests`, `LogbookArtTests` and
`ComposedBoardTests`, 94 passed; `-Filter career` 26 engine suites passed; `-Filter menu-original` 36
passed. *Runs on lb-c32b* (the smoothing): the same units, 95 passed; `-Filter career` 26 passed;
`-Filter menu-original` 36 passed; the goldens (`-SkipUnits -SkipEngine`) 14 shots hash-identical.

**Verified.** The complete battery on the career branch at 73600b9a0, which holds C21, C27, C28, C32 and C33 with the genworld biome merge, passed in 541.6 s: units 9696 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** Flying a contract rolls a sortie chart out over the strategic chart: a paper sheet with a
map window, the heat and fame stopwatches on its left corners, the rest of the roll at its right
edge, and the rail showing the sortie's steps (Chart, Briefing, Flight check, Launch). One working
document sits beside the sheet.

**Evidence (confidence: traced for today's screens, lead-only for placement).** The career's sortie
screens are four original 4:3 boards routed by `CareerSortieHost`
(`CSVM/src/UI/Menu/Original/CareerSortieHost.cs:50-53`: briefing, flight check, ammo, debrief).
Placement comes from the prototype's sortie screens, drawn at 1.2 times the authored space: the
sheet is about 583x433 authored pixels at the left and the document column about 400 wide at the
right.

**Approach.** A sortie page base beside the log's page base. It composes the strategic chart
dimmed, the sheet, the weights and the rail's sortie steps, and leaves a rectangle for the step's
document. The map window takes a picture and a world rectangle from the sortie's source (C33). The
strategic chart's labels under the sheet are hidden by A3's mechanism.

**Model recommendation.** Opus: the frame sits on the logbook router's module seam beside the live
scrapbook sortie flow, and the screens it claims decide where C33 to C36 land.

**Verify.** A posed capture of the frame with an empty document; the previous-tab and next-tab
commands step through the sortie's steps.

**⚠ Traps.** The stopwatches are the hub's (B14) moved onto the sheet, not second pictures with
their own values. The rail's Launch is an action and not a page; it refuses while no seat flies.

## C33 ☑ Briefing on the sortie chart

**Landed.** The sortie's briefing is the logbook's: the sortie chart's window shows the sortie's own map with a
numbered pin on each objective's site and a red pin on each known threat, and the typed orders slip lies beside it, a
card thrown at the prototype's 0.7 degrees, over FLIGHT CHECK and BACK TO THE LOG. The briefing no longer waits for
C34: `OriginalLogbookScreen` owns the briefing screen for good, and `SortieFrame` stays only for the flight check,
whose scrapbook board the briefing's FLIGHT CHECK opens until C34 lands (its RETURN TO BRIEFING and Back land on the new
briefing, since every door into the screen does). C34 drops the switch. By file:
- `UI/Menu/Original/CareerSortieBriefing.cs` (new, with its `.uid`): the page on C32's base. `Map` is the draft's
  `Window` at the window's shape. `ComposeMap` draws the pencilled start mark and line, then one `pin_objective` per
  objective and one `pin_threat` per clump of threats (the user's answers below). The slip (`orders_slip`, body 642,
  63, 392x467) types SORTIE ORDERS, the job's board head (`CareerContractsContent.BoardHead`), the briefing's text
  without its objective lines, then from its foot up OBJECTIVES, BONUS, KNOWN THREATS and TERMS. An objective's row
  carries its pin's number on a small pin while its pin lands in the window; one with none gets a grey pin with
  no number. BONUS lists what the radio revealed (`Revealed`) and "N more item(s) the radio room cannot read yet."
  (`ContractModifiers.Hidden` less `Jobs.Reveals`); KNOWN THREATS the revealed ambush or double-cross, the weather
  ("Weather: bright", the table's label) and the night; TERMS the four `TermText` lines; an empty section reads "None.". The text takes the room left between
  the job and the sections, a wrapped `BoardLine` whose `Height` the renderer shrinks it to (a `ponytail:` comment
  marks phase 6's longer original briefings, which may want the slip's further sheets). FLIGHT CHECK keeps the briefing
  board's key (`GoToFlightCheck`) and steps on as the rail does; BACK TO THE LOG (`ReturnToCabin`) goes to the
  Contracts spread, as Back does.
- `UI/Campaign/CareerSortiePages.cs`, `CareerSortieDraft`: `Sites`, `Threats` and `Window` (the two TODOs below).
  The scrapbook's briefing board is unchanged.
- `UI/Menu/Original/CareerSortiePage.cs`: `ComposeMap` (the step's pins over the sheet's frame, called with the window
  as an `EscapeMap` over `Map`'s world rectangle, `Window`), and `Go` protected for a page's own plaques. The
  `ponytail:` on `Map` is gone.
- `UI/Menu/Original/OriginalLogbookScreen.cs`: the briefing's page is a `CareerSortieBriefing`; `Owns` and the routing
  take the briefing always and the flight check while `SortieFrame` stands (`Framed`). The `career:sortie-frame` pose
  stays, now the briefing with the frame switched on for the flight check.
- Tests in `CSVM.Tests/OriginalLogbookTests.cs`: the slip is a tilted card with its head, the job, the briefing's text,
  the four sections and the terms, and FLIGHT CHECK, the flight check's RETURN TO BRIEFING and BACK TO THE LOG walk
  flight check, briefing and Contracts with the switch off; over a strike on a chapter sheet the two dumps make one pin
  "1" with "x2", the fighter one pin "2" and the two flak one threat pin with "x2", each, carried back through the
  window's crop, within 2 px of where the whole sheet shows the middle of its sites, and the start mark within 2 px of
  the start; the reserve's row on the slip has a grey pin with no number, and an ambush flight gets no pin; over a
  generated world the window's crop of the chart puts each point, and the start mark on the page, within 2 px of where
  `GeneratedMap` draws it. C32's frame test now
  stands on the flight check, whose document is still empty.
- Docs: a new `CareerSortieBriefing` entry and index bullet; the `CareerSortiePages`, `OriginalLogbookScreen` and
  `CareerSortiePage` entries; the `--career-logbook` bullet in `docs/cli.md`.

*Which objectives and threats carry a position before the flight* (the first TODO,
`CSVM/src/UI/Campaign/CareerSortiePages.cs`, `Sites` and `Threats`). An objective's sites are: `DestroyTargets`, each
non-flak target (`MissionSpec.Targets`); `DestroyAce`, the first-wave flight marked `Ace`; `DestroyWave` of the first
wave, each first-wave flight, less the ace where the job has a `DestroyAce` too (a bounty's escort); `DestroyCannons`,
`DestroyZeppelin` and `CaptureCargo`, `MissionSpec.EnemyZeppelin`; `EscortHull`, `MissionSpec.Client`. The reserve's
`DestroyWave` has none: its flights come in during the flight, from the side opposite the start
(`MissionGenerator.cs:609`), and the text tells it only as a count and a trigger. The known threats are the first-wave
flights no objective pins (an assault's or a cargo raid's escort, an escort job's raiders) and a strike's flak; a
ground defence's flak is the client's own (`MissionGenerator.cs:478`). An objective whose pin falls outside the window
gets none on the chart, and its row on the slip a grey pin with no number where a pinned one's carries its number. Nothing hidden can leak: the draft's `MissionSpec` comes from `CareerSorties.Generate`,
and the ambush (`CareerSorties.cs:301`), the third parties, the double-cross and the bonuses are added only at the
launch (`CareerDirector.cs:294` to `:316`), so no pin reads them; `Threats` also takes the first wave alone.

*The crop for the wide window* (the second TODO, `CareerSortieDraft.Window`). The window is 560x410; `ChartFrame`
(213, 19, 780, 580, 567x561) holds the chart on C2's sheet and on Hawaii's (the scrapbook capture shows that sheet's
chart running from about x 207 to 785 and y 16 to 585). The band is the frame's full width, 567x415 at the window's
shape, so a sheet pixel draws at 0.99 authored pixels. It slides up or down to centre the rows of the pins that land in
the frame's width, clamped inside the frame, or stands in the frame's middle with no pin. Its world rectangle runs on
linearly from the map's own clip and world windows, which hold one scale over the whole sheet. Over a generated world
the same band crops the rendered chart's crop, so the world's far north or south (about a quarter of its height) can
lie outside the window.

*The user's answers on the first captures.* "One pin per objective": a pin per site clumped on a strike, so each
objective has one numbered pin at the mean world position of its sites, through the same crop, with "x<count>" on a
scrap of paper at its head's right when it stands for more than one. The threats clump the same way: a threat within
1.5 pin rooms (45 px) of a clump's first joins it, and the clump has one red pin at its mean with its count. Every pin
stands clear: the first objective's pin is placed, then the line to it, then the other objectives and the threats. A pin
that would overlap a placed pin, its count, the start mark or the line tries a fixed ring of steps one pin room (30 px)
aside, then two, held inside the window, and hangs on a dashed pencil leader from its true point (a strike's defenders
ring the dumps, so their pin's mean falls on the dumps' and moves aside). The blank pin for an unpinned objective stays. "Add start mark + line": a pencilled ring (16 board
strokes, radius 7, with a centre tick) on the sortie's start through the same crop, and a dashed pencil line from it
to the first objective's pin (the first objective that has one). Every job lists its primary first, so the line
points at what the flight is for; the centre of all pinned objectives would fall between pins on an assault. A
start past the window's edge is clamped inside it (`StartMark`), the line still pointing from there. No art slot was
needed.

*The unroll and the generated map.* The page shows the picture `CareerSortieDraft.Open` already holds: `Open` renders
or reads the cached map (`GeneratedMap.Ensure`) before the briefing opens, so the unroll waits for it, and a render that
fails leaves the bare paper with no pins.

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:<pose> --career-logbook --presentation=original
--det --mute --frames=120`), in the orchestrator's `.scratch/logbook/captures/C33/`: `briefing-1920x1080` (the
`career:briefing` aid, a threat-1 client defence for Hollywood Knight against Black Hat over the Hawaii sheet) shows the
island in the window with two pins numbered 1 side by side on its west-central interior, the two first-wave raiders,
where the scrapbook's board (`scrap-briefing.png`, the same pose without `--career-logbook`) plants its two flags; the slip lists
the text, objective 1 with its numbered pin and the reserve's with a blank one, BONUS and KNOWN THREATS "None.", and
the four terms. `briefing-desert-1920x1080` (`career:briefing-desert`, a threat-2 strike over the Mojave for Blake
Aviation against Medusa) shows the generated desert in the window, the five supply dumps' pins numbered 1 in a tight
cluster at B2 with the five defenders' pins numbered 2 in a ring round them, and the slip with "Weather: bright" under
KNOWN THREATS. Zoomed crops: `crop-chapter-slip.png`, `crop-desert-pins.png`.

*The captures after the answers*, the same commands, `briefing-pins.png` and `briefing-desert-pins.png`, crops
`crop-chapter-pins.png` and `crop-desert-pins-one-per-objective.png`. Over Hawaii one pin 1 with "x2" stands where the
two raiders' pins stood, the start mark about 35 authored pixels north of it (where the scrapbook board draws the
ownship, just north of its flags), a short dashed line between them. Over the desert pin 1 with "x5" stands on the
dumps' buildings at B2, the start mark 3 km south of it with the dashed line up to the pin, and pin 2 with "x5" (the
five defenders, whose mean falls on the dumps') one pin room above it, clear of the line, on a short leader. No pin
touches another.

*Runs on lb-c33:* units `OriginalLogbookTests`, `OriginalCareerTests`, `OriginalCoverageTests`, `PageOverlayTests`,
`LogbookArtTests`, `ComposedBoardTests`, `CareerBriefingMapTests`, `GeneratedMapTests`, `OriginalCareerSidesTests` and
`CareerSortieTests`, 136 passed; `-Filter career` 26 engine suites passed; `-Filter menu-original` 36 passed. After the
answers, on the merged career tip: the same units 139 passed; `-Filter career` 26 passed; `-Filter menu-original` 36
passed.

**Verified.** The complete battery on the career branch at 73600b9a0, which holds C21, C27, C28, C32 and C33 with the genworld biome merge, passed in 541.6 s: units 9696 passed (6 skipped), engine 614 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** The briefing pins the objectives and the known threats on the sortie chart and shows a
typed orders slip beside it: the job, its text, the objectives, the bonus, the unread items, the
threats and the terms, with FLIGHT CHECK and the way back to the log.

**Evidence (confidence: traced for the content, lead-only for placement).** The briefing's content
is `CareerSortieDraft` (`CSVM/src/UI/Campaign/CareerSortiePages.cs:22`), opened by `Open` (`:92`)
over a chapter or over a generated world's seed. Over a generated world, `GeneratedChart` (`:145`)
crops the rendered map of `GeneratedMap` (`CSVM/src/Mech3/GeneratedMap.cs:20`) into `ChartFrame`
(`:26`) and returns an `EscapeMap` whose world window matches the crop, which the pins go through.
`--menu=career:briefing-desert` poses it. The career session reports that this pose opens deferred
because the map's offscreen render reads back black while the launch is still posing; that was not
re-read here.

**Approach.** The page reads the same draft. The map window shows the sortie's map picture, a
chapter's sheet or a generated world's rendered map cropped to the window's shape, each with its
world rectangle; the pins, the flight line and the threat marks are drawn by the page through that
rectangle. The briefing's source stays open, so career phase 6 can give it a campaign mission, and
the slip can run to several sheets, since an original briefing's text is longer than a contract's.
A chapter's sheet is the original picture, loaded from the game's data at run time and never
committed (decision 16). Which objectives and threats of a sortie carry a position the page can pin before the
flight, and what is shown for one that has none: answered in the Landed text. The crop rectangle for the wide window
(`ChartFrame` is sized for the C2 sheet): answered in the Landed text.

**Model recommendation.** Opus: the page moves a screen from the scrapbook router to the logbook while its neighbour
stays behind the switch, and the projection from the world through a band of the sheet into the window decides
whether every pin sits on its site; a mistake in either looks right in a capture of one sortie.

**Verify.** Posed captures over a chapter's world and over the generated desert: each pin sits on
its site. The sortie suites' briefing cases pass through the new page.

**⚠ Traps.** The prototype's sortie chart is a made-up drawing, and nothing on it is a source. A
hidden item (an ambush, an unread bonus) gets no pin and no line that gives it away. The unroll
either waits for the generated map's picture or shows the bare paper until it arrives; pick one
and say which.

## C34 ☑ Flight check: the roster clipboard and its pick sheets

**Landed.** The sortie's flight check is the logbook's: the sortie chart keeps the briefing's map and pins, and beside it
lies a clipboard whose top sheet is the flight roster, four seats each with a pilot, a plane and a load cell, with LAUNCH
and BRIEFING under the board. A wingman's pilot cell or a plane cell lifts the roster to that seat's pick list; a pick
drops it back with the change made, a pilot or plane another seat holds swapping places (the user's rule). The captain's
pilot cell never opens. The load cell shows today's load summary, and pressing it opens today's original ammo board for
that seat, as the flight check board's CHANGE AMMO does (`CareerSortieHost.cs:52`); its ACCEPT and CANCEL land back on
the roster. C35's armourer's chit is the clipboard's fourth sheet and replaces that press. `SortieFrame` is gone. By file:
- `UI/Menu/Original/CareerClipboard.cs` (new, with its `.uid`): the clipboard as a piece C36's debrief copies, generic
  over a page's sheet enum (the default is the top sheet). It lays the `clipboard` board on the document column, a
  `sheet_blank` peeking out under the showing sheet (whose slot the caller names, so the chit can take `sheet_chit`) and
  the `clipboard_clip`, as one page, and answers the layers for the sheet's writing. It holds the sheet showing and its
  subject (`Lift`, `Drop`), a lifted sheet's `Scroll` across the sheet's writing, and `Plaque` for the plaques under the
  board. No new art slot: B11's `clipboard`, `clipboard_clip`, `sheet_blank` and `sheet_chit` already existed.
- `UI/Menu/Original/CareerSortieFlightCheck.cs` (new, with its `.uid`): the page on C32's base. The roster heads FLIGHT
  ROSTER with "N of 4 seats fly"; a seat's pilot cell gives the name and the four skills in the crew page's words (the
  captain's "The captain flies seat 1.", an empty wingman seat's "No pilot: this plane stays home." from today's pilot
  field), the plane cell the name, airframe and state (red when it cannot fly), the load cell
  `CareerFlightCheckPage.LoadLine`. A seat the draft does not fill reads why (a duel flies the captain alone, else no other
  plane can fly), and a launch the picks refuse writes the order's refusal in red at the sheet's foot. The keys are the
  original board's where it has one: `ChangePlane[:seat]`, `ChangeAmmo[:seat]`, `FlyMission`, `ReturnToBriefing`; the
  pilot cells are `LB_PILOT_<seat>`, the entries `LB_PICK_<index>`, BACK TO THE ROSTER `LB_ROSTER`. The plane cell is
  live only while another plane can fly, as CHANGE PLANE stands; LAUNCH only while `CareerSortieDraft.Order` stands, and
  it leaves through the same `OriginalLogbookScreen.Launch` as the rail. A pilot list is no pilot then the crew's pilots
  ("this seat", another seat's, "free", or a hurt pilot's "Wounded, 6 day(s) left"); a plane list every gang plane with
  the plane picker's airframe and state ("grounded: in the shop"). One that cannot take the seat is faded with the reason
  in red; nine entries fit a sheet and the rest scroll with the bar. Back drops a lifted sheet, else steps back to the
  briefing; a new draft or a step away puts the roster back on top.
- `UI/Campaign/CareerSortiePages.cs`: `CareerSortieDraft.SwapPilot` and `CanSwapPilot` (any fit pilot or none, swapping
  with the wingman seat holding them, as `SeatPlane` swaps planes); the scrapbook's pilot field keeps `SeatPilot`.
  `CareerFlightCheckPage.LoadLine` is public and static, so the roster's load cell and a compact wingman share it.
- `UI/Menu/Original/CareerPlanePickContent.cs`: `State`, a plane's state on its own; a rebel's plane now reads "flies
  against the gang" in the scrapbook picker too, where it read "fit" greyed.
- `UI/Menu/Original/CareerSortieBriefing.cs`: the pins are `ComposePins`, static, which the flight check's chart calls.
- `UI/Menu/Original/CareerSortiePage.cs`: a virtual `Lists` and `Leave`, which `Go` calls first.
- `UI/Menu/Original/CareerLogbookChrome.cs`: `Scroll` takes a writing's left and width, for a clipboard's sheet.
- `UI/Menu/Original/CareerSortieHost.cs`, `OriginalCareerScreen.cs`, `OriginalLogbookScreen.cs`: `OpenAmmo(seat)`, CHANGE
  AMMO's door, which the load cell calls; the logbook owns the flight check screen for good, routes `Lists` to a sortie
  page, and poses `career:flight-check`, `-pilots` and `-planes`. The `career:sortie-frame` pose is gone with the switch;
  `career:briefing` shows the same frame.
- Tests in `CSVM.Tests/OriginalLogbookTests.cs`: the roster's four seats with the captain's pilot cell closed and LAUNCH
  and BRIEFING under the board; a free pilot seated and a pilot swap between wingmen 1 and 2; a free plane seated (the last
  plane grounded at FLY, so three seats and the empty-seat line, then mended) and a plane swap with the captain; a wounded
  pilot and a plane in the shop greyed with their reasons; a long pilot list that scrolls a walk off its end; LAUNCH refused
  with the order's refusal on the sheet while a seated wingman is hurt, then leaving with three wingmen; the load cell
  opening the ammo board for its seat and CANCEL landing back. C32's frame test now reads "clear of the document". In
  `OriginalCoverageTests.cs`, two logbook journeys: a plane pick and an emptied pilot seat on the clipboard, and the load
  cell onto the ammo board and back.
- Docs: new `CareerClipboard` and `CareerSortieFlightCheck` entries and index bullets; the `OriginalLogbookScreen`,
  `CareerSortiePage`, `CareerSortieBriefing`, `CareerSortieHost`, `CareerLogbookChrome`, `CareerSortiePages` and
  `CareerPlanePickContent` entries; the `--career-logbook` bullet in `docs/cli.md` (596 characters).

*What today's flight check and picker allow that the prototype does not show* (the TODO, from the code). The seats are the
draft's: up to four fit planes that no rebel flies, or the captain alone on a duel
(`UI/Campaign/CareerSortiePages.cs:40`, `SortieOrder.DefaultPlanes` at `Session/Career/SortieOrder.cs:206`). No action adds
a seat or takes a plane off one, so the prototype's "Leave the seat without a plane" has no rule; a roster seat the draft
does not fill stays empty with its reason. A wingman seat may have no pilot: its plane stays home and out of the order
(`Flying`, `CareerSortiePages.cs:407`), which is the prototype's "Leave the seat empty". The captain's seat always seats
the captain (`SeatPilot` refuses seat 0, `:357`). Today's pilot field offers only a fit pilot no other seat names
(`CanSeat`, `:349`), so the swap is new, through `SwapPilot` (`:375`). CHANGE PLANE stands only while the gang has more than
one fit plane (`CareerFlightCheckPage`'s rows, `:818`); CHANGE AMMO stands on every seat, a pilotless one too (`:828`). A plane
change swaps with the seat flying it, and each seat keeps its pilot, takes its new plane's kept rockets and goes back to
slug on its guns (`SeatPlane`, `:310` to `:330`). A rebel's plane cannot take a seat (`CanSeatPlane`, `:304`); a rebel pilot is
refused only by the order (`SortieOrder.cs:309`). FLY MISSION's refusals are `SortieOrder.Refusal` (`SortieOrder.cs:251` to
`:316`: no contract, a hurt captain, the seat count, a grounded or rebel plane, two seats on one pilot, a pilot who cannot
fly) and a specialist load the hold cannot cover (`:157`), shown as the board's detail (`CareerFlightCheckPage.Detail`,
`CareerSortiePages.cs:770`) and now on the roster's foot.

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:<pose> --career-logbook --presentation=original --det
--mute --frames=120`), in the orchestrator's `.scratch/logbook/captures/C34/`: `flight-check-1920x1080` shows the Hawaii
sheet with the briefing's pin and start mark, and the clipboard's roster: Mabel Malone ("The captain flies seat 1.") on
Devastator 1, Gus Haskins on Devastator 2, Mabel Hartley and Vera Vance on the two Brigand spares, each with skills,
airframe, "fit" and the load line, LAUNCH and BRIEFING under the board (zoomed: `crop-roster.png`).
`flight-pilots-1920x1080` lifts wingman 1's pilot list, "11 pilots aboard": No pilot, the seated pilots ("wingman 2's",
"this seat" washed, "wingman 3's"), Ida Quill faded with "Wounded, 6 day(s) left" in red, the free pilots, nine rows and
the bar, the swap rule at the foot, BACK TO THE ROSTER and LAUNCH. `flight-planes-1920x1080` lifts its plane list: the
four planes with "fit, the captain's", "fit, this seat", "fit, wingman 2's", and Spare 2 faded, "grounded: in the shop".

*Runs on lb-c34:* units `OriginalLogbookTests` 67 passed; `OriginalCoverageTests`, `OriginalCareerTests`,
`PageOverlayTests`, `LogbookArtTests`, `ComposedBoardTests`, `CareerSortieTests`, `OriginalCareerSidesTests` and
`CareerBriefingMapTests` 104 passed; `-Filter menu-original` 36 engine suites passed; `-Filter career` 26 passed.

*With C35.* The load cell lifts the armourer's chit (C35) in place of the ammo board, and the cell adds the load's cost
(`CareerSortieDraft.LoadCost`). LAUNCH is no longer on the rail (the user's call, "Only under the board"): the plaque under
the clipboard is the sortie's only LAUNCH, and the rail reads CHART, BRIEFING and FLIGHT CHECK (C32's note).

**Verified.** The complete battery on the career branch at b842027f4, which holds C35's chit with live loads, C37's work order and round 3, and the hint-line removal, passed in 297.5 s: units 9772 passed (6 skipped), engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Verified.** The complete battery on the career branch at e055db576, which holds C22's brig, C23, C25, C26, C29's plaques, C31's START, C34, C36 with C30, C37's blueprint and genworld's island biome (a853cadd7), ran in 539.2 s: engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical, units 9756 passed (6 skipped) and 1 failed, `SuiteShardsTests.The_checked_in_weights_file_names_only_registered_suites`, because the new `career-blueprint` suite had no weight; its measured 0.81 s was added to `analysis/engine-suite-weights.json` and that test passed alone.

**Original approach (kept for reference).**

**Goal.** The flight check is a clipboard beside the sortie chart. Its top sheet lists the four
seats, each with a pilot cell, a plane cell and a load cell, with LAUNCH under it. Accept on a
pilot or plane cell lifts the sheet to a pick list for that seat; a pick drops the roster back with
the change made, and a pilot or plane that already has a seat swaps places.

**Evidence (confidence: traced for the rules, lead-only for placement).** The career sends four
seats up and the captain always flies seat 1, and the zeppelin carries 3, 5 or 8 aircraft and 6, 10
or 16 crew by level (`docs/career-mode.md`). A plane list therefore fits one sheet of about ten
rows, and a pilot list can run past it. Today the flight check is the original board
(`CareerSortieHost.cs:51`) and the plane choice is `CareerPlanePickPage`, a scrapbook screen opened
from it. The layout and the swap are the prototype's.

**Approach.** One page with a sheet state: the roster, the pilot list, the plane list and C35's
chit. A list shows one candidate per row with the facts the choice needs, and says why one that
cannot fly cannot. A list longer than a sheet scrolls. Picking a pilot who already flies another
seat swaps the two seats' pilots, and picking a plane already chosen for another seat swaps the
planes (the user's rule). What today's flight check and picker allow that the prototype does not show,
such as an empty seat's rules: answered in the Landed text.

**Model recommendation.** <TODO: not settled in the session.>

**Verify.** The sortie suites' flight check and plane-pick cases through the new page; posed
captures of the roster with four seats, and of each list with a hurt pilot and a plane in the shop.

**⚠ Traps.** The captain's pilot cell does not open. The prototype's seat reasons and skill lines
are placeholder words; use the career's own. With LAUNCH on the top sheet, a launch the current
flight check refuses is still refused.

## C35 ☑ The armourer's chit: ammunition types

**Landed.** A seat's load cell lifts the flight check's clipboard to that seat's armourer's chit, its fourth sheet, in place
of opening the original ammo board. The chit is a drawing of the ammo board's own content: the logbook drives the same
`CareerAmmoPage` over a fresh working copy, so its keys, entries, greying and ACCEPT are that board's and no rule is new
beyond the step that skips a greyed type and the action for every hardpoint, both this item's. The original board still
serves the scrapbook drawing until D41. By file:
- `UI/Menu/Original/CareerSortieFlightCheck.cs`: `FlightSheet.Chit` on `sheet_chit`. The load cell (`OpenLoad`) sets the
  draft's `AmmoSeat`, discards the working copy as CHANGE AMMO does and lifts the chit with the first mount focused. ARMOURER'S
  CHIT heads it with the seat and plane; one row per mount, keyed as the board's fields (`FIELD:<row>`: each gun group with a
  gun, then each pylon the plane has), gives its name ("Gun 1, .50 twin", "Left wing 2"), load, count and cost. Under the rows,
  IN THE HOLD FOR the focused mount lists its field's entries (`ENTRY:<index>`, the board's list keys, which the pointer
  presses without taking the focus) with each type's armour and health damage a hit, a gun's fire rate or a rocket's blast
  radius, the stock left once every flying plane is loaded ("no limit" for slug) and the catalogue price ("free" for slug, a
  lot of 100 rounds, a rocket). A type the field greys stays listed, faded, with its count. Left and right on a mount step its
  load to the next type the field allows, skipping a greyed one (`StepSideways`); a pressed line takes it; on a pylon, SAME ON
  EVERY HARDPOINT (`AllPylonsKey`) puts its rocket on every pylon whose field allows it, in cell order. The focused mount
  follows the keyboard focus; only a press picks it for the pointer, whose hover crosses the mounts on its way to the list. The
  foot gives the plane's load cost. ACCEPT LOADOUT and CANCEL LOADOUT (`AcceptLoadout`, `CancelLoadout`) stand under the board:
  ACCEPT commits the working copy as the board's does (`CareerAmmoPage.Commit`, which saves the kept rockets), CANCEL and Back
  drop it, each onto the roster with the cursor on the load cell. The roster's load cell adds "Cost $N" under its load line.
- `UI/Campaign/CareerSortiePages.cs`: `CareerSortieDraft.Mount` (a mount's count and catalogue cost: a gun group's full load,
  slug's free; a pylon's rack only where the hold fills it), `LoadCost` (their sum, the roster's cell), `Left` (the hold less
  what the order with one seat's pick replaced, `OrderWith`, claims), `Weapon` (the `WeaponDefs` that `Open` already loads, a
  new optional constructor argument), and `ChartName` for the title card (C32 below). `Allows` goes through `OrderWith`.
  `CareerAmmoPage` gains `Loadout`, `Mount`, `EntryLoad`, `RocketOnEveryPylon`, and `Take` is public.
- `Session/Career/PortShelf.cs`: `RoundsValue`, the catalogue value of rounds, which `CareerState.CreditExpenses` now calls
  too, so the chit's cost and the employer's expenses share price stock alike (same arithmetic as before).
- `UI/Menu/Original/CareerSortieHost.cs`, `OriginalCareerScreen.cs`, `OriginalLogbookScreen.cs`: `Ammo`, the host's
  `CareerAmmoPage`, replaces C34's `OpenAmmo` door on the two routers; the host's `OpenAmmo` stays CHANGE AMMO's.
  `OriginalLogbookScreen.StepSideways` hands a sideways step to the sortie page (`CareerSortiePage.StepSideways`, none by
  default), and `career:flight-chit` poses the captain's chit over the flight check aid with one full load of magnesium for its
  first gun and one rocket short of a rack.
- Tests: in `CSVM.Tests/OriginalLogbookTests.cs` (`Armed`, a draft whose racks hold 4 and guns 200 or 100 rounds, every plane
  with a twin .30, a single .50 and two pylons a wing) the load cell lifts the chit with a row per mount and the hold's four
  rounds, a pylon's rockets with the action greyed, and CANCEL back on the load cell; right steps past dum-dum (50 in the hold,
  listed with 50) and armour-piercing to magnesium and left back to slug, a greyed line does nothing, a picked one sets it and
  ACCEPT writes it, and the roster's "Cost" and the chit's foot equal `LoadCost`, the sum of the mounts' costs; the action puts
  a rocket on three pylons of four with three racks in the hold, and on the fourth the rocket is greyed and a step leaves it
  none. In `CareerKeptRocketsTests.cs`, engine-free: two planes keep a rocket the hold has six of (a rack of four), the
  captain's loads and costs its rack, the wingman's flies empty at no cost with 2 left, and only the captain's chit allows it.
  `OriginalCoverageTests.cs`: the journey `career-logbook-chit`, the load cell onto the chit and CANCEL LOADOUT back.
- Docs: the `CareerSortieFlightCheck`, `CareerSortiePages`, `CareerSortieHost`, `OriginalLogbookScreen`, `CareerSortiePage`,
  `CareerClipboard` and `CareerSortieDebrief` entries; the `--career-logbook` bullet in `docs/cli.md` (`-chit`, the ammo board
  no longer named as 4:3 there).

*How today's ammo board groups guns, and what a gun takes when the hold is short* (the first TODO). A "group" is a gun slot:
`CareerAmmoPage` has one field per slot (`Groups = CustomPlaneDef.GunSlots`, `CareerSortiePages.cs:937`; a field only where
the slot has a gun, `Combo`, `:1071`), and `SeatPick.Guns` holds one kind per slot (`SortieOrder.cs:21`). A twin mount is
one slot carrying a full cluster, a single mount half (`SortieOrder.FullLoad`, `:81`). A gun never takes a partial load: the
order claims a full load from what the hold has left in seat order or refuses with "The hold lacks a full load" (`Claim`,
`:320`; `:159`), and the board's field greys a kind the order would refuse (`Allowed` through `CareerSortieDraft.Allows`,
`CareerSortiePages.cs:1170`, `:304`), so a short type is never picked and slug is always there. A rocket the hold cannot fill
a rack of flies empty, the pylon keeping its choice (`SortieOrder.cs:174`); its field greys it (`:1184`). The prototype's one
type per gun group matches; its magazine is the full load.

*Which figures the game has per round and rocket* (the second TODO). `WeaponDef` (`Flight/Weapons/WeaponDefs.cs:66`) has
armour and health damage a hit (`ArmorDamage`, `HealthDamage`, `:99`), fire rate (`:88`), velocity, range, the cluster size
(`:84`) and, for a rocket, the blast radius (`ImpactProximity`, `:107`), lock-on and the specials. Within a calibre the four
rounds share fire rate, velocity, range and cluster; only the armour and health split differs (`docs/formats/weapons.md`, the
player damage matrix). The chit shows armour, health, a gun's fire rate and a rocket's blast, read from the game's data at run
time; a draft made without the data (the unit tests) leaves them blank. Prices are the catalogue's (`PortShelf.LotPrice`,
`:43`, a lot of 100 rounds; `CareerTunes.RocketPrice`), the price the expenses share credits, not the moored market's buy
price.

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:<pose> --career-logbook --presentation=original --det
--mute --frames=120`), in the orchestrator's `.scratch/logbook/captures/C35/`: `flight-chit-1920x1080` shows Devastator 1's
chit: Gun 1 .50 twin, Gun 2 .40 twin and Gun 3 .30 twin on slug (2000, 2400 and 2800 rounds, $0), the four wing pylons on None,
and the .50's hold: slug 6.25/6.25 at 7.5/s, no limit, free; dum-dum 3.13/9.38 greyed with 0 left at $24/100; armour-piercing
9.38/3.13 greyed with 1000 left (short of the 2000 load); explosive (the career's word for magnesium) 6.75/5.75 live with 2000
left at $36/100; ACCEPT LOADOUT and CANCEL LOADOUT under the board (zoomed: `crop-chit.png`). `flight-check-1920x1080` shows
the rail as CHART, BRIEFING and FLIGHT CHECK, LAUNCH and BRIEFING under the clipboard, each load cell ending "Cost $0", and the
title card KAPUAI ISLANDS. `briefing-desert-1920x1080` and `briefing-desert-coast-1920x1080` show THE MOJAVE DESERT on one line
and THE MOJAVE DESERT COAST on two, centred on the tilted card (`crop-briefing-desert-title.png`, `crop-briefing-desert-coast-title.png`).

*Runs on lb-c35:* units `OriginalLogbookTests`, `CareerKeptRocketsTests`, `OriginalCoverageTests`, `OriginalCareerTests`,
`CareerSortieTests`, `OriginalCareerSidesTests`, `CareerBriefingMapTests`, `PageOverlayTests`, `LogbookArtTests` and
`ComposedBoardTests`, 190 passed; every unit test matching Career, Campaign, Original or Logbook, 1719 passed; `-Filter
menu-original` 36 engine suites passed; `-Filter career` 27 passed.

**Verified.** The complete battery on the career branch at b842027f4, which holds C35's chit with live loads, C37's work order and round 3, and the hint-line removal, passed in 297.5 s: units 9772 passed (6 skipped), engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

*Live loads* (the user's decision "Set loads live"). Every pick on the chit takes effect at once, as the roster's pilot and plane picks do, and supersedes the ACCEPT and CANCEL flow above. A sideways step, a pressed line and SAME ON EVERY HARDPOINT each commit through the ammo board's ACCEPT path once the pick changed something (`CareerSortieFlightCheck.Live` calls `CareerAmmoPage.Commit`, so `CareerSortieDraft.Commit` writes the seat and saves the kept rockets), and the board's greying and refusals are unchanged. ACCEPT LOADOUT and CANCEL LOADOUT are gone from the chit: BACK TO THE ROSTER (`RosterKey`, the pick sheets' plaque) stands under the board, and it and Back drop the chit with the loads kept and the cursor on the load cell. SAME ON EVERY HARDPOINT stays the row above the hold's list. The scrapbook's ammo board keeps ACCEPT and CANCEL until D41. Tests in `OriginalLogbookTests.cs`: each step and pressed line reads back from `draft.Picks` at once and Back keeps it, the chit has no `AcceptLoadout` row, and the all-hardpoints action lands in the seat; the `career-logbook-chit` journey returns through BACK TO THE ROSTER. The user's other C35 answers: the title card on a chapter chart names the port ("The port's name"), which `ChartName` already does (KAPUAI ISLANDS in the capture); the chit's prices are the catalogue's ("Catalogue price"), as above.

*Hint lines.* The user does not want faded sentences that explain a control (they removed the flight check's swap hint and said of the refit's paint sheet "Again no description text "APPLY TO GANG...""): the chit's foot drops "LEFT is what the hold keeps once every flying plane is loaded." and reads "Load cost $N". Capture: `.scratch/logbook/captures/hints/flight-chit-1920x1080.png`.

**Verified.** The complete battery on the career branch at b842027f4, which holds C35's chit with live loads, C37's work order and round 3, and the hint-line removal, passed in 297.5 s: units 9772 passed (6 skipped), engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** A seat's load cell lifts the roster to the armourer's chit for that plane. The chit has
one row per mount (each gun group, each hardpoint) with its load, count and cost. The list under
the rows shows what the hold has for the focused mount: each type's figures, the stock left once
every flying plane is loaded, and the price. Left and right step the focused mount's load, a picked
line sets it, and one action puts the focused rocket on every hardpoint.

**Evidence (confidence: traced for the rules, lead-only for placement).** Ammunition is stock: the
flight check loads rounds and rockets from the hold, the debrief returns what was not fired, and
slug is never bought (`docs/career-mode.md`, "Ammunition is stock"). Today the choice is the
original ammo board (`CareerSortieHost.cs:52`). The chit's layout is the prototype's.

**Approach.** The fourth sheet state of C34's page, over the ammo board's content. How today's ammo
board groups guns, and what a gun takes when the hold has less than a full load of a specialist round
(the prototype assumes one type per gun group and a full magazine): answered in the Landed text. Which
figures the game has per round and rocket (the prototype's damage, armour and fire numbers are
invented): answered in the Landed text.

**Model recommendation.** <TODO: not settled in the session.>

**Verify.** The sortie suites' ammo cases through the new page; an engine-free case in which two
planes want more of a rocket than the hold has.

**⚠ Traps.** A type the hold has too little of stays listed, greyed, with its count, and stepping
skips it. The cost on the roster and the cost on the chit come from the same sum.

## C36 ☑ Debrief on the stamped chart

**Landed.** The user's decisions: "Do the debrief sheet in a clipboard too, similar to the flight roster. First summary then
salvage then back to the chart." and, for the kill marks, "Record and draw them". After the flight the sortie chart lies on the
table with the briefing's map and pins, each objective's pin stamped MET or MISSED, a pencil cross where each enemy fell and a
red ring marked AMBUSH where an ambush came in. Beside it lies a clipboard whose top sheet is the after-action report: every
line today's debrief gives, under OBJECTIVES (the contract, the primary, each secondary met, every bonus met or missed with
the hidden ones marked, the captain down, a quit, a laid-up captain, a double-cross, each rival ace's fate, each third party,
the career's end), THE FLIGHT (each plane's kills, armour, parts hit, repair, its flier's injury or a traitor's fate, then the
capture), THE BILL (fee, bonus, a defence's plunder and cells, stock fired, standing, heat, fame) and RESULTS (the original
block's run time, hit ratio, cash and planes downed), headed by the outcome. A long report scrolls on the sheet. QUEUE ALL
and CONTINUE stand under the board; CONTINUE ("SALVAGE" while a pool waits, else "TO THE CHART") turns to C30's salvage sheet,
else back to the Chart. The rail shows DEBRIEF and SALVAGE. By file:
- `Session/Career/SortieResult.cs`: `EnemyDown.At`, where the enemy fell in world X and Z, and `SortieResult.Ambush`, where the
  ambush came in; both null where nothing recorded them. `Session/Career/Opposition.cs` fills `At` from the down's world
  position (`DownOf`, the point it already logged) and `AmbushAt` from the ambush flights' mean spawn point at the release;
  `CareerDirector.Finish` puts it on the result. No dice draw, no save change (the result is consumed at the debrief).
- `UI/Menu/Original/CareerSortieDebrief.cs` (new, with its `.uid`): the page on C32's base over the `CareerDebriefPage` the
  scrapbook's sortie host holds. It shows `CareerDebrief` (the report) and `CareerSalvage` (the salvage sheet). `Report` gives
  the report's lines, `Stamps` an objective's met or missed (a primary as the report's primary line, `PrimaryMet`; a secondary
  when the ending counts it). The chart is the briefing's draft when it is of the flown contract, else bare paper. Keys are the
  debrief board's (`Continue`, `QueueAllRepairs`, live as the board's) and the salvage page's; report lines are rows
  (`LB_REPORT_<n>`) the walk scrolls through, a press doing nothing.
- `UI/Campaign/CareerDebriefPage.cs`: `ObjectiveLines`, `FlightLines`, `BillRows`, `Results`, `Contract` and `Ending`, the text
  its spread already drew, which its `Captions` now read too (the scrapbook debrief draws as before).
- `UI/Campaign/CareerSortiePages.cs`: `CareerSortieDraft.Contract`, and `Open`'s `flown` contract for the pose.
- `UI/Menu/Original/CareerSortiePage.cs`: a virtual `Rail` (the sortie's four `Steps` by default), `StepLive`, `Shows` and
  `Key`; `CareerSortieBriefing.ComposePins` answers its objective pins' heads, and `Pencil` is internal;
  `CareerClipboard.Heading` is the flight check's sheet heading, shared.
- `UI/Menu/Original/CareerSortieHost.cs`, `OriginalCareerScreen.cs`, `OriginalLogbookScreen.cs`: `Debrief` and `LeaveDebrief`;
  the logbook owns the debrief and salvage screens and poses `career:debrief`, `debrief-fates`, `last-debrief` and `salvage`
  over the scrapbook's aids, the flown contract's chart drafted again and the aid's wrecks and an ambush placed on it.
- `Testing/CareerSuites.cs`: `career-weather-flown`'s ambush sortie checks the result records the ambush at its wave's mean spawn
  point and every down's position.
- Tests in `CSVM.Tests/OriginalLogbookTests.cs`: the stamps under each pin's head, the crosses and the ambush ring landing where
  their world points project through the window's crop; a result with no positions pencilling nothing; `Stamps` for a primary
  and secondaries; the three debrief aids' reports holding every line of today's debrief with the four headings (fates, a
  traitor, aces, third parties and the career's end among them) and scrolling; the flow report, salvage, report, salvage, Back
  onto the Chart; the salvage sheet's TAKE refused for an airframe on a full deck with its reason, a take, sales to the last
  one landing on the Chart. In `OriginalCoverageTests.cs`, two logbook journeys: the debrief onto the Chart, and its salvage
  sheet's DONE.
- Docs: the new `CareerSortieDebrief` entry and index bullet; the `OriginalLogbookScreen`, `CareerSortiePage`,
  `CareerSortieBriefing`, `CareerClipboard`, `CareerSortieHost`, `OriginalCareerScreen`, `CareerDebriefPage`,
  `CareerSortiePages`, `SortieResult` and `Opposition` entries; the `--career-logbook` bullet in `docs/cli.md` (586 characters,
  "map, ammo stay 4:3").

*The TODO (does the result carry positions).* It did not: `EnemyDown` held no position (`SortieResult.cs:58` before this item)
and the down point reached only the log (`Opposition.cs:476`, `:479`, "career: enemy ... down at (x,z)"), and the ambush's
release recorded nothing. They are recorded now (`SortieResult.cs:59`, `:149`; `Opposition.cs:482`, `:531`;
`CareerDirector.cs:701`). The result is not saved: no `CareerStore` code reads `SortieResult` (only `Session/Career`,
`Launcher`, `CareerFeature` and the pose aid do), so the save format is unchanged.

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:<pose> --career-logbook --presentation=original --det --mute
--frames=120`), in the orchestrator's `.scratch/logbook/captures/C36/`: `debrief-1920x1080` shows a client defence's chart with
its pin stamped MET, three crosses and the ambush ring, and the report scrolled at its head (objectives, four planes' lines with
injuries and lost skill points, the bill) with QUEUE ALL and SALVAGE. `debrief-fates-1920x1080` stamps the strike's pin 1 MET and
pin 2 MISSED, two crosses and the ambush, and reports the hidden bonuses missed, the double-cross, three aces' fates, three third
parties and the plane gone with the traitor (zoomed: `crop-fates-chart.png`). `last-debrief-1920x1080` reads Mission Failed,
the pin MISSED, "The collectors took the zeppelin. The career is over.", the plunder and cells, the results block, QUEUE ALL
greyed and TO THE CHART. `salvage-1920x1080` lights SALVAGE on the rail: six items with TAKE and SELL and their prices, "1
pick(s) left", the employer's line and DONE.

*Runs on lb-c36:* units `OriginalLogbookTests` 77 passed; with `OriginalCoverageTests`, `OriginalCareer*`, `Career*`,
`PageOverlayTests`, `LogbookArtTests`, `ComposedBoardTests` and `MenuSeam*`, 853 passed; `-Suite career-weather-flown` passed;
`-Filter menu-original` 36 engine suites passed; `-Filter career` 26 passed.

**Verified.** The complete battery on the career branch at e055db576, which holds C22's brig, C23, C25, C26, C29's plaques, C31's START, C34, C36 with C30, C37's blueprint and genworld's island biome (a853cadd7), ran in 539.2 s: engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical, units 9756 passed (6 skipped) and 1 failed, `SuiteShardsTests.The_checked_in_weights_file_names_only_registered_suites`, because the new `career-blueprint` suite had no weight; its measured 0.81 s was added to `analysis/engine-suite-weights.json` and that test passed alone.

**Original approach (kept for reference).**

**Goal.** After the flight the same sortie chart lies on the table with each objective stamped met
or missed, and the after-action report beside it: the objectives, the bonus with the unread ones
named, the bill, the flight and the standing changes, with SALVAGE and the way back to the chart.

**Evidence (confidence: lead-only).** Placement from the prototype. The debrief today is the
original debrief board fed by the career (`CareerSortieHost.cs:53`), and `docs/career-mode.md`
says it names every bonus, met or missed, marking the hidden ones.

**Approach.** One page on C32's frame over the debrief's content, with the stamps at the objective
pins. <TODO: whether the sortie's result carries positions for kills or an ambush; the prototype's
pencil crosses and ambush mark have no traced source and stay out unless it does.>

**Model recommendation.** <TODO: not settled in the session.>

**Verify.** The sortie suites' debrief cases through the new page; posed captures of `:debrief`,
`:debrief-fates` and `:last-debrief`.

**⚠ Traps.** The debrief carries more than the prototype shows (fates, a traitor, rival aces, the
career's end). Every line today's debrief gives has a place before D41.

## C37 ☑ Refit: the blueprint and the work order

**Landed.** REFIT on the Hangar spread opens the refit page under `--career-logbook`: the blueprint on C32's sheet and
the mechanic's work order on C34's clipboard. The original hangar screen stays for Instant Action and the scrapbook
drawing. Every rule and figure is `Workshop`'s and the catalogue's. By file:
- `UI/Menu/Original/CareerRefitPage.cs` (new, with its `.uid`): one plane's visit. It takes the career's `Snapshot` as
  it opens. The work order (`RefitSheet.WorkOrder`) holds the name box (`NameKey`) and a row a slot (`SlotKey`:
  engine, guns 1 to 4, armour, hardpoints L and R, paint), each with what the visit found, the change, its hours
  (`Workshop.RefitParts`) and what its picks paid (the cash each successful pick took). Under them stand the weight
  against the capacity with a bar, the work's hours and the visit's cost. BOOK THE WORK (`CareerFeature.CommitRefit`)
  and SCRAP IT (`CareerFeature.Restore`) close it. A slot's row lifts the sheet: the engine or a gun to the hold's
  parts (`Workshop.EngineChoices`, `GunChoices`, each with its stock and the plane's weight after it, scrolled), the
  armour and either wing's hardpoints to the presses (`StepKey`: nose, the wings together as `Workshop.FitArmour` sets
  them, tail, then left and right hardpoints apart), the paint to the pattern, three colours and shades, and three
  decals (`PaintKey`), with APPLY TO GANG (`CareerFeature.PaintGang`). Every pick saves at once; a refused one writes
  `Workshop.FitRefusal` in red and changes nothing. Back drops a lifted sheet, and on the work order scraps the visit.
  The name box renames through `CareerFeature.RenamePlane` with every keystroke, a refused draft kept with its reason.
- `UI/Menu/Original/CareerRefitBlueprint.cs`: the pin marks centred on the head (the capitals' middle on the pin's,
  not the ink box, which sat digits high); no line joins a gun group's two muzzles; an empty gun slot's pins (blueprint
  and PARTS) fade; the work order slot in hand lights its pins and PARTS row on `slot_pin`'s second frame (`Compose`'s
  `selected`). Each PARTS row is one line in short words (`CareerHangarContent.ShortEngineWords`, "Engine: Medium 2";
  `ShortGunWords`, "Twin .50"). The top view lies on its own page marked `BoardLayers.Linear`.
- `UI/Hangar/HangarBlueprint.cs`: the data pass renders at twice the picture's size (`PassScale`), and `Edges` draws
  the lines two picture pixels wide and shrinks the pass with each pixel's alpha the share it covers, so the edges are
  antialiased. `UI/Boards/ComposedBoard.cs` (`BoardPanel.Linear`, `Smooth`), `ComposedBoardView.ShowParts` and
  `UI/Menu/Original/BoardLayers.cs` (`Linear`): a square panel can sample linear as a turned one does; no existing
  board marks one, so no golden moves.
- `UI/Menu/Original/CareerHangarSpread.cs`: REFIT opens the visit (`ShowBlueprint`), which owns the page's rows, lists,
  presses, Back and drawing while it lies there; a closed visit leaves the spread with its plane picked and the cursor
  on REFIT. `OriginalLogbookScreen`: leaving the Hangar tab scraps an open visit (`LeaveRefit`); `CapturingText` and
  `TypeText` feed the name box (`OriginalShell`'s `CapturingText` and `TypeName`). The poses `career:refit` (gun 3 off,
  a nose press bought), `career:refit-parts` (gun 1's parts), `-armour` and `-paint`, beside `refit-blueprint[-N]`.
- `Session/Career/Workshop.cs`: `RefitParts` splits `RefitHours` by part (its sum). `UI/Menu/CareerFeature.cs`:
  `Repaint`. `OriginalHangarScreen.TypeInto` is internal for the name box.
- Tests (`CSVM.Tests/OriginalLogbookTests.cs`): the short one-line PARTS rows and unjoined muzzles; the cursor's stops
  being the name box, nine slots and two plaques, the engine's then gun 1's pins lit with the focus, and gun 4's
  faded; the work order's rows from `RefitParts` and the cash paid, each pick in the store before booking; a refused
  press in red with the snapshot unchanged; each wing's hardpoints apart and the wings' armour together; the pattern,
  colour and decal steps and APPLY TO GANG saved onto the second plane; the rename and another plane's name refused
  in red; BOOK THE WORK queuing `RefitHours` as one refit job; SCRAP IT, Back and leaving the tab each restoring the
  snapshot. The strip test goes through the new page. `HangarBlueprintTests`: a twice-sized pass shrinks with a half
  covered pixel half opaque. `OriginalCoverageTests`: the `career-logbook-refit` journey.
- Docs: the new `CareerRefitPage` entry and index bullet; the `CareerRefitBlueprint`, `CareerHangarSpread`,
  `HangarBlueprint`, `ComposedBoardView`, `BoardLayers`, `CareerFeature`, `CareerHangarContent`,
  `OriginalLogbookScreen` and `Workshop` entries; `docs/career-mode.md`'s hangar section; the `--career-logbook`
  bullet in `docs/cli.md` (the refit poses folded in, the head trimmed to stay at 600).

*Part 1's open points.* Leaving the Hangar tab closes the blueprint, scrapping the visit. No paint pin: the paint
covers the whole plane, so it has no spot, and the paint sheet lights none. *What the original hangar shows that the
prototype does not* (`docs/org/hangar.md`): the Paint tab's pattern, colours, shades and three decals are on the paint
sheet (a decal by its number, not its picture); the turret rule holds (a turret slot mounts a hold gun free,
`Workshop.FitGun`), but the gun rows say "Gun n" rather than the airframe's slot titles (Nose Turret, Rear Turret);
the description box (prose and figures: top speed, nitro, calibre, fire rate, ammo, range, agility, base armour) is
not on the page, the parts sheet giving each part's stock and the plane's weight after it instead. The last two are
the user's call (questions in the report).

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:<pose> --career-logbook --presentation=original
--det --mute --frames=120`), in the orchestrator's `.scratch/logbook/captures/C37/`: `part2-refit.png` (the work order:
gun 3 None, 2 h; armour N 25 to 30, 2 h, $20; 4 hours, $20, 9,560 of 10,100 lb; the armour row focused and A lit;
gun 3's and 4's pins faded), `part2-refit-parts.png` (gun 1's parts with the fitted twin washed, no gun and a single,
each with its stock and weight; both 1 pins and the PARTS row lit), `part2-refit-armour.png` (the five rows with what
the visit found, the damaged units that stay on, each kind's price, hours and paid), `part2-refit-paint.png` (pattern,
three swatches with their shades, three decals, APPLY TO GANG), `part2-crop-pins.png` (the marks centred, the faded
pins) and `part2-smoothing-before-after.png` (part 1's wing lines, then the antialiased ones at 3x).

*Runs on lb-c37b:* units `OriginalLogbookTests`, `HangarBlueprintTests`, `CareerRefitTests`, `OriginalCoverageTests`,
`OriginalCareerTests`, `ComposedBoardTests`, `PageOverlayTests`, `FamilyOrderTests`, `OriginalHangarTests`, `SuiteShardsTests`
and `LogbookArtTests`, 219 passed; `-Filter menu-original` 36 passed; `-Filter career`
27 engine suites passed, `career-blueprint` among them.

**Verified.** The complete battery on the career branch at b842027f4, which holds C35's chit with live loads, C37's work order and round 3, and the hint-line removal, passed in 297.5 s: units 9772 passed (6 skipped), engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Round 3: the user's verdict on part 2's captures.** "1. and the shade. Again no description text "APPLY TO GANG..."";
wing armour stays one row ("Keep both wings together"), and leaving the Hangar tab still scraps the visit. By file, all in
`UI/Menu/Original/CareerRefitPage.cs`:
- The parts sheet's foot carries the focused part's description, the box the original hangar fills
  (`HangarDescriptions.Engine` and `Gun`, docs/org/hangar.md): the figures two to a line, then the shipped prose. The
  catalogue price both info strings open on is left out, since a part from the hold costs nothing; an engine keeps its
  weight, top speed and nitro, a gun its weight, calibre, fire rate, range and ammunition. The parts list stops above the
  strip (its own `Scroll`).
- The gun rows and the parts sheet's heading use the airframe's slot titles (`AirframeStats.SlotTitle` through the menu
  strings, the original GUNS tab's, "Gun n" only without the strings). A title too long for the slot column wraps to two
  lines and steps down a size to fit its row; the rows are 30 high, the totals lower in the room the hint line left. The
  pins and the PARTS list keep their numbers.
- FITTED NOW and CHANGE TO write a gun in `ShortGunWords` ("Twin .50, damaged"), and the column is 100 wide, so gun 1
  reads whole.
- The paint sheet draws each colour's swatch in its default shade and each shade as a swatch of itself, as the original's
  two pickers do, and each decal as its tile of the hangar's decal sheet (`DecalArt`, the shipped layout's
  `PX_P_Decals.tga`) beside its number; a stock decal still reads "Stock".
- The hint lines are gone: "Parts taken off go back to the hold. SCRAP IT puts everything back as it was." and "APPLY TO
  GANG copies this scheme onto every plane." No other line on the refit screens explains a control. The line APPLY TO
  GANG writes once pressed ("Every plane of the gang now wears this paint.") stays, as the press's result.
- Tests (`OriginalLogbookTests`): the parts sheet's figures for the fitted engine (top speed, nitro) and a twin .50
  (calibre, fire rate, range, ammunition) from `HangarEconomy`; the four gun rows and the parts heading by the slot
  titles a strings table gives; the shade's swatch filled in its shade and the nose decal's tile drawn from the decal
  sheet. The work order test reads the short gun words.

*The captures*, in the orchestrator's `.scratch/logbook/captures/C37/`: `round3-refit.png` (the Devastator's rows Low
Inner Wing Guns to Upper Outer Wing Guns on two lines each, "Twin .50, damaged" whole, no line under the totals),
`round3-refit-parts.png` (LOW INNER WING GUNS over its three parts, the strip with weight 960 lbs., caliber 50, fire
rate 4.0/sec., range 1000 ft., ammo 2000 rounds and the Barret Arms prose) and `round3-refit-paint.png` (the swatches,
the decals 40, 8 and 7 as their pictures, no line under them).

*Runs on lb-c37c:* units `OriginalLogbookTests`, `HangarBlueprintTests`, `CareerRefitTests`, `OriginalCoverageTests`,
`OriginalCareerTests`, `ComposedBoardTests`, `PageOverlayTests`, `FamilyOrderTests`, `OriginalHangarTests`,
`SuiteShardsTests`, `LogbookArtTests` and `HangarDescriptionsTests`, 234 passed; `-Filter menu-original` 36 passed;
`-Filter career` 27 engine suites passed.

**Verified.** The complete battery on the career branch at b842027f4, which holds C35's chit with live loads, C37's work order and round 3, and the hint-line removal, passed in 297.5 s: units 9772 passed (6 skipped), engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Part 1 (landed earlier): the blueprint with its pins on the sortie frame.** The work order's clipboard (part 2) waits for C34's
clipboard. REFIT on the Hangar spread still opens the original hangar screen's career mode, the only place the edits
can be made until the work order carries them; the blueprint is reached by a pose only, `career:refit-blueprint` (the
hangar aid's first plane) or `career:refit-blueprint-N` (its Nth). By file:
- `UI/Hangar/HangarBlueprint.cs` (new, with its `.uid`): the offscreen top view. The plane is built as
  `HangarPreviewStage` builds it (`PlaneBuilder`, so the HD model pack and a mod plane apply, and the fitted HE rockets
  through the stage's `HangRockets`), unpainted, since the line material replaces every surface. It renders in a private
  `SubViewport` (800x640, no MSAA, transparent) under an orthographic camera straight above, nose up, framed round the
  meshes and every marker (a nose gun's muzzle can stand ahead of the nose). The blueprint material is a data pass,
  unshaded, writing each surface's view-space facing and its depth below the model's top. `Edges` turns the read-back
  into two-pixel white lines on a clear ground where the cover, the facing (about 20 degrees) or the depth (a fifteenth
  of the model's height) steps. It never reads `GraphicsMode`, so it draws the same with Enhanced on or off. A page asks
  `For` a pose while composing; `OriginalPresentation` renders the last pose asked on its next frame (`RenderWanted`,
  under its layer, as `ModPlaneArt` renders) and recomposes on `TakeLanded`. The dummy renderer is handled as
  `GeneratedMap` and `ModPlaneArt` handle it: headless, or a read-back with no covered pixel, logs and gives no picture,
  three tries a pose, and the page keeps the bare paper with the condition report. `Blueprint.Pins` puts the markers
  through the same view: each gun slot's firepoint pair (slot n owns 9-2n and 10-2n), each wing's pylons
  (`Loadout.LeftWingPylons` and `RightWingPylons`, opened as `CustomPlaneBuild.OpenPylons` opens them), the engines, and
  the armour spots on the mesh bounds' edges.
- `Flight/Hangar/PlaneEngines.cs` (new, with its `.uid`) and `CSVM/data/plane_engines.json` (new): the engine table.
  `Flight/Hangar/ModPlanes.cs`: `plane.json`'s optional `engines` (`ModPlane.Engines`), a malformed list skipping the mod.
- `UI/Menu/Original/CareerRefitBlueprint.cs` (new, with its `.uid`): the page's drawing, on the sortie frame's sheet
  (`CareerSortiePage.Sheet`, the chart's place) over the strategic chart and the sortie frame's veil. The `blueprint`
  slot carries the top view at the left, REFIT SHEET (plane, gang) and WEIGHT (`HangarEconomy.Price`'s total against
  the capacity, with the bar) in its title boxes. The pins (`slot_pin`) mark A at the bounds' middle, E on each engine, 1
  to 4 on each slot's two muzzles joined by a thin line, and H under each wing's pylons, which are filled where the fit
  hangs one. A pin that would cover one placed before it steps aside on a thin leader, since four gun pairs can stand
  within a metre. A PARTS list at the right gives E and each slot in the condition report's words
  (`CareerHangarContent.EngineWords`, `GunWords`, "No gun"). NOSE stands above the plane; under it LEFT WING and
  RIGHT WING stand at their wingtips beside TAIL (`ZoneWords`), with "Left hardpoints: n" and "Right hardpoints: n"
  under them, a separate count per wing (the user's verdict).
- `UI/Menu/Original/CareerHangarSpread.cs`: `ShowBlueprint` lays the blueprint in place of the spread (`Spread` false,
  no rows, the Hangar tab lit) and Back takes it up. `CareerLogbookPage.Spread` is virtual for it.
  `OriginalLogbookScreen`: `ShowBlueprint` and the pose. `UI/Hangar/HangarPreviewStage.cs`: `Parts` and `HangRockets`
  shared with the blueprint. `CareerHangarContent`: `EngineWords`, `GunWords` and `ZoneWords`, which `FitLines` now
  builds from.
- Tests: `CSVM.Tests/HangarBlueprintTests.cs` (engine-free): a mirrored rig's gun pairs pin both muzzles, W1 on
  firepoints 7 and 8 and W4 on 1 and 2, the odd pylons left of the middle and the even right, the fit opening the first
  of each wing; an engine 3 m aft pins 30 px below the middle; a rig short of firepoint 8 pins W1's one muzzle; `Edges`
  lines the cover's rim, a facing step two pixels wide and a depth step, not a gentle turn; the committed table names the
  eleven stock nodes with the four pushers' engines aft; a mod takes its parent's engines, its own `engines` when it
  names them, and a malformed list skips it. `CSVM.Tests/OriginalLogbookTests.cs`: a held top view pins both W1
  muzzles joined by a 1 px line and the engine where the view puts them, writes the engine's and W1's words, the nose
  and the per-wing hardpoints, keeps the log shut on the lit Hangar tab, and Back opens the spread again; before the
  top view lands the paper carries `FitLines`. The engine suite `career-blueprint` (`Testing/CareerBlueprintSuites.cs`,
  windowed through `analysis/headless-limits.json`) renders the Bloodhawk and the Fury: lines span the picture as
  framed and cover under a fifth of it, the engine pin stands on a drawn line aft on the Bloodhawk and forward on the
  Fury, and every muzzle and pylon lands in the picture with the left wing's left of the right's.
- Docs: new `HangarBlueprint`, `CareerRefitBlueprint` and `PlaneEngines` entries and index bullets; the
  `HangarPreviewStage`, `CareerHangarSpread`, `CareerLogbookPage`, `OriginalLogbookScreen` and `ModPlanes` entries;
  `docs/formats/mod-planes.md`'s `engines` key; the `--career-logbook` bullet in `docs/cli.md`.

*The engine table* (the TODO below). A JSON object, `planes`, of stock model node to a list of `[x, y, z]` positions in
metres, plane frame. Each is the middle of the model's `geometry/dontmove/staticpropN` disc (its `model_bbox` through
the accumulated node transforms below the `player_*` root, read from `extracted/planes/nodes.json`): Hoplite
`player_autogyro` (0.06, 0.22, -1.73); Hellhound `player_avenger` (-2.36, -0.89, -4.59) and (2.36, -0.89, -4.68);
Balmoral `player_balmoral` (4.78, -1.76, -2.68) and (-4.83, -1.70, -2.90); Bloodhawk `player_bhawk` (0.00, -0.02, 4.68);
Brigand `player_brigand` (0.00, 0.00, -2.10); Firebrand `player_fbrand` (-2.71, 0.41, 5.14) and (2.71, 0.41, 5.15); Fury
`player_fury` (0.00, 0.00, -3.32); Kestrel `player_kestrel` (1.97, 0.11, -3.56) and (-1.97, 0.11, -3.56); Peacemaker
`player_peacemaker` (0.00, 0.00, 3.75); Devastator `player_pfighter` (0.00, 0.00, 3.75); Warhawk `player_warhawk` (0.07,
0.50, -4.54), (-8.20, 0.30, -4.00) and (8.21, 0.30, -4.00). The Bloodhawk, Devastator, Firebrand and Peacemaker carry
theirs aft. A plane mod takes its parent's entry unless its `plane.json` names `engines`. The Hoplite's `staticrotor1`
is its lifting rotor and is left out. (Evidence: traced-to-data.)

*The captures* (`RunProbe.ps1 -Resolution 1920x1080 --menu=career:refit-blueprint[-2] --career-logbook
--presentation=original --det --mute --frames=120`, with `--graphics=original` and with `--graphics=enhanced`), in the
orchestrator's `.scratch/logbook/captures/C37/`: `refit-devastator-original.png` (the hangar aid's first plane, a
Devastator, whose engine is at its back) shows the blue paper over the dimmed chart, the plane in white lines nose up
with its canard, the E pin on the pusher prop at the tail, the four gun pairs' pins on their links, stepped apart round
the wing roots, the pylons under each wing (two filled each side) with an H, NOSE 16/25 above, LEFT WING 19/25, TAIL
19/25 and RIGHT WING 19/25 under it with each wing's "hardpoints: 2", the PARTS list (the engine, "twin .50 gun,
damaged", "twin .40 gun", "twin .30 gun", "No gun") and REFIT SHEET Devastator 1 and WEIGHT 10,100 of 10,100 lb.
`refit-brigand-original.png` (the third plane, the wrecked Brigand) shows its tractor engine's E on the nose, no guns,
armour 0/25 and no hardpoints. The `-enhanced` captures are byte-identical to the `-original` ones.
`crop-devastator-guns.png` zooms on the gun pins; `suite-bloodhawk-lines.png` and `suite-fury-lines.png` are the suite's
bare line drawings.

*Runs on lb-c37a:* units `HangarBlueprintTests`, `OriginalLogbookTests`, `ModPlanes*`, `HangarPreviewTests`,
`OriginalCareerTests`, `OriginalCoverageTests`, `PageOverlayTests`, `LogbookArtTests`, `ComposedBoardTests`,
`FamilyOrderTests` and the suite-render tests, 217 passed; `-Filter menu-original` 36 passed; `-Filter career` 27 engine
suites passed, `career-blueprint` among them.

**Verified.** The complete battery on the career branch at e055db576, which holds C22's brig, C23, C25, C26, C29's plaques, C31's START, C34, C36 with C30, C37's blueprint and genworld's island biome (a853cadd7), ran in 539.2 s: engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical, units 9756 passed (6 skipped) and 1 failed, `SuiteShardsTests.The_checked_in_weights_file_names_only_registered_suites`, because the new `career-blueprint` suite had no weight; its measured 0.81 s was added to `analysis/engine-suite-weights.json` and that test passed alone.

**Original approach (kept for reference).**

**Goal.** REFIT on the Hangar spread rolls the plane's blueprint out over the chart: a top view with
a pin on the engine, each gun slot, the armour, the hardpoints and the paint, each labelled with
what is fitted. The clipboard's top sheet is the mechanic's work order: every slot with what is
fitted now, the change, its hours and its cost, the plane's weight against its capacity, the work's
total hours and cost, the name box, READY TO PURCHASE and CANCEL PURCHASE. A slot, from its pin or
its row, lifts the sheet to the parts the hold has for it, to the armour and hardpoint presses, or
to the paint with APPLY TO GANG.

**Evidence (confidence: traced for the rules, lead-only for placement).** `docs/career-mode.md`,
"The hangar: aircraft, parts and condition": the airframe is locked; the Engine list holds the
plane's own engine, none and each engine in the hold that fits; a gun slot holds its own gun, none
and each calibre single or twinned the hold has the barrels for; a part taken off goes back to the
hold; armour and hardpoints are charged at the catalogue price and refund nothing; armour never
comes off below a zone's damaged units; a pick the cash cannot cover, or one that leaves the plane
over its weight capacity, is refused and named in red; every pick saves at once; READY TO PURCHASE
keeps the visit and queues its work hours, and CANCEL PURCHASE and Back put the career back as it
stood. Today the screen is `OriginalHangarScreen.OpenCareer` over the original hangar's art, with
`Workshop.EngineChoices`, `GunChoices` and `FitRefusal` and `CareerFeature`'s fits behind it
(`docs/architecture/UI.md`, the hangar screen's entry). Under Enhanced that screen already shows
the plane as a live model: `HangarPreviewStage` (`CSVM/src/UI/Hangar/HangarPreviewStage.cs:15-23`)
is a transparent viewport with a world of its own that holds the plane `PlaneBuilder` builds, its
rockets on its pylons and its paint on, and `HangarPreviewCamera` turns it, swings to an edit and
follows a drag. Every player aircraft's model carries a `markers` group of empty nodes with
positions in the plane's frame: `firepoint1` to `firepoint8` in left and right pairs, one pair
per gun group, and `pylon1` to `pylon8` (`docs/formats/markers.md`); it has no engine marker.
The layout is the prototype's.

**Approach.** One page on C32's frame with the blueprint as its sheet and C34's clipboard states
(work order, part list, armour and hardpoints, paint), over the same `Workshop` choices and
`CareerFeature` fits the original hangar screen calls in its career mode.

The blueprint's plane and its pins come from the model (decision 18). The plane is the one
`HangarPreviewStage` builds, seen from straight above, so an HD model, a mod plane, the fitted
rockets and the paint are whatever the game would fly. Each pin is a marker of that model put
through the same camera: a gun slot's pin from its firepoint pair, a hardpoint's dot from its
pylon. The armour zones' labels come from the model's bounds. The engine's pin comes from a small
table, one entry per airframe saying where the engine sits, because no marker names it and some
planes carry it at the back; a mod plane takes its parent's entry unless its definition names one.
The look (the user's call): "White line drawing", the model drawn as white edge lines by a blueprint material on the
blue paper (part 1, above: a data pass and an edge pass). The view (the user's call): "Top view only", a fixed top view
whose pins never move. Outside Enhanced (the user's call): "Render it anyway", the blueprint renders the model's top
view offscreen in either mode, and Enhanced controls only the live hangar stage. A gun group (the user's call): "Two
pins, linked", a pin on each muzzle of the firepoint pair joined by a thin line, one label per group (in part 1 the
label is the pin's row in the PARTS list). The engine table: its form and eleven entries are in part 1's text above.
What the original hangar shows that the prototype does not: filled in the Landed text above. The user's verdict on the prototype's refit screens: build as prototyped, with two
differences, the hardpoints split into left and right wing (a separate count and pin set per wing, landed in part 1)
and a way to rename the plane, which is the work order's name box (part 2).

**Model recommendation.** <TODO: not settled in the session.>

**Verify.** The hangar suites' refit cases through the new page; posed captures of `:refit` and
`:refit-paint` on the new screens; a refused pick shows its reason in red and changes nothing.

**⚠ Traps.** The prototype's weights, hours per part, prices and paint schemes are invented; every
figure comes from `Workshop` and the catalogue. The paint system is the hangar's own
(`docs/formats/paint.md`) and is more than a list of schemes. The original hangar screen is shared
with Instant Action, so D41 removes only the career's door to it.

## C38 ☑ Market economy: packages, no salvage mark

**Landed.** Rounds and rockets trade in packages and the hold carries no salvage mark.
- `PortShelf.RoundsPerPackage` is the calibre's `HangarEconomy.GunTable` magazine (2,800 a .30 to 1,200 a .70), which is
  every gun weapon's `CLUSTER_SIZE`, all four kinds alike. `CareerTunes.RocketRacks` holds each stocked rocket's
  `CLUSTER_SIZE` (1 to 6) so the weekly roll needs no game data; `CareerPackageTests.ThePackages_AreTheShippedClusterSizes`
  holds both to the shipped weapons. `PackagePrice` and `RackPrice` are the unit prices times the package.
- The shelf rolls up to `MaxRoundPackages` (3) and `MaxRocketRacks` (3) whole packages a line, kept in rounds and rockets;
  `PackagesOf` and `RacksOf` count them. `MaxSpecialistRounds` and `MaxRocketsPerId` are gone.
- `Market.BuyRounds` and `BuyRockets` take packages; `SellRounds` and `SellRockets` sell packages, the last the part left,
  pro rata (`RoundsSalePrice`, `RocketsSalePrice`), `int.MaxValue` all of it. `Affordable` is BUY ALL's count. `BuyEngine`
  and `SellEngine` take a count.
- `Hold`'s salvaged shares, `RestoreSalvaged` and the salvaged-first takes are gone; `Spoils.PickSalvage` adds plainly.
  `SellPrice(part: true)` pays `BrokerSellRate` for every gun and engine while a broker is in port; rounds and rockets
  never. The save writes no `salvaged` object and reads an older one past, its counts whole.
- The Market tab's SELL lists one line a stock, rounds and rockets as packages (`CareerWords.Packages`, "1.4"); the broker
  line reads "Broker in port: parts sell at 60 %.".

**Verified.** On lb-c38b: units `Career*`, `OriginalLogbook*` and `OriginalCareer*` 931 passed, among them the new
`CareerPackageTests` (12, its data test run against the extracted weapons) and the rewritten `CareerBrokerTests`;
`-Filter career` engine 31 passed and 1 failed, `career-worlds` on a cargo raid's escort spacing, which fails the same way on
the career branch at 49fbef8c6 without this item; `-Quick` passed (units 1799, engine 13).

**Original approach (kept for reference).**

**Goal.** Rounds and rockets are bought in packages, one press filling one mount, and nothing in the
hold says whether it was salvaged. The user's notes on C23's Market tab: "Buy complete packages of
Ammunition for their respective price instead of x100 or single rockets. Buying rockets and ammo after
every mission isnt fun." and "Dont mark munition as salvaged. Perhaps remove salvage marking completly.
1930 will not have DRM for plane parts. so nobody should now if its salvaged or used."

Settled with the user (2026-11-30):
- *A package is one fill.* A rounds package of a calibre and kind is a twin gun's full load of it
  (`SortieOrder.FullLoad` of a twin mount, the weapon's `CLUSTER_SIZE`), so a single gun flies two
  sorties on one. A rocket package is one rack (the rocket's `CLUSTER_SIZE`). Its price is its rounds or
  rockets at today's unit prices (`PortShelf.LotPrice` per 100, `CareerTunes.RocketPrice` each).
- *The shelf stocks packages.* Its restock rolls packages, not lots of 100 or single rockets. The save
  keeps raw counts, so an old save loads.
- *Quantities.* BUY takes one package (or one gun or engine); BUY ALL as many as the cash covers, up to
  the shelf, refused only when not one is affordable. SELL sells one package, or the remainder when
  less is held; SELL ALL every round, rocket, part or crate of the line, a part-package priced pro
  rata. Ten at a time (C39's shift-click) keeps the same caps. Slug is never listed, bought or sold.
- *No salvage mark.* `Hold`'s salvaged shares, `Market`'s salvaged-first sales and the split sale
  rows go. A save's `salvaged` object is read and dropped. While a broker is in port every part (gun
  or engine) sells at `BrokerSellRate`; rounds and rockets always at `SellRate`. The broker's rework is
  career-mode.md's phase 8 idea, not this item.
- *Rearm* (one press on the flight check buying what the chosen loads lack) is #462, not this item.

**Evidence (confidence: traced).** `Market.BuyRounds/BuyRockets/SellRounds/SellRockets/SellGuns/SellEngine`
(`Session/Career/Market.cs`), `PortShelf.Restock` (lots of `RoundsPerLot` = 100, at most
`MaxSpecialistRounds` = 600; rockets at most `MaxRocketsPerId` = 8 singly), `Hold`'s `_salvaged*` and
`RestoreSalvaged`, `CareerStore`'s optional `salvaged` object (write 171-178, read 472-476). Guns carry
`CLUSTER_SIZE == AMMO_LIMIT`, for example 2800 on a .30 (`docs/formats/weapons.md:173`), the
`HangarEconomy.GunTable` magazine column; rockets 3 or 4 a pylon (`weapons.md:175-178`).

**Approach.** The package size is a seam on the career, read from `WeaponDefs` by `CareerFeature`
where it loads the game's data (as `CareerSortiePages` builds its `cluster`), so `Session/Career` stays
engine-free and units pass a stub. `Market` gains package buys and sells with count, all and ten, and
the line's sale value pro rata. The sale's salvage branches and the split rows go; `SellPrice` keeps
its broker rate for parts only.

**Model recommendation.** A mid-tier model: one module and its save, with unit tests.

**Verify.** Units: a package's size and price per calibre, kind and rocket; BUY ALL capped by cash and
by shelf; SELL of a part-package; SELL ALL pro rata; a broker's 60 % on a gun and 40 % on rounds; an
old save with `salvaged` loads with its counts whole; the restock rolls whole packages. The career
engine suites (`-Filter career`).

**⚠ Traps.** `SortieOrder.Create` claims rounds seat by seat (`Claim`), and the flight check's chit
greys what the hold cannot fill: a package size other than its full load leaves a gang one press
short. The salvage page's picks still put parts in the hold, now unmarked; `CareerSalvageTests` and
`CareerBrokerTests` assert the mark and change with it. The tunes' shelf caps are in lots and rockets
today and become package counts; any economy retune beyond that is out of scope.

## C39 ☑ The Market spread redrawn on the prototype's table

**Landed.** The Market tab is one Hold | Item | Shelf | Price table under four filter tabs, the pick on the right page.
- `CareerMarketContent` (new) builds the table, one `MarketItem` a stock across the shelf and the hold, and holds its prices,
  buys and sales, flavour text, figures and fits; `CareerPortContent.MarketLines` is gone, and the spread trades through
  `CareerFeature` rather than the port page's keys.
- `CareerMarketTexts` (new) reads `CSVM/data/market_texts.json`: our texts by item key, overriding the original's prose;
  it carries the six cargo texts. The original's prose is `IDS_AMMODESCRIPTION`, `IDS_ROCKETDESCRIPTION` (by
  `CareerFeature.RocketRow`) and `IDS_GUNDESCRIPTION` (`HangarDescriptions.GunProse`); engines have none of their own (the
  game's is per airframe), so they show the file's text or nothing.
- The right page: the name, the text (five lines, the rest scrolled as `LM_PROSE`), the figures as bars off the launch's
  `WeaponDefs` (armour and health damage, fire rate or a rocket's blast, each a share of its class's most), the facts, the
  port's and broker's lines, the refusal, then BUY | BUY ALL over SELL | SELL ALL.
- Input: a key or pad press on a line goes on to BUY; a double-click on the Shelf cell buys one, on the Hold cell sells one;
  Shift with a click there or on BUY or SELL moves ten. `MenuPointer` gained `DoubleClicked` and `Shift` (`PointerSeat`
  reads them, 0.4 s and 6 px), the shell hands them to the activated row as `IOriginalScreenHost.Press`. LT and RT step
  the filter: new menu actions `MenuPreviousFilter`/`MenuNextFilter` on the triggers, unbound in the menu before, carried
  as `MenuCommands.PreviousFilter`/`NextFilter` to `CareerLogbookPage.StepFilter`.
- A rocket's name is the Ammo Selection dropdown's (`High explosive`, `Armor-piercing`), so the rocket and the rounds of
  one kind differ only by the rounds' calibre.

**Verified.** On lb-c39: the complete unit set 9986 (6 skipped) before the last layout change, then `-Quick` passed (units
1804, engine 13); new `CareerMarketContentTests`, the rewritten `TheMarketSpread_*` tests in `OriginalLogbookTests`, the
double-click case in `MenuCueTableTests` and the trigger rows in `MenuInputBindingTests`. `-Filter menu-original,career,menu`
engine 77 passed and `career-worlds` failed, the cargo raid escort red the career branch already has (C38). Captures
`.scratch/c39/market-buy.png` and `market-sell.png` (1920x1080) in the lb-c39 worktree.

**Original approach (kept for reference).**

**Goal.** The Market tab is the prototype's: one table, Hold | Item | Shelf | Price, a line per item,
filtered by paper tabs, with the item on the right page and its BUY and SELL buttons. The user's notes
on C23: "The prototype had tabs/filter for Everything, ammunition/rockets (can be merged), parts,
cargo. The table could be more like the prototypes."; "two buttons "buy" and "buy all" / sell and
"sell all""; "Select a item with pressing A button => focus buy/sell button, user can press right to
"buy all"/"sell all" buttons"; "Sell does not need two line with the same goods"; "Mouse doubleclick
buys or sells"; "Shift click buys ten or sells ten (not needed on controller)"; "We should display
ammunition thats in the hold on the market."

Settled with the user (2026-11-30):
- *One table*, not BUY and SELL pages: Hold | Item | Shelf | Price, one line per item. The shelf lists
  rounds in the calibres the gang mounts; the hold lists every round it has. Hold counts packages, a
  part-package as a decimal ("1.4"). Slug is not listed.
- *Filters.* Paper tabs where BUY and SELL stand: Everything, Ammunition (rockets with it), Parts,
  Cargo. They are focusable rows, and LT and RT cycle them (#463 shows their glyphs).
- *The right page*, in the prototype's order: the name; the flavour text; stat bars from real weapon
  figures only, never invented; In the hold, On the shelf and the price per package with exact counts;
  Fits, the gang's planes that mount it; then BUY and BUY ALL in a row and SELL and SELL ALL under
  them; the port's line and the broker's at the foot.
- *The flavour text.* The original's own prose, whole: `IDS_AMMODESCRIPTION` 3370, `IDS_ROCKETDESCRIPTION`
  3410 (`docs/formats/campaign-screens.md:596-601`), `IDS_GUNDESCRIPTION` 3330 and the engines' 3240
  (`HangarDescriptions`), in a box that scrolls when it does not fit. `CSVM/data/market_texts.json` holds
  this project's own texts by key (`ammo:<kind>`, `rocket:wep_NN`, `gun:<calibre>`, `engine:<id>`,
  `cargo:<kind>`); an entry overrides the original's, a missing one falls back to it. Cargo has no
  original prose, so its texts are written there. No sentence explains a control.
- *Input.* A on a line focuses BUY; Right goes to BUY ALL, Down to SELL and SELL ALL. A double-click on
  a line's Shelf cell buys one, on its Hold cell sells one; shift-click on those cells or on BUY or SELL
  moves ten. A plain click anywhere on a line picks it.

**Evidence (confidence: traced).** The prototype's design D draws design B's market
(`analysis/career-ui-prototype/index.html:680-681`: the `Everything/Ammunition/Rockets/Parts/Cargo`
chips, `itemTable` at 505 with Hold, Item, Shelf and Price, the right page's text, `statBars`,
`itemFacts` and Fits). Today's page is `CareerMarketSpread` over `CareerPortContent.MarketLines`.
LB and RB turn the log's tabs (A4, `MenuInput.MenuPreviousTab/MenuNextTab`).

**Approach.** The table is built from C38's `Market` per item, merging the shelf and the hold by key;
the page keeps C23's `Scroll`, list rows and cached table. The buttons call `Market` directly, not
through the port page's keys. LT and RT go into the menu input map only if they are unbound there.

**Model recommendation.** A mid-tier model on C23's page, with the user judging captures.

**Verify.** `OriginalLogbookTests`: the merged table under each filter; A, Right and Down through the
buttons; a double-click on each cell; shift-click's ten; BUY ALL and SELL ALL; an override from the data
file and the fallback. Captures of `career:market-buy` and `career:market-sell` (reposed for the one
table) at 1920x1080 for the user.

**⚠ Traps.** The prose is the player's game data: never committed, never quoted into the repo; the
data file holds only this project's words. A double-click's first click is a plain pick, so it must
not move stock. C23's frame fix (build the table once per rows pass, 056287c92) must survive the
merge: the merged table is costlier than either half.

# Wave D, the changeover

## D41 ☑ Switch the CAREER door and delete the scrapbook drawing

**Landed.** The CAREER door opens the logbook (`OriginalLogbookScreen.Open`, the roster's shelf) with no flag;
`--career-logbook`, `ModeSpec.CareerLogbook` and `OriginalPresentation.CareerLogbook` are gone, and the shell builds
one career module (`OriginalShell.Logbook`; `OriginalShell.Career` is gone).

*The survey.* Every `OriginalScreen.Career*` screen and what drew it under the flag before the switch:

| Screen | Drawn under the flag by | Home now |
|---|---|---|
| `CareerRoster` | `CareerRosterShelf` | the same |
| `CareerBridge` | `CareerChartPage` | the same |
| `CareerContracts`, `CareerHangar`, `CareerCrew`, `CareerPort`, `CareerReputation`, `CareerLedger` | the Contracts, Hangar, Crew, Market, Standing and Ledger spreads | the same |
| `CareerAircraft`, `CareerZeppelin`, `CareerTimeline` | the logbook alone | the same |
| `CareerBriefing`, `CareerFlightCheck` | `CareerSortieBriefing`, `CareerSortieFlightCheck` | the same |
| `CareerDebrief`, `CareerSalvage` | `CareerSortieDebrief` (C36, C30) | the same |
| `CareerMap` | the scrapbook's 4:3 map, reached only from the bridge page's MAP plaque, which no logbook row carries | (a) the Chart: the pins, a port's tag and TRAVEL with the same `CareerFeature.Travel`. The 4:3 map's animated zeppelin run is not on the Chart (B14's own call), the trip is the same |
| `CareerPlanePick` | the scrapbook's plane picker, reached only from the 4:3 flight check's CHANGE PLANE | (a) the flight check's plane sheet (C34, `CareerSortieFlightCheck.cs:229`, `CareerSortieDraft.SeatPlane`) |
| `CareerAmmo` | the original ammo board, reached only from the 4:3 flight check's CHANGE AMMO | (a) the armourer's chit (C35) over the same `CareerAmmoPage` content (`CareerSortieFlightCheck.cs:382`, its ACCEPT path) |

No screen fell under (b), and no deletion takes an action from the player: the three screens with no logbook door
were already unreachable under the flag. `CareerMap`, `CareerPlanePick` and `CareerAmmo` leave the enum. The traps'
homes are in code: C23's prize flow on the Aircraft tab (found planes' SELL and KEEP and the full-deck question,
`CareerAircraftSpread.cs:86`), the Zeppelin tab (`CareerZeppelinSpread`, `CareerPrizesContent.ZeppelinLines`) and the
Crew tab's brig (`CareerCrewSpread.cs:174`, `CaptiveLines`); C30's salvage on the debrief's clipboard
(`CareerSortieDebrief.cs:397`, `PickSalvage`); C34's plane sheet; C37's refit (`CareerHangarSpread.cs:215`,
`ShowBlueprint`).

*The shape: the pages' actions kept, their drawing deleted, one router.* The scrapbook pages that held presses the
spreads used keep their keys, state and `Activate` as `CareerActionPage`s (the renamed `CareerScrapbookPage`, now
keys, state and presses only): `CareerRosterPage` (the typed name, open, START), `CareerBridgePage` (WAIT A DAY, the
skip, the event sortie, the event box, SCUTTLE's question), `CareerContractsPage` (the pick, the negotiation, ACCEPT,
FLY, ABANDON), `CareerHangarPage` (the queue rows, STRIP ALL, `CanRefit`), `CareerPortPage` (the shelf, the trade with
the prizes, the zeppelin rows, `TurnTo`, `Keeping`) and `CareerCrewPage` (FIRE, raises, HIRE, the Articles). Each lost
its `BuildRows`, `Lists`, `Compose`, `ComposeRow`, 4:3 layout constants and the keys no logbook row carries (the
bridge's door plaques and BACK, `PageBackKey`, the port's and crew's page plaques). `OriginalLogbookScreen` builds
them and hands each to the spreads that show it, so `ScrapbookAction` is gone: a spread presses its page directly
(the bridge's through `Bridge` from the Chart and the Timeline; the port's through `Port` from the Market, Aircraft,
Zeppelin and Crew tabs). The router also took the scrapbook router's doors (`Open`, `OpenBridge`,
`OpenBridgeOrSalvage`, `AskEvent`, `ShowDebrief`, `IsAid`), the roster's typing (`TypeText`, `CapturingText`,
`TypedName`) and the sortie's state, `CareerSortieHost`, which keeps the draft, the ammo content, the debrief, LAUNCH
and the debrief's way on and lost the 4:3 boards' rows, drawing, presses and Back. This is smaller than moving the
logic into the spreads: the bridge's and the port's rules are shared by two and four spreads, the keys stay where the
tests and the pose aids find them, and no rule moved twice.

*Deleted* (20 files: seven source files with their `.uid`s, two test files and four map sheets; two files
renamed; 6,257 lines out against 1,459 in across the change, this text included):
`OriginalCareerScreen`, `CareerChrome`, `CareerLedgerPage`, `CareerReputationPage` (its standing and rival list keys
moved to `CareerStandingSpread`), `CareerSalvagePage` (its keys moved to `CareerSortieDebrief`), `CareerPlanePickPage`,
`OriginalTooltip` (the scrapbook pages' tag, with no other caller), the 4:3 map page (`CareerMapPage`; `MapWindow`
and `MapSheets` stay as `MapSheets.cs`, and the chart's window, sheet, art, pin and TRAVEL keys moved to
`CareerChartPage`: `Sheets`, `Chart`, `ChartArt`, `ChartMargin`, `PortRowPrefix`, `TravelKey`; `MapSheets` lost the
voyage run and the 4:3 tag), the mainland and Hawaii sheets with their masks (`career_map_ground.json` and
`CropCareerMapGround.ps1` now cut the chart alone), and the career's 4:3 board pages `CareerBriefingPage` and
`CareerFlightCheckPage` (`UI/Campaign/CareerSortiePages.cs`; their one shared line, `LoadLine`, is now
`CareerSortieDraft.LoadLine`). The original hangar loses only the career's door: the shell hands no REFIT callback,
and `OriginalHangarScreen`'s career mode stays in place, now with no caller. `CareerLogbookChrome` took the
`ListKey` and `ListRow` the spreads used from `CareerChrome`.

*The poses.* `OriginalLogbookScreen.Pose` stands every `--menu=career[:page]` aid, falling back to `CareerPoseAid`'s
state for an aid it adds nothing to, and every former scrapbook aid renders on the new screens: `map` is `chart`,
`voyage` the chart after TRAVEL, `prizes` the Aircraft tab's sale (as `aircraft-sell`), `brig` the brig's ace (as
`crew-brig`), `planepick` the captain's plane sheet and `ammo` the captain's chit; `port`, `market`, `zeppelin`,
`reputation`, `crew`, `crew-scrolled` and `articles` open their tabs. The pose aid's `refit` and `refit-paint`
(the original hangar's) are gone; the logbook's own `refit` aids stand. The prize texts that named PORT, SELL now
name the tab that settles them ("sell or keep it on the AIRCRAFT tab", "sell or ransom it on the ZEPPELIN tab",
ACCEPT's "settle it on the AIRCRAFT or ZEPPELIN tab").

*Tests.* The `logbook:` switch is gone from every helper. `OriginalCareerTests` (52 facts on the scrapbook),
`OriginalCareerPrizesTests` (5) and `OriginalCareerSidesTests` (6) became one `OriginalCareerTests` of 17 facts on
the logbook for the rules no logbook test held: the door over a career feature, a hurt captain greying FLY and the
skip's days, ACCEPT refused while a prize waits, a pool waiting on reopening, a finished career, the chart's travel
refusals, the chart window against `career_map_ground.json` and `Clip`, the empty hold, the broker's line, the
board's sides and tiers, the briefing's sides, and the debrief's words (injuries, standing, heat and fame, the aces'
fates, a traitor, the collectors' win, a capture) read from `CareerSortieDebrief.Report`, which `OriginalLogbookTests`
proves holds every line of the debrief. The rest were dropped with a logbook test holding their rule: the roster's
typed start, the bridge's doors and Back (the tabs and Back tests), the board's take and fly, negotiation, reveals
and tags (the Contracts spread tests), the sortie walk and the flight check's seats and pilots (the briefing, roster
clipboard, pick list, chit and launch tests), the debrief's lines, QUEUE ALL and salvage (the debrief and salvage
sheet tests), the hangar's queue rows (the Hangar spread tests), the refit (the work order, refusal, paint, name box
tests), the port's shelf, market, sale, zeppelin page and brig (the Market, Aircraft, Zeppelin and Crew tests), the
crew page (the Crew spread tests), the reputation page (the Standing tests), the map (the hub tests), the events and
the event sortie (the hub test), scuttling and reopening (the roster tests), and the cash tag (the rail). Dropped
with no replacement because they test only the 4:3 drawing: the flight check's and the debrief's 4:3 layouts, the
4:3 map's sheets, insets and zeppelin run, the scrapbook tags' threads, the sale table's 4:3 cells and window, the
crew page's 4:3 window, and the original hangar's career mode reached through REFIT (`Refit_OpensTheOriginalHangar...`,
`Refit_ChargesArmour...`, `Refit_APaintPick...`, `Refit_TheNameBox...`, `Refit_ShowsASalvagedPlanesShippedSkins...`),
whose door is gone; the refit's rules are the C37 tests'. `OriginalLogbookTests` lost `WithoutTheFlag_...`. The
coverage journeys are the logbook's alone (the roster, a start, the Chart, each tab, negotiation, the refit, the
briefing, the flight check, the chit, LAUNCH, the debrief and the salvage). No engine suite drove the scrapbook, so
no suite, weight or headless limit changed.

*Docs.* `docs/cli.md` drops the flag and lists the career poses under `--menu=career[:<pose>]`; the menu inventory's
`career` row lists every pose on the new screens. `docs/career-mode.md`'s Screens section describes the logbook,
and its map, refit, skip and salvage lines name the new screens. The UI architecture entries and index bullets are
rewritten for the action pages, the router, `MapSheets`, the sortie host and the deleted modules.

*Left for later.* Content members whose last caller was the scrapbook drawing stay (for example
`CareerBridgeContent.Lines`, `CareerReputationContent.HeatLines`, `CareerPrizesContent.Counts`,
`CareerMapContent.StatusLines`' under-way argument), as do `CareerSortieDraft.CanSeat` and `SeatPilot` and
`CampaignBoards`' career flight-check slots, and `OriginalHangarScreen`'s career mode.

Captures at 1920x1080 with no flag: `.scratch/logbook/captures/D41/` (`chart`, `roster-shelf`, `crew`,
`briefing`, `debrief`, `refit`).

**Verified.** The complete battery on the career branch at b5601c082, which holds D41 with genworld's wave B (69631c4e6), passed in 293.1 s: units 9729 passed (6 skipped), engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

Dead code removed after the changeover: the content members only the scrapbook drawing called (`CareerBridgeContent.Lines`,
`CareerPrizesContent.Counts`, `CareerReputationContent.HeatLines` and `RivalRows`, `CareerLedgerContent.Recent`,
`CareerHangarContent.MechanicLine` and `QueueLive`, `CareerCrewContent.RaiseLabel`, `CareerWords.Status`, and
`CareerMapContent.StatusLines`' under-way and prompt arguments), `CareerSortieDraft.CanSeat`, `SeatPilot` and `Rack`,
`OriginalLogbookScreen.TypedName`, the 4:3 board drawing of `CareerAmmoPage` and `CareerDebriefPage` (both now plain
classes; their `CareerPage` and `CareerSortiePage` bases are gone, and `CareerBonusTests` reads `ObjectiveLines`),
`CampaignBoards`' career slots (the third and fourth crews' flight-check plaques with `FlightCheckSeatPitch`, the debrief's
CONTINUE and QUEUE ALL slots with `CareerCornerInset` and `CareerCornerY`), and `OriginalHangarScreen`'s career mode
(`OpenCareer`, `CareerMode`, `CareerShipped`, `PaintGangKey`, the career fields, fits, refusal line and list mapping) with
`HangarPreviewPose.Shipped`, which only that mode set.

**Verified.** The complete battery on the career branch at 77d7401b4, which holds the dead-code cleanup, genworld's C13 and the island chart crop, passed in 456.9 s: units 9733 passed (6 skipped), engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** The CAREER door opens the new screens with no flag, and the scrapbook drawing of the
career pages no longer exists.

**Evidence (confidence: lead-only).** Decision 9.

**Approach.** One commit: the door switches, the flag goes, the scrapbook pages, `CareerChrome`,
the 4:3 map placement and their poses are deleted, and `docs/career-mode.md`'s Screens section and
the UI architecture entries describe the new screens.

**Model recommendation.** <TODO: not settled in the session.>

**Verify.** The complete battery on the career branch. Every `--menu=career:<page>` pose renders on
the new screens.

**⚠ Traps.** The campaign and Instant Action keep the original sortie boards and the original
hangar; delete only what the career's own screens own, and of the hangar only the career's door to
it. Check C23's prize flow, C30's salvage, C34's plane sheet and C37's refit have landed before
deleting their old homes.

## D42 ☑ File the follow-up issue

**Landed.** Issue #445, "Career: aircraft on offer with a rolled fit and worn condition", filed with the labels backlog, theme:missions, type:feature, size:M, next:decide, impact:low and evidence:trace. It cites decision 8, says how C24's pricing and C25's sheet would carry a worn offer, and names the traps (the airframe's slot and turret rules, a buy-side floor where the quote exceeds the value).

**Verified.** `gh issue view 445` reads open with the body citing decision 8.

**Original approach (kept for reference).**

**Goal.** The deferred decision exists as an issue.

**Evidence (confidence: traced).** Decision 8 of this plan.

**Approach.** File one issue for rolled aircraft fits with worn condition, per
`docs/agents/issue-tracker.md`.

**Model recommendation.** <TODO: not settled in the session.>

**Verify.** The issue is open and cites its decision.

**⚠ Traps.** None known.

# Wave E, final art and motion

## E51 ☑ The Blender scene and the final stills

**Goal.** Every placeholder of B11 is replaced by a rendered picture of the same slot and size, in
the pre-rendered look of the original game's boards.

**Evidence (confidence: lead-only).** Decision 5. The slot list is B11's.

**Approach.** One Blender scene holds the table, the log open and closed, the stopwatch and the
rail; a script renders each slot. The scene file and the script are committed with the stills.
The art direction is the original boards' mood: warm lamp light, worn leather and brass, 1930s pulp
props. The user judges it from side-by-side captures, before and after on the same screens and one
beside an original board. No original image is a texture, nor a base layer.

*Pilot.* `CSVM/data/logbook/blender/logbook_scene.py` builds the scene from primitives and
procedural materials (no image is read) in the 1067x600 authored space, one Blender unit per 100
authored pixels, each slot's objects at the screen place the board draws them, so one lamp lights
the open log's four pieces as one spread. A warm low sun from the upper left casts every slot's
shadow the same way; a shadowless warm area lamp over the table adds the pool, and the table's wood
darkens toward its edges. Each slot renders alone in Cycles under an orthographic camera fitted to
its `slots.json` frame at the file's scale, on a transparent ground with a shadow catcher whose
faint ambient haze (alpha 6 of 255 or less) is cleared, so a frame's corner stays clear. The script
saves the built scene as `logbook_scene.blend` beside it (about 0.25 MB), every object and material
named by its slot, for a re-render or for reuse as 3D assets; the folder's `.gdignore` keeps Godot
from importing or exporting the `.blend`. `scripts/RenderLogbookArt.ps1` runs it headless in Blender 5.3 (the vegetation script pins
5.2, which is not installed here) and writes the stills over the placeholders. The pilot renders
the table, the open log's boards and blank pages, the closed cover, the tab plate (off and on), the
plaque, the paper note and the stopwatch's case, face and hand; every other slot keeps B11's
placeholder, byte for byte. The page rectangles do not move: the pages fill their frames and the
boards keep `body` and `page` from `slots.json`, and no code changed.

*Round 2.* The user on the pilot: "Right direction, two things: the book is a straight in the middle
looks more like a board." On table props: "A few props". And: "The post-it's could need some
structure too". The brass plaques and tab, the brass stopwatches and the cream paper stood.
- *The open log.* Within 22 px of the spine each page curves down 12 px into the gutter, pinched,
  with a painted gutter shadow, and its head and tail edges dip 4 px toward the book's middle line,
  as a lower surface does seen from the lamp. That leaves the page frame clear above and below the
  fold, where the board shows through. The flat page where the text stands (24 px in from every
  side) does not move, and the page still fills its `page` rectangle. The fore-edge rolls down over
  its last 6 px. Under the page the board carries five leaves that step out at the fore-edge, head and
  tail as page edges, pinched into the gutter with the page, a red headband at the spine's head and
  tail, and leather that rolls down over 40 px into a rounded spine. Every bend stays above the
  table, since the shadow catcher hides whatever sinks below it.
- *Props.* The table holds a green pencil with a brass ferrule at the lower left, a brass pocket
  compass at the upper right and a coffee ring at the upper left, in the strips the open log leaves
  bare and on the roster's table.
- *The note.* Stronger fibres, a fold across its middle, a crease across the foot's right corner, a
  slight cockle and edges worn darker. The telegram keeps its placeholder (B11 has no clipping slot).
- Re-rendered: `table`, `log_board_left`, `log_board_right`, `page_left`, `page_right`, `note`.

**Verified.** The user approved round 2 on its captures ("Approve, render the rest"). On the branch `LogbookArtTests` and `OriginalLogbookTests` passed 93, `-Filter menu-original` 36 engine suites with engine errors clean; only the six re-rendered stills, the scene and its script changed. The complete battery on the career branch at b263e0223, which holds the pilot and round 2, passed in 430.2 s: units 9736 passed (6 skipped), engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

*Round 3, the rest.* The user on round 2: "Approve, render the rest"; and of the roster's shelf, "Keep it, move
the props". `logbook_scene.py` now draws every slot in `slots.json`, each in the same lamp light and from
primitives and procedural materials. No frame, `body` or other rectangle in `slots.json` moved, and the faces
the game writes on stay flat and plain.
- *The roster's spines.* The open log's leather rounded over the spine, raised bands at head and tail with gilt
  fillets beside them, and the label: the cover's brass plate in a gilt rim for a gang, bare paper on paler
  leather for the blank log.
- *The rail.* A dark wooden batten with a brass strip along its foot and brass dividers, each with two screws,
  between the gang, the tabs and the cash.
- *The sortie frame.* The chart's paper round a clear map window, its grid letters, neat line, faint grid and
  compass rose in ink; the title card ruled with a heavy and a fine line; the rolled end a paper cylinder; the
  map pins round glass heads, blue and red; the orders slip typing paper folded in three and opened flat.
- *The flight check.* A pressed-board clipboard, a brass clip with a rolled hinge, a rib and two rivets, and its
  sheets flat white paper and a buff chit.
- *The refit.* Cyanotype paper, mottled and faded at its edges, with the grid, neat line, title blocks and
  weight bar's box in white; the slot pins enamel buttons in brass rims, white and yellow while lit.
- *The Zeppelin tab.* The cutaway on a card of the same blueprint paper, each module's compartments washed in its
  colour; each highlight frame that module's compartments in full colour with a heavy white edge.
- *The papers.* The telegram buff paper folded once; the string tag manila card with nothing that changes down
  its stretched middle (frame y 40 to 117).
- *Slots no screen draws yet.* The leaf (the page's paper shaded toward its gutter), the port tacks (red and
  blue enamel, a brass rim when picked), the two rubber stamps (broken ink) and the swatch's gilt frame.
- A slot with several frames (`FRAMED`: the spines, the tacks, the slot pins, the highlights) renders one frame
  at a time at the same place, so every frame takes the same light, and the frames are laid side by side in one
  file.
- *The wall.* The user on the round's captures: "place the gang select screen on a wall instead of the table",
  as "Dark wood panelling". The roster's shelf hangs on the new `wall` slot (1067x600, opaque like the table):
  upright oak boards darker than the shelf, under the same lamp, with a dado rail across the strip below the
  shelf. Of the shelf's back panel against the panelling, the user chose "Drop the shelf's back": the `shelf`
  slot is now its two sides, its top and its shelf board, open at the back, so the wall shows between the sides
  and the frame's shadow falls on it. Its frame and its `body` and `board` rectangles do not move.
- *The props.* The pencil, the compass and the coffee ring lie in the table's lower strip (y 502 to 590). The
  compass stays above y 590, where the Chart's paper ends. The roster no longer draws the table, and on the Chart
  and the spreads the chart's paper covers the table but for a border about 10 px wide, so no prop shows on any
  screen; they stay in the table's art.
- Re-rendered: the 23 slots above, the table, the shelf, and the new `wall`. The pilot's other eleven slots and the
  ribbon keep their files. `OriginalLogbookTests`' shelf test checks that the roster draws the wall and no table.

**Verified.** The user approved round 3 on its captures ("Approve, close E51"), after the wall and the open-backed shelf. On the branch the logbook units passed 98 and `-Filter menu-original` passed (units 9747, 36 engine suites, 14 goldens hash-identical), `-Filter career` 27 engine suites; only the slots named above changed. The complete battery on the career branch at 594aa09a9 passed in 370.3 s: units 9747 passed (6 skipped), engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Model recommendation.** <TODO: not settled in the session.>

**Verify.** Captures of the chart and two spreads before and after, sent to the user for the look
verdict.

**⚠ Traps.** Text sits on the pages at fixed authored positions, so the open log's page rectangles
must not move between the placeholder and the render. No original-game image is a texture source.

## E52 ☐ Flat motion: the log's flight, the notes, the hands, the chart

**Goal.** The log flies from its corner to the centre and back, the veil fades, the hub's notes
drop in, the stopwatch hands tick up, the zeppelin bobs, the route marches and the picked port
pulses. The sortie chart and the refit's blueprint unroll, and on the sortie chart its pins, weights
and document come in, the document changes between steps, and the debrief's stamps land one after
another. The lamp's light does not sway: the user on the filmstrips, "Drop the sway". No slot holds a
lamp light (B11 left it out, and E51 bakes the light into the table).

*Landed.* `UI/Menu/Original/LogbookMotion.cs` is one clock on the router's chrome
(`CareerLogbookChrome.Motion`) that the Original presentation advances each frame through
`OriginalLogbookScreen.Advance`. `Compose` reads the arrival against the screen it last composed
(`ArrivalFor`, the prototype's `arrival()`): `Hub`, `Open`, `Close`, `Turn`, `Unroll` or `Step`.
Each composer draws the pose at the clock's time, so an arrival is composed again every frame until it lands; the loops move on panels of their own.
- *The log's flight.* On `Open` the closed log's cover grows from its corner on the Chart to the
  open log's right half, which the folded log covers, over the veil coming up; the spread shows
  when it lands. On `Close` the cover flies back over the Chart's paper as the veil goes. The cover
  stays opaque both ways, the user's "Opaque"; the prototype's starts home at 0.85 opacity, which
  showed the chart through the leather. E53's opening strip plays where the flight lands
  (`OriginalLogbookScreen.Compose`); a `Turn` plays nothing yet.
- *The drops.* The user on the prototype's fade-in: "The other elements looked like they fade in,
  can we move them in?", and chose "Dropped from above". A dropping element stays solid: it falls
  from above its place and shrinks onto it from a little larger, as paper landing on the table, and
  is not drawn before its turn comes (`LogbookMotion.Drop`).
- *The hub.* On `Hub` (the Chart from the roster or a sortie) the telegram, the two notes, the two
  stopwatches and the moored note drop in turn, and the hands tick up from 0 to their values. The
  zeppelin bobs on every logbook screen. While a port is picked, a dashed pencil route runs from the
  moored zeppelin to it, its dashes marching toward the port (the user's "Add a marching route"),
  and the picked city sends out a red ring that spreads and fades. At rest the route still stands.
- *The sortie chart.* On `Unroll` the sheet's crop widens from its left edge with `sortie_roll`
  riding at it; the map's marks and the title card wait until the paper is out. Then the pins drop
  in turn and the stopwatches after them as weights. The briefing's orders slip drops with its
  plaques; the flight check's and the debrief's clipboards come in solid from the right edge, the
  side they sit on (the user: "Clipboard can come in from the side for sorties"). The document lands
  with the map (the user: "Move Mission Map and clipboard at the same time"): a clipboard comes in
  over the whole unroll on its easing, and the slip drops so that it lands as the paper is out. A
  clipboard follows a curve (the user: "Can we move the clipboard on a curve instead of straight
  in"): it enters low and to the right and rises into place, turned a few degrees that settle to 0
  as it lands, like a hand laying it down. On `Step` the document comes in again. The pencilled
  line from the start to the first pin marches.
- *The debrief.* Its MET and MISSED stamps land one after another, shrinking onto the paper and
  fading in, the prototype's stamp.
- *The refit.* The blueprint unrolls the same way behind the sortie sheet's roll, its drawing,
  marks and pins waiting, and the clipboard drops from above to land as it is out.

Timings, the prototype's (lengths at 1/1.2) unless named, all TUNE:

| Motion | Timing |
|---|---|
| The log's flight | 0.5 s; the veil 0.4 s in, 0.45 s out; the cover opaque |
| A hub note's drop | 0.5 s, 0.07 s apart; falls 60 px from 1.12 times its size (the user's drop, picked to read in a filmstrip) |
| The hands | after 0.6 s, over 1.5 s in 18 ticks |
| The unroll | 0.85 s |
| A pin's drop | 0.35 s from 0.85 s, 0.12 s apart, the stopwatches as the sixth and seventh; the same 60 px and 1.12 |
| The document | With the unroll (the user's "Move Mission Map and clipboard at the same time"): the sortie clipboards come in over the unroll's 0.85 s on its easing, 0.35 s on a step; the slip and the refit's clipboard drop 60 px from 1.12 over 0.45 s from 0.4 s, landing with the unroll |
| The clipboard's curve | The user's "Can we move the clipboard on a curve instead of straight in": from 40 px past the right edge and 90 px low, across in step with the unroll and up by the square of what is left, turned 7 degrees anticlockwise and settling to 0 as it lands; no fade |
| A stamp | 0.25 s from 2.4 times its size, fading in, from 1.4 s (0.35 s on a step), 0.25 s apart |
| The bob | 2 px either way over 5 s |
| The march | 21.7 px a 1.3 s, on the sortie chart's line and the hub's route |
| The pulse | 1.8 s, 4.2 to 20 px, fading from 0.9 |

**Evidence (confidence: traced).** A `BoardPicture` carries position, `Opacity`, `Revs`, `Width`,
`Height`, `Scale` and a `Crop` (`CSVM/src/UI/Boards/ComposedBoard.cs:256-259`), and a board is
composed per frame, so each of these is a value that changes with time. The unroll is the sheet's
crop widening with a roller strip moving at its edge. The map page already turns a zeppelin
icon by `Revs` (`CareerMapPage.cs:196`). No composer read time before this item: the cabin's memento
is a fixed scale and turn, and the scrapbook's swelling scrap (`git log -S HoverGrow`) a focused
state. The time-driven precedent is the view's marquee, whose clock `BoardMarquee.PinnedSeconds`
holds still under `--det` and `--run-tests`. A card's words do not ride a picture's `Scale`, so a
`BoardPanel` gained `Scale`, `Shift` and `Fade`, which `BoardLayers.AddPage` lays and hands on to
the pages laid into it.

**Approach.** A small clock on the router feeds each composer; timings start from the prototype's.
`LogbookMotion.LaunchPin` is what a new clock reads: settled unless the launcher lets it run, so
unit suites, `--run-tests` and `--det` see every motion finished and every loop at rest, and
`--menu-time=<seconds>` pins a time for a capture (`career:chart-close` poses the flight home).

**Model recommendation.** <TODO: not settled in the session.>

**Verify.** The user judges the motion at the controls in E54. Suites run with motion finished, so
a golden never lands mid-flight. `CSVM.Tests/LogbookMotionTests.cs` covers the clock, the easing,
the arrivals and the settled pin; `OriginalLogbookTests.APressWhileTheLogFlies_ActsOnThePageArriving`
the input rule. Filmstrips of each motion at fixed times are in the career worktree's
`.scratch/logbook/captures/E52/`.

**⚠ Traps.** Input during a flight: a press while the log is moving must act on the page that is
arriving. The screen changes at the press and only the drawing moves, so the arriving page's rows
take a press while its spread is still unseen. Timings are TUNE.

**Verified.** The user saw the filmstrips and settled the route, the sway, the cover, the solid drop and the sortie clipboard; the motion itself is judged at the controls in E54. On the branch the logbook, motion and board units passed 161 and the engine suites `-Filter menu-original` 36, `-Filter career` 27 and `-Filter menu` 46; no golden poses a career screen. The complete battery on the career branch at ade568a76 passed in 432.4 s: units 9768 passed (6 skipped), engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

## E53 ☐ The opening and the page turn as frame strips

**Goal.** The log opens on its spine and a leaf turns between tabs, forwards or backwards by tab
order, as rendered frames. The clipboard's top sheet turns up over its clip like a page to show the
sheet under it, and turns back down over it.

*Landed.* Three strips in `slots.json`, rendered by E51's `logbook_scene.py` (`STRIPS`): each one rig
posed for each frame and rendered apart in the same lamp light, its frames laid left to right as a
framed slot's. Frame k of n poses the motion (k + 1) / (n + 1) of the way, so the still art stands
for both ends; `sheet_flip` holds its end (`HOLDS_END`), frame k of n posed (k + 1) / n, its last the
sheet turned up over the clip. `RenderLogbookArt.ps1 -Slots log_open,leaf_turn,sheet_flip` rendered
them; every other slot's file is hash-identical. The `.blend`, saved with no `.blend1`, is 1.38 MB.

| Slot | Frames | Frame (authored px) | File | Bytes |
|---|---|---|---|---|
| `log_open` | 8 | 910x576 at (80, 24) | 7280x576 | 1,942,648 |
| `leaf_turn` | 8 | 812x540 at (128, 56) | 6496x540 | 1,218,455 |
| `sheet_flip` | 8, and the held end | 457x481 at (610, 49) | 4113x481 | 1,044,035 |

- *The budget.* The strips add 4.21 MB to the 14.16 MB of `.png.bin` art (18.37 MB now), and about 39 MB of
  texture memory while all three are loaded. They are rendered at the authored size, a slot's own
  `scale` of 1 over the file's 2 (`LogbookArtTests` reads it): at twice the size they would add
  about four times as much, and `log_open` would be 14,560 px wide, near the 16,384 px limit. The user:
  "Strips stay at screen size". A strip shows only while it moves, for 0.45 to 0.6 s. 8 frames step a
  turning half or leaf 20 degrees apart; at a turn's 0.6 s that is 13 frames a second on average, and
  the easing holds the slow ends longer. 6 frames would step 26 degrees and strobe; 12 would add half
  again for frames a 60 Hz screen shows for 3 refreshes at the fastest. TUNE at the controls in E54.
- *The opening.* `log_open` is the open log's left half (its board, leaves and page) turned on its
  spine from shut over the right half, outside up, to open, under a perspective camera 3000 px over
  the spine: the table's plane matches the still art's orthographic view and the rising half looms.
  Its outside is the `cover` slot's leather, spine band, gilt tooling, plate and corners stretched as
  the flying cover is drawn (its 125x163 body onto the half), so the landed flight hands over to the
  first frame unseen. The user on the plate: "Words on the swinging plate": while the plate faces up
  (its slant's cosine at least 0.4, frames 0 to 2) FLIGHT LOG and the gang's name ride it, moved with
  the plate's middle as the camera sees it, grown with its nearness and narrowed by its slant. The flat
  board cannot tilt them. The right half is still art under it (shadow catchers in the render). After
  the 0.5 s flight the landed cover holds until the first frame, then the half swings over 0.6 s on the
  prototype's easing (0.45, 0, 0.2, 1); flight and opening run 1.1 s against the prototype's 1.13 s.
- *The page turn.* `leaf_turn` is a leaf of the page's paper turning from the right page to the left
  over the spine, its spine end leading by up to 0.42 rad (`LEAF_LAG`) so it bows, under the same
  camera. A turn to a tab right of the last plays it forward over 0.6 s (CSS `ease-in-out`), one to
  the left plays it backward: the forward strip run back in time (`LogbookMotion.Strip` with
  `Backward`). The user: "Reverse is fine".
- *The sheet flip.* The user on the clipboard's sheet change: "it should not be a roll but like a page
  turn, you dont roll up a sheet on a clipboard", and for its end "stays under the clip". `sheet_flip`
  is the top sheet (`sheet_blank`'s paper; every clipboard's top sheet is plain) turning up like a
  page, hinged at the clip's foot (y 88), its hinge end leading by up to 0.35 rad (`FLIP_LAG`), to 176
  degrees, folded back over the clip; past upright the sheet is mostly above the frame, so its frames
  gather where it rises (the turn's share to the power 1.6). It is cut at the rail's foot, under the
  same 3000 px camera over the sheet's middle. A `CareerClipboard.Lift` from the top sheet plays it
  forward over 0.45 s (CSS `ease-in-out`) and a `Drop` backward. While a sheet is lifted the top sheet
  stays turned up, the strip's last frame, under the clip, a strip of its back showing above the next
  sheet's heading. The flight check's pilot, plane and chit sheets and the refit's parts, armour and
  paint sheets flip this way. The debrief's report and salvage are two screens of one page, so a step
  between them arrives as a `Flip` instead of a `Step` (backward to the report), the salvage is the
  clipboard's lifted sheet (`CareerClipboard.Show`), and the clipboard stays where it lies.
- *The text.* The user: "Show text as uncovered". No text rides a rendered frame: a strip is laid over
  the writing. While the log opens the right page's writing shows as the cover swings off it, and the
  left page's once the cover has landed there. While a leaf turns, the page it lands on keeps the last
  spread's writing until the leaf covers it, and the page it uncovers shows the arriving spread's
  (`CareerLogbookChrome.Part` cuts each page from its spread's writing). A sheet turning up uncovers
  the lifted sheet's writing as it goes; one turning down covers the lifted sheet's writing as it goes,
  and its own appears as it lands (`CareerClipboard.Lay`). The user on the flip's first blank tenth of a second:
  "Merge, fix the 0.1 s gap". While the top sheet lies within about 20 degrees of flat (frames 0 and 1, at 5 and 16
  degrees) its own writing rides it: the leaving sheet's as it starts up, the arriving one's as it lands. The plaques
  under the board stay.
- *The contracts terms.* The user on THE JOB's negotiation rows: "the negiotation points panel has text growing out of the
  brass area, keep only the buttons brass". A plaque narrower than its two rounded ends laid its middle at width 0, which
  draws at the art's own size: a brass strip under each term's words. `CareerLogbookChrome.ComposePlaque` lays no middle
  there, so only the minus and plus buttons are brass and the terms stand in ink on the page.
- *The pin.* Under `Settled` no motion plays; a lifted clipboard shows its top sheet turned up.
  `--menu=career:turn` and `turn-back` (Contracts then Crew, or back) and `sheet-flip` and
  `sheet-flip-back` (the flight check's roster lifted to wingman 1's pilots, or laid back) pose a turn
  and a flip for `--menu-time=` captures.

| Motion | Timing |
|---|---|
| The opening | 0.6 s after the 0.5 s flight, easing (0.45, 0, 0.2, 1), 8 frames, the plate's words on frames 0 to 2 |
| The page turn | 0.6 s, `ease-in-out`, 8 frames, backward to a tab left of the last |
| The sheet flip | 0.45 s, `ease-in-out`, 8 frames and the held end, backward laying it back |

**Evidence (confidence: traced).** The board has no perspective: a picture can be scaled, sized and
turned in the plane only (`ComposedBoard.cs:256-259`). A `BoardArt` holds stacked frames
(`ComposedBoard.cs:248`), which a strip of rendered frames fits.

**Approach.** E51's scene renders the cover's swing, the leaf's turn and the sheet's flip as strips;
the router plays them over the spread or the clipboard. Frame count and strip size against the
texture budget are the *budget* bullet above.

**Model recommendation.** <TODO: not settled in the session.>

**Verify.** The user judges it at the controls in E54. `LogbookMotionTests` covers the frame a strip
shows, a backward strip and nothing under the settled pin; `OriginalLogbookTests` the opening and its
plate's words, the turn's direction by tab order, the flip both ways and at rest, and the debrief's
flip, each with each page's text shown as the strip uncovers it. Filmstrips and the raw strips are in
the career worktree's `.scratch/logbook/captures/E53/`.

**⚠ Traps.** The page's text cannot ride a rendered leaf, so the arriving page's text appears as
the leaf uncovers it, as the prototype does it.

**Verified.** The user approved round 2 on its filmstrips ("Merge, fix the 0.1 s gap"); the motion itself is judged at the controls in E54. On the branch the logbook units passed 125, `-Filter menu-original` passed (units 9775, 36 engine suites, 14 goldens hash-identical) and `-Filter career` 27 engine suites; every existing art slot stayed hash-identical. The complete battery on the career branch at e07a53d5e passed in 479.1 s: units 9775 passed (6 skipped), engine 616 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.
## E54 ☐ At-the-controls batch

**Goal.** The user has flown the career on the new screens and given the verdicts: the screens
themselves, and the gameplay of career phases 2 to 5, whose at-the-controls batches are this one.

**Evidence (confidence: lead-only).** The checks owed by decisions 3 and 11 and by E52 and E53, and
the batches of PLAN-career-zeppelin-travel D31, PLAN-career-living-sky D31,
PLAN-career-wingmen-market D32 and PLAN-career-full-board D31, and the sortie features of
PLAN-career-sorties, which had no batch of its own. Those plans are closed; a step cites
their items by short name and item ("zeppelin-travel B13"), and this plan's as "logbook C37".

**Approach.** One career on the career branch's build, started fresh from the CAREER door in a 16:9
window, flown in the order below; the last three steps change the window and the device. Each step
names the items it judges and what to judge. Every number in a step is a provisional call those
plans accepted as a starting value (zeppelin-travel decision 33, full-board decision 16), to
retune after this batch, so "feels wrong" on a number is a tune. Some steps need a state the run
reaches slowly (a traitor, heat 100, a missed instalment); a throwaway career or a seed launch
(`--career-seed=`) stands in where the step says so. Ask each step's look question after the run.

1. **The roster shelf and a new gang** (logbook B12, C31, E52, E53; wingmen-market A1;
   zeppelin-travel A1). The CAREER door opens the roster shelf. Open the blank log, name the gang,
   START: the log flies in, the chart slides in and the book settles in its corner. A gang saved
   by an older build stands on the shelf and opens with its planes, crew and cash. Judge the
   opening and the book's flight.
2. **The Chart and travel** (zeppelin-travel A1, A2, A3, C21; logbook B13, B14). Pick port pins:
   the tag gives days, fuel, threat floor and shipyard, and TRAVEL goes. The moored note tells of
   the trip, the coming events note opens TIMELINE, WAIT A DAY and SKIP TO move the calendar. Each
   port has its own CONTRACTS board, MARKET shelf and CREW recruits. Travel until a trip rolls an
   ambush: the moored note names the raiders and the skip row reads FIGHT THE RAIDERS (flown in
   step 14).
3. **Tabs on a pad, and the motion** (logbook decision 11, A4, E52, E53). On a pad, LB and RB walk
   all ten tabs from the Chart and wrap; on the keyboard, Page Up and Page Down. Judge the leaf
   turn, the hub's notes dropping and the hands ticking, the zeppelin's bob and the marching
   route, and whether a press during a motion is lost.
4. **CONTRACTS** (living-sky A1, A2, A9, C23; full-board A2, A3, C21). Offers read "employer vs
   target" with a tier; THE JOB shows the standing terms and a support flight when there is one.
   The focused offer's tag shows what the radio reveals. Spend negotiation points with each term's
   minus and plus (Fee, Salvage, Expenses, No questions); an offer line carries its weather and
   Night, and the revealed ambush and bonuses move its threat and fee. ACCEPT, FLY, ABANDON.
5. **CREW** (wingmen-market A1, A2, A3, D31; zeppelin-travel A5; full-board A1). The captain, one
   pilot and a mechanic, and the week's four recruits. HIRE a pilot, and a gunner, navigator or
   radio operator when one is offered; FIRE someone from the personnel file (it asks first); the
   wage bill line moves. RAISE a pilot's skill. A full crew quarters refuses HIRE.
6. **MARKET and AIRCRAFT** (wingmen-market C21, A5; logbook C23, C24). On MARKET BUY take rounds,
   rockets, an engine and a gun; on MARKET SELL sell something. On AIRCRAFT BUY take a plane, which
   comes with its stock fit; on AIRCRAFT SELL sell a plane whole. Are the prices sensible against
   the fees?
7. **HANGAR and the refit** (wingmen-market C22, A5, fix F1; logbook C21, C37). REFIT the new
   plane: fit the engine and guns from the hold, armour and hardpoints, paint it and APPLY TO
   GANG, then BOOK THE WORK. Refit again and SCRAP IT: the visit is undone. STRIP ALL a plane into
   the hold. QUEUE a worn plane, try UP, FIRST and QUEUE ALL, and watch the days work the SHOP
   QUEUE off.
8. **ZEPPELIN, and the first payday** (zeppelin-travel A4, C22; full-board A1; loop A2; logbook
   C28, C29). At a shipyard port (Hollywood, Sky Haven, Manhattan) UPGRADE a module: TRAVEL is
   refused while the yard works and TIMELINE shows the day it is done. The lines give the deck and
   quarters caps and the upkeep. At the payday, LEDGER's THIS WEEK holds wages, upkeep and debt,
   and TIMELINE's days matched what came.
9. **A near sortie** (zeppelin-travel B12, B13; wingmen-market B11, B12, B13, B14, fixes F1, F2;
   logbook C32 to C35). Take a contract close to the mooring and FLY. BRIEFING: the orders slip
   and the pins. FLIGHT CHECK clipboard: seat the captain and three wingmen through the pilot and
   plane pick sheets, and once leave a seat empty to see that plane stay home; on the chit change
   a mount's load and try SAME ON EVERY HARDPOINT; LAUNCH. The captain rides the trapeze through
   the hangar and drops; the wingmen drop from the cargo bay. Give each order (hold Y with d-pad
   up, down, right, left; keyboard U, I, O, P): do the HUD lines show, do the wingmen follow after
   a short delay, and does the d-pad keep its own job without Y? Do skilled wingmen fly visibly
   better than poor ones, and do the planes wear the gang's paint? Win, then HOOK UP ON THE
   ZEPPELIN and watch the hookup. On a later near sortie let the window home run out: LEDGER
   charges the ferry fee.
10. **The relaunch** (zeppelin-travel B14). On a near sortie get the captain shot down: the plane
    pick list over the crash camera, the wait, Respawn or Fire Guns launches the pick, and the
    ride and drop replay from the hangar. A second down ends the sortie. Judge the pick list and
    the crash camera.
11. **The debrief and salvage** (wingmen-market A4, C23, fixes F3, F4; living-sky C23; logbook
    C30, C36). Win with kills over land. The debrief clipboard's summary: the stamped pins, a
    cross per enemy down, OBJECTIVES, THE FLIGHT with each plane and any injury, THE BILL, RESULTS
    with the standing, heat and fame moves. CONTINUE to the salvage sheet: TAKE one pick, SELL
    another, DONE. A hurt wingman reads red on CREW and TIMELINE names his day fit to fly; a hurt
    captain's days pass at once, the Chart's calendar jumping with the paydays in between charged.
    If an airframe is offered, TAKE it, fit it at REFIT and fly it: it wears the enemy's skins
    until painted.
12. **A far sortie and the other worlds** (zeppelin-travel B11, B12). Fly a contract far from the
    mooring: it starts at the flight's start, with no hookup and no ferry fee. Moor at La Push
    (C1B), Astoria (C1C) or Catalina (C2B): the board offers no strike or ground defence. Strike a
    target on C1, C2, C4 and C5 and judge our own supply dump (sorties D31): a fenced pen of crate
    stacks and tents, standing on clear ground off rails, roads and water, inside a city block on
    C5, its flak beside it. A strike may name several sites (sorties A1): each one's dump down
    is its own objective, and the briefing pins them all.
13. **Every job type** (full-board A3 to A6, B11 to B19; living-sky A9; loop B12). Enemies fly
    their faction's airframes (Black Hat's Hoplites, Brigands, Warhawks). Over the run fly a patrol, a
    strike, a bounty (the rolled ace; the debrief names his fate), a duel (the captain alone), a
    client defence, an escort, a ground defence, a zeppelin assault (the hull surrenders, then fly
    level into the ladder's cone to board it) and a cargo raid (capture the transport and its
    crates). Along the way: a rolled weather and a night contract; a revealed ambush ("RADIO:
    AMBUSH EXPECTED") and a hidden one ("AMBUSH!" once half the first wave is down); a bonus
    objective met and paid. The prizes: crates in the cargo hold, sold one or ALL on MARKET SELL; a
    found plane's SELL IT and KEEP IT on AIRCRAFT SELL, with a full deck once; a captured
    zeppelin's SELL and RANSOM on ZEPPELIN; captives into the brig (step 19).
    The sortie plan's work, on the same run or a seed launch where the board is slow to offer it:
    - a patrol flown along waypoints (sorties A2, `--career-seed=179`): each waypoint stamped in
      turn, the enemy met in groups along the legs;
    - a recon (sorties B11, `--career-seed=63`): pass each checkpoint under its ceiling, then take
      the whole flight 2 km clear; a pass above the ceiling counts nothing;
    - a smuggling run from a broker (sorties B12, `--career-seed=399`): stay under 120 m through
      every checkpoint against the clock; climb over for 3 s once to raise an alert, see the
      patrol wake and hunt, and the debrief pay 80 %;
    - a nation's contract against a rival nation (sorties F51, `--career-seed=360`): the Kingdom of
      Hawaii against the British, flown by British planes in their livery; STANDING moves both;
    - the crate hook (sorties D31, `--career-seed=2198`): fly level past the loose crate by the
      dump, hook it, carry it home under the plane, and find it in the cargo hold;
    - the glidebomb (sorties E41): buy it on MARKET's rocket shelf, fit it to a pylon at REFIT,
      and drop it from level flight on a dump. Judge the fall, the whistle and the burst.
14. **The base defence, won and lost** (zeppelin-travel B15, A5). FIGHT THE RAIDERS from step 2's
    ambush. Do the torpedo raiders go for the gas bags often enough to threaten the hull, and do
    the broadside's volleys and the gunner's aim read? Win once: salvage, no fee, the cells
    wrecked if a gas bag fell. Lose once: the debrief's plunder and wrecked cells, LEDGER's plunder
    line, ZEPPELIN's REPAIR AT YARD and QUEUE FOR MECHANIC rows, slower trips.
    Travel until an ambush rolls on the way (sorties C21, C22): a trip to or from a Hawaii port is
    fought over open sea, and an ambush elsewhere over the region's generated ground. The briefing
    reads "Ambush", there is no hull, the flight starts in the air, and the captain down loses it.
15. **The broker** (zeppelin-travel A6). In a week a port has a broker, MARKET's right page names
    it, and a salvaged stock sells on MARKET SELL at the broker's rate.
16. **STANDING, heat, fame and No questions** (living-sky A2, A3, C21). Fly for one faction and
    against another: STANDING moves +10, -6 and -2 and the tiers change. Broker work and a cargo
    raid raise the heat stopwatch; at 25 the law's fee comes on a payday moored at a lawful port
    (LEDGER); No questions cuts the heat. Fame lifts some offers' threat and the recruits. A
    faction low enough refuses the mooring on its port's tag.
17. **The Articles and morale** (living-sky A5, C22). On CREW, under THE ARTICLES, CHANGE to SHARES
    (in force from the next payday); LEDGER's shares line after a contract; each member's morale cell,
    and a low-morale wingman.
18. **Events and event sorties** (living-sky A6, B16, C22). WAIT A DAY and travel until events
    fire: the message box on the Chart (ANSWER THE EVENT), its numbered choices. FLY THE EVENT on
    the moored note: the merchant, or the pilots' duel.
19. **The brig** (living-sky A7; full-board A5). With captives taken, CREW's THE BRIG: RECRUIT one,
    RELEASE another, RANSOM a third from the captive's file.
20. **Rivals and their aces** (living-sky A4, B12). STANDING's RIVALS show the four gangs and their
    aces. Take a bounty or duel against a rival's ace; the debrief names the ace's fate, and an
    escaped ace returns later.
21. **Third parties and the double-cross** (living-sky B11, B13). `--career-seed=10` flies none. At
    heat 50 bounty hunters join a sortie; a trusted faction's support flight flies beside the gang.
    A revealed "Double-cross expected" contract turns its employer's planes after the primary
    ("DOUBLE-CROSS!").
22. **A traitor** (living-sky B14). A traitor in the crew is a rare weekly roll; if one turns, the
    radio warning, then the attack, and the debrief keeps the wreck or loses the plane to a rival.
23. **The hunt and Sky Haven** (living-sky A3, B15 and decision 16). At heat 75 every port's tag but
    Sky Haven's refuses the zeppelin. At heat 100 the navy zeppelin and the law ace come to the
    mooring, and the coming events note names the hunted region.
24. **The collectors and a career's end** (living-sky A8, B15). In a throwaway career run the cash
    out until an instalment is missed: the debt warning event, then a second miss sends the
    collectors. Win once; lose once with the hull down: the skip row reads THE CAREER IS OVER,
    every tab refuses its actions, and the gang's spine on the roster shelf reads "(finished)".
25. **An ultrawide or 4:3 window** (logbook decision 3). The same layout, letterboxed; walk the
    tabs and one sortie's screens.
26. **The Steam Deck at 16:10** (logbook decision 3). The roster, the tabs on its pad, a flight
    check and a debrief: the bars, and whether the text reads at the Deck's size.
27. **The VR theater**. The roster, the tabs and a sortie's screens on the theater screen, pointed
    at by hand.

**Model recommendation.** <TODO: not settled in the session.>

**Verify.** Each step's verdict is recorded in this item's Landed text; a failed step becomes a fix
or an issue.

**Verdicts.** Steps 1 to 7 are flown. Wave F holds the fixes and is worked before steps 8 to 27.

1. The new-gang logbook runs at a low frame rate (F61). The rest passes.
2. The Chart: no port can be picked on a pad, and the travel pin does not close on a click off a port
   or on B (F62); ports draw under the state lines (F62); the tag wants skulls for threat and a
   crane for the shipyard on one line, and "day" or "days" (F63); the Region line goes once the
   names are on the map (F64). The moored note wants a FLY button once a contract is accepted,
   standing orders opening CONTRACTS, and an ambush's raid on the right page (F65). An ambush should
   strike during the trip, not on arrival (#501). The rest passes.
3. The motion wants more frames: it does not look smooth at 60 fps (F66). The rest passes.
4. Passes.
5. CREW wants crashes in the pilots' statistics and a tooltip on traits (F67). The rest passes.
6. Planes are cheap against the fees: a trader's markup (#503).
7. The refit wants a dialog on leaving with the fit changed, and a paint page like the original's
   (F68).

Notes beside the steps: a new chart map (#505); B or Esc on the Chart (F69); abandoning a contract
costs standing (#504); the pause menu's sound (#506); ambush rules (#502); the pad rule on list
pages (F70); STANDING's tooltips and LEDGER (F71); rivals beyond the gangs (#507); prose for
ambushes (#508); the briefing lacks its objectives, employer and target (F72).

Steps 8 to 21 are flown but for 12, 14, 15 and 21. Wave G holds the fixes and is worked before E54 continues.

8. Passes.
9. CONTRACTS and the briefing want skulls for threat (G81). Use rockets cannot be turned off in
   flight (G82).
10. The relaunch pick (G83): the countdown should read "select a plane or fail the mission", and the
    fail timer runs while the pick is open instead of after the countdown; up and down on the stick
    or d-pad reached only planes 2 and 3 of 3; A does not confirm (a second Y does); the game stops
    responding while the picked plane loads (the Windows cursor shows); nothing says only one
    relaunch is allowed.
11. Salvage is too generous: an airframe is worth more than four negotiation points of fee, so its
    chance should be low, and the planes burst on the ground; munitions should be the usual salvage
    (G84). A refit in the enemy's paint works. The captain's injury no longer passes days at once:
    the captain is grounded until fit and a sortie is refused meanwhile, so step 11's text is stale.
12. Not flown; owed with steps 22 to 27.
13. Weather and night were not met. A contract's weather is a sky borrowed from one of its
    chapter's missions (`career_weather.json`), and every chapter but C4 offers only clear or bright
    skies; night is fixed per world (C1B and C5), never rolled (#558). The glidebomb works and its sound
    passes; its model and fall are G87.
14. Not flown; owed with steps 22 to 27.
15. Not flown; owed with steps 22 to 27.
16. Works. No questions should not be offered on a job that raises no heat (G85).
17. Morale needs a rework: it is unclear how it falls, and the only low-morale hands seen were
    ransomed captives recruited, the traitors (G86).
18. Passes.
19. Passes.
20. Passes.
21. Not flown; owed with steps 22 to 27.

Notes beside the steps: the glidebomb's model, an animation in its fall and a target marker (G87);
STANDING shows too much (G88); CONTRACTS' focus order (G89); a recon briefing pins only checkpoints
1 and 2 (G90); the loading and pause screens read "free flight" (G91); a recon cannot be flown
unseen (G92); the client escort (G93); THE JOB's lines overlap (G94).

**⚠ Traps.** A symptom seen in the run is evidence about the build that was running; check which
worktree the user launched before filing anything.

# Wave F, the first E54 run's fixes

The user's verdicts on E54 steps 1 to 7. Every item is landed before E54 continues at step 8, and
each item's look is judged at the controls in E54's remaining run. Evidence for every item is the
user's verdict (lead-only); an item's code paths are found when it starts.

## F61 ☑ The new-gang logbook's frame rate

**Landed.** The roster shelf read every save on the disk several times a frame. `CareerFeature.Careers`
listed the gangs through `CareerStore.List`, which deserialises each save to learn its name, and the
shelf asked for it in `BuildRows`, twice in `Compose` and, on the blank log, twice more through
`NameRefusal` (START's enabled state and the refusal line). `Careers` is now read once and dropped on a
save, a delete or a `Close`, as `IsFinished` already was. A player's own saves are larger than the
pose aid's fresh ones, so their shelf ran slower than the table below shows.

Measured through `RunProbe.ps1 -Resolution 1920x1080 --menu=career:<pose> --career-logbook
--presentation=original --no-det --perf --no-vsync --frames=400` (the blank log's before run 600), the
mean of every 60-frame `[perf] window` after the first two, uncapped, on the pose aid's scratch store:

| Screen | Pose | Before: frame / script pass | After: frame / script pass |
|---|---|---|---|
| The roster shelf | `roster-shelf` | 35.5 ms (28 fps) / 32.8 ms | 0.70 ms / 0.28 ms |
| The blank log, naming the gang | `roster-blank` | 86.1 ms (12 fps) / 79.8 ms | 0.82 ms / 0.28 ms |
| An existing gang's Chart (the control) | `chart` | 3.45 ms / 0.58 ms | 4.79 ms / 0.76 ms (unchanged code, load noise) |

The blank log opens on the shelf with no strip, so no strip decode is in it, and START's arrival on
the Chart is the flat hub motion. The other suspects are ruled out by the after column: with the store
reads gone, the board's compose, the caret and the scene behind the book cost under 0.3 ms of script a
frame.

The first spread opened in a session also stalled once, on the frame the `log_open` strip starts: the
board decoded the strip on its first draw (70 to 100 ms; F66 doubled it), with the open log's right
board and page beside it (about 20 ms). The upload after a decode costs 1 to 3 ms, so the whole stall
is the decode. A preload on the main thread would have put that stall on the shelf's first frames, so
the art decodes on a worker instead. `ComposedBoardView.Warm(path)` starts a loose file's decode on a
worker on its first call and uploads it on a later call once the decode is done. `Load` takes a decode
still running and waits for it. A part view now reads its board's file textures, since the strip is
drawn by a part and a part's own cache would have missed the warmed one. `OriginalPresentation` warms
`OriginalLogbookScreen.WarmArt` while a career screen shows, one upload a frame: the three strips, the
open log's two boards and its two pages. The warm-up starts on the roster shelf, and again on the first
career screen after a flight, when the view is new.

Measured per frame on `career:contracts-taken` (the same probe, 600 frames), two runs each on one build
with the warm-up switched off by a temporary switch and on. A pose starts the warm-up and the opening
together, so its uploads land in the log's flight; in play they land on the shelf.

| Frame | Warm-up off | Warm-up on |
|---|---|---|
| The strip's first frame | 138.4 ms and 105.2 ms | 23.0 ms and 15.7 ms at worst near it, its loads 0 |
| The landing (the left board and page) | 83.5 ms and 24.8 ms | under 8 ms, its loads 0 (one earlier warmed run showed a 97 ms frame there with no load, on a machine under other agents' load) |
| The frames the warm-up uploads on | | one file each, 0.2 to 3.5 ms of upload |

On `career:roster-shelf` the seven uploads land on the shelf's frames 1 to 10 at 0.2 to 3.1 ms each.
The shelf's own first frames (its wall and shelf art, 20 to 45 ms) cost the same with the warm-up off.
Both opening runs, warmed or not, also show one frame of about 35 ms about 0.6 s in, which no file
load explains; it is left as found. Files: `CSVM/src/UI/Menu/CareerFeature.cs`,
`CSVM/src/UI/Boards/ComposedBoardView.cs` (`Warm`, `LooseImage`, the parts' shared cache),
`CSVM/src/UI/Menu/Original/OriginalPresentation.cs`, `OriginalLogbookScreen.cs` (`WarmArt`),
`CareerLogbookChrome.cs` (`ArtPath`), `CSVM.Tests/CareerFeatureTests.cs`,
`CSVM.Tests/OriginalLogbookTests.cs`, `docs/architecture/UI.md`.

**Verified.** The complete battery on the plan branch (Verification commit 3d3b72c0c) passed: units 10193/0, engine suites 614/0 with engine errors clean, goldens 14 hash-identical. The look and the feel at the controls are judged in E54 from step 8 on.

**Original approach (kept for reference).**

**Goal.** Opening a blank log and naming a new gang runs at the game's normal frame rate.

**Evidence (confidence: lead-only).** E54 step 1: "New gang logbook is running at low fps".

**Approach.** Measure the frame time on the roster shelf, the blank log's opening and the naming
page (the frame instruments, a `--frames` probe), find what costs it (a strip's texture upload, a
per-frame text layout, the scene behind the book) and fix that.

**Verify.** The measured frame time on those screens before and after, and the user at the controls.

## F62 ☑ The Chart on a pad, and the travel pin

**Landed.** Each port's row names its neighbour each way (`OriginalRow.LeftTo`/`RightTo`, new beside
`UpTo`/`DownTo`, which `OriginalFocus.Step` takes first): `CareerChartPage.Toward` picks the nearest
pin that way, the distance across the press counting double and no pin further across than twice its
distance along. A press toward no port is the spatial walk's, so the cursor leaves the map at its edges
(east of Manhattan, for one). The stick walks the same way, since it sends the same moves. The focused
pin wears a red ring (the focus box's grey is lost on the nations' tints; orchestrator default, open to
the user). A on a pin opens its tag with TRAVEL under the cursor where the trip can go, so A then A
travels. B (Esc on the keyboard), a click on no row, or a press on any other row of the Chart but
TRAVEL closes the tag (`Unpick`, through `CareerLogbookPage.Back`/`ClickOff`); B leaves the cursor on
the port. With no tag open B leaves the career as before (F69 changes that). The cities are now a page
laid over the map in `MapSheets.Compose`, so no nation's outline crosses one; the zeppelin stays in the
map's own layers. `--menu=career:chart-cursor` poses Hollywood's tag closed by B, the cursor on its
pin. Files: `CareerChartPage.cs`, `MapSheets.cs`, `OriginalShell.cs` (`OriginalRow`),
`OriginalFocus.cs`, `OriginalLogbookScreen.cs` (the pose), `OriginalLogbookTests.cs`,
`docs/architecture/UI.md`, `docs/org/menu-inventory.md`.

**Verified.** The complete battery on the plan branch (Verification commit 3d3b72c0c) passed: units 10193/0, engine suites 614/0 with engine errors clean, goldens 14 hash-identical. The look and the feel at the controls are judged in E54 from step 8 on.

**Original approach (kept for reference).**

**Goal.** A pad picks ports on the Chart. The travel pin closes on a click anywhere that is not a
port, and on B. Ports draw above the state lines.

**Evidence (confidence: lead-only).** E54 step 2.

**Approach.** Give the Chart a port cursor the d-pad and stick move between ports (nearest port in
the pressed direction), A opening its pin. Close the pin on a click off every port and on B or Esc.
Draw the port layer after the state lines.

**Verify.** A logbook test walks the ports by direction and closes the pin both ways; the user at the
controls.

## F63 ☑ The port tag: skulls, a crane, day or days

**Landed.** The tag's line under the name is left blank (`CareerMapContent.MarksLine`) and the card
draws its marks on it (`CareerChartPage.ComposeMarks` over `CareerMapContent.Marks`): a skull per
point of the region's threat floor, then a crane at a shipyard port, as vector strokes in the
logbook's ink with the eyes and teeth cut back in the card's paper, so they turn with the card. No art
file (orchestrator default, open to the user). The trip reads "1 day" or "N days"
(`CareerWords.Days`), on the tag and in the moored note's "N days passed on the way". Files:
`CareerMapContent.cs`, `CareerChartPage.cs`, `CareerWords.cs`, `CareerLogbookChrome.cs`
(`TagLine`), `OriginalLogbookTests.cs`.

**Verified.** The complete battery on the plan branch (Verification commit 3d3b72c0c) passed: units 10193/0, engine suites 614/0 with engine errors clean, goldens 14 hash-identical. The look and the feel at the controls are judged in E54 from step 8 on.

**Original approach (kept for reference).**

**Goal.** The tag shows threat as skull icons and the shipyard as a crane icon, on one line, and the
trip's length reads "1 day" or "N days".

**Evidence (confidence: lead-only).** E54 step 2.

**Approach.** Skull and crane glyphs in the logbook's ink, one skull per threat point, the crane
only at a shipyard port; the day count's word follows the number.

**Verify.** A test of the tag's line for threat 1 and 5, a shipyard and not, 1 day and 3 days; the
user judges the icons.

## F64 ☑ Region and nation names on the chart

**Landed.** `MapSheets` writes every nation's name at the middle of its fill (the widest run on the
row through its centre of area, sized to that run between 8 and 12 and kept inside the window) and
each region's name in bold capitals under its ports' lowest city. The regions' names are placed
first, then the nations' from the largest, each moved a line down or up off the names already placed.
They are in the map's own layers, over the borders and under the cities, so the sortie sheet and the
refit's table carry them too. The tag's Region line is gone. The current chart had no nation tooltip
on a port to remove. Sizes, the region's place under its cities and the nudge are orchestrator
defaults, open to the user; #505 redraws the map. Files: `MapSheets.cs`, `CareerMapContent.cs`,
`OriginalLogbookTests.cs`, `docs/architecture/UI.md`, `docs/architecture.md`.

**Verified.** The complete battery on the plan branch (Verification commit 3d3b72c0c) passed: units 10193/0, engine suites 614/0 with engine errors clean, goldens 14 hash-identical. The look and the feel at the controls are judged in E54 from step 8 on.

**Original approach (kept for reference).**

**Goal.** Each region's and nation's name is written on the Chart, and the tag's Region line and the
ports' nation tooltips go.

**Evidence (confidence: lead-only).** E54 step 2 and its note 1. The new chart map itself is #505;
this item writes the names on the current chart.

**Approach.** Place each name at its region's or nation's middle in the chart's lettering, sized to
read at the Chart's zoom.

**Verify.** A capture of the Chart for the user; a test that the tag no longer carries the Region
line.

## F65 ☑ The moored note: FLY, standing orders, an ambush's raid

**Landed.** While a board contract is taken, FLY stands under the skip row on the Chart (`CareerBridgePage.FlyKey`),
greyed while `Jobs.CanFlyContract` is false, and opens the contract's briefing through the same call as CONTRACTS' FLY.
A taken base defence or event sortie shows no FLY: FIGHT THE RAIDERS and FLY THE EVENT fly those. The standing-orders telegram is a row
(`CareerChartPage.OrdersKey`) drawn only as its focus mark, as the coming events' note is; a click or A on it opens
CONTRACTS. A raid closing in (`Jobs.PendingDefence`, not yet taken) stands on CONTRACTS' right page as THE JOB
(`CareerContractsContent.Job`): its head reads AMBUSH for one met on the way (a crossing or overland ambush) or BASE
DEFENCE at the mooring, with the threat in stars and no fee, and its lines (`RaidLines`) name who raids ("Raiders of"
the collectors' firm or the law's nation, else "Raiders under no flag"), the ground ("Over the open sea", "Over" the
generated place, or "Round the zeppelin at" the port) with the weather and night, and "No fee". A taken defence keeps
those lines. While the raid stands the offers grey and none picks, as under a taken contract, ACCEPT and ABANDON stay
grey, and CONTRACTS' FLY flies the raid through FIGHT THE RAIDERS' own call (`CareerBridgePage.FightRaiders`): it takes
the defence and opens its briefing, a hurt captain included, or stays on CONTRACTS when no plane can fly. The raid's lines are
the career's own state; the first wave's size would need the mission generator and stays on the briefing. Two pose aids:
`--menu=career:contracts-raid` (raiders met on the crossing, on CONTRACTS) and `career:chart-leave` (F69's box); the
`bridge` aid shows FLY. Files: `CareerBridgePage.cs`, `CareerChartPage.cs`, `CareerContractsContent.cs`,
`CareerContractsSpread.cs`, `OriginalLogbookScreen.cs` (the aids), `OriginalLogbookTests.cs`,
`CareerContractsPage.cs`, `docs/architecture/UI.md`, `docs/org/menu-inventory.md`.

**Verified.** The complete battery on the plan branch (Verification commit 3d3b72c0c) passed: units 10193/0, engine suites 614/0 with engine errors clean, goldens 14 hash-identical. The look and the feel at the controls are judged in E54 from step 8 on.

**Original approach (kept for reference).**

**Goal.** With a contract accepted, a FLY button stands under "skip to <event>". A click on the
standing orders opens CONTRACTS. A pending ambush shows its raid on the right page.

**Evidence (confidence: lead-only).** E54 step 2.

**Approach.** The FLY button launches the accepted contract as CONTRACTS' FLY does. The standing
orders line is a link to the CONTRACTS tab. The pending defence's raid (raiders, threat, the world
it is fought over) fills the right page as an offer's terms do.

**Verify.** Logbook tests for the button, the link and the raid page; the user at the controls.

## F66 ☑ Smoother strips: more frames

**Goal.** The log's opening, the page turn and the clipboard's sheet turn look smooth at 60 fps.

**Landed.** The strips' frames are evenly spaced in time, with each motion's easing rendered into
them, and there are more of them. E53's frames were evenly spaced in pose and picked through the
easing, so the slow ends of a motion held one frame for up to 10 refreshes at 60 Hz (the opening's
landed pose from 0.43 s on, its start for 0.1 s) and the fast middle stepped 20 to 30 degrees at an
uneven beat. `logbook_scene.py` now poses frame k of n at the strip's CSS cubic-bezier of
(k + 1) / (n + 1) (`EASE`, `eased`, the same halving `LogbookMotion.Ease` solves it by), and
`LogbookMotion.Strip` picks the frame by the share of the time alone. `LogbookMotion.Posed` gives
the share of the motion a frame poses, which the leaf's writing (`ComposeLeafWriting`) and the
plate's words (`ComposePlateWords`) read; the sheet's writing rides its first nine frames, those
within about 20 degrees of flat (`CareerClipboard.FlatFrames`). Each motion keeps its length and
easing, and the flip keeps its slow rise (the turn's share to the power 1.6).

| Slot | Frames | At 60 Hz | File | Bytes | Texture (RGBA8) |
|---|---|---|---|---|---|
| `log_open` | 17 (was 8) | a new frame every other refresh | 15470x576 | 4,733,740 | 35.6 MB (was 16.8) |
| `leaf_turn` | 17 (was 8) | a new frame every other refresh | 13804x540 | 3,018,202 | 29.8 MB (was 14.0) |
| `sheet_flip` | 26 and the held end (was 8) | a new frame every refresh | 12339x481 | 3,097,061 | 23.7 MB (was 7.9) |

- *The budget.* One frame every 60 Hz refresh is 35 frames for the opening and the turn. That row
  would be 31,850 px and 28,420 px wide, past the 16,384 px a GPU texture takes, so the strips would
  need a grid layout, and the three would hold about 158 MB of texture memory against E53's 39 MB.
  The texture loads on the strip's first frame: the opening's PNG alone would take about 0.19 s to
  decode (PIL on this machine, a stand-in for Godot's libpng), a hitch at the motion's start. The
  orchestrator default, open to the user: the opening and the turn at the fewest frames that change
  every other refresh (0.6 s over 18 steps), which fit one row; the flip at one frame a refresh,
  which fits one row at 23.7 MB. The three take about 89 MB of texture memory while loaded and
  10.85 MB of files (E53's 4.21 MB), so the logbook's `.png.bin` art is 25.01 MB. Decoding them on first use takes 81, 28 and 48 ms (E53's 43, 13 and 19 ms, PIL as above). The scene rendered the 61 frames in 26 minutes at 96 samples.
- *What the player sees.* `.scratchKeep/f66/` holds, for each strip, a contact sheet of its frames
  before and after (`<slot>-frames.png`) and what each 60 Hz refresh shows over the motion before
  and after (`<slot>-per-refresh.png`).
- *E52's flat motions.* The flight, the drops, the unroll, the document, the stamps, the bob, the march and
  the pulse are computed every frame from the clock and interpolate. The stopwatch hands step in 18
  ticks over 1.5 s by design, a stopwatch's tick, and stay.
- Files: `CSVM/data/logbook/blender/logbook_scene.py`, `CSVM/data/logbook/slots.json`, the three
  strips' `.png.bin`, `LogbookMotion.cs`, `OriginalLogbookScreen.cs`, `CareerClipboard.cs`,
  `LogbookMotionTests`, `LogbookArtTests`, `OriginalLogbookTests`. The `.blend` does not change.

**Verified.** The complete battery on the plan branch (Verification commit 3d3b72c0c) passed: units 10193/0, engine suites 614/0 with engine errors clean, goldens 14 hash-identical. The look and the feel at the controls are judged in E54 from step 8 on.

**Original approach (kept for reference).**

**Evidence (confidence: lead-only).** E54 step 3: "animation could use more frames, does not look
smooth even when running at 60fps". E53 rendered the strips at the frame counts it settled.

**Approach.** Re-render E53's strips with more frames (E51's `logbook_scene.py` `STRIPS`), keeping
each motion's length, and check the atlas sizes stay within their budget.

**Verify.** The strips' filmstrips for the user, then the user at the controls.

## F67 ☑ CREW: crashes in the statistics, a tooltip on traits

**Landed.** `CrewMember.Crashes` counts the planes lost under a flier: `Hands.AwardExperience`, which
credits the sorties and kills, adds one for each report of theirs that went down (`PlaneReport.Crashed`,
set by the aircraft's `Downed`: shot down, flown into the ground or water, or bailed out of; the game has
no separate ditching). A relaunched captain who loses both planes counts two; a plane that withdrew or
came home damaged counts none. A co-op guest's crash is credited to the pilot whose seat it took, as
its kills are. The save writes `crashes` with the member when above 0, and an older save reads 0. On
CREW the record reads "sorties N, kills N, crashes N": on the captain's line, and on a pilot's own
"Record:" line under "Pilot, $N a week". A pilot's list line on the left page is now the role and wage
alone, as a ground hand's is (orchestrator default, open to the user). Each trait is a cell of its own at
the end of the role-and-wage line, on the personnel file, a captive's file and a recruit's block, and the
focused or hovered cell wears a tag on the left page saying what the trait does (`CareerCrewContent.TraitTip`,
its figures read from `CareerTunes`): Gunslinger's aim and firing-cone points, Careful's repair saving,
Hothead's orders, Greedy's wage and share factors, Loyal's mutiny, traitor and code-breaking morale,
and the gang a Rival ace flew for. Rival ace has no effect in flight or aboard beyond naming that gang.
A trait cell does nothing pressed. Three traits on one line narrow the cells, so a long word may
scroll. `--menu=career:crew-trait` poses the starting pilot's file with its Gunslinger's tag; the `:crew`
aid gives the pilots crashes. Files: `CrewMember.cs`, `Hands.cs`, `CareerStore.cs`,
`CareerCrewContent.cs`, `CareerCrewSpread.cs`, `CareerPoseAid.cs`, `OriginalLogbookScreen.cs` (the
pose), `CareerCrewTests.cs`, `CareerBrigTests.cs`, `OriginalLogbookTests.cs`,
`docs/architecture/UI.md`, `docs/architecture/Session.md`, `docs/career-mode.md`,
`docs/org/menu-inventory.md`.

**Verified.** The complete battery on the plan branch (Verification commit 3d3b72c0c) passed: units 10193/0, engine suites 614/0 with engine errors clean, goldens 14 hash-identical. The look and the feel at the controls are judged in E54 from step 8 on.

**Original approach (kept for reference).**

**Goal.** A pilot's statistics count their crashes, and each trait explains itself in a tooltip.

**Evidence (confidence: lead-only).** E54 step 5.

**Approach.** Count a pilot's crashes where the career counts their sorties and kills, saved with the
pilot (an older save reads 0). A tooltip on each trait gives what it does.

**Verify.** A test that a crash counts and an old save reads 0; the user judges the tooltips.

## F68 ☑ Refit: the leave dialog and the paint page

**Landed.** A refit visit is "changed" when the career's snapshot differs from the one it took on
opening (`CareerRefitPage.Changed`), so every pick that saved counts, and a pick put back exactly does
not. Every way out of a changed visit but BOOK THE WORK asks first: SCRAP IT, Back (B or Esc) on the
work order, another tab's plate, LB and RB. A click off the log does not leave a refit. The box
(`CareerHangarSpread.AskLeave`, the shell's `RaiseDialog` with the query icon, the logbook's FIRE and
SCUTTLE style) reads "The work order on <plane> is not booked." with Book it (books the work as BOOK
THE WORK does, then leaves), Scrap it (puts the career back, then leaves) and Stay (also Back's answer);
an unchanged visit leaves at once (orchestrator default, open to the user). A tab change goes on to the
tab named after Book it or Scrap it. The paint sheet now follows the Instant Action paint tab's
arrangement in the clipboard's ink: Pattern over its box, a rule, Colour and Shade over three rows of
swatch boxes, a rule, Decal with Nose, Tail and Wing tiles, a rule, and the paint's description where
the original's ABOUT box stands, then BACK TO THE WORK ORDER and APPLY TO GANG. Each box carries its
drop arrow; a press opens its list over the sheet, and a pick or Back closes it. The picks go through
`HangarFeature`'s paint rules, now statics over any plane that the Instant Action tab's members call,
so the two painters share one rule set. Orchestrator defaults, open to the user: the lists show every
item without a scroll (27 swatches, the colour's shades, the airframe's patterns), and the decals open
as a 10 by 5 grid across the sheet's writing rather than the original's scrolling five by two; left and
right step a box's pick and wrap; up and down walk the boxes in reading order (pattern, each colour
then its shade, nose, tail, wing). The refit still saves each pick at once, so quitting the game mid
visit keeps the unbooked picks, as before. Poses: `career:refit-paint-colour`, `refit-paint-decal` and
`refit-leave`. Files: `HangarFeature.cs`, `CareerRefitPage.cs`, `CareerHangarSpread.cs`,
`OriginalLogbookScreen.cs`, `OriginalLogbookTests.cs`, `OriginalCoverageTests.cs`,
`docs/architecture/UI.md`, `docs/org/menu-inventory.md`.

**Verified.** The complete battery on the plan branch (Verification commit 3d3b72c0c) passed: units 10193/0, engine suites 614/0 with engine errors clean, goldens 14 hash-identical. The look and the feel at the controls are judged in E54 from step 8 on.

**Original approach (kept for reference).**

**Goal.** Leaving the refit with the fit changed asks first: SCRAP IT, another page, LB or RB. The
paint page is laid out like the Instant Action paint tab (pattern, three colour rows with their
shades, decals), drawn in the logbook's blueprint style, APPLY TO GANG kept.

**Evidence (confidence: lead-only).** E54 step 7. The Instant Action paint tab already matches the
original's `CustomPlane Paint*.png` stills (docs/org/menu-inventory.md, Paint).

**Approach.** A dirty flag on the refit's work order; each way out checks it and offers keep or
discard. Reuse the paint tab's controls and arrangement on the refit's page.

**Verify.** Tests for each way out with and without a change; a capture of the paint page for the
user.

## F69 ☑ B or Esc on the Chart asks, then returns to the roster shelf

**Landed.** B or Esc on the Chart with no tag open raises "Close the log of <gang>?" with OK and Cancel. OK closes the
career onto the roster's shelf, as the CAREER door opens it, with the cursor on the gang's spine; Cancel, or B again,
stays on the Chart. B on the shelf with no log open still leaves for the main menu, and a co-op guest's Chart still
closes onto its CO-OP page. The box is the shell's message box, the one SCUTTLE, FIRE and GIVE UP THE ACT raise; the
logbook draws no dialog of its own (orchestrator default, open to the user). B on any other tab closes the spread onto
the Chart, as it did, so the box is always one press away (orchestrator default, open to the user). The coverage test's
Back chain answers OK on the Chart's box, since B there cancels. Files: `OriginalLogbookScreen.cs` (`Back`, `Leave`),
`OriginalLogbookTests.cs`, `OriginalCareerTests.cs`, `OriginalCoverageTests.cs`, `docs/architecture/UI.md`,
`docs/org/menu-inventory.md`.

**Verified.** The complete battery on the plan branch (Verification commit 3d3b72c0c) passed: units 10193/0, engine suites 614/0 with engine errors clean, goldens 14 hash-identical. The look and the feel at the controls are judged in E54 from step 8 on.

**Original approach (kept for reference).**

**Goal.** B or Esc on the Chart shows a dialog; OK returns to the roster shelf, not the main menu.

**Evidence (confidence: lead-only).** E54 note 2.

**Approach.** The Chart's back action opens a confirm dialog in the logbook's style; OK closes the
log onto the roster shelf.

**Verify.** A logbook test of both answers.

## F70 ☑ The pad rule: A on a list focuses the page's action, B returns

**Landed.** One rule in `CareerLogbookPage`, which the router applies to every spread. A page with a list on the left and
the pick's actions on the right names its picked row (`PickKey`, scrolled into view) and those actions best first
(`PickActions`). A key's or a pad's press on the picked row moves the focus to the first live action (`ActionAfter`), and
stays on the row when none is live; a click only picks, as before (`IOriginalScreenHost.Press`). Back with the focus on a
row of the right page returns it to the picked row while that row is live (`BackTo`), ahead of the page's own Back, so it
is not the tab and not the Chart; Back on the list is as it was (the Chart, which asks per F69). The pages and their
actions (orchestrator defaults, open to the user):

- ZEPPELIN: UPGRADE, then the wrecked cells' REPAIR AT YARD and REPAIR IN SHOP. The row Back returns to is the one
  pressed, a repair row included, so a greyed UPGRADE on the cells goes on to the live repair.
- AIRCRAFT, both sub-pages: the line's BUY or SELL, then a prize's KEEP. None while the full deck's question asks, whose
  Back still puts it away.
- CONTRACTS: ACCEPT, then FLY. ABANDON is never reached for. A taken contract greys the offers, so Back from FLY then
  closes onto the Chart as before.
- HANGAR: QUEUE REPAIR, then REFIT (QUEUE ALL and STRIP ALL are not reached for). The hold and a refit have no pick, so
  F68's refit keeps its own Back chain and leave dialog untouched; after BOOK THE WORK the cursor stands on REFIT, and Back
  from there returns to the plane.
- CREW, included: the member list is the left page and the file's buttons the right. A pilot's first live RAISE, then FIRE
  (which asks first); a captive's RANSOM, RECRUIT, RELEASE. Back from the file returns to the member's row; Back there
  closes the file as before, then the Chart. The recruits' HIRE has no pick, so Back on it is as before.
- MARKET, included: it already went on to BUY and back on its own (C39), and now does so through the rule: BUY, then SELL.
  One change: where neither moves one, A stays on the line instead of landing on a greyed BUY.
- STANDING, LEDGER and TIMELINE have no list of this shape and are left out.

`OriginalCoverageTests`' `career-refit` journey ends on REFIT after BOOK THE WORK, so its Back chain takes one more Back
(`LeavePick`). The others keep `LeaveSpread`: `career-hangar`'s QUEUE ALL and `career-zeppelin`'s UPGRADE grey once
pressed, which moves the shell's cursor to the first live row, the CHART tab, as before.
`--menu=career:aircraft-pad` poses AIRCRAFT after a pad's A on the first line, the cursor on BUY. Capture:
`.scratchKeep/f70/aircraft-pad-buy.png`. Files: `CareerLogbookPage.cs`, `OriginalLogbookScreen.cs` (`Activate`, `Back`,
`BackToPick`, the pose), `CareerZeppelinSpread.cs`, `CareerAircraftSpread.cs`, `CareerContractsSpread.cs`,
`CareerHangarSpread.cs`, `CareerCrewSpread.cs`, `CareerMarketSpread.cs`, `OriginalLogbookTests.cs`,
`OriginalCoverageTests.cs`, `docs/architecture/UI.md`, `docs/org/menu-inventory.md`.

**Verified.** The complete battery on the plan branch (Verification commit 3d3b72c0c) passed: units 10193/0, engine suites 614/0 with engine errors clean, goldens 14 hash-identical. The look and the feel at the controls are judged in E54 from step 8 on.

**Original approach (kept for reference).**

**Goal.** On every page with a list on the left and actions on the right (ZEPPELIN, AIRCRAFT,
CONTRACTS, HANGAR), A on a list row focuses the right page's action button and B returns the focus
to the list.

**Evidence (confidence: lead-only).** E54 note 6.

**Approach.** One rule in the logbook's page base, so every list page follows it.

**Verify.** A logbook test per page; the user on a pad.

## F71 ☑ STANDING without tooltips, LEDGER summed and plain

**Landed.** STANDING draws no tag. What the tag said stands on lines under each gauge in the note type
(`CareerReputationContent.Facts`, `Tip` renamed and without the faction's name, which the row carries): the
faction's kind and ports, then the same facts for every tier: what its tier gives in figures (the offers' fee and
negotiation points, prices and stock at its ports, a refused mooring, a trusted faction's support flights), then the
next tier up and down with its floor and what changes there (`At +25 liked: negotiation +1`). The tier's
name stays on the row with its standing. A rival's facts stand between its strength line and its aces. The spread keeps
its fixed-pitch scroll, so every block on a page takes the height of the one with the most facts: on the `:reputation`
aid the left page shows 4 of its 7 factions and scrolls (orchestrator default, open to the user; blocks of their own
heights would need a scroll with a pitch per entry). The `:reputation` aid now scrolls Pacifica into view before it
focuses it (`OriginalLogbookScreen.RevealStanding`). What moved a standing last is not shown: the career keeps no
history of standing changes, only the current value.

LEDGER sums one day's entries of one category into one line (`CareerLedgerContent.Entries`, a day's categories in
their latest entry's order), drops the "1 to 17 of 18" count, and is text with no rows, so no cursor lands on it. It
scrolls a line under the wheel, the right stick, and up or down on the d-pad, left stick or arrow keys
(`CareerLedgerSpread.StepVertical`, a new `CareerLogbookPage.StepVertical` the router asks before the cursor moves,
as the debrief's report does). The cursor stays on the LEDGER tab throughout, and a press at either end moves nothing.
The Page keys are not bound to the ledger: Page Up and Page Down are the logbook's tab step (`MenuPreviousTab` and
`MenuNextTab`, shared with LB and RB), so they still turn to STANDING and TIMELINE (orchestrator default, open to the
user). `career:ledger-payday` writes its sale as two on one day, which read as one $1,240 line.

Captures in `.scratchKeep/f71/`: `standing-before.png` (Pacifica's tag over the rivals) and `standing-after.png`
(Pacifica's five facts under its gauge, the page scrolled 4 to 7 of 7); `ledger-before.png` and `ledger-after.png`
(day 29's two sales as one Sale line, no count). Files: `CareerReputationContent.cs`, `CareerStandingSpread.cs`,
`CareerLedgerContent.cs`, `CareerLedgerSpread.cs`, `CareerLogbookPage.cs`, `OriginalLogbookScreen.cs`
(`StepVertical`, `RevealStanding`, the ledger aid, `Browsing`), `CareerPoseAid.cs`, `OriginalLogbookTests.cs`,
`docs/architecture/UI.md`, `docs/org/menu-inventory.md`.

**Verified.** The complete battery on the plan branch (Verification commit 3d3b72c0c) passed: units 10193/0, engine suites 614/0 with engine errors clean, goldens 14 hash-identical. The look and the feel at the controls are judged in E54 from step 8 on.

**Original approach (kept for reference).**

**Goal.** STANDING shows no tooltips; each bar's extra facts stand on lines below it. LEDGER sums the
same category on the same day into one line, drops the "y to x from z" text at the upper right, and
is a plain list that scrolls with the stick, d-pad, mouse wheel and Page keys, with no row cursor.

**Evidence (confidence: lead-only).** E54 notes 7 and 9. LEDGER's rows take a cursor only because the
page reuses the generic list rows (`CareerLedgerSpread.ComposeRow`); a row does nothing.

**Approach.** Move the tooltips' text onto the bars' lines. Group the ledger's entries by day and
category before composing; draw the rows as text without focus.

**Verify.** Tests of the summed ledger and the scrolling; a capture of STANDING for the user.

## F72 ☑ The briefing names its objectives, employer and target

**Landed.** The orders slip writes "Employer: " and "Target: " under the job's head (`CareerSortieDraft.Sides`, the
names `Briefing` used to put in a "For X, against Y." line), and OBJECTIVES at its foot lists every objective of the
sortie, numbered as its pin on the chart, "Primary: " or "Secondary: " and `CareerBriefing.Objective`, then the
bonuses the radio revealed as before. The story prose, which every contract with a pool entry shows alone, sits between
them and shrinks to fit the room left. `CareerSortieDraft.Briefing` no longer carries the sides line or the objectives'
lines, so the generated text does not repeat them. A side with no faction is left out: a base defence or an ambush has
no employer, and raiders under no flag read "Target: raiders under no flag", as CONTRACTS' raid lines word them.
Which kinds carry what: every board contract (patrol, strike, escort, recon, smuggling, the defence, cargo and zeppelin
jobs) names its employer, and its target unless the employer has no enemy (`Factions.Assign`). A base defence or an
ambush has a target only, or none under no flag. The event sorties: the merchant's defence an employer only, the
merchant raid a target only, the bounty hunters a target only, a pilot duel and a mutiny neither, so their slips show
no side lines. The objectives come from the generator: a patrol's waypoints then its fighters, a strike's sites then a reserve,
a recon's checkpoints then the leave, a smuggling run's checkpoints, an escort's hull, a defence's fighters and reserve.
An objective with no site (the reserve, the leave) has a number and no pin. Overflow: the sections stack from the foot
and the prose takes what is left; the test checks every slip line inside the slip for a patrol of five, a strike of
three and an ambush of two.

Captures in `.scratchKeep/f72/`: `briefing-patrol-before.png`/`-after.png` (`career:briefing-waypoints`,
`--career-seed=179`), `briefing-strike-before.png`/`-after.png` (`career:briefing-sites`, `--career-seed=108`) and
`briefing-clientdefence-before.png`/`-after.png` (`career:briefing`, whose board offers no strike today, so it takes a
client defence). Files: `CareerSortiePages.cs` (`Sides`, `Briefing`), `CareerSortieBriefing.cs`,
`OriginalLogbookTests.cs`, `docs/architecture/UI.md`.

**Verified.** The complete battery on the plan branch (Verification commit 3d3b72c0c) passed: units 10193/0, engine suites 614/0 with engine errors clean, goldens 14 hash-identical. The look and the feel at the controls are judged in E54 from step 8 on.

**Original approach (kept for reference).**

**Goal.** The sortie briefing shows the objectives, the employer and the target.

**Evidence (confidence: lead-only).** E54 note 11. The 16:9 briefing page shows the story prose and
the orders slip only.

**Approach.** Add the employer, the target and the objective lines to the briefing page, from the
lines `CareerBriefing` already builds.

**Verify.** A test of the briefing page's lines for a patrol, a strike and an ambush; a capture for
the user.

# Wave G, the second E54 run's fixes

The user's verdicts on E54 steps 8 to 21 and the notes beside them. Every item is landed before E54
continues, and each item's look is judged at the controls in E54's remaining run. Evidence for every
item is the user's verdict (lead-only); an item's code paths are found when it starts, beyond the
leads named here.

## G81 ☑ Skulls for threat on CONTRACTS and the briefing

**Landed.** A job's head is a `CareerContractsContent.ContractHead` (title, threat, fee) in place of a string with stars,
and `CareerContractsSpread.ComposeHead` draws it in three columns: the title, the threat as F63's skulls
(`CareerChartPage.ComposeSkulls`, the tag's skull scaled to the line's type and inked as the row), then the fee
right-aligned. The skulls stand in a fixed column with room for five, so they line up down the board (orchestrator
default, open to the user). It draws the board's offer rows, THE JOB's head and the orders slip's head; a raid's head has
no fee. The reveals tag's title and the Chart's standing-orders telegram read the head's words, the title and the fee,
with no threat (orchestrator default: the row beside the tag shows the skulls; the telegram is a wrapped block that
cannot carry them). Test: `AJobsHead_DrawsItsThreatAsSkulls_InAColumnBetweenTheTitleAndTheFee`, and the slip, raid and
board tests read the head's parts. Captures in `.scratchKeep/g81/`: `contracts-board-before.png`/`-after.png`
(`career:contracts-tag-first`), `contracts-taken-before.png`/`-after.png`, `briefing-patrol-before.png`/`-after.png`
(`career:briefing-waypoints`, `--career-seed=179`) and `contracts-raid-after.png`. Files: `CareerContractsContent.cs`,
`CareerContractsSpread.cs`, `CareerChartPage.cs`, `CareerSortieBriefing.cs`, `CareerBridgeContent.cs`,
`OriginalLogbookTests.cs`, `CareerProseTests.cs`, `docs/architecture/UI.md`.

**Verified.** The complete battery on the plan branch (Verification commit 27f6940e4) passed: units 10395/0, engine suites 585/0 with engine errors clean, goldens 13 hash-identical. The look and the feel at the controls are judged in E54's next run.

**Original approach (kept for reference).**

**Goal.** An offer's threat on CONTRACTS (the board and THE JOB) and on the briefing's orders slip
reads as skulls, as the port tag's threat does, not as asterisks.

**Evidence (confidence: lead-only).** E54 step 9. The slip reads "RECON *** $4,370"
(`Screenshots/crimsonskies_2026-12-05_20-37-03-762.png`); F63 drew the port tag's skulls.

**Approach.** Reuse F63's skull glyph wherever a tier's threat is written as stars.

**Verify.** A logbook test of the head lines; captures of CONTRACTS and a briefing for the user.

## G82 ☑ Use rockets turns off again

**Landed.** Use rockets is a toggle on the pad and on the wingmen. `OrderPad.Give` flips `Rockets`, so a second
order (hold Y and d-pad left; keyboard P) stops the ROCKETS label's glow, and the label flashes on both presses as any
given order does. `FlightOrders.Due` flips each wingman's flag when the order comes due after its Talker delay, and
`GangFlight.Stand`, which sets `AiRocketeer.RefireScale` every step from that flag, returns the wingman to its normal
rocket wait (1) from `RocketOrderRefireShare`. The pad and every wingman stay in step because every wingman obeys
every Use rockets (only Cover has a Hothead exception). The order is not relayed in co-op: a guest's plane takes no
orders and the orders reach only the host's AI wingmen, so nothing changes there. Tests:
`OrderPadTests.ASecondUseRockets_WithdrawsIt_FlashingOnBothPresses`,
`FlightOrdersTests.ASecondUseRockets_WithdrawsIt_AfterTheWingmansDelay`, and the career-orders suite now gives a
second Use rockets and checks the rocket wait back at x1. No capture: the look is the existing flash and glow. Files:
`Flight/Hud/OrderPad.cs`, `Session/Career/FlightOrders.cs`, `Testing/CareerSuites.cs`, `CSVM.Tests/OrderPadTests.cs`,
`CSVM.Tests/FlightOrdersTests.cs`, `docs/career-mode.md` ("Wingman orders"), `docs/architecture/Flight.md`,
`docs/architecture/Session.md`.

**Verified.** The complete battery on the plan branch (Verification commit 27f6940e4) passed: units 10395/0, engine suites 585/0 with engine errors clean, goldens 13 hash-identical. The look and the feel at the controls are judged in E54's next run.

**Original approach (kept for reference).**

**Goal.** A second Use rockets order (hold Y and d-pad left; keyboard P) withdraws it: the label stops
glowing and the wingmen go back to their guns-first fire.

**Evidence (confidence: lead-only).** E54 step 9. `OrderPad.Give` sets `Rockets` and never clears it
("it stands for the rest of the sortie"); the wingmen's side of the order (`AiRocketeer`'s lowered
gate) is found when the item starts.

**Approach.** Make the order a toggle on the pad and on the wingmen, with its flash on both presses.

**Verify.** A unit test of the pad's toggle and the wingmen's gate; the user in flight.

## G83 ☑ The relaunch pick: the countdown, the cursor, A, one relaunch

**Landed.** The cursor fault was on the realtime path: the pitch pair is bound with no deadzone, so
a resting pad stick's drift read as held up or down, which swallowed the d-pad's presses in that
direction and turned every flick of the stick into a move and its return. `FlightController.HoldsThroughHold`
now counts a control only past `ActiveDevice.PressTravel` (half its travel), so the d-pad and a deliberate
push reach every spare. Fire Rockets, the pad's A, now confirms beside Fire Guns (B) and a fresh respawn
press (Y). Opening the list restarts the countdown, so the time before it opened is not taken from the
pick: the closed line keeps "[Y] for a spare plane, N s", and the open list reads "Select a plane or
fail the mission, N s" with `RelaunchWaitSeconds` (10 s) of its own (orchestrator default, open to the
user: the user's "the fail timer starts only after the countdown runs out" read as the pick getting a
whole countdown once the list opens). A dim "One relaunch per sortie" line sits under the rows. The
load stall is measured, not removed: `RelaunchOn` now logs the swap's and the launch's milliseconds.
In the career-relaunch suite (stock airframe, no HD pack, no draw) the swap takes 188 to 197 ms and the
launch 143 to 175 ms; the user's E54 log shows the relaunch's frame at 3340 ms (`menu-20261205-201023`,
frame 560625, unattributed by the hitch sidecar) after eight frames of about 500 ms GPU time during the
offer, which nothing in the relaunch draws. The swap now runs `RelaunchOffer.LaunchingSeconds` (0.2 s,
longer than the eight physics steps a frame may run) after the pick, with "Launching <plane>" on the
HUD, so the frozen frame shows that line instead of the list. The stall's own cost is unchanged. Moving
`FlightRoster.SwapPlayerAirframe` off the main thread is a larger change, left until the user's own
log with the new timing line shows where the 3 s goes. Captures: `.scratchKeep\g83\pick-list-before.png`,
`.scratchKeep\g83\pick-list-after.png`. Files: `Session/Career/Relaunch.cs`, `Session/Career/CareerDirector.cs`,
`Flight/Hud/RelaunchHud.cs`, `Flight/Airframe/FlightController.cs`, `Flight/Airframe/SeatControls.cs`,
`Testing/CareerSuites.cs` (career-relaunch: A picks, three spares reached under a drifting stick, the
late-opened list's whole countdown), `CSVM.Tests/CareerRelaunchTests.cs`, `docs/career-mode.md`,
`docs/architecture/Flight.md`, `docs/architecture/Session.md`.

**Verified.** The complete battery on the plan branch (Verification commit 27f6940e4) passed: units 10395/0, engine suites 585/0 with engine errors clean, goldens 13 hash-identical. The look and the feel at the controls are judged in E54's next run.

**Original approach (kept for reference).**

**Goal.** After the captain's first down, the pick list reads "Select a plane or fail the mission"
with its countdown, and the mission's fail timer starts only when that countdown runs out. Up and down
on the stick or d-pad cycle through every free plane, A confirms the pick, the list says one relaunch
is allowed, and the game keeps drawing while the picked plane loads.

**Evidence (confidence: lead-only).** E54 step 10: only planes 2 and 3 of 3 could be picked; A did
nothing and a second Y launched; the fail timer ran while the pick was open; the game stopped
responding with the Windows cursor showing while the plane loaded. `Relaunch` and
`CareerDirector`'s relaunch offer are the leads.

**Approach.** Fix the cursor's range and the confirm binding in the pick list; hold the fail timer
until the countdown ends; move the plane's load off the frame or behind a drawn wait; add the line.

**Verify.** A suite of a captain down with three free planes (each reachable, A launches, the fail
timer still while the pick is open); a frame-time probe of the load; the user at the controls.

## G84 ☑ Salvage rarer: munitions first, airframes seldom

**Landed.** The wreck's roll in `Spoils.RollSalvage` is retuned in `CareerTunes`, and a wreck now yields rounds as
well as rockets, the two munitions the decision names. The chances per enemy the gang downed over land:

| Salvage item | Before | After |
|---|---|---|
| Whole airframe | the enemy's bail roll (its Constitution chance), every bailed down | 5 % per down (`SalvageAirframeChance`), the bail no longer counts |
| Each gun mount, the engine | 70 % whole (`SalvageRuinChance` 0.3) | 15 % whole (`SalvageRuinChance` 0.85) |
| Each rocket id's unfired stack | 70 % whole (the same 0.3) | 70 % whole (`SalvageMunitionsRuinChance` 0.3) |
| A package of rounds | none | 70 % (`SalvageMunitionsRuinChance`) |

A typical wreck (two guns, an engine, one rocket stack) so leaves about 1.4 munitions, 0.45 parts and 0.05 airframes,
where it left 2.1 parts, 0.7 rockets and an airframe whenever the pilot bailed. Rounds are a new `SalvageKind.Rounds`:
one package (`PortShelf.RoundsPerPackage`, a twin's full load) in the calibre of the wreck's first gun, taken into the
hold as rounds or sold at the package's price. The AI flies slug, which the market never sells, so the kind is rolled
from the three specialist kinds the shelf stocks (orchestrator default, open to the user: the package size and the
rolled kind). The rates (15 % for parts, 70 % for munitions) are orchestrator defaults inside the user's 5 % and
"munitions most, parts some". The save writes a rounds item's kind as `ammo`; an older save's pool reads as before.
The salvage sheet names a package by its calibre and kind (".50 Armor-piercing"), as the market's rows do; a count
pushed the name into the TAKE column. The debrief and salvage pose aids keep one airframe in the pool whatever the
rolls gave, so their pages still show an airframe row and its full-deck refusal, and the long pool's wrecks fall ten
times over (four before) so its list still runs past the page. Captures in `.scratchKeep/g84/`: `salvage-after.png`
(`career:salvage`) and `salvage-long-after.png` (`career:salvage-long`, the rounds rows). Tests: `CareerSalvageTests.OverManySorties_AboutOneKillOverLandIn20LeavesAnAirframe_AndMunitionsAreMostOfThePool`
(100 seeded sorties of 20 land downs each at the default tunes: the airframe rate inside 3.5 % to 6.5 %, munitions over
half the pool, parts fewer than munitions), `TakenRounds_JoinTheHoldAsOnePackage`, and the existing salvage tests
moved to the new rolls. Files: `Session/Career/CareerTunes.cs`, `Session/Career/Spoils.cs`, `Session/Career/SortieResult.cs`,
`Session/Career/PortShelf.cs` (`SpecialistKinds` made internal), `Session/Career/CareerStore.cs`, `UI/Menu/Original/CareerSalvageContent.cs`,
`UI/Menu/Original/CareerPoseAid.cs`, `CSVM.Tests/CareerSalvageTests.cs`, `CSVM.Tests/OriginalLogbookTests.cs`,
`docs/career-mode.md`, `docs/architecture/Session.md`.

**Verified.** The complete battery on the plan branch (Verification commit 27f6940e4) passed: units 10395/0, engine suites 585/0 with engine errors clean, goldens 13 hash-identical. The look and the feel at the controls are judged in E54's next run.

**Original approach (kept for reference).**

**Goal.** Salvage reads as rare. A whole airframe is a seldom find, since one is worth more than four
negotiation points of fee and the planes burst when they hit the ground; munitions are the usual
pick.

**Evidence (confidence: lead-only).** E54 step 11. The chances are tunes in `CareerTunes` (a
provisional call, so a retune).

**Decision (the user).** About one enemy down over land in 20 leaves an airframe; munitions (rounds
and rockets) fill most picks, parts some.

**Approach.** Set the airframe chance to about 5 % a kill over land and shift the pool's weight to
rounds and rockets; record the before and after chances in the item.

**Verify.** A seeded test over many sorties' salvage counts; the user over the next run.

## G85 ☑ No questions only on jobs that raise heat

**Landed.** `Heat.CanDraw` says whether a contract can draw heat from a source of its own, the sources `Heat.GainOf`
counts that the contract fixes: broker or pirate work, a civilian job, a smuggling run, or a target the law hears of (not
a pirate gang). A lawful job against a pirate gang and a base defence draw none, so CONTRACTS shows no No questions row
or line on them (`CareerContractsContent.TermCount`), and the page refuses a point on it there
(`CareerContractsPage.Activate`). A third party's bailed pilot can still draw witness heat on such a job; no contract
names one beforehand, so it does not count (orchestrator default, open to the user). Tests:
`CareerHeatTests.CanDraw_IsWhetherTheContractsOwnSourcesDrawHeat_SoNoQuestionsBuysSomething` and
`TheContractsSpread_OffersNoQuestions_OnlyOnAJobThatDrawsHeat`. Captures in `.scratchKeep/g85/`:
`contracts-pick-lawful-before.png`/`-after.png` (`career:contracts-tag-first`, a militia employer's recon against a
pirate gang: three terms after). Files: `Heat.cs`, `CareerContractsContent.cs`, `CareerContractsPage.cs`,
`CareerContractsSpread.cs`, `CareerHeatTests.cs`, `OriginalLogbookTests.cs`, `docs/architecture/UI.md`.

**Verified.** The complete battery on the plan branch (Verification commit 27f6940e4) passed: units 10395/0, engine suites 585/0 with engine errors clean, goldens 13 hash-identical. The look and the feel at the controls are judged in E54's next run.

**Original approach (kept for reference).**

**Goal.** THE JOB offers the No questions term only on a contract that raises heat; on any other
it is not shown.

**Evidence (confidence: lead-only).** E54 step 16. No questions cuts the heat a job raises (living-sky
A2), so on a job that raises none it buys nothing.

**Approach.** Hide the term's line where the job's heat is zero, and refuse spending on it there.

**Verify.** A logbook test of a heat job and a lawful job's term lines.

## G86 ☑ Morale reworked

**Landed.** Two new falls for every member but the captain, both in `CareerTunes` beside the other
morale tunes. A sortie's failed primary costs `MoraleFailed` (5) and a dropped contract, any but an air
race, `MoraleAbandoned` (5) in `Jobs.AbandonContract`. Each wingman shot down and alive costs the crew
`MoraleWingmanDown` (5). A killed one still costs `MoraleDeath` (10), and the captain's own down costs
nothing. The values are orchestrator defaults, open to the user: a failure undoes a win
(`MoraleWin` 5), so a gang that fails as often as it wins drifts only by its paydays (about +6 a week
with wages met, in port, sound cells), and a lost wingman costs half a death. The death's cost moved
from `RollInjury` into `WeighSortie`, which takes the sortie's injuries. Every morale move now goes
through `CrewMember.MoveMorale`, which keeps a `MoraleCause`. A payday is one move, named "wages
unpaid" when the wage went unpaid, else "payday". Of a sortie's moves the last to touch a member names
it (share paid, then won or failed, wingman shot down, comrade killed, code broken). A recruited
captive starts at "taken captive", so a low-morale hand met in a run says why. CREW writes the cause
faded at the right end of each member's line, under the morale cell. The save writes `moraleCause` by
name only once morale has moved, and a member without it loads with no cause. The effects are
unchanged. Captures: `.scratchKeep\g86\crew-before.png`, `.scratchKeep\g86\crew-after.png` (the
`career:articles` pose, its three marked hands now with causes). Files: `Session/Career/CrewMember.cs`,
`Session/Career/Hands.cs`, `Session/Career/Jobs.cs`, `Session/Career/Brig.cs`,
`Session/Career/CareerState.cs`, `Session/Career/CareerStore.cs`, `Session/Career/CareerTunes.cs`,
`UI/Menu/Original/CareerCrewContent.cs`, `UI/Menu/Original/CareerCrewSpread.cs`,
`UI/Menu/Original/CareerPoseAid.cs`, `CSVM.Tests/CareerArticlesTests.cs`,
`CSVM.Tests/CareerEventSortieTests.cs`, `CSVM.Tests/OriginalLogbookTests.cs`, `docs/career-mode.md`,
`docs/architecture/Session.md`, `docs/architecture/UI.md`.

**Verified.** The complete battery on the plan branch (Verification commit 27f6940e4) passed: units 10395/0, engine suites 585/0 with engine errors clean, goldens 13 hash-identical. The look and the feel at the controls are judged in E54's next run.

**Original approach (kept for reference).**

**Goal.** Morale moves for reasons the player sees and can steer, and a low-morale hand is met in a
normal run, not only among ransomed captives recruited.

**Evidence (confidence: lead-only).** E54 step 17. Morale today rises with pay met, a week in port,
a well-kept zeppelin, the quarters' level, a won sortie and a share paid, and falls with unpaid
wages, a trip longer than `LongTripDays`, a job against a Loyal hand's code and a lost pilots' duel
(`Hands.WeighWeek`, `WeighSortie`, `ArriveCrew`, `Jobs`). A gang that pays and wins only ever
rises.

**Decision (the user).** Two new falls for every member but the captain: losses (a wingman shot down
or hurt costs the crew, a comrade killed costs more) and a failed primary or an abandoned contract.
The effects stay as they are (a skill step below the low line, leaving under the leave line, the
traitor roll), and CREW names each member's morale and the cause of its last move.

**Approach.** New tunes for the falls beside the existing morale tunes, applied in the sortie's
weighing and on abandoning; each member keeps the cause of its last morale move for CREW.

**Verify.** Unit tests of each move; CREW shows the cause of the last move; the user over a run.

## G87 ☑ The glidebomb's model, its fall and a target marker

**Landed.** The bug: `ProjectilePool.BuildFlyoutModel` never showed the body's root. Off C3 and C5 the
bomb flies the incendiary body posed at the incendiary def's `RESET_STATE`, which hides the root, and only a
rocket runs a def that shows it again, so on C2 (where E54 flew) the dropped bomb fell unseen. The pool
now shows every flyout body's root at spawn; a rocket's def still poses it after. The bomb now draws our
own model on every world (`CSVM/data/ordnance_models/glidebomb.py` on the model kit, written to
`glidebomb.glb.bin` through `MakeVegetationModel.ps1 -Folder ordnance_models -Species glidebomb`): an
olive body with a yellow nose band, four tail fins in an X, and two wings on one dorsal pivot that hang
folded back along the body on the pylon and swing open from 0.25 s after release over 0.6 s
(`GlidebombModel`). In the glide it rolls 3 degrees either way at 0.8 Hz with a third of that in yaw,
growing in as the wings open, and lays a thin grey smoke trail of the muzzle smoke sprites every 1.2 m
(`GlidebombModel.Trail`), all (orchestrator default, open to the user). The incendiary body stands in
only without the file; the chapters' `glide_bomb` stays the scripted drops' own. The ring
(`BombRing`): while the selected pylon holds an armed bomb, a thin see-through warm-white ring lies on
the ground where a drop now would land, its radius 1.8 percent of the eye's distance and at least 3 m
(orchestrator default, open to the user). It is flown by `Ballistics.BombImpact` over `BombStep`, the
step the pool now flies every bomb with, so the two cannot disagree. `HumanFlightAdapter` adds it only
to a fit carrying a bomb, so no other flight draws anything new. Tests: `CareerBombTests.TheRingsPoint_IsWhereALevelDropBursts`
(three speeds and heights: the predicted point is the pool's stepped burst exactly, the ring's 6-step
stride within 5 cm); `career-bomb-drop` now checks the folded hung wing, the ring shown before the drop
and hidden after, and the burst within 3 m of the ring's point (measured inside it), and photographs
each stage. Captures in `.scratchKeep\g87\`: `bug-c2-falling-before.png` and `bug-c2-falling-after.png`
(C2, the incendiary path before and after the root fix), `hung.png`, `ring.png`, `ring-above.png`,
`unfold.png`, `glide.png`, `falling.png`, `burst.png`, `montage.png`. Files:
`Flight/Weapons/Projectile.cs`, `Flight/Weapons/ProjectileFlyoutAnim.cs`, `Flight/Weapons/Ballistics.cs`,
`Flight/Weapons/GlidebombModel.cs`, `Flight/Weapons/BombRing.cs`, `Mech3/SceneBuilder.cs`
(`OwnModelMaterial`), `Session/Roster/HumanFlightAdapter.cs`, `Testing/CareerSuites.cs`,
`CSVM.Tests/CareerBombTests.cs`, `data/ordnance_models/`, `scripts/MakeVegetationModel.ps1`,
`docs/formats/weapons.md`, `docs/tooling.md`, `docs/architecture.md`, `docs/architecture/Flight.md`.

**Verified.** The complete battery on the plan branch (Verification commit 27f6940e4) passed: units 10395/0, engine suites 585/0 with engine errors clean, goldens 13 hash-identical. The look and the feel at the controls are judged in E54's next run.

**Original approach (kept for reference).**

**Goal.** The glidebomb has its own model, is seen in flight from the drop to the burst with some
motion of its own (fins or a glide wobble), and a marker shows where a drop from the current flight
would land.

**Evidence (confidence: lead-only).** E54 note 1: nothing was seen between the drop and the burst;
the sound passes. Sorties E41 built the weapon. `Projectile` is meant to draw the dropped bomb with
the original's `glide_bomb` model on C3 and C5 and `wep_25`'s flyout body elsewhere, so the drawing
is broken somewhere.

**Decision (the user).** Fix the drawing, then give the bomb our own model on every world: wings
that unfold after release, a slight wobble in the glide, a thin smoke trail. While a glidebomb is
the selected ordnance, a ring on the ground shows where a drop now would land.

**Approach.** Find why the body is not drawn; own art only, a Blender model through the repo's model
kit with the unfold as a short animation; the ring from the same fall the bomb flies.

**Verify.** Captures of the hung bomb, its fall and the marker; a test that the marker's point
matches the burst for a level drop; the user in flight.

## G88 ☑ STANDING trimmed

**Landed.** Each entry is now the faction's name, its kind and standing against the row's right edge
("Nation -70", `CareerStandingSpread.KindLine`, red below 0) and the gauge. The tier word, F71's facts
lines (`CareerReputationContent.Facts`, removed) and the pages' "x to y of z" counts are gone; the
scroll bars stay. A faction's block is now one fixed height, and a rival's keeps its strength line and
its aces. The kind is the faction table's (`CareerReputationContent.Kind`), so a rival gang reads
"Pirate gang" and the security companies and militias their own word. `Cells` and its tier word stay
for the Contracts spread. Captures: `.scratchKeep\g88\standing-before.png`,
`.scratchKeep\g88\standing-after.png` (the `career:reputation` pose). Files:
`UI/Menu/Original/CareerStandingSpread.cs`, `UI/Menu/Original/CareerReputationContent.cs`,
`UI/Menu/Original/CareerPoseAid.cs`, `CSVM.Tests/OriginalLogbookTests.cs`,
`CSVM.Tests/CareerAlliancesTests.cs`, `docs/architecture/UI.md`.

**Verified.** The complete battery on the plan branch (Verification commit 27f6940e4) passed: units 10395/0, engine suites 585/0 with engine errors clean, goldens 13 hash-identical. The look and the feel at the controls are judged in E54's next run.

**Original approach (kept for reference).**

**Goal.** STANDING shows each faction's gauge with its kind (Corporation or Nation) and no more: no
per-tier explanation under every entry, no "Neutral: ..." line, and no "x to y of z" page count.

**Evidence (confidence: lead-only).** E54 note 2. F71 put the tags' facts under each gauge; the user
finds it too much.

**Decision (the user).** Each entry is the faction's name, Nation or Corporation, and the gauge with
its number: no tier word, no facts lines, no page count. Rivals keep their aces.

**Approach.** Drop `CareerReputationContent.Facts` and the tier word from the spread, and the count.

**Verify.** A logbook test of the lines; a capture for the user.

## G89 ☑ CONTRACTS' focus: the offer, its terms, ACCEPT, FLY

**Landed.** CONTRACTS' pick actions are the Fee's plus, then ACCEPT, then FLY (`CareerContractsSpread.PickActions`), so A
on an offer goes to Fee plus, or to ACCEPT when the offer has no points. `CareerLogbookPage.ActionAfter` is now virtual,
and the spread's override adds one rule: a term's minus or plus, or ACCEPT, that its own press greyed sends the focus to
the first live of those actions instead of letting the shell drop it on the CHART tab. Spending the last point on any
term goes to ACCEPT, and ACCEPT taking the job goes to FLY. A live button keeps the focus, so each A on Fee plus spends
one more point. A click still only acts. Tests: `ThePadRule_OnContracts_AFocusesTheFeesPlus_AndBReturnsToTheOffer` and
`ThePadRule_OnContracts_SpendsThePoints_ThenAccepts_ThenFlies_NeverLeavingThePage`. Nothing changes on screen, so no
capture. Files: `CareerContractsSpread.cs`, `CareerLogbookPage.cs`, `OriginalLogbookTests.cs`,
`docs/architecture/UI.md`.

**Verified.** The complete battery on the plan branch (Verification commit 27f6940e4) passed: units 10395/0, engine suites 585/0 with engine errors clean, goldens 13 hash-identical. The look and the feel at the controls are judged in E54's next run.

**Original approach (kept for reference).**

**Goal.** On a pad, A on an offer moves the focus to the terms' negotiation buttons (Fee plus first),
then to ACCEPT, then FLY. Today A goes to ACCEPT, the points are spent elsewhere, and the cursor ends on
the CHART tab in the upper bar.

**Evidence (confidence: lead-only).** E54 note 3. F70's `PickActions` for CONTRACTS lists ACCEPT then
FLY.

**Approach.** Put the terms' buttons ahead of ACCEPT in the page's action order, and keep the focus
on the page after spending (on ACCEPT when the points run out).

**Verify.** A logbook test of the pad's walk; the user on a pad.

## G90 ☑ A pin on every recon checkpoint

**Landed.** The missing pins were sites past the chapter sheet's chart: `TryProject` failed for them
and `ComposePins` dropped the pin. Every kind does it, not only recon (the first sweep found C2's
recon missing 9 objective pins over 12 seeds, C2's smuggling 18, C1B's patrol 19), so no framing of
the window fixes it. An objective pin off the window is now held at the window's edge, as the start
mark already was, and the route's dashes run to it (orchestrator default, open to the user: such a
pin points the way rather than marking the place; placing it truly needs the sites kept on the
chapter's chart or a wider chart).
- `UI/Menu/Original/CareerSortieBriefing.cs`: `ComposePins` clamps an off-window pin to the window.
- `UI/Menu/Original/CareerPoseAid.cs`: `--menu=career:briefing-recon-hollywood`, seed 2's recon moved
  to C2, whose checkpoints all lie past Hollywood's chart (no `FirstOffer` seed briefs one).
- Tests: the `career-briefing-pins` suite (every chapter, patrol, strike, recon and smuggling, seeds
  1 to 12: each objective has as many pins as site groups, all inside the window);
  `OriginalLogbookTests.AWaypointPastTheChartsWindow_IsPinnedAtItsEdge`.
- Captures in `.scratchKeep/g90/`: `briefing-recon-hollywood-before.png` (pin 2 only, the user's
  report) and `-after.png` (pins 1, 2 and 3 at the edges with their dashes);
  `briefing-recon-before.png`/`-after.png` (seed 63 on C3, unchanged).

**Verified.** The complete battery on the plan branch (Verification commit 27f6940e4) passed: units 10395/0, engine suites 585/0 with engine errors clean, goldens 13 hash-identical. The look and the feel at the controls are judged in E54's next run.

**Original approach (kept for reference).**

**Goal.** A recon briefing pins every checkpoint, numbered as its objective.

**Evidence (confidence: lead-only).** E54 note 4: four checkpoints, pins only for 1 and 2
(`Screenshots/crimsonskies_2026-12-05_20-37-03-762.png`). Either 3 and 4 lie outside the chart's map
window or their objectives carry no site; F72 left an objective with no site unpinned.

**Approach.** Find which; frame the map window on all the sortie's pins, or give the checkpoints
their sites.

**Verify.** A logbook test that every recon checkpoint has a pin inside the window; a capture.

## G91 ☑ The loading and pause screens name the sortie

**Landed.** A career sortie's loading and pause screens are the briefing's wide board: the strategic
chart, the sortie sheet with its pins and title card, and the orders slip, composed by the same code
the briefing draws with (`CareerSortieBriefing.Orders` over `CareerSortiePage.ComposeSheet` and the
static `ComposeSlip`). The menu sortie composes it once at launch from the draft its host already
holds, so the load screen adds no work while the world builds; a `--career-seed=` flight composes it
from a scratch career's draft of the same contract. An air race, a Legends flight and a co-op guest
keep their own screens; Restart keeps the orders.
- Pause: the blackboard sheet's five strips stand under the slip, RESUME, RESTART and PREFERENCES
  across and PHOTO MODE and QUIT under the last two (orchestrator default, open to the user), with
  the walk, hit test, cursor and pointer of the pause dialog; the pointer maps through the wide fit.
- Loading: the blackboard's propeller and lamp bar stand under the slip, centred in the document
  column (orchestrator default, open to the user), on the Paper palette.
- Files: `UI/Menu/Original/CareerSortieBriefing.cs` (`Orders`, `PauseStrips`, `ComposeSlip`,
  `LoadPropellerAt`), `CareerSortiePage.cs` (`ComposeSheet`), `CareerSortieHost.cs`,
  `OriginalPauseBoard.cs` (`Under`), `UI/Menu/MenuExit.cs` (`CareerSortieExit.Orders`),
  `UI/Boards/AuthoredPointer.cs` (an authored width), `UI/Screens/LoadScreens.cs` (`Orders`,
  `OrdersMotion`), `LoadBoard.cs`, `Launch/LaunchBoards.cs`, `SessionBoards.cs`
  (`BuildCareerPauseBoard`), `Launcher.cs` (`CareerOrders`), `GameSession.cs`, `ProcessMenu.cs`.
- Tests: the `career-sortie-orders` suite (a patrol's and a strike's board is wide and writes the
  slip and pin 1; the five strips stand under the slip, each hit at its own plate, and walk as above).
- Captures in `.scratchKeep/g91/`: `pause-patrol-before.png` and `load-patrol-before.png` (the FREE
  FLIGHT blackboard); `pause-patrol-after.png`, `pause-strike-after.png`, `load-patrol-after.png`,
  `load-strike-after.png` (seeds 179 and 108).
- A `--debug-load` CLI capture holds at 0.30 until the probe's timeout, before this change as after
  it; the frames up to there are the screen.

**Verified.** The complete battery on the plan branch (Verification commit 27f6940e4) passed: units 10395/0, engine suites 585/0 with engine errors clean, goldens 13 hash-identical. The look and the feel at the controls are judged in E54's next run.

**Original approach (kept for reference).**

**Goal.** A career sortie's loading screen and pause screen show the mission type and its objectives
instead of "free flight"; better, they reuse the campaign's map loading and pause screens with the
sortie's chart, or one of their own.

**Evidence (confidence: lead-only).** E54 note 5.

**Decision (the user).** Our own: the briefing's sortie chart with its pins and the orders slip (the
mission type and its objectives), on both screens.

**Approach.** Draw the sortie chart and slip the briefing composes on the loading screen and the
pause screen of a career sortie; other modes keep theirs.

**Verify.** Captures of both screens for a patrol and a strike; the user.

## G92 ☑ Recon flyable: the enemy farther, a leash, a warning, checks at the ground

**Landed.** A recon's fighters could not be flown past. The first wave stood on the legs between the checkpoints, each leg's
group live once the checkpoint before it was passed, and the reserve came at 120 s from the far side; every career enemy carries
Instant Action's 10 km attack and return volumes, so each plane once live hunted the gang wherever it flew. The user's E54 recon
(C2, threat 2, the game log of that evening) shows it: 10 enemies, 2 in reserve, a group released at each checkpoint (40.9, 57.3,
95.3 s) and the reserve at 120 s, all chasing the captain. Now the whole air sleeps in nets (`EnemyFlight.Net`), one per
checkpoint, `ReconNetOffset` (1.5 to 2 km) off it on whichever of 12 bearings stands farthest from the route flown from the launch.
Each plane circles its spawn point (`ReconNetOrbit`, 400 m, orchestrator default, open to the user) with its pilot's tether at
radius 0, which keeps its gunner disengaged; the tether is the CTF defender's (`AiPilot.Tether`). `Opposition.StepNets` wakes a net
once a gang plane comes within `ReconNetWake` (1 km) of its middle, `ReconNetWakeLow` (500 m) under `CheckpointCeiling` over the
ground beneath it; the tether becomes `ReconNetLeash` (3 km) and the HUD reads SPOTTED!. Past the leash the pilot disengages
itself, `StepNets` sets the tether back to 0, the plane flies its circle home asleep and wakes again on the same rule. The recon's
reserve purchases join the nets (orchestrator default, open to the user): a reserve on a clock would hunt a flight no net saw. The
briefing reads "N enemy aircraft wait off the checkpoints". `ClearSpawns` leaves a sleeping net where it is placed, and
`NearMooring` does not count the nets, so whether a recon drops from the gang's hull still depends on its checkpoints alone. The
checkpoint's marker stands on the ground at its middle (`Site.Floor`), so its range reads to the place; the ceiling rule is
unchanged, and a smuggling run's marker keeps its ceiling. Every figure is a tune in `CareerTunes`, marked provisional.
- Before picture in the numbers above; after: `career-recon-nets` (seed 63 on C3, nets of 2, 2 and 2 at 1580, 1523 and 1963 m
  off their checkpoints, the gang's closest pass on the deck 1287 m from a net).
- Files: `MissionGenerator.cs` (`Nets`, `ClearOfPath`, `ClearSpawns`), `MissionSpec.cs` (`EnemyFlight.Net`), `Opposition.cs`
  (`Orbit`, `NetCentre`, `StepNets`, `NetsWoken`), `CareerDirector.cs`, `Site.cs` (`Floor`, the marker), `CareerSorties.cs`
  (`NearMooring`), `CareerBriefing.cs`, `CareerTunes.cs`, `CareerSuites.cs`, `analysis/engine-suite-weights.json` (an estimated
  weight for the new suite), `docs/career-mode.md`, `docs/architecture/Session.md`.
- Tests: the `career-recon-nets` suite. The gang warped on the deck along every checkpoint and out wins with no net woken; 900 m
  off net 1 at 60 m over the ground wakes nothing, at 300 m it wakes the net with SPOTTED!; a woken plane steps engaged, then 3.3 km
  out with the captain 200 m off it breaks off and steers for its net. The session's own steps then fly it 30 s, back from 3300 m
  to 1461 m off its net, still asleep; the gang back near the net wakes it again. That flight runs the session's live steps and asks no
  physics query, so the single-frame harness limit (INSTR-13) does not touch it; no live RunProbe flight was needed. Unit tests
  `CareerReconTests.ItsOpposition_IsTheBudgets_InNetsOffTheCheckpoints_AndFlakAtTheCheckpoints` (400 seeds, threats 1 to 5: each
  net in its offset band, more than 500 m from every leg flown from the launch and more than 1 km from the launch) and
  `TheReconSeed_FliesThreeCheckpointsOnHawaii_OutOfTheMooringsLeaveRing`; `CareerSpawnRulesTests` skips the sleeping nets.
- No capture: a hands-off probe of seed 63 shows the checkpoint only as the edge arrow, and the marker's height is the one look change.
- Open: a sleeping plane shot at does not wake its net; a net is kept clear of the flight's start, not of the gang's hull when a
  recon drops from it.

**Verified.** The complete battery on the plan branch (Verification commit 27f6940e4) passed: units 10395/0, engine suites 585/0 with engine errors clean, goldens 13 hash-identical. The look and the feel at the controls are judged in E54's next run.

**Original approach (kept for reference).**

**Goal.** A recon can be flown through without a fight: the enemy nets sit farther from the
checkpoints, their detection range is shorter, a warning shows when the gang is spotted, and an
enemy that strays too far from its spawn breaks off and returns to its holding net. The checkpoint's
marker and distance check stand at the ground, not 150 m up.

**Evidence (confidence: lead-only).** E54 note 6: flown without firing, more than five enemies on
the captain's tail. Sorties B11 built the recon.

**Decision (the user).** The nets sit 1.5 to 2 km off the checkpoints; a net wakes when the gang
comes within about 1 km of it, half that flying low; the radio calls "SPOTTED"; a pursuer more than
about 3 km from its net breaks off and flies back. Every figure is a tune, retuned after the run.

**Approach.** Recon-only tunes for the nets' placement and detection; a leash on the AI's pursuit;
the HUD's radio line for the warning; the checkpoint at ground level with its ceiling as before.

**Verify.** A seeded suite flying the checkpoints on the deck reaches the end unengaged; the user.

## G93 ☑ The client escort: the hull in danger, either win, "No gasbag lost"

**Landed.** The hull could always be downed; the raiders were drawn off it. Each step a raider took a gang plane on its
tail before its torpedo run (`ZvzBotObjective.Pick`'s pursuer rule), so a gang flying among the raiders kept every
torpedo in its pylon. The user's E54 escort (C2, `multiplayer1zep`, the game log of that evening) shows it: the raiders
flip between "torpedoes a gas bag" and "turns on its pursuer" for 162 s and launch three torpedoes, and no gas bag is lost.
Left alone the hull falls: a live `--career-seed=9` escort on C3 with the gang held 6 km off (a temporary hook, not kept)
loses `cargozep1` to torpedoes after 114.5 s of its 240, and the same with the wingman left free. `Pick` now takes
`pressTorpedo`, and `Opposition.StepRaiders` passes it on a client defence and an escort: a raider with a torpedo ready goes
for the nearest gas bag past any pursuer, and between launches turns on its pursuer as before. The base defence and
Zeppelin vs Zeppelin keep the old order (orchestrator default, open to the user). The either-win was already built
(`ObjectiveKind.EscortHull`: 4 minutes with the hull flying, or every raider of both waves down, whichever first; the
hull lost before it fails the job), so the escort's win is unchanged; `career-escort` already flew each way of winning
and the loss. The client defence has no clock: it is won with every raider down, so evading never wins it (the user keeps
it so: only the escort has the clock), and the same
torpedo press now applies to its raiders. The bonus reads "no gasbag lost" (`CareerBriefing.Bonus`); it suits only the
escort and the client defence, both of which judge it on a gas bag lost, so the label changed for both and the cargo raid
never shows it. The engine harness cannot measure hits on the hull: a moved physics body misses the space queries inside
one frame (the `zeppelin-damage` suite's INSTR-13), so a suite flight of 240 s there left every pool at full health while
the live run brought the hull down. The suites check the targeting instead. `career-escort` and `career-client-defence`
each add a flight that puts the captain on a raider's tail inside its attack range, and the raider, its torpedo ready,
holds a gas bag (fails with the press off: the raider takes P1). Unit test
`APressedTorpedoRunTakesAGasBagPastAPursuer`; `CareerEscortTests` checks the label. No captures: nothing drawn changes but
the bonus's words. Files: `ZvzBotObjective.cs`, `Opposition.cs`, `CareerBriefing.cs`, `CareerTunes.cs` (comment),
`CareerSuites.cs`, `ZvzBotObjectiveTests.cs`, `CareerEscortTests.cs`, `docs/career-mode.md`,
`docs/architecture/Flight.md`, `docs/architecture/Session.md`.

**Verified.** The complete battery on the plan branch (Verification commit 27f6940e4) passed: units 10395/0, engine suites 585/0 with engine errors clean, goldens 13 hash-identical. The look and the feel at the controls are judged in E54's next run.

**Original approach (kept for reference).**

**Goal.** The escorted zeppelin can be shot down, so an escort cannot be won by evading. The win is
either the hull alive for 4 minutes or the escort's fighters down, not both. The bonus reads "No
gasbag lost", not "No transport lost".

**Evidence (confidence: lead-only).** E54 note 7: an escort won without a shot.

**Decision (the user).** Whichever is met first wins and ends the sortie; the hull lost before
either fails it.

**Approach.** Find why the enemy cannot down the hull (targeting or damage); make the objectives an
either; rename the bonus.

**Verify.** A suite where the enemy downs an unescorted hull, and one each way of winning; the user.

## G94 ☑ THE JOB's lines do not overlap

**Landed.** The story's type (the Note rung, 11 units) is already the smallest the renderer fits a block to
(`ComposedBoardView.MinBlockPoints`), so the old box, the room the lines left above fixed gauges, could not shrink it and
the prose ran under "Until day". THE JOB now lays out in turn (`CareerContractsSpread.Flow`): the story's box is its
estimated wrap (`CareerLogbookChrome.WordRows`, a word-by-word wrap at 0.52 of the type's size a glyph), its lines start
under it, the sides' gauges under them, and a pick's points and terms follow, never above their old top, so a short
story leaves them where they were. The estimate is held to the real face by the new `career-story-fit` engine suite
(`CareerStoryFitSuites.cs`): a story for every employer's job against each enemy over each chapter's port, wrapped at
720p and 1440p, never draws past its box (the widest mean glyph measures 0.50, the closest story 1.6 units inside its
box). The unit test `TheJobsLines_NeverOverlap_UnderTheLongestStoryInThePool_PickedOrTaken` checks every right-page line's
box against the others for the longest nation patrol or client defence story, picked and taken. `career:contracts-story`
poses Hollywood's longest story taken with its bonuses and its points on the fee. Captures in `.scratchKeep/g94/`:
`contracts-story-before.png` (the last prose line touching "Until day 5" at 1080p) and `contracts-story-after.png`.
Residual: a pick with the longest story, five lines under it and both sides can push the terms' last line to the foot
plaques; the test's longest case stays clear. Files: `CareerContractsSpread.cs`, `CareerLogbookChrome.cs`,
`OriginalLogbookScreen.cs` (the pose), `CareerStoryFitSuites.cs`, `OriginalLogbookTests.cs`, `docs/architecture/UI.md`,
`docs/org/menu-inventory.md`.

**Verified.** The complete battery on the plan branch (Verification commit 27f6940e4) passed: units 10395/0, engine suites 585/0 with engine errors clean, goldens 13 hash-identical. The look and the feel at the controls are judged in E54's next run.

**Original approach (kept for reference).**

**Goal.** On THE JOB the story prose and the "Until day ..." line never overlap, whatever the prose's
length; the page has room below.

**Evidence (confidence: lead-only).** E54 note 8
(`Screenshots/crimsonskies_2026-12-05_21-24-53-830.png`): a strike's prose runs under "Until day 61;
bright; Over the Mojave desert."

**Approach.** Lay THE JOB's lines out in sequence from the prose's measured height, as F72 did for
the orders slip.

**Verify.** A logbook test that no two lines' boxes intersect for the longest prose in the pool.
