# Career mode, phase 6: Legends and co-op

**ACTIVE PLAN** (written 2026-11-28). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan delivers phase 6 of the career mode designed in [`career-mode.md`](career-mode.md#roadmap),
on top of phases 1 to 5 (PLAN-career-loop, PLAN-career-wingmen-market,
PLAN-career-zeppelin-travel, PLAN-career-full-board and PLAN-career-living-sky, all closed) on the
career branch `ccr-8016035e-a2d0lf`. It covers four things. The original's 24 story missions become
five Legends acts on the career's calendar, flown by the gang's own captain and wingman for pay, fame,
standing and five unique planes. Co-op guests join the host's career in the wingman seats. A career
is started with options: starting region and position, economy, pilot death and second chances.
Ironman makes every result stand and lets the captain die. The career is a remake-only feature:
nothing in it is a decode, and every number is a tune.

Out of scope: retirement and its endings (decision 20), guest access to the hangar, market and crew
(decision 13, a later step the host grants), alliances between pirate gangs, more lore factions, the
smuggling run, recon, rescue and the air race wager (decision 1). This plan draws no `backlog`
issues. Its substance is the design doc, the phase 6 grilling (`.scratch/career-p6/grilling.md`
in the career worktree), and a read-only code survey at 736ab5f40 (below, "What the code has today").

This plan starts on top of phase 5's landed code; phases 2 to 5 owe only their at-the-controls
batches, and their verdicts may land fixes on the career branch while this plan runs.

## Milestone goal

- A new career is started with its options: any of the five regions, one of three starting
  positions, an economy setting, pilot death and second chances, and Ironman. The options are saved
  with the career and shown in its roster slot.
- The five Legends acts sit on the calendar in story order, one every six weeks from week 4, with
  a warning two weeks ahead on the bridge and the map. A zeppelin in the act's region on its date
  starts the act; a missed date skips it.
- An act's missions are flown in order with the gang's captain in any gang plane and a gang wingman
  in the mission's authored seat. A met mission pays a fee and fame and moves standing; a failed one
  waits for a retry after repair days. Five story planes join the hangar when their mission is met.
- Up to three co-op guests join the host's career. In a contract a guest takes an AI wingman's seat
  and plane; in an act guests join as the campaign's co-op does, in hangar spares the host picks.
- With second chances on, a failed sortie offers to fly it again from launch. Ironman saves the
  launch, counts a quit as a failure, allows no restart, and a captain killed ends the career.

**The story missions run as authored.** A Legends act adds the calendar, the gang's seats, the pay
and the salvage around the original's missions; it adds no planes to a mission, scales no enemy and
edits no objective script, so the authored balance holds (decision 7).

## Decisions (2026-11-28)

From the phase 6 grilling, answers verbatim in `.scratch/career-p6/grilling.md`. This table is the
authority when the prose below contradicts itself.

| # | Question | Decision |
|---|---|---|
| 1 | What phase 6 covers | **All four, one plan**: Legends acts, co-op guests, career options, Ironman. The smuggling run, recon, rescue and the air race wager stay out |
| 2 | How an act gets onto the calendar | **Fixed dates, 6 weeks apart**: act 1 opens in week 4, then weeks 10, 16, 22, 28; the warning shows 2 weeks ahead. Tunes |
| 3 | A failed Legends mission | **Retry after repair days**: the act waits on that mission; repair and rest cost days and money; a failure pays nothing; giving up skips the rest of the act |
| 4 | How an act pays | **A fee per mission, rising by act**: each mission met pays a fixed fee above the best board contract of the act's threat; fame per mission and a bonus at the act's end. Tunes |
| 5 | (Correction) | My question named "Red Skulls", which do not exist. The user: "There are no red skulls. Do we have the British as faction?" They do: `british`, a foreign nation faction |
| 6 | Legends and the living sky | **Standing moves, heat does not**: a met mission moves its story employer +10 and target -6 like a contract; no heat, no rivals. The user: "But on some missions the fortune hunters fly for themselves. So no employer faction for those missions". The plan lists all 24 missions' sides for the user to check |
| 7 | Who flies a Legends mission | **Authored seats only**: the captain in any gang plane, plus one gang wingman (skills, plane, stored damage) where the mission authors the seat; eight missions are solo |
| 8 | Which story planes the gang keeps | **Both kinds**: the planes the story swaps the pilot into and the campaign's named reward planes join the hangar once their mission is met; nothing else gives them |
| 9 | The career's clock during an act | **Paydays run, the rest waits**: the weekly bill charges; events and attacks on the zeppelin are held until the act ends, then come due; travel is locked to the act's region |
| 10 | Guests in a Legends mission | **As campaign co-op does**: up to three guests join as extra planes; the gang's AI wingman keeps the authored seat; the campaign co-op code runs unchanged |
| 11 | A guest's plane | **The host assigns it**: in a contract a guest takes an AI wingman's seat and plane from the host's flight orders; in an act the host picks a hangar spare for each guest, and a guest left without one flies the campaign co-op's stock plane on loan |
| 12 | The relaunch in a Legends mission | **No relaunch in acts**: the captain going down fails the mission (decision 3); a downed guest spectates. Contracts keep the relaunch for the captain and each guest |
| 13 | What a guest sees between sorties | **The co-op lobby** and a short result after a sortie. The user: "For now later they should have some way to interact with hangar, market, crew... Host decides if they may access that." Out of scope here |
| 14 | Which options to build | **Starting region and position, economy, pilot death, second chances**, plus Ironman. The user: "Second chances should offer a restart dialog when a mission fails." |
| 15 | The starting positions | **Debt-ridden** as today (6,000 cash, 25,000 debt). **Privateer**: 3,000 cash, no debt, a letter of marque from the starting region's nation (standing 40 with it, heat decays twice as fast). **Notorious**: 40,000 cash, no debt, heat 60, standing -30 with every map nation. Tunes |
| 16 | A far start against the act dates | **Story order, fixed dates**: a far start travels early or skips act 1 |
| 17 | The economy setting | **A quarter either way**: Generous fees x1.25 and costs x0.8; Harsh fees x0.8 and costs x1.25; starting cash and debt are not scaled. Tunes |
| 18 | Quitting mid-sortie under Ironman | **A failed sortie**: the launch is saved; a quit or crash counts as failed: no fee, the contract lost, ammunition spent, planes keep their launch damage, no one hurt |
| 19 | The captain's death | **Pilot death governs everyone**: under Ironman a captain's Killed roll stands and ends the career with a final debrief; Pilot death Off spares everyone, the captain included; without Ironman the captain is never killed |
| 20 | Retirement | **Later**: retirement and its endings are a later item |
| 21 | Which sorties offer the restart | **Every sortie**: contracts, base defences (the collectors' fall included) and Legends missions. Second chances defaults On; Ironman forces it Off |

## ⚠ Read this before implementing anything

The survey found six places where the design and the code disagree, or where the code holds a
fact the design does not. The decisions settle the first two; the rest are traps each item names.

### ⚠ Design against code

| # | The design says | The code does | This plan |
|---|---|---|---|
| 1 | Co-op guests "fill those seats" a Legends mission authors (`career-mode.md` "Legends") | Campaign co-op adds guests as extra human seats after the host, beside `wingman_1` (`UI/Menu/NetPlayFeature.cs:354-374`, `Launch/SeatFields.cs:60-97`) | Decision 10: guests join as campaign co-op does |
| 2 | Ironman is "one save slot" | One JSON per career with a `.json.bak` that Load falls back to (`Session/Career/CareerStore.cs:557-573`); the pause-menu restart restores a pre-flight snapshot (`Launch/Launcher.cs:2169`, `:2243-2249`, `UI/Menu/CareerFeature.cs:358-365`); nothing is saved at launch | A2: a saved launch, no restore, no restart. The `.bak` stays as crash protection only |
| 3 | "When an authored mission swaps the pilot into a new aeroplane, the gang keeps that plane" | The three swap planes are the same airframes as three of the five named reward planes: CM02's Balmoral (967) is Jumping Jane, CM07's Bloodhawk (965) is Blue Streak, CM19's Warhawk (966) is Accipiter Annie (`Session/Roster/AirframeSwap.cs:69-71`, `Session/Campaign/CampaignProgression.cs:97-108`, airframe order `Mech3/InstantAction.cs:62-63`) | A4: five planes in all, one per mission, never two for the same mission |
| 4 | Options scale fees, prices and upkeep per career | Tunes are never saved; a loaded career runs on `CareerTunes.Default` (`CareerState.cs:91-92`, `CareerTunes.cs:24-25`), and the director reads `CareerTunes.Default` directly (`CareerDirector.cs:486`, `:2093`, `:2403`) | A1: the options are saved and rebuild the career's tunes on load; every `CareerTunes.Default` read in flight goes through the career's tunes |
| 5 | Any of five starting regions | Every career moors at `_ports[0]`, `CareerPorts.Start`, Kapuai on C3 (`CareerState.cs:80`, `CareerPorts.cs:30-48`), and the start port keeps the career seed, not a derived one (`CareerPorts.cs:64-65`) | A1: a different start must not move Kapuai's board: every pinned seed starts in Kapuai |
| 6 | Legends pay "its pay" | The original pays cash rewards at six missions and gates every reward, planes included, on an objective bit newly set (`CampaignProgression.cs:91-108`) | Decision 4 replaces the cash with the career's fee; A4 keeps the original's objective gate for the planes |

### Confidence

| Confidence | Items | What that means for you |
|---|---|---|
| **Traced to an exact mechanism in code** | the seams in every item's Evidence (survey at 736ab5f40) | Confirm the line, then build. |
| **Direction sound, magnitude a judgement call** | none measured | |
| **Leads only** | every number and rule from the design and the grilling; the co-op transport of a generated sortie (B13) | Every fee, date and scale is a tune: propose it, mark it "provisional, user to confirm", and record it in the item's Landed section. B13 begins with a measurement of what a guest needs to build the host's generated sortie. |

**⚠ Worktree hazard.** `git stash` is repo-global and shared across worktrees, never use it in a
worktree session here; use a local commit or a file copy.

## What the code has today

Survey of the career worktree at 736ab5f40 (paths under `CSVM/src/` unless they start `docs/` or
`CSVM.Tests/`).

**The story campaign.**
- `CampaignSequence` reads `cm_sequence` into 24 flat `CampaignMission(Seq, Desc, Campaign, Mission,
  Area, Wingman)` entries with no branches (`Mech3/CampaignSequence.cs:11-38`, `:46-144`).
- The cabin's FLY MISSION calls `StartCampaignFromMenu` (`Launch/Launcher.cs:2149-2159`):
  `_net.TakeCoopLaunch`, then `SessionSpec.FromCampaign` (`Launch/Spec/SessionSpec.cs:2248-2272`),
  which sets `CampaignProfile`, `CampaignMissionSeq`, `CampaignWingman` and `Coop=true`.
- `CampaignDirector.ResolveSpec` maps the seq to the chapter and mission folders
  (`Session/Campaign/CampaignDirector.cs:302-318`); `ResolveSeatedPlane` seats the profile's plane on
  a CLI launch (`:325-356`); `TryCreate` loads the profile and the objective script (`:399-458`).
  With `CampaignProfile == ""` (the co-op guest path, `:408-417`) a director runs with no store and
  keeps its result in memory.
- One wingman seat, the roster block `wingman_1` (`CampaignDirector.cs:43`), offered when
  `cm_sequence[seq].wingman` is set (`BindWingman` `:1224-1242`, `BindHostWingman` `:1247-1270`). The
  profile swaps in only the airframe node and fit (`CampaignRosterPlan.Build`, `:562`); who flies it
  is the mission's `aiv.zrd`. Code 968 removes `bswingman_1` (`:60-61`, `:1544`).
- Mid-mission swaps are CALLBACK 965, 966 and 967 (`Session/Roster/AirframeSwap.cs:6-17`, `:69-71`),
  rebuilding the player's own rig.
- The mission reward table (`CampaignProgression.cs:97-108`), keyed by the 1-based mission ordinal,
  gated on the objective bit newly set.
- A downed player in campaign co-op spectates (`CampaignDirector.cs:1034-1056`).

**The career sortie.**
- `StartCareerFromMenu` (`Launcher.cs:2164-2177`) builds the spec from `CareerDirector.SortieOf`
  (`Session/Career/CareerDirector.cs:545-582`), a `CareerSortieSpec` (`SessionSpec.cs:137-141`)
  whose seats are `CareerSeatSpec`s (build, zone damage, fit, pilot skills; `:161-168`).
- `SessionSpec.FromCareer` nulls the campaign fields (`WorldSpec.WithCareer`), sets `Coop=false`,
  and forces `Mission="IA1"`, as `WithCareerChapter` does, so no campaign script runs. The career's
  launch fields (`CareerSeed`, `CareerWingmanSkill`, `CareerSortie`, `Career`) live on `WorldSpec`.
- `CareerDirector.TryCreate` (`CareerDirector.cs:690`) generates a `MissionSpec`
  (`Session/Career/MissionSpec.cs:118`) from the contract; the result reaches `EndCareerSortie`
  (`Launcher.cs:2186`).

**Co-op.**
- `NetPlayFeature.IsCoopHost`/`IsCoopGuest` (`UI/Menu/NetPlayFeature.cs:280-285`). A guest seat is a
  `CoopGuest(Peer, Slot, Ready, Airframe, Fit, Name, Left, Plane, Build, Voice, Local)` (`:31-33`);
  `CoopGuests` (`:354-374`) numbers slots after the host's seats and takes each plane from the host's
  hangar through `CoopPlanePool.Resolve` (`Session/Campaign/CoopPlanePool.cs:6-31`), a stock
  Devastator when it runs out.
- `NetFlight.TakeCoopLaunch` (`Launch/NetFlight.cs:300-322`) builds the roster with
  `SeatFields.CoopLaunchField` and sends the seat fits, builds, the wingman and the persist log.
  The wingman travels as `CoopWingmanMessage` (an airframe byte and a `CoopFit`), so a wingman's
  build, damage and skills are not carried.
- Restart goes through the co-op door (`NetFlight.cs:342-360`).
- The career path has no net hookup: `StartCareerFromMenu` never calls `TakeCoopLaunch`, and no
  `Net/` or `Launch/*Net*` file mentions the career.

**Career start, options and saving.**
- The roster page asks only for the gang's name (`UI/Menu/Original/OriginalCareerScreen.cs:724-726`,
  `:1151`; `CareerFeature.NameRefusal`, `UI/Menu/CareerFeature.cs:79-96`). `CareerFeature.Start`
  (`:100-113`) uses `CareerTunes.Default` and `CareerState.New` (`CareerState.cs:426-453`).
- `CareerTunes` (`CareerTunes.cs:13-35`) is an init-only bag: `StartingCash` 6000, `StartingDebt`
  25000, `ThreatFloors` per region (`:600-606`), fame tunes (`:990-1004`), `HeatDecayPerWeek` (read at
  `CareerState.cs:2553`).
- One JSON per career at `user://Careers/<name>.json` (`CareerStore.cs:12-18`, `:48`), atomic, with
  a `.json.bak` copy and fallback (`:557-573`). Every page action saves (`CareerFeature.cs:375-393`);
  `CompleteSortie` saves at once (`:222-233`).

**Injury and the end of a career.**
- `InjuryAtDown` (`CareerDirector.cs:2401-2410`) calls `CareerState.InjuryOf`, which turns a captain's
  Killed into BadlyHurt (`CareerState.cs:1979-1992`); `ApplyInjury` repeats it (`:2275-2279`).
- `RelaunchRefusal` (`CareerDirector.cs:850-856`); `CaptainDown` (`:2071-2096`).
- `Finished` (`CareerState.cs:179`) is set only when the collectors win with the hull down
  (`:2095-2106`); the bridge shows it (`OriginalCareerScreen.cs:2052-2057`); `CareerFeature.Change`
  refuses every action on a finished career (`CareerFeature.cs:375-393`).

**The calendar.**
- `Day` (`CareerState.cs:89`), `Week` (`:261`), `NextPayday` (`:264`), `CareerEventKind` (`:11-30`),
  `NextEvent()` (`:791-824`), `SkipToNextEvent` (`:827`), the private `AdvanceDays` loop
  (`:2426-2466`; payday, law, hunt, event rolls). `PendingEvent` blocks `AdvanceDays` (`:510-516`),
  `TripQuote` (`:550-553`), `Accept` (`:902`), `TakeEventSortie` (`:980`), `CareerFeature.Wait`
  (`CareerFeature.cs:139-148`) and the bridge's WAIT and EVENT rows (`OriginalCareerScreen.cs:737`,
  `:748`).
- The bridge is `ComposeBridge` (`OriginalCareerScreen.cs:2020-2060`); the map's status lines and
  port tag are `ComposeMap` (`:2861-2875`) and `PortTag` (`:1860`).

**Not checked by the survey:** GameSession's `OnCampaignMissionEnded` and how `CampaignProgression`
writes a result; the `CareerStore` read code past the version and `Finished` fields; the 16-of-24
wingman count against the shipped `cm_sequence` (it comes from `docs/formats/campaign-missions.md`).

### The 24 missions

From `docs/formats/campaign-missions.md:34-59` and the reward table. The sides are filled by A4 from
each mission's briefing and checked by the user (decision 6); a mission where the Fortune Hunters
fly for themselves has no employer.

| CM | Act | Folder | Name | Wingman seat | Plane kept | Employer | Target |
|---|---|---|---|---|---|---|---|
| CM01 | Hawaii | C3/M01 | The Lost Treasure of Sir Francis Drake | yes | | <TODO: A4> | <TODO: A4> |
| CM02 | Hawaii | C3/M05 | The Great British Bomber Heist | no | Jumping Jane (Balmoral, swap 967) | <TODO: A4> | British |
| CM03 | Hawaii | C3/M02 | Nathan Zachary & The Secret Invasion | yes | | <TODO: A4> | <TODO: A4> |
| CM04 | Hawaii | C3/M03 | Nathan Zachary & The Sinister Sub | yes | | <TODO: A4> | <TODO: A4> |
| CM05 | Hawaii | C3/M04 | The Union Jack's Revenge | yes | | <TODO: A4> | <TODO: A4> |
| CM06 | Northwest | C1C/M01 | Nathan Zachary & The Red Menace | no | | <TODO: A4> | <TODO: A4> |
| CM07 | Northwest | C1/M02 | Nathan Zachary & The Pilfered Prototype | no | Blue Streak (Bloodhawk, swap 965) | <TODO: A4> | <TODO: A4> |
| CM08 | Northwest | C1B/M03 | Nathan Zachary & The Petrol Pit | yes | | <TODO: A4> | <TODO: A4> |
| CM09 | Northwest | C1/M04 | Peril for Paladin Blake | yes | | <TODO: A4> | <TODO: A4> |
| CM10 | Northwest | C1/M05 | Nathan Zachary & Mercy's Errand | yes | | <TODO: A4> | <TODO: A4> |
| CM11 | Hollywood | C2/M02 | Nathan Zachary & The Stolen Starlet | yes | | <TODO: A4> | <TODO: A4> |
| CM12 | Hollywood | C2/M01 | The Great Plane Robbery | yes | | <TODO: A4> | <TODO: A4> |
| CM13 | Hollywood | C2/M03 | Nathan Zachary & The Nefarious Trap | yes | Red Hot Spender (Fury) | <TODO: A4> | <TODO: A4> |
| CM14 | Hollywood | C2B/M04 | Nathan Zachary & The Clash of Dreadnaughts | yes | | <TODO: A4> | <TODO: A4> |
| CM15 | Hollywood | C2/M05 | The Fight for the FIGAROA | yes | | <TODO: A4> | <TODO: A4> |
| CM16 | Colorado | C4/M01 | Raid on the Rocky Express | no | | <TODO: A4> | <TODO: A4> |
| CM17 | Colorado | C4/M02 | Nathan Zachary & The Pirate's Duel | no | Minx (Autogyro) | <TODO: A4> | <TODO: A4> |
| CM18 | Colorado | C4/M03 | Deceit at Devil's Horn | no | | <TODO: A4> | <TODO: A4> |
| CM19 | Colorado | C4/M04 | Rescue the Black Swan | no | Accipiter Annie (Warhawk, swap 966) | <TODO: A4> | <TODO: A4> |
| CM20 | Colorado | C4/M05 | Nathan Zachary & The Unholy Alliance | yes | | <TODO: A4> | <TODO: A4> |
| CM21 | Manhattan | C5/M01 | Death on the Docks | no | | <TODO: A4> | <TODO: A4> |
| CM22 | Manhattan | C5/M02 | Nathan Zachary & The Runaway Witness | yes | | <TODO: A4> | <TODO: A4> |
| CM23 | Manhattan | C5/M03 | Nathan Zachary & The Criminal Exodus | yes | | <TODO: A4> | <TODO: A4> |
| CM24 | Manhattan | C5/M04 | Battle over Broadway | yes | | <TODO: A4> | <TODO: A4> |

The airframe names follow the reward table's airframe index in Instant Action's plane order
(`Mech3/InstantAction.cs:62-63`: 0 Autogyro, 2 Balmoral, 3 Bloodhawk, 7 Fury, 10 Warhawk).
<TODO: A4 confirms that index is the reward table's airframe index.> Act 2 (Northwest) spans
chapters C1, C1B and C1C and act 3 (Hollywood) C2 and C2B (`campaign-missions.md:24-26`), so an act's
region is a map region, not one chapter.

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

### Wave A, the career's state (engine-free)

1. ☑ Career options: saved with the career, the tunes rebuilt from them, starting region and position, economy, pilot death
2. ☑ Ironman and second chances: the saved launch, a quit as a failure, the captain's death, the restart rule
3. ☑ The Legends calendar: five acts, the warning, starting, skipping, retrying and giving up an act
4. ☑ Legends rewards: the fee, fame, standing by the story's sides, and the five planes

### Wave B, in flight

11. ☑ The Legends launch: a story mission flown by the gang's captain and wingman, its result back to the career
12. ☑ The restart dialog on a failed sortie
13. ☑ Co-op guests in contracts: the career over the net session, guests in AI wingmen's seats, their relaunch
14. ☑ Co-op guests in Legends: campaign co-op seats in hangar spares

### Wave C, the pages

21. ☑ The new-career page's options and the roster slot
22. ☑ Legends on the bridge and the map, the act's mission page and its debrief
23. ☑ Co-op on the career pages: the host's guest seats and the guests' result

### Wave E, the playtest notes

41. ☑ The hold on its own logbook page, behind a bookmark on the right
42. ☑ A captive's faction on the crew page
43. ☑ Timeline days that wrap instead of scrolling
44. ☑ The UI copy rule, its sweep, and the four named texts
45. ☑ The loadout's hardpoint fields: click to open, hover inert, the controller's moves and glyphs
46. ☑ The zeppelin gliding along its route on the chart
47. ☑ The page flip showing the real pages
48. ☑ The way out after the primary: a map-edge waypoint where no zeppelin is near
49. ☑ Ground defence that can be won
50. ☑ The enemy factions a career meets
51. ☑ Wingmen that shoot enemies down and stay airborne

### Wave F, the second playtest notes

52. ☑ Wingmen on Engage leave the side's own ground targets alone
53. ☑ Gun ammunition kept between sorties
54. ☑ The salvage page scrolls
55. ☑ The briefing as the employer's prose, with only revealed bonus objectives and the terms bought
56. ☑ The market's focus after BUY ALL, SELL ALL and Back
57. ☑ The Devastator's .30 silenced by a nose hit
58. ☑ Part damage as a chance that rises with the zone's lost structure

### Wave G, the co-op playtest notes

59. ☑ A Legends act starts in co-op: the guest can ready
60. ☑ The guest flies on after the goal is reached, with no black screen
61. ☑ The guest sees the way out
62. ☑ The guest spawns in its wingman slot, clear of the captain and the enemies
63. ☑ A borrowed zeppelin shows its mission's state on every machine
64. ☑ The guest sees the cutscenes, and no plane hangs in the air through them
65. ☑ Zeppelins fly at their route's height
66. ☑ An empty ammunition line greyed on the chit
67. ☑ A HANGAR button on the hold's page
68. ☑ A co-op guest browses the host's career, read-only
69. ☑ A co-op guest's debrief, its own plane first
70. ☑ The guest's debrief chart shows the host's pencil and stamps

### Wave D, the controls

31. ◐ The at-the-controls batch

## Dependency and parallelism notes

A1 blocks every other item (they read the options and the career's tunes). A2 needs A1 (Ironman and
second chances are options). A3 needs A1 (the starting region). A4 needs A3. B11 needs A3 and A4.
B12 needs A2 and, for the Legends case, B11. B13 needs A1 only; it is the largest unknown and can run
beside A2 to A4 with stated file ownership. B14 needs B11 and B13. C21 needs A1 and A2; C22 needs A3,
A4 and B11; C23 needs B13 and B14. D31 comes last.

⚠ **No new draw may move an existing roll.** The suites pin `--career-seed=` sorties by job
(`Testing/CareerSuites.cs`: patrol 14136 and 10, strike 70, bounty 3, duel 129, client defence 662
and 38, assault 32, cargo raid 47, escort 9, ground defence 51, ambush 46), all from a Kapuai start on
default options. A1's defaults must leave every pinned seed's job, threat and seed as they are, and
any new draw goes on a new stream.

File contention: `CareerState.cs`, `CareerTunes.cs` and `CareerStore.cs` are touched by every A item
(run them one at a time, A1 first); `Launch/Launcher.cs` and `Launch/Spec/SessionSpec.cs` by B11, B12
and B13; `CampaignDirector.cs` by B11 and B14; `OriginalCareerScreen.cs` by every C item.

**Per-item file ownership** (paths under `CSVM/src/Session/Career/` unless named; "new" is a new
file the item owns alone):

| Item | Writes | Shares with |
|---|---|---|
| A1 | new `CareerOptions.cs`; `CareerState.cs` (`New` from options, the start port), `CareerTunes.cs` (scaled tunes), `CareerStore.cs`, `CareerDirector.cs` (the `CareerTunes.Default` reads), `UI/Menu/CareerFeature.cs` (`Start`) | every A item |
| A2 | `CareerState.cs` (the launch marker, `InjuryOf`, `ApplyInjury`, `Finished` by death), `CareerStore.cs`, `UI/Menu/CareerFeature.cs` (`Snapshot`/`Restore` refused), `Launch/Launcher.cs` (the pause-menu restart) | A1, B12 |
| A3 | new `Legends.cs`, new `CSVM/data/career_legends.json`; `CareerState.cs` (`CareerEventKind`, `NextEvent`, the `AdvanceDays` loop, `TripQuote`, `Accept`), `CareerStore.cs`, `CareerTunes.cs` | A4 |
| A4 | `Legends.cs`, `CSVM/data/career_legends.json` (sides, fees, planes), `CareerState.cs` (`CompleteSortie` for an act mission), `Standing.cs` only if `Weigh` needs a no-employer case | A3 |
| B11 | `Launch/Launcher.cs`, `Launch/Spec/SessionSpec.cs` (a Legends spec: the campaign seq and the career seats), `Session/Campaign/CampaignDirector.cs` (career seats in `BindWingman`, the result routed to the career, the swap reported), `CareerDirector.cs` or a new `LegendsDirector.cs`, `Testing/CareerSuites.cs` | B12, B14 |
| B12 | `Launch/Launcher.cs`, the debrief or a new dialog under `UI/Campaign/`, `UI/Menu/CareerFeature.cs` | A2 |
| B13 | `Launch/NetFlight.cs`, `Launch/SeatFields.cs`, `UI/Menu/NetPlayFeature.cs`, `Launch/Launcher.cs`, `Launch/Spec/SessionSpec.cs`, `CareerDirector.cs` (guest seats, their relaunch and results), `SortieResult.cs`, `Testing/` net suites | B11 on `Launcher.cs`/`SessionSpec.cs` |
| B14 | `Session/Campaign/CampaignDirector.cs`, `Session/Campaign/CoopPlanePool.cs` (the gang's spares), `UI/Menu/NetPlayFeature.cs` | B11, B13 |
| C21 | `UI/Menu/Original/OriginalCareerScreen.cs`, `UI/Menu/CareerFeature.cs` | every C item |
| C22 | `UI/Menu/Original/OriginalCareerScreen.cs`, `UI/Campaign/CareerDebriefPage.cs`, `UI/Campaign/CareerSortiePages.cs` | every C item |
| C23 | `UI/Menu/Original/OriginalCareerScreen.cs`, `UI/Menu/NetPlayFeature.cs`, the co-op lobby page | every C item |

---

# Wave A, the career's state

## A1 ☑ Career options: saved with the career, the tunes rebuilt from them, starting region and position, economy, pilot death

**Landed.** `CareerOptions` (region, position, economy, pilot death, second chances, Ironman) is
saved as an optional `options` object, written only when it differs from the defaults; a save
without it, or missing a key, loads the default. `CareerTunes` is a record and `CareerTunes.For`
derives a career's tunes from its options; `CareerState.Restore` re-derives them on load. The
position sets starting cash and debt and a Privateer's doubled heat decay. The economy sets
`FeeScale` (applied inside the board's fee roll, so the debrief pays what the board shows) and
`CostScale` (inside `Market.BuyPrice` and `Workshop.RepairPrice`), and scales the costs the tunes
hold: upkeep and its per-level share, upgrades, gas cells, fuel, the ferry fee and the law fee.
Wages, hire fees, sale prices, ransoms, event cash and the arrears penalty are not scaled. Pilot
death off folds each Killed chance into BadlyHurt, wingmen included; flight reads it through
`CareerSortieSpec.PilotDeath`. Each region's start port is data: a `regionStart` flag on one
`career_ports.json` row per region (Kapuai, Neah Bay, Hollywood, Sky Haven, Manhattan, the user's
choice), and only the mooring moves, so Kapuai keeps the career seed. Privateer
takes standing 40 with the start port's nation; Notorious heat 60 and standing -30 with every
port-owning nation. The director's and `Relaunch`'s `CareerTunes.Default` reads go through the
career's tunes; flight timing, footprint, ordnance and skill reads stay on Default until an option
first touches them. Ironman forcing second chances off (decision 21) is not enforced here; A2 and
C21 own it.

**Verified.** `CareerOptionsTests` (24): the 12 pinned seeds' first offers under default options, a
Colorado start leaving Kapuai's board identical, each position, each region's one start port and its
threat floor, Generous and Harsh on a fee, a repair bill and the upkeep, pilot death off never
Killed, pilot death through `SortieOf`, the store round trip and an older save. Agent run on lc-a1:
-Filter career passed (units 9819, engine 29, goldens 14). The complete battery at 01c15b638
passed in 432.5 s: units 9820 passed, 6 skipped; engine 619 passed, 3 skipped, engine errors
clean; goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** A career is created with a set of options that is saved in its file, survives a reload,
and decides its tunes: where it starts, what it starts with, how fees and costs scale, and whether
anyone can die. A career with the default options plays exactly as today's.

**Evidence (confidence: traced for the seams, lead-only for every number).** Decisions 14, 15, 16,
17, 19. Design against code rows 4 and 5. Tunes are never saved (`CareerState.cs:91-92`,
`CareerTunes.cs:24-25`); the director reads `CareerTunes.Default` (`CareerDirector.cs:486`, `:2093`,
`:2403`). The start port is `_ports[0]` (`CareerState.cs:80`) with the career seed
(`CareerPorts.cs:64-65`). Heat decay is `Tunes.HeatDecayPerWeek` (`CareerState.cs:2553`). Killed
becomes BadlyHurt for the captain at `CareerState.cs:1979-1992` and `:2275-2279`.

**Approach.**
- A new `CareerOptions` record: starting region (one of the five), starting position (Debt-ridden,
  Privateer, Notorious), economy (Generous, Standard, Harsh), pilot death (on by default), second
  chances (on by default), Ironman (off by default). Saved as an optional object; a save without it
  loads as the defaults.
- `CareerTunes` gains a way to derive the career's tunes from the options (economy scales fees by
  1.25 or 0.8 and costs by 0.8 or 1.25; starting cash and debt unscaled; Privateer doubles
  `HeatDecayPerWeek`). The loaded career keeps its derived tunes, and every `CareerTunes.Default`
  read in the director goes through the career's tunes (carried on `CareerSortieSpec` where flight
  needs it).
- `CareerState.New` takes the options: the starting region's start port (<TODO: which port of each
  region is its start; Kapuai stays Hawaii's>), the position's cash, debt, heat and standing
  (Privateer: 3,000, no debt, standing 40 with the starting region's nation; Notorious: 40,000, no
  debt, heat 60, standing -30 with every map nation).
- Pilot death off turns every Killed roll into BadlyHurt, wingmen included. The captain's Killed
  stays BadlyHurt unless Ironman is on and pilot death is on (decision 19; A2 owns the death).
- Second chances is stored here; A2 and B12 read it.

**Model recommendation.** high: every item reads it, and the draw stability is the trap.

**Verify.** Unit tests: default options leave every pinned seed's offer as it is (the
`CareerFactionsTests` pattern); each position's starting cash, debt, heat and standing; each
region's start port and its board's threat floor; Generous and Harsh scale a fee and a repair bill;
pilot death off never yields Killed; the options round-trip the store and an older save loads with
the defaults. `RunTests.ps1 -Filter career` stays green.

**⚠ Traps.** A start port other than Kapuai must not change Kapuai's seed, or a career that later
travels there sees a different board from a Kapuai start's. A scaled fee rounds; keep the rounding
in one place so the board and the debrief agree. The UI is C21.

## A2 ☑ Ironman and second chances: the saved launch, a quit as a failure, the captain's death, the restart rule

**Landed.** `CareerOptions` normalises Ironman to force second chances off (decision 21) in its
constructor and setters. Under Ironman, `Jobs.MarkLaunch` saves the launch (`Jobs.Launch`, one
`PlaneReport` per seat with every loaded round and rocket counted as fired and no damage taken,
exactly the failed sortie) as an optional `"launch"` array, written in
`Launcher.StartCareerFromMenu` before `BeginLaunch`, so it is on disk before the world builds; a
world that fails to build drops it. `CareerFeature.Open` settles a saved launch through
`Jobs.SettleLaunch` and the normal failed-sortie path (no fee, contract lost, loads spent, launch
damage, nobody hurt, the employer's standing and the sortie's days as after any failure). A
pause-menu quit under Ironman is swapped for the same saved failure (`Jobs.Counted`), even after the
primary was met; a quit on the way home after a win stands. `CareerTunes.CaptainMortal` (Ironman and
pilot death on) lets the captain's Killed roll stand: `Finished` with `CareerState.CaptainKilled`,
the captain kept on the crew, the chart's telegram and the debrief reading "The captain was killed."
`CareerSortieSpec.SecondChances` takes the pause board's Restart away and
`CareerFeature.RestartSnapshot` refuses; `Snapshot`/`Restore` themselves stay open because the refit
page's SCRAP IT and Back use them (nothing is flown during a refit). The command-line
`--career-seed=` sortie keeps Restart (it has no career save). The `.json.bak` is never offered.

**Verified.** `CareerIronmanTests` (12) and the engine suite `career-ironman` (an Ironman career in
the suite's scratch store: the launch on disk before the world builds, no Restart, a pause-menu quit
counted as the saved failure, a reopened career settling it). Agent run on lc-a2: -Filter career
passed (units 9832, engine 30, goldens 14). The complete battery at 63ddbb309 (A2 and A3 with genworld's plains D8, E9, D11 and E10) passed in 322.8 s: units 9853 passed, 6 skipped; engine 620 passed, 3 skipped, engine errors clean; goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** In an Ironman career nothing can be undone: the launch is saved, a quit or a crash counts
as a failed sortie, the pause-menu restart and the restart dialog are gone, and a captain killed
ends the career with a final debrief. With second chances off the restarts are gone too, without
the rest of Ironman.

**Evidence (confidence: traced for the seams, lead-only for the rules).** Decisions 18, 19, 21.
Design against code row 2. The pause-menu restart restores `CareerFeature.Snapshot` (`Launcher.cs:2169`,
`:2243-2249`, `CareerFeature.cs:358-365`). Nothing is saved at launch. `Finished` is set only by the
collectors (`CareerState.cs:2095-2106`).

**Approach.**
- A launch marker saved in the career at launch when Ironman is on: the contract, the seats and
  their launch damage. A load that finds the marker settles the sortie as failed (no fee, the
  contract lost, the ammunition spent, the planes at their launch damage, no injury) and clears it.
- A captain Killed under Ironman with pilot death on sets `Finished` with its own reason, read by
  the bridge and the debrief as the collectors' end is.
- Ironman or second chances off: `CareerFeature.Snapshot`/`Restore` refuse, and the pause menu
  shows no restart.
- The `.json.bak` stays as protection against a broken write and is never offered as a restore.

**Model recommendation.** high: a save rule a crash must not break.

**Verify.** Unit tests: a saved marker loads as a failed sortie with the launch damage and spent
ammunition; a captain Killed under Ironman ends the career, and under pilot death off does not;
`Restore` refuses under Ironman and under second chances off. <TODO: a suite that quits a sortie
mid-flight under Ironman and reloads, without writing `user://Careers`.>

**⚠ Traps.** No suite or test may write `user://Careers`. The marker must be written before the
sortie's world loads, or a crash during loading escapes it. A finished career's file is still
readable (living-sky decision 4).

## A3 ☑ The Legends calendar: five acts, the warning, starting, skipping, retrying and giving up an act

**Landed.** `CSVM/data/career_legends.json` lists the five acts in story order (hawaii, northwest,
hollywood, colorado, manhattan), each with its region and its missions as zero-based campaign seqs,
read strictly like `career_events.json`. `CareerState.Legends` (`Legends.cs`) holds each act's day,
outcome (Ahead, Running, Done, Skipped, GivenUp) and next mission, saved as an optional `legends`
object (an older save loads the calendar with passed days skipped). The days are tunes
(`LegendsFirstWeek` 4, `LegendsWeeksApart` 6, `LegendsWarningDays` 14): acts on days 21, 63, 105,
147 and 189, each a payday with the defaults. `NextEvent` stops at the warning and the act's day
(new kinds last in the enum, so a payday tie returns what it did before). The act opens before that
day's payday (the plan's TODO, settled provisionally while the user is away: the act first, the
event held); a zeppelin in the act's region starts it, otherwise it is skipped, and an act whose day
comes while another runs is skipped. While an act runs, `Accept`, event sorties and trips out of the
region are refused, paydays charge, and events (through the new `Jobs.Raise`) and defences
(`Jobs.RaiseDefence`, a travel ambush in `Travel`) are held and come due at the act's end; held
collectors replace any other held defence. `CompleteLegendsMission(met)` passes the sortie's days and
advances or keeps the act; `Legends.GiveUp` gives up the running act. The calendar sits behind
`CareerTunes.LegendsOn`, off until B11 and C22 land, so a career played before them is not stuck at
day 21; off, no act opens and `NextEvent` never stops for it, while the state is still saved. A
loaded career re-derives its tunes, so turning it on means flipping the default or deriving it.

**Verified.** `CareerLegendsTests` (11, with the tune on, plus a default career passing day 21 with
contracts open): the shipped table, the five days, the warning stop, skipping by being away and a
far start travelling early, refusals during an act, the same-day order with the held event coming
due, the held collectors coming due, a failure keeping the mission, giving up, the store round trip
and an older save. Agent run on lc-a3: -Filter career passed (units 9831, engine 29, goldens 14).
The complete battery at 63ddbb309 (A2 and A3 with genworld's plains D8, E9, D11 and E10) passed in 322.8 s: units 9853 passed, 6 skipped; engine 620 passed, 3 skipped, engine errors clean; goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** The five acts sit on the calendar in story order on fixed days. Two weeks ahead the career
knows the next act and its region. A zeppelin moored in the act's region on its day starts the act;
a missed day skips it. During an act only its next mission can be flown, travel stays in its region,
paydays still charge, and events and attacks wait until it ends. A failed mission waits for a retry;
giving up skips the rest of the act.

**Evidence (confidence: traced for the seams, lead-only for every date).** Decisions 2, 3, 9, 16.
`NextEvent` (`CareerState.cs:791-824`), the `AdvanceDays` loop (`:2426-2466`), the blocks a pending
event raises (`:510-516`, `:550-553`, `:902`, `:980`). Act regions span several chapters
(`campaign-missions.md:24-26`).

**Approach.**
- A committed `CSVM/data/career_legends.json`: the five acts in order, each with its region and its
  missions (the CM seq), read like `career_events.json`.
- A `Legends` state saved in the career: each act's day (weeks 4, 10, 16, 22, 28; tunes), its
  outcome (ahead, running, done, skipped, given up), and the running act's next mission.
- `NextEvent` stops at the warning day and the act's day. On the act's day the act starts if the
  zeppelin is moored in its region; otherwise it is skipped.
- While an act runs: `Accept` refuses contracts, `TripQuote` refuses a trip out of the region, event
  rolls and base-defence raises are held and come due when the act ends, paydays charge.
- A met mission advances the act; a failed one leaves it waiting (repair and rest days as after any
  sortie); giving up marks the act given up.

**Model recommendation.** high: the calendar gates every action.

**Verify.** Unit tests: the five days from defaults; skipping by being away; a held event comes due
at the act's end; contracts and out-of-region trips refused during an act; a failure keeps the act on
its mission; giving up skips the rest and later acts stay; the state round-trips the store.

**⚠ Traps.** An act and a pending event can fall on the same day; decide the order once (<TODO: the
act first, or the event?>). A held collectors' attack must still come due, or a broke gang escapes it
by flying an act.

## A4 ☑ Legends rewards: the fee, fame, standing by the story's sides, and the five planes

**Landed; the user approved the sides as read.** Each mission in
`career_legends.json` is `{seq, employer, target, fee, fame}` and each act has a `bonus`; the plane
rewards stay the decoded `CampaignProgression.MissionRewards`, one source. `Legends.Pay` (from
`CompleteLegendsMission(met, objectives)`, before the sortie's days pass) earns the fee, plus the
bonus on the act's last mission, through `FeeScale` rounded to the hundred as the board does, charges
crew shares through `Hands.PayShares`, adds fame, and moves standing (+`StandingGain` to the
employer, -`StandingTargetLoss` to the target; no employer moves only the target). A failed mission
pays and moves nothing. The story plane comes from the reward table gated on its objective bit, built
by `CampaignProgression.AwardBuild` (the five special-plane templates, so the named build with its
paint and fit), stowed on the deck or among the found planes (`Spoils.Stow`); once per career needs no
saved state, since a met mission never runs again. The reward table's airframe index is Instant
Action's plane order (MaskOrder, the `langui` type names and the swap codes agree). Fees per mission
by act 3,000 / 6,000 / 9,000 / 13,500 / 18,000 (each above the best board fee at its threat), fame 2
to 6, act bonus 5,000 to 30,000, all TUNE. CM10 pays no fee ("No shares. No pay."), its act's bonus
still paid as the act's last mission. The 24 missions' sides were read from the briefing and
in-mission transcripts, and the user approved the table as read.

**Verified.** `CareerLegendsTests` 16 (5 new): the 24 missions' keys and ids, fees above the board
and rising, a met mission's fee, fame and target-only standing, Generous, a failed mission paying
nothing, the Colorado act's employer, bonus and planes behind their bits, every act's five planes
once with the award's build byte for byte. Agent run on lc-a4: -Filter career passed (units 9858,
engine 30, goldens 14). The complete battery at 1bad32614 (A4, C21 and B13) passed in 346.9 s: units 9870 passed, 6 skipped; engine 620 passed, 3 skipped, engine errors clean; goldens 14 hash-identical; -Filter net-coop on it ran the 15 co-op suites with the release-tier two, all passed.

**Original approach (kept for reference).**

**Goal.** A met Legends mission pays its fee and fame and moves standing with its story sides; the
act's last mission adds the act bonus; five missions add their plane to the hangar. A failed mission
pays nothing.

**Evidence (confidence: traced for the planes, lead-only for the sides and every amount).** Decisions
4, 6, 8. Design against code rows 3 and 6. `Standing.Weigh` (`Standing.cs:66-79`) already takes a
null employer (`Change` ignores null). The reward table (`CampaignProgression.cs:97-108`) and the swaps
(`AirframeSwap.cs:69-71`).

**Approach.**
- Each mission's row in `career_legends.json` gains its employer (or none), its target, its fee and
  its fame; each act its bonus. The fee rises by act and sits above the best board fee at the act's
  threat (tunes).
- The sides come from each mission's briefing text. <TODO: fill "The 24 missions" table's Employer
  and Target columns from the briefings and ask the user to check them before A4 lands.>
- The five planes join the hangar as plane instances with the named build (Jumping Jane CM02,
  Blue Streak CM07, Red Hot Spender CM13, Minx CM17, Accipiter Annie CM19), gated on the objective
  the original gates them on, once per career. A swap mission gives its plane once, not a second copy.

**Model recommendation.** medium: data and bookkeeping on top of A3.

**Verify.** Unit tests: a met mission pays its fee and fame and moves standing; a mission with no
employer moves only the target; the act bonus at the last mission; each plane once, on its mission,
behind its objective; a failed mission pays nothing.

**⚠ Traps.** The original's cash rewards do not also pay (decision 4 replaces them). <TODO: confirm
how the named planes' builds (paint, loadout) are stored in the campaign, so the hangar gets the
named plane and not a stock one.>

# Wave B, in flight

## B11 ☑ The Legends launch: a story mission flown by the gang's captain and wingman, its result back to the career

**Landed.** `CareerSorties.LegendsOf` builds the seats for the running act's next mission: the
captain's plane, and where the host picks one, a second gang plane with a fit pilot, each with its
build, stored zone damage and the pilot's skills. It refuses with no act running, a hurt captain, a
plane that cannot fly, the same plane twice or no fit pilot. The loads are slug and no rockets until
C22's page picks them. `SessionSpec.FromLegends` is the campaign launch over the empty profile (the
guest path, no profile store) with the seats on `WorldSpec.Legends`; `World.Career` stays false, so no
contract is generated and the mission runs as authored. `CampaignDirector` seats the mission's own
`wingman_1` block, where it authors one, in the gang wingman's build, paint, nitro and pilot skills
(`RosterSpawnPlan.Build`), and its award save is skipped without a store. `LegendsFlight` (beside the
director in `GameSession`) puts each seat's stored armour loss on its aircraft, counts its loads, and
reads damage, rounds and rockets fired, a crash and a bail-out while the aircraft lives. A swap
callback (965 to 967) freezes the captain's gang-plane report and is carried on `SortieResult.Swap`.
The mission's end (its `MissionEnded`, after the leaving hold) becomes a `SortieEnding` for
`EndCareerSortie`, never `CampaignProgression`: met from the outcome, the objective mask on
`SortieResult.Objectives`, the captain's kills, shots and hits from the attempt. A quit before the end
is a failure. `Launcher` takes a `LegendsMissionExit` (C22's page raises it) and hands the result to
`CareerFeature.CompleteLegends`, which runs `CareerState.CompleteLegendsMission` with the flown result
and saves. That applies each report as a contract's are (sortie, kills, armour lost, a crash's wreck,
stock out of the hold, each flier's experience, injuries rolled) on `LegendsResult.Flown`, met or not.
Restart follows the seats' second chances, so an Ironman's Legends mission offers none. Under
Ironman the launch is saved before the world builds through A2's mechanism: `Jobs.MarkLaunch(seq,
seats)` keeps the seats as `Jobs.Launch` and the mission on `Jobs.LaunchLegends` (an optional
`"launchLegends"` key), `Jobs.Counted` turns a quit into that failure, and `Jobs.SettleLaunch` on the
next open settles it through `CompleteLegendsMission` as the failed mission. Any landed result clears it.

Not done: a wingman's kills are not counted (the campaign tallies only the player's); carried damaged
parts are not enforced on a Legends aircraft and `PartsHit` stays empty; the saved Legends launch
counts no loads (slug and no rockets until C22); the chapter's persisted
log does not carry between Legends missions; the HUD kill line names no pilot.

**Verified.** `CareerLegendsTests` (19, three new: a flown failed mission lands its planes; the seats,
refusals and launch spec; an Ironman launch saved, settled on the next open as the failed mission,
a quit counted as it) and the engine suite `career-legends`: CM01 (seq 0) in the gang's seats with
the captain's nose armour loss on the aircraft, the mission's wingman block in the second Warhawk, no
career director, no campaign store, Restart offered, a docking win ending as a met sortie reporting both
planes, its fee paid and the act moved to CM02; CM02 on Ironman seats with no Restart, the captain's
crash ending it failed with the captain down, nothing paid, the plane wrecked and the act held.
Agent run on lc-b11: -Filter career units 9920 passed, 6 skipped; engine 33 passed; goldens 14
hash-identical. -Filter campaign: engine 79 passed, 1 skipped; goldens 14 hash-identical. The complete battery on the merged career branch passed: units 9920, engine 621, goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** The act's next mission launches as the original mission with its own script, the captain
in the gang plane chosen for it (build, fit, stored damage) and, where the mission has the seat, a
gang wingman with their skills in the gang plane chosen for them. The mission's end comes back to the
career as a sortie result: met or failed, kills, spent ammunition, damage, injuries, and a swapped-in
plane.

**Evidence (confidence: traced for the seams, lead-only for the route).** Decisions 7, 12. "What the
code has today", the campaign and the career sortie. The guest director path with no profile
(`CampaignDirector.cs:408-417`) is a template for a director with no campaign store. The wingman bind
(`:1224-1270`) takes only an airframe node and fit (`:562`). Nobody applies stored zone damage in a
campaign launch.

**Approach.**
- A Legends launch spec: the campaign seq with the career's seats, built from the act's mission and
  the host's choice of planes, and no campaign profile written.
- The captain seat takes the career build through the existing custom-plane path; the wingman bind
  takes a `CareerSeatSpec` (build, fit, damage, skills) where the mission authors `wingman_1`.
- Zone damage applied at spawn as a career sortie does.
- The mission's end feeds a `SortieResult` to `EndCareerSortie`, never to `CampaignProgression`. The
  captain down fails the mission with no relaunch; injuries roll as in a contract.
- A swap callback (965, 966, 967) reports the swapped plane in the result.

**Model recommendation.** max: it joins the campaign and the career, the two largest session paths.

**Verify.** <TODO: a suite per kind: a mission with the wingman seat (CM01) and a solo one (CM02),
each met and failed, checking the result reaches the career and no campaign profile is written.>
The campaign's own suites and goldens stay green.

**⚠ Traps.** The campaign profile store must not be written by a Legends mission. A mission's
authored enemies, objectives and swaps are untouched (the milestone boundary). Campaign co-op's
tested path must keep working (B14 relies on it).

## B12 ☑ The restart dialog on a failed sortie

**Landed; the user approved the place and the look.** The dialog sits on the debrief's clipboard,
with no separate dialog, and a pause-menu quit's debrief offers it too. The odometer's "The career is
over" scrolls in its box rather than wrapping. A failed
sortie's report carries FLY AGAIN as the first of three plaques under the board, before QUEUE ALL
and CONTINUE; CONTINUE is the accept. `Launcher.EndCareerSortie` builds the `CareerDebriefReturn`
with `FlyAgain` set when the primary was missed, the launch took a restart snapshot
(`CareerFeature.RestartSnapshot`, so never under Ironman or with second chances off) and the flight
had no network link (a co-op host's door is gone by the debrief). The plaque raises a new
`CareerFlyAgainExit`, which the launcher hands to the pause board's own `RestartSession`: the
snapshot is restored and saved, the contract is the flown one again, and the same spec is rebuilt
with the seed stepped as any restart. FLY AGAIN stays live on a finished career, so the collectors'
fall that ends a career is offered the restart (the trap); the restore puts back the unfinished
career, the save included. The fall is still applied and saved before the choice, as every
debrief's result is, so a crash on that debrief keeps it, as the user accepted. A Legends
launch now keeps the same snapshot with no contract, so a restart after its result landed (the
pause board during the leaving hold) puts the career back too. A Legends mission has no debrief
until C22, so its FLY AGAIN plaque is C22's: the exit and the restore are in place for it. The
pose `career:last-debrief` shows the plaque.

**Verified.** `OriginalLogbookTests.AFailedSortiesDebrief_OffersFlyAgainFirst_EvenOnAFinishedCareer_AndAWonOneDoesNot`
(the plaque first and live on the collectors' fall, its press the exit, none on a won debrief) and
`CareerIronmanTests.FlyAgain_PutsTheCareerBackAsItsLaunchSnapshot_EvenAfterTheCollectorsEndedIt`
(the restored career serialises as its launch snapshot, unfinished, the defence active again, the
store unfinished); the existing `TheRestartSnapshot_IsRefusedUnderIronman_AndWithSecondChancesOff`
covers no offer under Ironman. No engine suite drives the launcher's FLY AGAIN: nothing instantiates
a `Launcher` headlessly, and the path is the pause board's `RestartSession`. Agent runs on lc-b12: -Filter career passed (units 9922, 6 skipped; engine 33;
goldens 14 hash-identical); -Filter menu-original passed (engine 36, goldens 14 hash-identical).
Capture for the user in the career worktree's `.scratch/legends/b12/`. The complete battery follows
on the merged career branch.

**Original approach (kept for reference).**

**Goal.** With second chances on, a failed sortie (contract, base defence or Legends mission) ends in
a dialog: fly it again from the moment before launch, or accept the result. Accepting goes on to the
debrief; flying again restores the career as it was at launch.

**Evidence (confidence: traced for the restore, lead-only for the dialog).** Decisions 14, 21. The
pause-menu restart and `CareerFeature.Snapshot`/`Restore` (`Launcher.cs:2169`, `:2243-2249`,
`CareerFeature.cs:358-365`).

**Approach.** Show the dialog where a failed sortie's result arrives, before the debrief; reuse the
snapshot the pause-menu restart already takes. Not shown under Ironman or second chances off (A2).
<TODO: the dialog's place (the flight's end screen or the career's debrief) and its look; career UI
is temporary.>

**Model recommendation.** medium.

**Verify.** Unit tests on the restore; a suite that fails a sortie and takes FLY AGAIN, checking the
career matches its launch state; none offered under Ironman.

**⚠ Traps.** The collectors' fall that ends a career is also offered the restart (decision 21); the
career must not be marked finished before the player chooses.

## B13 ☑ Co-op guests in contracts: the career over the net session, guests in AI wingmen's seats, their relaunch

**Landed.** The measurement: a guest needs the host's whole launch spec (the `CareerSortieSpec` with
every seat, the world, the seed and the stage), not the generated `MissionSpec`; the seed and the
contract fall short because third parties, aces, shown bonuses, deserters, the AI wingmen's builds
and the defence kind come from the career. `CareerDirector.TryCreate` builds the sortie from the spec
and committed data alone, and #427 made ground placement order-free, so a shared spec gives both ends
the same mission, AI order and hulls. The spec travels as one JSON line in a new reliable lobby
message (`0x6F`, `CoopCareerMessage`). `CareerSeatSpec.Guest` names the network seat;
`CareerSorties.SeatGuest` keeps the seat's plane, build, damage and loads and sends the pilot home,
`GuestRefusal` refuses the captain's seat, a spare, a duel or a taken seat, `SeatGuests` fills the
wingman seats in order. The host launches through `NetFlight.TakeCareerCoopLaunch` and `TellCareer`;
the guest through `NetPlayFeature.CareerGuestExit`, `Launcher.StartCareerGuest` and
`SessionSpec.FromCareerGuest`, keeping no career. The host decides waves, hulls, objectives and the
ending (world event 8); the guest's director runs only its plane's damage, parts and relaunch. A
networked career puts every human on the player's team. A spare flies for one human: a guest's
relaunch is an ask (event 9) the host grants when the spare is free and the captain is not choosing.
The guest reports armour, parts, crash and rounds every half second and at its down (event 10); the
host folds the row with no pilot, so no wage, injury or skill. The seam C23 calls:
`CareerSortieExit(..., Net, GuestSeats)` on the host and `door.CareerGuestExit()` on the guest.

**Verified.** `CareerCoopTests` (9) and the release-tier loopback suites `net-coop-career` (patrol
14136: identical mission fingerprint and AI order on both ends, the guest's damage, rounds, crash
with no injury, relaunch ask, grant and swap, a kill credited to the spare, the ending with two
result rows) and `net-coop-career-strike` (strike 70: every target and flak copy at the same place
on both ends). Agent runs on lc-b13: -Filter career passed (units 9862, engine 31, goldens 14);
-Filter net-coop passed (15 suites). The complete battery at 1bad32614 (A4, C21 and B13) passed in 346.9 s: units 9870 passed, 6 skipped; engine 620 passed, 3 skipped, engine errors clean; goldens 14 hash-identical; -Filter net-coop on it ran the 15 co-op suites with the release-tier two, all passed.

**Original approach (kept for reference).**

**Goal.** The host's career sortie runs as a co-op session. Each guest takes an AI wingman's seat and
plane from the host's flight orders, flies with one relaunch from the zeppelin, and their kills,
spent stock and damage count for the gang. A guest has no wage, no injury and no skills, and spends
nothing.

**Evidence (confidence: lead-only).** Decision 11 and `career-mode.md` "Co-op". The career path has
no net hookup; campaign co-op's launch (`NetFlight.cs:300-322`), seats (`NetPlayFeature.cs:354-374`)
and the wingman's narrow message (airframe and fit only). <TODO: measure what a guest needs to build
the host's generated sortie (the `MissionSpec`, the placed ground targets, the zeppelin, the third
parties): send the spec, or the seed and the contract, and what the multiplayer milestone's
host-authoritative match already carries.>

**Approach.** <TODO: after the measurement.> Launch the career through `TakeCoopLaunch`; a guest's
seat replaces an AI wingman's in `CareerSortieSpec.Seats`, carrying the plane's build and damage; the
guest's relaunch uses the zeppelin's spares as the captain's does; the guest's result rows fold into
the gang's.

**Model recommendation.** max: net code, the largest unknown in the plan.

**Verify.** <TODO: a loopback co-op suite, in the style of the existing co-op mission suites, that
flies a career patrol with one guest and checks the guest's kill and damage reach the gang's result.>

**⚠ Traps.** No suite may write `user://Careers`, on the host or the guest. A guest's death never
rolls an injury. `net-coop-mission` watches the real profile store and can go red while the user
plays.

## B14 ☑ Co-op guests in Legends: campaign co-op seats in hangar spares

**Landed.** The measurement: the campaign's co-op seats a guest in a plane of the host's campaign
hangar, which the host offers through the co-op flow and settles with `CoopPlanePool.Resolve`; a
Legends launch has no campaign profile, so that hangar is empty and every guest would fly the stock
Devastator. The campaign's guest also builds the wingman from `CoopWingmanMessage` (an airframe and a
fit), which carries no build, paint or pilot, and its host's word for an empty profile names the
fresh profile's plane, not the gang's. A guest's plane is owned on its machine, so the host's copy
cannot measure its damage; B13's report words (world event 10) already carry it. So a Legends guest
travels as a contract guest does: `CareerSorties.LegendsSpares` settles the host's pick per guest
among the planes that can fly and no gang seat holds (through `CoopPlanePool.Resolve`, the index as
the clash key, since two gang planes may share a name), refusing a pick that is no spare or a guest
left without one; each spare loads slug and no rockets until C22 picks loads. `SeatLegendsGuests`
appends each spare after the gang's seats with `Guest` set and no pilot; `Wingmen` is unchanged, and
`CampaignDirector.BindLegendsWingman` now reads seat 1 only when `Wingmen` is 1, so a guest's spare on
a solo mission is never bound as the wingman. `LegendsMissionExit` carries `Net` and `Spares`;
`StartLegendsFromMenu` seats them through `NetFlight.TakeCareerCoopLaunch(..., spares)` and tells the
guests with `TellCareer`. `CareerCoopWord.Legends` names the `cm_sequence` position (a `"legends"`
key in the 0x6F JSON); `CareerCoop.GuestSpec` turns it into `SessionSpec.FromLegends` over the
guest's spare, the campaign's co-op launch over no profile, so the campaign co-op code runs
unchanged (decision 10). A Legends guest binds the wingman from the host's seats, so both ends spawn
the gang's wingman alike. `LegendsFlight` seats each guest's spare by network seat: on the guest it
puts the spare's stored wear on its own plane and sends report words every half second, at its down
and at the mission's end; on the host it folds them with `GangFlight.GuestReport` into a row with no
pilot, so no wage, injury or skill. A guest raises no ending; its flight ends at the host's, as the
campaign's co-op does, and a downed guest spectates (decision 12, no relaunch). A guest's kills are
not counted, as a wingman's are not (B11). The seam C23 calls: on the host, build
`CareerSorties.LegendsSpares(career, sortie, picks, out refusal)` with one pick per joined guest
(`door.CoopGuests` order, `CoopPlanePool.Unpicked` for none) and raise `LegendsMissionExit(seq,
sortie, seats, door.BuildLaunch(), spares)`; on the guest, `door.CareerGuestExit()` as for a
contract.

Not done: the host's ending settles before the guest's last words arrive, so fire in the last half
second and the link's delay is missed (as B13's fold); the guest lands through `CoopGuestReturn` with
its campaign attempt, which the campaign's guest debrief shows, not a career result.

**Verified.** `CareerLegendsTests` (two new: the spares settle the host's picks, a clash takes the
next free plane, a non-spare pick and too few spares refuse; the guests ride after the gang's seats,
the wingman count unchanged, the word round-trips the mission and the guest's spec is the campaign's
co-op launch in its spare) and the release-tier loopback suite `net-coop-legends`: CM01 with one guest
in a Bloodhawk spare with stored nose wear, the host chasing a remote copy, both ends flying the
wingman block in the gang's second plane; the guest's nose loss and burst reach the host's met ending
as a row for the spare with no pilot, the guest raising no ending, and the career lands the spare's
new nose wear and the fee. Agent runs on lc-b14: -Filter career passed (units 9922 passed, 6 skipped;
engine 33; goldens 14 hash-identical); -Filter net-coop -SkipGoldens passed (16 suites, the new one
included). The complete battery at 63015ebfd passed (units 9947, engine 621, goldens 14 hash-identical), and on it -Filter career-worlds (all eight worlds) and -Filter net-coop (16 co-op suites) passed.

**Original approach (kept for reference).**

**Goal.** A Legends mission flown in co-op seats up to three guests as the campaign's co-op does,
beside the gang's wingman in the authored seat, each in a hangar spare the host picked. A downed
guest spectates.

**Evidence (confidence: traced for the campaign side).** Decisions 10, 11, 12. `CoopGuests` and
`CoopPlanePool.Resolve` (`NetPlayFeature.cs:354-374`, `CoopPlanePool.cs:6-31`); spectating
(`CampaignDirector.cs:1034-1056`).

**Approach.** The co-op guests' planes come from the host's picks among the gang's spares instead of
the campaign hangar, with their builds and stored damage; their damage and spent stock come back in
the career's result.

**Model recommendation.** high.

**Verify.** <TODO: a loopback suite flying CM01 with one guest in a gang spare, checking the spare's
build and that its damage returns to the hangar.>

**⚠ Traps.** The campaign's own co-op stays as it is.

# Wave C, the pages

## C21 ☑ The new-career page's options and the roster slot

**Landed; the user approved the look, and Ironman off restoring second chances.** The page is now the logbook's roster (PLAN-career-logbook
C31): the blank log's right page carries six option rows level with the name box (Region, Position,
Economy, Pilot death, Second chances, Ironman), each two small `<` `>` plaques and a line such as
"Region: Hawaii", the Contracts terms' and the refit's stepper layout. Defaults pre-selected; lists
wrap, on/off flips. Ironman on turns second chances off and greys its row; Ironman off restores it.
START (or Enter in the name box) calls `CareerFeature.Start(name, options)`; starting a gang or the
CAREER door resets the rows. A picked gang's log shows "<Region>, <Position>", "<Economy> economy",
and "Ironman", "Pilot death off" or "Second chances off" only when they apply. No BACK plaque (B or a
click outside closes the log, as the logbook decided); a controller moves onto an arrow and presses
Accept. Poses `career:roster-ironman` and `career:roster-options` join `roster-blank`.

**Verified.** OriginalLogbookTests: the blank log's rows step and wrap, Ironman greys second chances,
START passes the exact options, the controller path, the picked log's options. Agent runs on
lc-c21: -Filter menu-original passed (units 9861, engine 36, goldens 14), -Filter career passed
(engine 30). Captures for the user in the career worktree's `.scratch/legends/c21/`. The complete
battery at 1bad32614 (A4, C21 and B13) passed in 346.9 s: units 9870 passed, 6 skipped; engine 620
passed, 3 skipped, engine errors clean; goldens 14 hash-identical.

**Original approach (kept for reference).**

**Goal.** The new-career page asks for the gang's name and its options; the roster slot shows a
career's options.

**Evidence (confidence: traced).** The roster page asks only for the name
(`OriginalCareerScreen.cs:724-726`, `:1151`).

**Approach.** Rows for each option of A1 and Ironman beside the name field; the defaults
pre-selected; Ironman turns second chances off and greys it. The slot line shows region, position,
economy and Ironman. The page rules apply: no redundant text, tooltips only for what is not beside
them, BACK lower right outside the book.

**Model recommendation.** medium.

**Verify.** Page tests in the existing career page suites; a capture of the page for the user.

**⚠ Traps.** Career UI is temporary: no look polish.

## C22 ☑ Legends on the bridge and the map, the act's mission page and its debrief

**Landed; the user approved the look.** `CareerTunes.LegendsOn` is now on by default, so every career
lays the acts; with the tune off nothing here shows. The Chart
(the bridge and the map in one hub) lists "Legends: Hawaii act, day 21" under the coming events from
the warning, and a port in the act's region carries the same line in its tag. START is the skip row,
which now names the warning and the act ("SKIP TO HAWAII ACT (14 DAYS)"); an act starts by A3's rule,
moored in its region on its day, so no new start rule. While the act runs, the telegram heads
"Legends: Hawaii act, mission 1 of 5" and the mission's long name (langui `3450 + seq`), and the hub
offers FLY THE ACT and GIVE UP THE ACT (a Yes/No box, then `Legends.GiveUp`); the event sortie's
plaque stands down, as the act refuses it. FLY THE ACT opens the logbook's sortie screens over a
Legends draft (`CareerSortieDraft.OpenLegends`): no contract, the captain's seat and a wingman's only
where `cm_sequence` authors one, the loads picked on the flight check's chit. The briefing's window
shows the original briefing board's map as a full-width band, slid to centre the briefing reveal's
pictures, and draws the reveal at its end (pictures and lines); the slip shows the mission's name,
the original objectives note's lines and the career's terms (fee, the act's bonus on its last
mission, the sides, the story plane). No narration plays and the reveal does not animate. Back goes
to the Chart. LAUNCH raises `LegendsMissionExit` with the order, so the seats fly their picked loads
(`CareerSorties.LegendsOf(career, order)`, the Ironman launch saved with them); B11's slug-only
launch stays for a caller without an order. LAUNCH goes through C23's `LegendsLaunch`, so an open
co-op door's guests fly hangar spares with the wire, and LAUNCH greys worded as `LegendsRefusal`'s
refusal ("No spare plane for every guest"). The act's debrief tells the guests the Legends fee and
bonus through `TellGuests`. The debrief bills "Legends fee", "Act bonus" and "Plane
kept" in the contract's rows, heads the objectives "Legends, Hawaii act: <name>." and met or not,
counts the act's fame and standing, and stamps no pins. The menu is built afresh after a flight, so
the debrief does not rely on the briefing's draft: `LegendsResult.Seq` names the flown mission, and
the debrief rebuilds its name and chart from the data (`OpenLegends` with that seq, as the act has
moved on). A failure offers FLY AGAIN under B12's conditions. Two unit tests that model the contract
economy past day 21 now turn the tune off, since the Hawaii act would refuse the board and the trip
out: `CareerSimulation.Run` and `CareerPortsTests.Gang`. Poses `career:legends-warning`, `legends-act`, `legends-briefing`,
`legends-flight-check`, `legends-debrief` (CM02 met, Jumping Jane kept) and `legends-failed`.

**The user's look, applied.** The story map is the briefing board's 800x600 (`StoryWidth`/`StoryHeight`), so the
window shows the whole board where it showed its left 640 columns, enlarged. A Legends chart's title card names the
port that flies the mission's chapter ("Kapuai Islands" for Hawaii; the chapter folder is matched without case), and a
chart with no name lays no card. The debrief puts the mission's long name on a line of its own under "Legends, Hawaii
act:". Captures in lc-polish's `.scratch/polish/`.

**Verified.** `CareerLegendsTests` (the hub lines and FLY THE ACT on and nothing off, a Legends
order's refusal, its loads into the launch spec and the Ironman launch, the debrief's bill) and
`OriginalLogbookTests.TheLegendsAids_PoseTheActsPages` (each pose's screen, LAUNCH's exit, the
debrief's fee and FLY AGAIN only on the failure), and
`TheActsDebrief_FromAFreshReturn_RebuildsTheFlownMissionsChart` (a logbook with no draft rebuilds the
flown mission's chart and name), and `ACoopHostsAct_LaunchesItsGuestInASpare_AndTellsTheLegendsFee`
(C23's seams). Agent runs on lc-c22 with the tune on, career merged in: -Filter career
passed (units 9942, 6 skipped; engine 33; goldens 14 hash-identical); -Filter menu-original passed
(engine 36, goldens 14 hash-identical); -Filter net-coop -SkipGoldens passed (engine 16). No capture yet: the probe launch for the poses was refused in the agent's
session. The complete battery at 63015ebfd passed (units 9947, engine 621, goldens 14 hash-identical), and on it -Filter career-worlds (all eight worlds) and -Filter net-coop (16 co-op suites) passed.

**Original approach (kept for reference).**

**Goal.** The bridge and the map show the next act's region and date from its warning, the running
act and its next mission, and offer START, FLY and GIVE UP. The act's mission page picks the captain's
plane and the wingman (where the seat exists). The act's mission plays its original briefing in the
career's sortie screens: PLAN-career-logbook's 16:9 sortie chart over the mission's chapter sheet,
the briefing's own text and pins in place of a contract's. The debrief shows the fee, fame, standing
and any plane kept.

**Evidence (confidence: traced for the hooks).** The bridge and map pages (`CareerBridgePage`,
`CareerMapPage`, their content classes) and the sortie host (`CareerSortieHost`) since #429. The
logbook's sortie screens are prototyped in design D (16:9, a sortie chart that unrolls over the
strategic chart); they take a generated world's map in the same window.

**Approach.** A bridge line and a map marker for the next act; the act's mission page from the
sortie page's seat picker limited to the authored seats; the act's briefing through the logbook's
sortie chart, fed from the campaign mission's briefing instead of `CareerSortieDraft`'s contract;
the debrief's rows from A4's result. Built on the logbook's pages, which land before phase 6.

**Model recommendation.** medium.

**Verify.** Page tests; captures of the bridge, the map, the mission page and a debrief.

**⚠ Traps.** The mission's own briefing is the original's; the page adds no story text.

## C23 ☑ Co-op on the career pages: the host's guest seats and the guests' result

**Landed; the user approved the look.** The host's seat assignment lives on the flight check, not in a
lobby: the career has no co-op lobby page, and the flight check is where a wingman's seat is picked.
Over a network door the flight check carries a third plaque, HOST CO-OP, which asks Game and Player
Information and opens the career's co-op door for three guests (CLOSE NETWORK shuts it; leaving the
career shuts it too), with the campaign's host band at the table's foot. Each joined guest follows
the crew's pilots in a wingman's pilot list; picking it seats the guest there, and the seat's pilot
cell names the guest over the pilot it takes over and the guest's Ready mark. A guest nobody placed takes the first free wingman's
seat. A seat that takes no guest fades the entry with `CareerSorties.GuestRefusal`'s reason (a duel,
the captain's seat, no wingman's seat, or a seat with no pilot, since the guest flies in a pilot's
place). LAUNCH then carries the door's wire and the seats as `CareerSortieExit.GuestSeats`. The
career host names its boards to its guests every frame (`OriginalLogbookScreen.StepCoop`): no
mission and the gang's name. A guest whose host names no mission (`NetPlayFeature.FollowsCareer`)
leaves the games list for the new `CareerGuestPage` instead of a campaign cabin, follows the host onto
its briefing and flight check, launches on the host's word (`CareerGuestExit`), and lands back on the
page after the flight. The result reaches the
guest on the host's debrief flow: `CoopHostFlow.ShowCareerResult` sends the primary and the fee to
everyone and each guest's own kills in its flow's objectives field, counted from the result's rows
by the new `PlaneReport.Guest` (filled by `GangFlight` from the seat). The guest page shows the host,
the players, whether the host is in flight, and LAST SORTIE: completed or failed, kills and fee. The
guest reaches no hangar, market or crew. For a Legends act the launch and its greying are in place
for C22's mission page: `OriginalLogbookScreen.LegendsLaunch(seq, sortie, seats, picks, out refusal)`
builds the `LegendsMissionExit` with the door's wire and `CareerSorties.LegendsSpares`' spares, and
`LegendsGuestRefusal(sortie, picks)` is the refusal ("No spare plane for every guest") a page shows
as its greyed LAUNCH's label; `TellGuests(ending, fee)` is the Legends debrief's call.
`CareerSorties.LegendsSpares` is unchanged. Poses: `career:flight-coop`, `career:coop-guest`,
`career:coop-guest-sortie` (`:briefing`, `:planes`).

A guest takes its seat's pilot over: `CareerSorties.SeatGuest` keeps the pilot on the seat,
`GangFlight.GuestReport` names it on the guest's row, and `CareerState.CreditFliers` credits it the
sortie's experience, kills and sortie count and rolls it no injury, since it was not aboard. Wages are
the weekly crew bill (`Hands.WageBill`) and do not depend on who flew. A Legends act seats guests in
spares with no pilot, so nobody is credited there; a relaunched guest keeps its pilot on the spare
(`CareerDirector.GrantRelaunch`). The heat and fame watches stay on the Chart; the briefing, flight
check and debrief carry the title card alone. While the host shows its briefing or flight check it
sends a draft word (`0x6F` kind 1): its career packed, the settled picks, and each guest's seat,
name, Ready mark and refusal. The guest opens that career unsaved (`CareerFeature.Follow`; `Save`
writes nothing while following) on the same `CareerSortiePage`s, read only but for its own seat's
plane, ammunition and pilot, with LEAVE in BACK TO THE LOG's place and READY (CANCEL READY) in
LAUNCH's. Each change goes to the host at once as a pick (kind 2) and clears Ready; the host settles
it as it arrives (`CareerSortieDraft.SettleGuestPick`), the first seat holding a plane or pilot, and
names a refused pick on the guest's pilot cell. Every machine greys a plane or pilot another seat
holds with the holder's name. READY is the campaign pick's Ready bit, and LAUNCH waits for every
guest to be Ready, as the campaign's FLY MISSION does. `CareerGuestPage` remains for the wait while
the host shows no sortie and for LAST SORTIE. A guest's picked pilot rides on
`CareerSeatSpec.Pilot` for a later use of pilot skills on a player's flying:
`GangFlight.BuildWingmen` reads it for an AI seat, and `SessionSpec.FromCareerGuest` and
`CareerDirector.OwnSeat` are where a guest's flight would read it.

**The user's look, applied.** The roster's load cell is two columns, a row per gun and hardpoint: the gun's round by the
game's abbreviation (`IDS_AMMOABBRNAME`: Slug, DD, AP, EX) and the hardpoint's rocket by its dropdown word, the
two-word ones as AP and HE; an empty rack or a missing mount is blank. The cell and the chit's foot no longer show a
cost, since the hold's stock is paid for (`LoadCost` and the chit's COST column are gone). A seat the mission does
not author reads "No seat". On a guest, the plane and pilot lists name an AI wingman's seat by its pilot; the host
holds the captain's seat and a guest its own.

**Verified.** `OriginalLogbookTests`: a career host's HOST CO-OP opens the door through the network
boxes, the loopback guest takes the first wingman's seat and moves to the third, the guest hears the
host's draft, LAUNCH stays greyed with the guest Not ready and goes live once it is Ready, then carries
the wire and `GuestSeats` [3], and after the debrief the guest's own flow reads completed, its 2 kills
and the fee; a guest given the host's draft follows it onto the briefing (LEAVE) and the flight check,
where only its own seat's cells are live, READY stands in LAUNCH's place and turns CANCEL READY, and
another guest's name and refusal show; two guests picking one plane in turn, the first holding it, the
second refused unchanged until the first moves back, and a pilot another seat names refused; the
guest page shows the session and the result, and LEAVE asks; the sortie frame carries the title card
alone. `CareerCoopTests`: the seated guest keeps the seat's pilot, the guest's report names it, and
the career credits that pilot the sortie and the kill with no injury on a certain-death crash. The
release-tier suite `net-coop-career` checks both of the guest's rows name the pilot it took over.
Agent runs on lc-c23b: all units passed (10002, 6 skipped); -Filter career passed (units 9933, 6
skipped; engine 33; goldens 14 hash-identical); -Filter menu-original passed (engine 36, goldens 14
hash-identical); -Filter net-coop -SkipGoldens passed (engine 16). Captures in lc-c23b's
`.scratch/c23b/` (`flight-coop.png`, `coop-guest.png`, `coop-guest-sortie.png`,
`coop-guest-sortie-briefing.png`, `coop-guest-sortie-planes.png`, `flight-check.png`). The Legends
seam is not driven by a test until C22's page calls it. The complete battery follows on the merged
career branch.

**Original approach (kept for reference).**

**Goal.** The host assigns each joined guest a seat: an AI wingman's in a contract's flight orders, a
hangar spare in an act. Guests wait in the co-op lobby and see a short result (kills, the fee) after
a sortie.

**Evidence (confidence: lead-only).** Decision 13. The co-op lobby's seat rows (`NetPlayFeature.cs`).
The seams: B13's `CareerSortieExit(..., Net, GuestSeats)`, and B14's `CareerSorties.LegendsSpares`
(one pick per guest in `door.CoopGuests` order) into `LegendsMissionExit(..., Net, Spares)`; a guest
of either takes `door.CareerGuestExit()`. A Legends guest currently lands on the campaign's guest
debrief through `CoopGuestReturn`.

**Approach.** <TODO: after B13: where the host's seat assignment lives (the flight orders page, the
lobby) and how the result reaches the guest.>

**Model recommendation.** medium.

**Verify.** Page tests; a capture of the host's seat rows and the guest's result.

**⚠ Traps.** Guest access to the hangar, market and crew is out of scope (decision 13).

# Wave E, the playtest notes

The user's playtest notes on the career, settled in a grilling. Each item lands after the user's look or at-the-controls
check; D31 follows the wave.

## E41 ☑ The hold on its own logbook page, behind a bookmark on the right

**Goal.** The hold (rounds, rockets, guns, engines) is a full logbook page reached by a bookmark on the logbook's right
edge, beside the hangar. The hangar's hold textbox over the logbook goes.

**Landed.** A HOLD bookmark, the rail's tab plate standing out of the log's right edge level with the headings, turns a
leaf on the Hangar tab to the hold's spread (`CareerHangarSpread.TurnHold`, the leaf through
`OriginalLogbookScreen.TurnLeaf`): THE HOLD's rounds and rockets on the left page, PARTS' guns and engines on the right,
each kind under its heading with a count per line, each page scrolling (`CareerHangarContent.HoldStock`). The bookmark,
the HANGAR plate or Back turn back to the deck. THE HOLD under the deck's planes is gone. `career:hold` poses it.

## E42 ☑ A captive's faction on the crew page

**Goal.** Each captive on the crew page shows the faction it was taken from.

**Landed.** A brig row reads the captive's faction beside its ransom, the figures under a Ransom column head, and the
captive's file names the faction after what it was ("A rival's named ace, Black Hat"). A captive taken before
factions shows none.

## E43 ☑ Timeline days that wrap instead of scrolling

**Goal.** The timeline gives each day more room, and a long day wraps onto a second line instead of scrolling.

**Landed.** The gap between days grows from 6 to 10, and a fact or a "Later" line too long for its line wraps onto the
next. `CareerLogbookChrome.WrapRows` estimates its lines from a mean glyph width, as a tag's height is, and the block
shrinks if the real wrap runs over.

## E44 ☑ The UI copy rule, its sweep, and the four named texts

**Goal.** UI text is labels, figures, and refusals only where the player would otherwise try and fail. The rule goes into
PROJECT_CONTEXT.md's conventions; the stop-describing-ui skill points at it, without its ban on colons and its icon-led
lines, which do not fit the original's labels. Removed by name: the aircraft's "its value as fitted ... never under", the
hangar deck's "A full deck refuses a bought or salvaged airframe", the hardpoints' "(empty)" (the grey 0 stays), and the
docking hook's "slower than 220mph" (the prompt names the control and the action; the speed is a refusal when too fast).
The sweep removes the plainly explanatory sentences on the career pages and lists the doubtful ones for the user.

**Landed.** The rule is PROJECT_CONTEXT.md's "UI text is labels, figures, and refusals"; the skill moved into the repo
pointing at it, its colon ban and icon-led lines dropped. The four named texts are gone. The boarding prompt reads "BOARD
UNDER ITS CRANE HOOK", and a plane on the approach above 220 mph gets "TOO FAST TO
BOARD" once a pass (`Boarding.TooFast`). The sweep also removed the Aircraft sheet's sell sum, the gas cells' repair
tags, "Repair one in the hangar.", the salvage's "The employer takes the rest.", "The shop is idle.", "There is room
for it on the deck.", the empty shelf's, recruits' and standing's lines, "this plane stays home" and "its pages stay to
be read". The doubtful lines took the user's choices: the zeppelin modules' about lines in the gang's voice, and
short port, prize, briefing, debrief and seat lines.

## E45 ☑ The loadout's hardpoint fields: click to open, hover inert, the controller's moves and glyphs

**Goal.** Hover only highlights a hardpoint; a click opens its list, and moving down the list never switches the
hardpoint. On a controller, up and down move between hardpoints, left and right cycle the rocket, A opens the list, and
button glyphs show beside the focused field.

**Landed.** Under the pointer only a click picks the armourer's chit's mount, so a hover crossing the mounts on its way
to the list leaves it standing. Keys and pad step the mounts with the list following; A on a mount moves the focus into
its list at its load, and a pick or B returns it to the mount. On the pad the focused mount draws the d-pad's sideways
glyph (`ControlGlyphs.PadSideways`) at the right of its load. The chit has no COST column. The chit draws its own rows, so the campaign's Ammo Selection is
unchanged. Pose `career:flight-chit-pad`.

## E46 ☑ The zeppelin gliding along its route on the chart

**Goal.** A voyage moves the zeppelin's marker along its route to the new port over a few seconds while the days tick on
the timeline; a click skips to the end.

**Landed.** TRAVEL moors the career at once; the chart's zeppelin then glides from the old mooring to the new, nose along
its course, for a time set by the trip's distance (`LogbookMotion.VoyageTime`: `VoyagePace`, 1 s to 4 s, TUNE) while
the rail's day counts up. Any press, Back or tab step lands it. The event the trip rolled and the moored note wait for
the landing.

## E47 ☑ The page flip showing the real pages

**Goal.** The logbook's page flip shows the pages it turns, rendered to a texture, instead of empty pages.

**Landed.** As a turn starts, the page the leaf lifts and the page it lands as are laid side by side and rendered once
into a 2134x1200 transparent SubViewport (about 10 MB of video memory while the logbook shows, one extra render per
turn). Each frame of the turn cuts that texture into 48 strips along the leaf, posed and projected as the Blender rig
poses `leaf_turn`, so the writing bends and foreshortens with the paper.

## E48 ☑ The way out after the primary: a map-edge waypoint where no zeppelin is near

**Goal.** After the primary, with no zeppelin near enough to dock, the mission goes on and a waypoint marks the map's
edge; reaching it ends the mission as completed. Docking still ends it where a zeppelin is near.

**Landed.** With no hookup armed, the objectives met no longer end the sortie: `CareerDirector.Step` opens `WayOut`, the point `ExitInsetM` (500 m, TUNE) inside the nearest map edge whose line is still ahead of the captain, posts LEAVE THE AREA TO THE NORTH (or SOUTH, EAST, WEST; north is world -Z) and selects the `career_exit` site, and crossing that edge's inset line (`ExitEdge`) ends it won with the kills and wingmen counted as before. The session sets `MapArea` from `world1`'s area. Checked by `CareerWayOutTests` and `career-mooring`'s far win; the other far wins in `CareerSuites` clear `MapArea` and end at their objectives.

## E49 ☑ Ground defence that can be won

**Goal.** The attackers spawn farther out so the player meets them before the targets, the targets spread over the site,
and each takes more hits; bounty hunters stay. Today the attackers kill the targets in one or two strafing runs. The user
judges the tune at the controls.

**Landed.** A ground defence's first wave now reaches the site `GroundDefenceHeadStartSeconds` (60 s, was the raids' 30 s) after the gang could, its buildings stand at `GroundDefenceRim` (0.9) to 1 of their pad's or square's room (was 0.6), the fallback cluster spreads over `GroundDefenceRadius` 1400 m (was 800 m), and each building's health is times `GroundDefenceHealthScale` (3). All four are TUNE. The draws are unchanged, so every pinned seed keeps its counts. Bounty hunters stay.

## E50 ☑ The enemy factions a career meets

**Goal.** Count the factions and planes a career's missions spawn (the user met mostly Furies, perhaps only Black Swan).
Where one faction is picked too often by a fault, contracts draw from the region's factions and their own plane mixes.

**Landed.** No fault found, nothing changed in the draw. Over every port's board and 400 seeds the four pirate gangs are drawn about equally (Broadway Bomber 4992, Medusa 4802, Black Swan 4713, Black Hat 4655 offers), and no region shifts the split, since `Factions.Assign` draws the target evenly from the employer's enemies. The Furies come from the plane mixes: Black Swan flies only the Fury, Hughes and Studio Security fly it too, and a target with no livery draws from every airframe its threat unlocks. Weighted planes: Peacemaker 5691, Fury 5263, Brigand 4211, Kestrel 2921, Warhawk 1742, Autogyro 1709, the rest under 650. `CareerFactionsTests` pins each gang's share between 20 and 30 %. At the user's call a contract's target now favours the rival gangs homed in the port's region, `CareerTunes.HomeGangWeight` (3, TUNE) against 1 for every other enemy; Black Swan's mix is unchanged.

## E51 ☑ Wingmen that shoot enemies down and stay airborne

**Goal.** The gang's AI wingmen down enemies and crash less. The user's career game logs (`.scratch/logs/` in the career
worktree) are the evidence of today's behaviour.

**Landed.** Two causes in `GangFlight`. Cover, the starting order, freed a wingman only onto an enemy whose gunner held the captain, so on a client defence, an escort or a ground defence, where the raiders go for the hull or the site, the wingmen held station: measured headless on seed 38's client defence with three wingmen, they were released onto their target 18 of 32400 wingman-steps. Cover now frees onto any hostile attacking the gang's side (a gang plane, or a hull, pool or gun), and the same run reads 32400 of 32400. The wingmen also flew the airframe's 1200 m return range, where Instant Action's wingmen and every career enemy fly `ApplyActorVolumes`' 10 km, so a freed wingman broke off live chases; they fly the actor volumes now. Not fixed: wingmen ramming each other on one shared quarry and the terrain crashes in the logs.

# Wave F, the second playtest notes

The user's notes after wave E's checks at the controls. D31 follows the wave.

## F52 ☑ Wingmen on Engage leave the side's own ground targets alone

**Goal.** On a ground defence, Engage sent the wingmen onto the ground targets and the town the gang defends. A wingman
attacks only the enemy side, whatever the order.

**Landed.** `GangFlight.Orderable` hands Attack my target to the wingmen only for a selection hostile to the captain's team; a defended dump sits on the Enemy/Objective cycle on the gang's own team, and an ordered target bypasses the gunners' team gate, which Engage did not clear. `career-ground-defence` orders onto a defended dump and checks no wingman holds it.

## F53 ☑ Gun ammunition kept between sorties

**Goal.** A plane's gun loads (Slug, DD, AP, EX) stay as picked on the next sortie, as its hardpoints' rockets already do.

**Landed.** A plane keeps its gun loads (`PlaneInstance.GunAmmo`), saved as an optional `gunAmmo` array; an older save reads Slug. A kept load the hold no longer covers flies Slug and the plane keeps its choice.

## F54 ☑ The salvage page scrolls

**Goal.** A salvage list longer than its page scrolls with the wheel, the keys and the pad.

**Landed.** The salvage sheet lists the whole pool through the clipboard's scrolled list. Every `CareerLogbookChrome.Scroll` opens at its top on a new visit or new content (`Visit`, `Turn`), keeps its place within one, and scrolls a page's pick into view (`Follow`).

## F55 ☑ The briefing as the employer's prose

**Goal.** The briefing's prose carries the mission; the contract-type, thread, faction, target-count, reserve and defender
lines go, so nothing overlaps the objectives. OBJECTIVES lists only the bonus objectives the radio room revealed, and
TERMS only the terms the player put points in.

**Landed.** With a story in the prose pool the briefing is the story alone; OBJECTIVES lists the radio room's revealed bonuses and TERMS the terms with points, each left out when empty. The board's Negotiated line names only the bought terms. Pose `career:briefing-prose`. A base defence has no story in the pool yet and still shows the old lines (#468).

## F56 ☑ The market's focus after BUY ALL, SELL ALL and Back

**Goal.** After BUY ALL or SELL ALL the focus returns to the item. On a controller, B on the buy field returns the focus to
the item instead of closing the logbook.

**Landed.** A trade from a key or the pad that greys its button (BUY ALL, SELL ALL, or the BUY or SELL that takes the last one) returns the focus to the item's row; Back on a buy or sell button returns to the item and keeps the logbook open.

## F57 ☑ The Devastator's .30 silenced by a nose hit

**Goal.** On some sorties the stock Devastator's gun select cycled only the .50 and the .40.

**Landed.** The .30 pair (Upper Inner Wing Guns) stands 0.998 m off the centreline, inside the 1 m `CareerTunes.FuselageHalfWidth`, so a nose breach silenced it and the selector skipped the empty group. The band is 0.9 m (TUNE), between every stock rig's innermost wing pair and outermost fuselage pair. `GangFlight` logs each gang plane's guns, rounds and zones at spawn. Repairs were already right.

## F58 ☑ Part damage as a chance that rises with the zone's lost structure

**Goal.** The first hit that reached a zone's structure broke every gun and the engine in it. Instead, every hit that
reaches a zone's structure rolls each unbroken part there on its own, at the share of that structure lost, so a zone
with no structure left breaks everything it holds (career-loop decision 44).

**Landed.** `GangFlight.BreakHitParts` keeps each zone's structure at its last roll (`HpSeen`) and rolls once per drop: each of the zone's muzzles and its engine at `BreakChance`, `1 - Hp / MaxHp`. A broken muzzle leaves the zone's list, so it breaks once; it drops out of its gun or silences a gun's last, and marks the gun damaged. The dice are one `System.Random` per plane seeded from `Rng.PartDamage` and the plane, rolled only on the machine that owns the plane, so a co-op guest's breaks reach the host in its report words as before. The log line carries the roll's chance. `career-sortie` grazes a wing with nothing broken, then empties it and every zone.

# Wave G, the co-op playtest notes

The user's notes from D31's co-op steps, flown with a friend as the guest over the master server.
The host's logs are in the career worktree's `.scratch/logs/`; the guest's are not available, so each
item starts from a loopback co-op reproduction. The user's wishes from the same run are parked
issues: a downed co-op player's free camera, the guest's full debrief, and the guest's own pick of
an AI wingman's plane or pilot.

## G59 ☑ A Legends act starts in co-op: the guest can ready

**Goal.** D31 step 10 failed: with a guest joined, the act's mission could not launch because the
guest could not select ready. A guest readies and the host launches the act's mission, the guest in
the hangar spare the host picked (decision 10, 11).

**Landed.** The host's draft word listed a guest only on a wingman's seat, and a Legends order refuses every seat to a guest because the guest flies a spare (`CareerSorties.GuestRefusal`), so the guest heard no seat of its own and its READY stayed greyed. The guest also opened every draft as a contract's (`CareerSortieDraft.Open`), which throws when no contract is taken. `CareerDraftWord.Legends` names the act's `cm_sequence` position, and a guest opens that draft with `CareerSortieDraft.OpenLegends`. On an act's draft `CareerSortieHost.StepHost` lists every joined guest with no draft seat (`CareerDraftGuest.Spare`) and settles no pick; the guest edits no seat, READY is its only live plaque, and LAUNCH waits on it as for a contract. The launch settles the guest's spare through `CareerSorties.LegendsSpares` as before. `OriginalLogbookTests.ACoopHostsAct_LaunchesItsGuestInASpare_AndTellsTheLegendsFee` drives a loopback guest shell onto the act's briefing and flight check and presses its READY. The host's flight check shows no Ready mark for an act's guest, since no draft seat names it.

## G60 ☑ The guest flies on after the goal is reached, with no black screen

**Goal.** When the sortie's goal is reached the guest's screen goes black instead of flying on. The
guest keeps flying to the way out as the host does. The first human to cross the way out ends the
sortie for every machine (the user's call), and the ending reaches all of them together.

**Landed.** A near sortie's host fixed its ending as its way home opened and sent it to the guests at once (`NetWorldEvent.CareerEnded` in `Finish`), so a guest ran the fly-out and faded to black while its host flew home for up to 120 s. The host sends the ending at `Hand`, when the result is handed on at the hookup, the window's end or a far sortie's line, and every machine runs the same fly-out from that word. The first human across the way out ends the sortie: `StepWayOut` reads the captain and each guest's copy on the host. A guest's own hookup film decides nothing (`HookUp`); the host's landing trigger reads the guest's copy and its film ends the sortie for all. `net-coop-career-marks` (release tier, about 40 s) checks on every board job that the guest has no ending and no fade past the goal, that its crossing of the way out ends the sortie won on both machines, and that the host's hookup ends a near one on both.

## G61 ☑ The guest sees the way out

**Goal.** The guest gets no mission end point, and on a cargo raid no marker on the transport's dock.
The way out after the primary (E48), its HUD line and its marker, and the boarding point's objective
marker show on every machine. The first human to cross the way out ends the sortie on every machine.
Markers are one mechanism, not a fix per job: every objective marker a sortie raises (targets, the
client, the boarding point, the way out) reaches every guest, and a loopback co-op test runs every
job kind and checks the guest's markers against the host's (the user's call).

**Landed.** Every marker built from the career director's state lived on the host alone: the way out and its LEAVE THE AREA line, the open hookup, and the prize struck or boarded. A guest never found the prize hull or its dock, since only the host's `ArmAssault` did. The host sends its markers as one word whenever they change (`NetWorldEvent.CareerMarks`: struck, boarded, hookup open, the way out with its edge, height and place along the edge). A guest's `FollowMarks` sets the same `Site`, `HookOpen` and `WayOut` with the host's lines, `SelectMarks` selects them for its own plane, and `Site.FindPrize` finds the prize and its dock on every machine. Every other marker reads the replicated world, so `Site.Sites` marks the same sites on every machine with no per-job code. `net-coop-career-marks` flies all eight board jobs on C3 (a duel seats no guest, a base defence is no board job) and compares the guest's markers with the host's at the start, at the strike and past the goal. A guest still cannot board a struck prize itself (`StepPrize` reads the host's planes only), and lines such as PRIMARY COMPLETE stay host-only. The suite keeps the host's copy of a far-start guest out of play until it flies, a workaround for G62 that goes when G62 lands.

## G62 ☑ The guest spawns in its wingman slot, clear of the captain and the enemies

**Goal.** The guest spawns directly next to enemies, and on the host its copy can stand on the
captain's start point and collide with the captain on the first frame (#479). Every machine spawns
the guest in its wingman slot from its first frame.

**Landed.** Both human seats were built on the captain's start, and `SeatGuests` then warped the guest's plane to its wingman slot. The warp moves the plane at once, but its airframe's kinematic body reaches the physics space only at the next physics step, so a host that releases the start on its first tick has the captain's first sweep strike the copy's airframe still on the start, and a far sortie is lost at 0.0 s. The career's spawn list is one entry per network seat (`CareerDirector.SeatStarts`), each guest's in its slot off the start, the spawn draw kept so no later roll moves. Every plane is built where it starts on every machine, and nothing warps. A guest's copies of the AI wingmen form on the captain's copy. Every co-op career loopback pair checks, at each machine's release, that the guest's plane and the host's copy stand in the guest's slot by pose and by airframe body, clear of the captain, and that nothing touches in the first two seconds; `net-coop-career-marks` flies without its old workaround. Why the guest saw enemies beside it is not reproduced in the loopback.

**Landed (the near start).** The user: "my friend spawned besides the enemies while I was far out. Happened in bounty and patrol." A guest started in its slot off the sortie's start, kilometres from the hull, while the captain dropped from the trapeze. The user chose: "Only one cutscene then n placed on the spawn point like in the campaign". On a near sortie the captain's trapeze launch is the only film a co-op sortie plays at its start. Each guest's plane, its own and every copy, waits it out of play on every machine (`CareerDirector.HoldGuests`, `Waits`), its own already in its wingman slot off the trapeze's drop, so no frame shows it at the start. As that machine's captain drops, the own plane joins there flying, level and nosed towards the start, and a copy joins once its owner's reports stand near the drop (`JoinGuests`, `Mooring.Hanging`). The slot stands 100 m beside the captain's line out, and the airframe body a placement leaves behind stays at the start, kilometres off. A far sortie's guest keeps its slot off the start from its first frame. `net-coop-career-marks` checks on every near job that both planes stay out of play while the captain hangs and then stand within 40 m of the slot off the captain (by pose: the loopback harness never flushes a moved body), and `net-coop-career-films` checks that the host's copy is out of play at the release of an unskipped launch.

## G63 ☑ A borrowed zeppelin shows its mission's state on every machine

**Goal.** The guest sees the cargo zeppelin in the wrong animation state, and on the host a client
defence over C4 shows a borrowed hull's destroyed and healthy meshes at once (#469). Every zeppelin a
sortie borrows from another mission is posed by that mission's resets, the client's and the enemy's
alike, on the host and on every guest.

**Landed.** A hull a sortie borrows from a mission other than IA1, a client defence's or an escort's client and a raid's transport, is posed in `CareerDirector.Begin` on every machine, a co-op guest's included (`Site.Pose`). That mission's RESET_STATEs pose it, then each part `Site.DestroyedStates` reads off its definitions is hidden: a node a definition switches on in place of a healthy twin, which no reset holds on, such as a torpedo hit's `burnpanels`. C4's client cargozep2 and C5's workersvoyagezep stand whole. C2/M05's `brokenzep` pods are switched by no definition, so they stay the one named case, hidden on every machine. `career-borrowed-hulls` (release tier, about 40 s) flies every job with a borrowed hull on C2, C3, C4 and C5, and `net-coop-career-hulls` (release tier) flies the C3 client defence and raid in co-op; both check that no destroyed part draws beside its twin, on the host and the guest, and `career-borrowed-hulls` photographs each hull (#469).

## G64 ☑ The guest sees the cutscenes, and no plane hangs in the air through them

**Goal.** The guest does not see the cutscenes (the boarding film among them) while the host's plane and the AI
wingmen hang still in the air on the guest's screen. As the story campaign's co-op does, every machine
plays the sortie's films, flight waits for all, a skip by any seat ends the film for everyone, and
every plane resumes where the film leaves it, none frozen in flight on any machine.

**Landed.** Every film a co-op career sortie plays runs on every machine. A guest hangs its copy of the captain on the trapeze at its own release, as the host hangs the captain. A relaunch or a boarding sends a `CareerFilm` word (seat, film; a host relays a guest's), which the other machines play on that seat's copy through `CareerDirector.FollowFilm`. `Mooring` and the crane's `DockingRun` leave a remote-owned copy to its owner's samples. The follower's own planes wait out of flight under the film, and a skip from any seat ends it everywhere through the cutscene link, since both ends count the same episodes. The hookup row plays on both machines from the host's landing trigger, and the guest's copy keeps its shot until the host's ending. After each film every plane flies on from where the film left it: `CutsceneController` hands each pane plane that was flying as the film took it the velocity and lever it had, in every mode, so a story campaign plane flying into an out-of-flight film resumes at its speed too, not stalled. `net-coop-career-films` (release tier, 13 to 20 s) covers the launch with a guest skip, the hookup and the crane docking over a lossy loopback. Not covered: a relaunch's film word, a skip of the hookup film before its code 13 (which would lose the career's `HookUp`), and the guest's camera during a followed docking.

## G65 ☑ Zeppelins fly at their route's height

**Goal.** Zeppelins fly too low: a cargo zeppelin on C5's own world, and the zeppelins of a C6 sortie.
A sortie's zeppelin flies at the height its route and its world give it, clear of the ground and the
buildings.

**Landed.** A cargo raid's transport is a cargo hull off any berth, the highest record first (`SiteCatalogue.CargoOf`, `BerthMetres`), so C5's raid boards M03's `cargozep3` on `M3Cargo3` at 250 m instead of `cargozep1`, which the original flies at 100 m over the river (the user's choice over raising it). "C6" is the user's name for the dust bowl generated worlds (the plains biome): there a borrowed hull's route never flies under its record's height (`GeneratedSites.Hulls`), so C2's `cargozep2` crosses the plains at 475 m. The career owns flown hulls' heights with one clearance rule on every world (`CareerDirector.ClearRoutes`, `CareerTunes.HullClearance`), which the release tier's `career-zeppelin-heights` holds.

## G66 ☑ An empty ammunition line greyed on the chit

**Goal.** On the armourer's chit it is hard to see which ammunition is empty. A load the hold has none
of is greyed and the left/right cycle skips it; a kept load that ran dry shows Slug.

**Landed.** A load the hold cannot fill is greyed on the armourer's chit and the left/right step skips it, on every seat. A seat that stays home is outside the order, so a gun's round there also needs a full load in the hold alone (`CareerAmmoPage.Covers`), as a home seat's rack already does (`CareerSortieDraft.Loads`). A mount whose load its field greys, such as a kept rack the hold cannot fill, writes its chit line in the faded ink its list line uses. A kept round that ran dry flies Slug (`CareerSortieDraft.Kept`); a kept rack stays picked and flies empty, its count 0. `OriginalLogbookTests` `TheChitOfASeatThatStaysHome_GreysARoundTheHoldHasNoneOf_AndTheStepSkipsIt` and `TheChit_GreysAMountsLine_WhoseKeptRackTheHoldCannotFill` hold it. Such a load draws in `CareerLogbookChrome.Spent`, paler than the `Faded` column heads, on the chit alone; the user judged the capture readable.

## G67 ☑ A HANGAR button on the hold's page

**Goal.** With the hold open there is no way back to the hangar, and the hold button still shows. While
the hold is open a HANGAR button sits on the left and turns back to the hangar, and the hold button
is hidden.

**Landed.** On the hold's spread the HOLD bookmark gives way to a HANGAR bookmark (`CareerHangarSpread.HangarKey`), a tab plate out of the log's left edge level with the headings. A press turns the leaf back to the deck, as the rail's HANGAR plate and Back do, and the cursor on one bookmark goes to the other as the leaf turns. `OriginalLogbookTests.TheHold_HidesItsBookmark_AndAHangarBookmarkOnTheLeftTurnsBackToTheDeck` holds it, and `career:hold` poses it.

## G68 ☑ A co-op guest browses the host's career, read-only

**Goal.** Between sorties a guest sees only its one CO-OP page. The user: "have a look in bringing the
coop partner into the career ui, (debriefings, chart, hangar, etc)". The host's career reaches each
guest whenever it is saved, not only on the sortie screens, and the guest's logbook opens it with all
ten tabs ("all so we can talk about the contracts without me reading everything out loud"). The
guest turns the tabs freely, not following the host's page, and acts on nothing: every action is
refused on a guest ("read only for now"). The host granting a guest actions (decision 13) stays out
of scope. A loopback test opens each tab on a guest and checks it shows the host's career and that no
action changes it.

**Landed.** The host sends its career packed as it last saved it (`CoopCareerKind.Saved`, about 7 KB for a new career and 9 KB at day 151) on every board, once per save and once to a guest that joins later, packed as the draft word packs it (`CareerSortieHost.Packed`). Between sorties a guest follows it (`CareerFeature.Follow`), and its CO-OP page's FLIGHT LOG opens the Chart over it: the ten tabs with the rail and spreads as the host sees them, turned freely. The Chart's Back returns to the CO-OP page, which stays the guest's landing and its one way out (LEAVE). Every action is refused at `CareerFeature.Change` while the career is followed, `Travel` too. The logbook greys every row outside a short browse list (the rail, the log, a list's pick, a filter, a sub-tab, the hold's bookmarks), so a new action row is refused by default, and no event box rises and no sortie opens on a guest. The host's briefing still pulls a browsing guest in, the draft's career ruling on the sortie screens and the last save again after. `OriginalLogbookTests.ACareerHostsGuest_BrowsesTheHostsCareerOnEveryTab_ActsOnNothing_AndHearsEachSave` holds it over the loopback, and `career:coop-guest-log[:<tab>]` poses it. After a flight the guest shows the pre-sortie career until the host's first board sends the new save, and a guest the host's sortie screens pulled in lands back on its CO-OP page. The host granting a guest actions (decision 13) stays out of scope.

## G69 ☑ A co-op guest's debrief, its own plane first

**Goal.** A guest sees a short result after a sortie (#481). The host sends its settled debrief, and
each guest opens the same debrief the host sees, its own plane, kills and share first ("theirs
first"), then the rest of the flight. The guest cannot act on it. A loopback test checks the guest's
debrief lines against the host's.

**Landed.** The host's debrief goes to its guests in full, not only as a short result. The host sends the report its debrief shows (`CareerDebriefPage.Word`, a `CareerDebriefWord`: the outcome line, the objectives, the flight's lines each tagged with the guest whose plane it reports, the bill and the results, about 0.7 to 1.1 KB) as `CoopCareerKind.Debrief` on the debrief board, under that board's round, and the same text again under a new round. A guest back from the flight opens it once (`CareerSortieHost.HearDebrief`) while its host's flow shows that round, so an earlier sortie's never stands for the one just flown. Its own planes' lines lead THE FLIGHT (`CareerDebriefWord.FlightFor`, by `PlaneReport.Guest`), the rest in the host's order, and a Legends act's spare leads the same way. Nothing on it acts: QUEUE ALL is greyed, SALVAGE shows the host's pool read-only with no pick (#579), no FLY AGAIN stands, and CONTINUE reads CO-OP and returns to the guest's page; the host's next briefing pulls it in from the debrief. The career gives a guest no share of its own: its kills stand in its plane's line, and the fee in the bill and on its CO-OP page. The guest draws the host's text rather than a rebuilt `CareerDebriefPage`, so its chart is bare paper with no pencil or stamp, and its report is the snapshot taken as the host's debrief opened. `OriginalLogbookTests.ACareerHostsGuest_OpensTheHostsDebrief_ItsOwnPlaneFirst_ActingOnNothing` holds it over the loopback, `ACoopHostsAct_LaunchesItsGuestInASpare_AndTellsTheLegendsFee` holds an act's, and `career:coop-guest-debrief` poses it (#481).

## G70 ☑ The guest's debrief chart shows the host's pencil and stamps

**Goal.** G69's guest debrief draws the host's report beside bare grid paper. The user wants the chart as the host sees it ("Yes"): the flown contract's chart with its title card, the kill crosses where each enemy fell, the ambush ring and the MET/MISSED stamps, read-only. The fee stays the host's alone, with no guest share (the user: "All host"). A loopback test checks the guest's chart marks against the host's.

**Landed.** A guest keeps the draft of the host's briefing it last left (`CareerSortieHost.Briefed`), built from the host's career and so the host's chart. The host's debrief word carries the marks drawn on that chart (`CareerDebriefWord.Chart`, a `CareerDebriefChart`): the flown contract's id and seed, where each enemy fell, where an ambush came in, and each objective's stamp, about 0.1 KB more. The guest's debrief draws them over its briefed chart when the contract matches (`CareerSortieDebrief.ChartOf`), with the title card, kill crosses, ambush ring and MET/MISSED stamps the host shows, read-only. A Legends act's guest draws its story chart the same way, untested. A guest briefed on no matching draft shows bare paper. The fee stays the host's, with no guest share. `OriginalLogbookTests.ACareerHostsGuest_OpensTheHostsDebrief_ItsOwnPlaneFirst_ActingOnNothing` checks the guest's chart marks against the host's over the loopback, and `career:coop-guest-debrief` poses it.

# Wave D, the controls

## D31 ◐ The at-the-controls batch

**Goal.** The user flies each part once and judges it.

**Approach.** One pass in this order, each step judged before the next. A step that fails is filed or
fixed and the batch goes on; tuning notes go to the issues for after the landing.

1. **The new-career page.** Start three careers, one per position (Debt-ridden, Privateer, Notorious),
   each in a different starting region and economy. Each starts where it says, with the cash, debt,
   heat and standing its position names, and its roster slot shows its options.
2. **A Debt-ridden career in Hawaii, second chances on.** Fly two contracts with wingmen. The wingmen
   are called by their crew names on the HUD and the radio, kept gun loads and hardpoints fly as
   picked, and the debrief, salvage and market read right.
3. **The restart dialog.** Fail a contract (crash or let the client die). The dialog offers to fly it
   again from launch; take it once, then decline it once and see the failure stand.
4. **The act's warning.** WAIT to week 2: the bridge and the map warn of the Hawaii act two weeks
   ahead. Moored in Hawaii in week 4, the act starts; travel is locked to Hawaii and events wait.
5. **The act's missions.** Fly CM01 with the gang's wingman in the authored seat and CM02 solo. Each met
   mission pays its fee and fame, moves standing, and CM02 puts Jumping Jane in the hangar.
6. **A failed act mission.** Fail one on purpose: no pay, repair days pass, and the act waits on it.
   Retry and meet it. Then give up on a later act and see the rest of that act skipped.
7. **A missed act.** In the Privateer career, be away from the act's region on its date: the act is
   skipped and the next one still comes on its own date.
8. **Ironman.** A new Ironman career with pilot death on. Quit a sortie mid-flight: it counts as failed
   (no fee, contract lost, ammunition spent, launch damage kept) and no restart is offered. Get the
   captain killed: the final debrief shows and the career ends.
9. **A co-op contract**, with a second machine or the Deck as the guest. The guest takes a wingman's
   seat and plane from the flight orders, relaunches after going down, and sees the short result
   after the sortie; the host's debrief counts the guest's kills and damage.
10. **A co-op act.** The host picks a hangar spare for the guest, the guest flies beside the authored
    wingman, and a downed guest spectates.
11. **A base defence and a ground defence**, the events and the defences each once more as a last
    look before main.

**Verify.** The user's verdicts, quoted in the run log.

**Verdicts.** Steps 1 to 8 pass. Step 5 passes, CM01 and CM02 with Jumping Jane in the hangar, and asks
for the Legends briefing with its narration and animation (#474). Notes beside them: the refit
blueprint flickers on a colour change (#475); a generated islands world's airfield is overgrown
(#476). Step 9 passes. Step 10 fails: the act could not launch, the guest could not ready (G59).
Wave G holds the co-op run's notes; step 11 waits.

Step 10 flown again launches and flies. Its notes, each built and owed a look with a guest:
- A guest lands on the host's Chart once the host's career has arrived, not on the CO-OP page.
- An act's guest has a seat of its own on the flight check, in a spare, and picks that plane and its
  loads off the host's hold. G59's "no seat, slug and no rockets" no longer holds.
- A co-op contract ends when every human is down, as an act and a duel do. The captain's wreck and
  injury settle at the debrief as ever.
- The guest lost the act's end to its link: a 7 s wifi reassociation outlasted ENet's 5 s timeout
  floor. The floor is 15 s.
