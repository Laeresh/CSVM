# Career issues: the ready backlog

**ACTIVE PLAN** (written 2026-12-05). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

The open career issues that need no decision, no new data and none of the generated-world work,
triaged from the open `backlog` issues after PLAN-career-logbook's wave F landed: four bugs, the
travel and standing rules the user settled in the E54 verdicts, the missing prose, two economy
features, the pad glyphs, and four co-op and Legends features. Each item cites its issue, `#N`, and
closes it when it lands. No item was re-verified against the code in the triage: each was read from
its issue's text and labels only, so every item's first step is to confirm the issue still holds
(`gh issue view N --json state` and the code it names).

Out of scope, each waiting on something this plan cannot supply: the decisions in #483, #484, #486,
#487, #488, #490, #491, #492, #497, #507 and #494's look at the numbers; the art or data in #485 and
#489; the generated-world issues (#420, #439, #449, #452, #466, #467, #476, #493, #496, #499,
#500), which belong to the genworld branch; #470 until the genworld branch says whether its sortie
flak battery covers it; #505's chart map prototype and #473's rescue job, each its own plan.

## Milestone goal

- The co-op guest no longer starts on the captain, a borrowed zeppelin shows one mesh per part, the
  pause menu silences a paused game, and the refit draws no stray frame.
- Trip ambushes follow the user's rule, planes carry a trader's markup, abandoning costs standing,
  and an ambush strikes during the trip.
- Base defences and ambushes have their story; pirate gangs hire more often.
- REARM buys short loads, a port sells its cheap goods, and the logbook shows its pad glyphs.
- A downed co-op player can watch freely, a guest sees the full debrief and picks a seat, and a
  Legends briefing plays its narration.

**No new career mechanic beyond what an issue states.** An item that grows a question the issue does
not answer stops and asks; the answer becomes a Decisions row.

## Decisions (2026-12-05)

| # | Question | Decision |
|---|---|---|
| 1 | How are trip ambushes ruled (#502)? | **A 2-week cooldown after an ambush, the base chance halved, each pirate gang hostile to the player adding its share.** The user's choice in the E54 grilling. |
| 2 | What is the trader's markup random per (#503)? | **Per port, per week**, drawn when the port's stock refreshes. |
| 3 | What does the markup apply to (#503)? | **Planes only** (AIRCRAFT BUY); every other price and every sale is unchanged. |
| 4 | What does abandoning a contract cost (#504)? | **Standing with its employer worth half of what success would have gained.** |
| 5 | How does this plan run? | **Orchestrated**: per-item agents in their own worktrees off the plan branch, two at a time, the orchestrator reviewing, squashing and landing through Land.ps1 at the end. |
| 6 | Does the cooldown cover the bounty hunters' ambush (B11)? | **No: the hunters' roll stays separate**, the user's answer. |
| 7 | Does the markup reach used planes and prizes (B12)? | **Yes, both**, the user's answer. |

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

### Wave A, bugs

1. ☑ Co-op: the guest starts in its wingman slot, not on the captain (#479)
2. ☑ A borrowed zeppelin shows one mesh per part on every mission (#469)
3. ☑ The pause menu pauses the game's sound (#506)
4. ☑ The refit blueprint draws no stray frame on a colour change (#475)

### Wave B, travel and standing

11. ☑ Trip ambush rules: a cooldown and hostile gangs (#502)
12. ☑ A trader's markup on planes (#503)
13. ☑ Abandoning a contract costs standing (#504)
14. ☑ An ambush interrupts the trip, then CONTINUE TRAVEL (#501)

### Wave C, prose and tuning

21. ☑ Prose for base defences and ambushes (#468, #508)
22. ☑ Pirate gangs as employers more often (#478)

### Wave D, flight check, market and glyphs

31. ☑ REARM buys what the chosen loads are short of (#462)
32. ☑ A port sells its cheap goods (#465)
33. ☑ Controller glyphs for the logbook's tab and filter commands (#463)

### Wave E, co-op and Legends

41. ☑ A downed co-op player with no relaunch gets a free camera (#480)
42. ☑ The co-op guest sees the full debrief (#481)
43. ☑ The co-op guest picks which AI wingman's seat it takes (#482)
44. ☑ A Legends briefing plays its narration and timed reveal (#474)

## Dependency and parallelism notes

Waves run in order, two agents at a time. Within a wave: A1 and A2 both touch the sortie set-up
(`CareerDirector`, the borrowed movers); run A1 beside A3 or A4, not beside A2. B11 and B14 both edit
the trip (`CareerTravel`, the Chart's travel); B14 runs after B11. B12 and B13 are independent of each
other and of B11. C21 edits `career_prose.json` only. D31 and D32 both touch `Market`; run D31 beside
D33, then D32. E41 to E43 all touch the co-op session (`CareerSortieHost`, the guest pages); run
them one at a time, E44 beside any of them. <TODO: each agent names the files it owns once it has
read the code; the orchestrator re-checks contention before pairing.>

---

# Wave A, bugs

## A1 ☑ Co-op: the guest starts in its wingman slot, not on the captain (#479)

**Landed.** No code in this plan: PLAN-career-legends-coop's G62 (7b6c884e2) fixed #479 before this plan
began and left the issue open. The reporting log was written on a build older than that commit (its
spawn lines read `#0 of 1`, the one-entry spawn list). The cause was the warp: both human seats were
built on the captain's start and `SeatGuests` then warped the guest's plane to its slot, but a warped
airframe's kinematic body reaches the physics space only at the server's next step, so the captain's
first sweep at a first-tick release struck the host copy's body still on the start. The career's spawn
list is now one entry per network seat (`CareerDirector.SeatStarts`), each guest's in its slot, so
every plane is built where it starts on every machine and `SeatGuests` warps nothing. The test is the
`SpawnClear` leg every `FlyPair` co-op career suite runs (`NetCoopCareerSuites`): at each machine's
release it reads the guest's own plane and the host's copy, pose and physics-space airframe body, checks
both stand within 5 m of the guest's wingman slot and at least the slot's distance less 5 m off the
captain, and that no graze or crash is logged in the first 2 s. Files: none.

**Verified.** The complete battery on the plan branch with main merged in (b42fd6dff) passed: units 10233/0 (6 skipped), engine 615/0 (3 skipped), goldens 14 hash-identical. The item's targeted runs are in its commit message (`git log --grep=` its ID).

**Original approach (kept for reference).**

**Goal.** In a co-op career sortie every human seat starts at its own point, so no plane collides with
another at the release.

**Evidence (confidence: lead-only).** #479: in the host log of a cargo raid, both human seats spawn
at the same position and heading; `CareerDirector.SeatGuests` (CareerDirector.cs:1078, per the issue)
warps each guest to its wingman slot afterwards on every machine, yet the host's copy of the guest
was on the captain's spot at the release, and the captain crashed into it at 0.0 s.

**Approach.** Find which copy keeps the captain's point (the host's copy of the guest, per the log)
and give the guest's plane its wingman slot before the first frame on every machine, from the slot
the seat already names. <TODO: confirm in the code whether the spawn or the warp is at fault.>

**Model recommendation.** high: a network ordering fault across machines.

**Verify.** A loopback co-op career test starts a sortie with one guest and checks the two human
planes' positions differ by at least the wingman spacing on the first frame on both machines.

**⚠ Traps.** Three of four launches in the reporting log survived, so a single green launch proves
nothing; the test must read positions, not wait for a crash.

## A2 ☑ A borrowed zeppelin shows one mesh per part on every mission (#469)

**Landed.** No code in this plan: PLAN-career-legends-coop's G63 (2dcebfc32) fixed #469 before this plan
began and left the issue open, with a comment that it closes when career lands. The one place every
borrowed hull passes through is `CareerDirector.Begin`, which poses the client's hull and the enemy hull
on every machine through `Site.Pose`: the lending mission's RESET_STATEs, then each part
`Site.DestroyedStates` reads off the same definitions (a node a definition switches on where it switches
a healthy twin off and no reset holds on, such as a torpedo hit's `burnpanels`). Only the lending
mission's animation definitions are read, not the whole mission. C2/M05's `brokenzep` pods, which no
definition switches, stay a named case. The test is G63's `career-borrowed-hulls` (release tier): it
flies every job with a borrowed hull (client defence, escort, cargo raid) on C2 to C5 and checks no
destroyed-state part draws beside its healthy twin at spawn; `net-coop-career-hulls` checks the same on a
co-op host and guest. With the two `Site.Pose` calls disabled, `career-borrowed-hulls` fails on all nine
borrowed hulls (C4's client defence lists `burnpanels`, `burnpl1`..`burnprb2`, `gasbagleft`/`right`,
`propstill` and `structureleft`/`right` beside their twins). Files: none.

**Verified.** The complete battery on the plan branch with main merged in (b42fd6dff) passed: units 10233/0 (6 skipped), engine 615/0 (3 skipped), goldens 14 hash-identical. The item's targeted runs are in its commit message (`git log --grep=` its ID).

**Original approach (kept for reference).**

**Goal.** A zeppelin a career sortie borrows from another mission draws its healthy meshes only, on
every chapter.

**Evidence (confidence: lead-only).** #469: a C4 client defence borrows `cargozep2` from M05 into
IA1, which never loads M05's reset states, so the burnt panels, broken crane and story pods show
beside the healthy hull. The fault has turned up on other sorties; the issue asks for one generic fix.

**Approach.** When a sortie borrows a hull, apply its own mission's reset states (or the equivalent
hide list) to it, in the one place every borrowed hull passes through. <TODO: find that place and
whether the reset states can be read without loading the whole mission.>

**Model recommendation.** high: a fix across every chapter's borrowed hulls.

**Verify.** A suite places every hull the career borrows, on every chapter that lends one, and checks
no destroyed-state mesh is visible at the start; the C4 client defence capture before and after.

**⚠ Traps.** Do not fix C4's `cargozep2` alone: the issue asks for the generic fix.

## A3 ☑ The pause menu pauses the game's sound (#506)

**Landed.** The issue held: the pause halted the sim clock, but only the own plane's engine, whine and
rattle loops followed it (`FlightAudio.SetPaused`); every other player under the session (AI engines and
guns, gun voices, one-shots, world emitters, the mission radio) and the mission's score played on.
`Launch/SessionSoundPause.cs` follows `PauseState.Changed`: when the pause halts the clock (not a
network overlay), it pauses every sounding `AudioStreamPlayer` and `AudioStreamPlayer3D` under the
session in place and the process's `MusicPlayer`, and the resume takes back only what it paused. The
menu's sounds play on `MenuAudioService`, outside the session, and are untouched. A network pause holds
nothing. The score pauses too, since the mission cues it and its battle ramp follows the mission's
combat (orchestrator default, open to the user). A results board's halt is unchanged. A side effect: the
pause PREFERENCES Music row has no score to judge a level by while paused. Files:
`CSVM/src/Launch/SessionSoundPause.cs` (new), `CSVM/src/Launch/GameSession.cs` (one line, the build),
`CSVM/src/Flight/Airframe/FlightController.cs` (comment), `CSVM/src/Testing/NetSessionSuites.cs`
(`net-pause-overlay` extended), `docs/architecture.md`, `docs/architecture/Launch.md`.

**Verified.** The complete battery on the plan branch with main merged in (b42fd6dff) passed: units 10233/0 (6 skipped), engine 615/0 (3 skipped), goldens 14 hash-identical. The item's targeted runs are in its commit message (`git log --grep=` its ID).

**Original approach (kept for reference).**

**Goal.** Opening the pause menu over a paused game silences the game's sound until it resumes; the
menu's own sounds play; in multiplayer, where the game runs on, its sound runs on.

**Evidence (confidence: lead-only).** #506, from the user's E54 note 4.

**Approach.** Pause the game's audio buses (or its players) where the pause menu pauses the tree, and
leave them when the session does not pause. <TODO: find where the pause menu pauses the game.>

**Model recommendation.** medium.

**Verify.** A test opens the pause menu in a single-player mission and in a loopback multiplayer
session and checks the game buses' state in each.

**⚠ Traps.** The engine loop, radio and music may live on different buses; check each one stops.

## A4 ☑ The refit blueprint draws no stray frame on a colour change (#475)

**Landed.** The flicker still happened after F68: `HangarBlueprint` held each top view under the whole
`HangarPreviewPose`, paint included, though its render reads no paint (the data pass replaces every surface). A
pattern, colour, shade or decal pick was a new pose, so `For` missed, `CareerRefitBlueprint.Compose` drew its
stand-in (the condition report, `CareerHangarContent.FitLines`, armour first, at the drawing's upper left) and no top
view, and the next frame rendered the same picture again and recomposed. `For` and `Hold` now key the pose with its
paint cleared (`Unpainted`), so a repaint finds the picture already drawn. The test
`APaintPick_KeepsTheBlueprintsTopView_EveryFrameComposingTheSettledPagesLayers` (`OriginalLogbookTests`) opens the
paint sheet over a held top view and, after each list pick (pattern, colour, shade, decal) and each sideways step,
checks the composed board has the settled page's overlay count, the top view's page, and no condition report at the
drawing's corner; it failed on the first pick before the fix. A hardpoint change still renders a new picture, since the
rockets it hangs are drawn, so it shows the stand-in until that render lands; #475 names only paint. Files: `HangarBlueprint.cs`,
`OriginalLogbookTests.cs`, `docs/architecture/UI.md`.

**Verified.** The complete battery on the plan branch with main merged in (b42fd6dff) passed: units 10233/0 (6 skipped), engine 615/0 (3 skipped), goldens 14 hash-identical. The item's targeted runs are in its commit message (`git log --grep=` its ID).

**Original approach (kept for reference).**

**Goal.** A colour change on the refit redraws the blueprint with no frame showing the armour readout
or another layer at its upper left.

**Evidence (confidence: lead-only).** #475, seen at the controls before PLAN-career-logbook F68
rebuilt the refit's paint page; it may no longer happen.

**Approach.** First reproduce on the current build (step the page through a colour change and compare
each frame's layers); close the issue with that evidence if it is gone, else fix what draws.

**Model recommendation.** medium.

**Verify.** The test the issue names: every frame of a colour change composes the same layers as the
settled page.

**⚠ Traps.** A gone symptom after F68 is a valid close; record the frames that show it.

# Wave B, travel and standing

## B11 ☑ Trip ambush rules: a cooldown and hostile gangs (#502)

**Landed.** The issue held: `Voyage.Ambushes` rolled every trip at `AmbushChance` 0.15 plus 0.05 per floor point, with no
memory of the last ambush and no standing term. The base is halved in the tunes (`AmbushChance` 0.075,
`AmbushChancePerThreatFloor` 0.025, so Manhattan's floor 3 runs 12.5 %). `CareerTravel.AmbushChance` takes a count of
hostile gangs and adds `AmbushChancePerHostileGang` 0.05 each, before the navigator's cut; `Voyage.HostileGangs`
counts the pirate gangs whose standing tier is at or below `AmbushHostileTier` 1 (disliked, below -25, or hated). The
share and the tier are orchestrator defaults, open to the user: with all four gangs hostile a floor 1 trip runs
27.5 %. The raiders skip their roll within `AmbushCooldownDays` 14 of `Voyage.LastAmbushDay`, the departure day of
their last ambush, which a raider ambush sets (a Legends-held one included). The hunters' `Heat.Hunted` roll stays
outside it: it neither waits for the cooldown nor starts one (Decisions row 6). The roll stays on its `ambush-<port>`
stream keyed by the day, so a skipped roll moves no other draw. The save writes the root's optional `ambushDay`; an
older file reads none. A side effect for the user: the navigator's one point a skill now takes a larger share of the
halved base, so a skill 8 or better navigator makes a floor 1 trip with no hostile gang ambush-free. Files:
`CareerTunes.cs`, `CareerTravel.cs`, `Voyage.cs`, `CareerStore.cs`, `CSVM.Tests/CareerTravelTests.cs`,
`docs/architecture/Session.md`, `docs/career-mode.md`.

**Verified.** The complete battery on the plan branch with main merged in (b42fd6dff) passed: units 10233/0 (6 skipped), engine 615/0 (3 skipped), goldens 14 hash-identical. The item's targeted runs are in its commit message (`git log --grep=` its ID).

**Original approach (kept for reference).**

**Goal.** Trip ambushes follow Decisions row 1: a 2-week cooldown, the base chance halved, each
hostile pirate gang adding its share.

**Evidence (confidence: lead-only).** #502; `CareerTunes.AmbushChance` 0.15 and
`AmbushChancePerThreatFloor` 0.05, `CareerTravel.AmbushChance` and `Ambushed` (read in this
session's grilling).

**Approach.** Keep the roll on its own `ambush-` dice stream; add the cooldown from the last
ambush's day, halve the base, add a per-hostile-gang share from the standing tiers. The shares are
tunes, flagged for the user.

**Model recommendation.** medium.

**Verify.** A test over many careers: no two ambushes inside the cooldown, a fresh career rarely
ambushed, one hostile to several gangs often; no other dice draw moves.

**⚠ Traps.** The hunters' separate ambush chance (`HuntedAmbushChance`) stays its own roll, outside
the cooldown and the hostile-gang shares (Decisions row 6).

## B12 ☑ A trader's markup on planes (#503)

**Landed.** The issue held: `Market.PlaneBuyPrice` and `UsedPlaneBuyPrice` priced a plane at the
catalogue's `BuyPrice` with nothing on top. `Market.PlaneMarkupOf(portSeed, week, tunes)` now draws a whole
percent from `CareerTunes.PlaneMarkupMin` (20) to `PlaneMarkupMax` (40) on its own `plane-markup` stream,
keyed by the port's seed and the week, the way `RollsBroker` draws the broker. It is pure, so it changes
with the payday's restock, needs no save field and moves no other draw. `PlaneMarkup` is the moored
port's this week, and `MarkedUp` puts it on a price. `PlaneBuyPrice` (and so `BuyAirframe`'s charge) and
`UsedPlaneBuyPrice` (and `BuyUsedPlane`'s) are marked up; every AIRCRAFT BUY line, sheet price, cash
refusal (`CareerPortContent.TradeLines`' `Short`), the pad pick and the pose aids read those two, so
the shown price is the price charged. A used plane is its value less its repair quote, marked up,
never under `UsedPlaneFloor`, a quarter of the marked-up new price (orchestrator default, open to the
user: the floor scales with the markup too). Rounds, rockets, guns, engines and every sale, a plane
sold by the gang included, are unchanged. No port offers a prize plane for sale in the code: a found
plane is the gang's own and only sells, so Decisions row 7's prize case has nothing to price. The
AIRCRAFT page shows "Markup 34 %" faded at the right end of BUY's heading line, where a scroll count
stands (orchestrator default, open to the user: the place and the word). Files:
`CSVM/src/Session/Career/Market.cs`, `CareerTunes.cs` (the two band values, after `UsedPlaneFloor`),
`CSVM/src/UI/Menu/Original/CareerAircraftSpread.cs`, `CSVM.Tests/CareerMarketTests.cs`,
`docs/architecture/Session.md`, `docs/architecture/UI.md`, `docs/career-mode.md`.

**Verified.** The complete battery on the plan branch with main merged in (b42fd6dff) passed: units 10233/0 (6 skipped), engine 615/0 (3 skipped), goldens 14 hash-identical. The item's targeted runs are in its commit message (`git log --grep=` its ID).

**Original approach (kept for reference).**

**Goal.** AIRCRAFT BUY prices carry a markup between 20 % and 40 %, drawn per port per week, on
planes only (Decisions rows 2 and 3).

**Evidence (confidence: lead-only).** #503, from the user's E54 step 6 verdict.

**Approach.** Draw the markup on its own dice stream keyed by port and week; apply it where AIRCRAFT
BUY prices a plane; show it on the AIRCRAFT page.

**Model recommendation.** medium.

**Verify.** A test: the same port and week draw the same markup, ports and weeks differ inside the
band, no other price or draw moves.

**⚠ Traps.** The markup applies to new and used planes alike, and to a prize the port offers for
sale (Decisions row 7); a plane the gang sells is unchanged.

## B13 ☑ Abandoning a contract costs standing (#504)

**Landed.** The issue held: `Jobs.AbandonContract` dropped a board contract with no consequence, and it is
the only abandon path (CONTRACTS' ABANDON through `CareerFeature.Abandon`; the bridge's base-defence case
lands on the same press). `Standing.Abandon` takes half of `CareerTunes.StandingGain` off the contract's
employer, rounded away from zero (5 at the shipped gain of 10), and moves no other faction, cash, debt,
ledger line, heat or fame. The success gain is a flat tune, so nothing about it waits on the flight; a
hidden double-cross is not counted, since the board may not have revealed it
(orchestrator default, open to the user). A base defence names no employer and costs nothing; an event
sortie costs nothing even where it names one (the merchant's defence names the port's nation). A board
contract carrying the studio's camera plane is a board contract and costs. The loss shows on the
STANDING page's figures, which read the live value; the ledger carries no standing lines, so none was
added. Abandoning now costs more than failing (`StandingFailedLoss`, 4), as the user's rule gives.
Files: `CSVM/src/Session/Career/Standing.cs`, `CSVM/src/Session/Career/Jobs.cs`,
`CSVM.Tests/CareerStandingTests.cs`, `docs/architecture/Session.md`, `docs/career-mode.md`.

**Verified.** The complete battery on the plan branch with main merged in (b42fd6dff) passed: units 10233/0 (6 skipped), engine 615/0 (3 skipped), goldens 14 hash-identical. The item's targeted runs are in its commit message (`git log --grep=` its ID).

**Original approach (kept for reference).**

**Goal.** ABANDON lowers the standing with the contract's employer by half of what flying it
successfully would have gained (Decisions row 4).

**Evidence (confidence: lead-only).** #504, from the user's E54 note 3.

**Approach.** Where ABANDON drops the contract, apply half the contract's success standing gain as a
loss to its employer, and record it where the standing page or the ledger shows it.

**Model recommendation.** medium.

**Verify.** A test: abandoning moves the employer's standing down by half the success gain and
nothing else.

**⚠ Traps.** A contract with no employer standing (a base defence, an event) has nothing to lose.

## B14 ☑ An ambush interrupts the trip, then CONTINUE TRAVEL (#501)

**Landed.** The issue held: `CareerState.Travel` settled the ambush at departure and moored at once, and the Chart's
zeppelin glided all the way in with the destination's pages open. The trip is still settled at departure as before (fuel,
days, mooring, the crew's arrival, no trip or arrival event for an ambushed trip), so no dice draw moves and the defence is
drawn on the same day as before. What is new is the hold: `Voyage.Held` (the port of departure and the `Trip` as taken),
which `Travel` sets when an ambush stands and `CareerState.ContinueTravel` clears once `Jobs.PendingDefence` is clear (won,
lost or conceded), changing nothing else. The strike falls at a fixed half of the route (`CareerChartPage.StrikeShare` 0.5,
orchestrator default, open to the user); since the trip is already settled, only the chart and the rail's day read it, so it
needs no draw. While held: the Chart glides the zeppelin to the strike and parks it there (also after a reload), the moored
note reads "Under way to" the port with the raiders' line, the skip row reads FIGHT THE RAIDERS and, once the fight is over,
CONTINUE TRAVEL, which glides the zeppelin on and lays the usual "N days passed on the way" and "Fuel paid" note; the rail
reads the strike's day (`CareerChartPage.HeldDay`, the days still to fly left out). The port pages are not offered: the
MARKET and AIRCRAFT tabs are closed (grey plates, `OpenTab` refuses, `StepTab` steps over, `OpenLast` falls back to
CONTRACTS), `Voyage.Board` and `Voyage.Recruits` answer empty (so CONTRACTS shows no board and CREW no recruits), the yard
refuses ("The zeppelin is under way"), as do TRAVEL, WAIT A DAY and `Jobs.TakeEventSortie`. CONTRACTS, CREW and ZEPPELIN stay
open for the gang's own business; CONTRACTS still carries the raid as THE JOB and is where a gang that cannot fly concedes.
The save writes the root's optional `heldFrom`, `heldDays` and `heldFuel`; an older file reads moored. The crossing and
overland worlds are untouched (`career-crossing`, `career-overland`). One accepted inconsistency: the career's calendar
(`state.Day`, the coming events, the ledger) already stands on the arrival day while held, only the rail shows the strike's.
Pose aids `career:voyage-held` and `career:voyage-continued` (the hold laid on, not rolled). Files: `Voyage.cs`,
`CareerState.cs`, `CareerStore.cs`, `Jobs.cs`, `Zeppelin.cs`, `CareerFeature.cs`, `CareerBridgeContent.cs`,
`CareerBridgePage.cs`, `CareerMapContent.cs`, `CareerChartPage.cs`, `OriginalLogbookScreen.cs`, `CareerTravelTests.cs`,
`OriginalLogbookTests.cs`, `docs/career-mode.md`, `docs/architecture/Session.md`, `docs/architecture/UI.md`,
`docs/org/menu-inventory.md`.

**Verified.** The complete battery on the plan branch with main merged in (b42fd6dff) passed: units 10233/0 (6 skipped), engine 615/0 (3 skipped), goldens 14 hash-identical. The item's targeted runs are in its commit message (`git log --grep=` its ID).

**Original approach (kept for reference).**

**Goal.** An ambushed trip stops the chart's travel animation where the raiders strike, the fight
flies from there with no port page reachable, and CONTINUE TRAVEL finishes the trip.

**Evidence (confidence: lead-only).** #501, from the user's E54 step 2 verdict.

**Approach.** Settle where in the trip the ambush strikes; hold the travel motion there; offer the
fight on the moored note's place; after the debrief, CONTINUE TRAVEL resumes the motion and the
arrival. The crossing (C21) and overland (C22) worlds are unchanged. <TODO: where the trip stands in
the save while paused.>

**Model recommendation.** high: a new state in the trip and the save.

**Verify.** Logbook tests: an ambushed trip pauses, no port page opens, CONTINUE TRAVEL arrives; a
save made mid-trip reloads paused; captures of the paused chart.

**⚠ Traps.** Runs after B11, which changes the same roll.

# Wave C, prose and tuning

## C21 ☑ Prose for base defences and ambushes (#468, #508)

**Landed.** The issue held: a base defence's briefing (any `DefenceKind`) fell back to `CareerBriefing`'s lines
without the objectives, under F72's Target line: "Base defence, threat N of 5: raiders are closing in on the
zeppelin." (or "Ambush, ... over the open sea / over open country."), the area's distance and bearing, the first
wave's count, the reserve's release and "Zeppelin near". `career_prose.py` gains a `defences.<DefenceKind>` cell per
kind, 8 crew-chief variants each, written through its `claude-code` backend: `Ambush` (raiders at the mooring),
`Crossing` (fighters jumped over the open sea on the crossing to the port), `Overland` (jumped over the region's land
on the trip), and `Collectors` and `Hunt` too, so no base defence a career can launch falls back (orchestrator
default, open to the user). Each variant must name `{raiders}` and `{port}`, and `{place}` where the kind has one;
the validator drops a line missing one. Four hunt lines that put the navy hull on the water were hand-edited, since a
hunt can come at an inland port. `CareerProse.Story` reads a `JobType.Defence` contract without an event by
`Jobs.PendingDefenceKind`: `{raiders}` is `CareerSorties.DefenceFaction`'s names, else "raiders under no flag" (a hunt
with no law to send has none, so it keeps the old lines); `{port}` is the port the defence is pending at; `{place}` is
that port's areas, "over " + `CareerPorts.PlaceOf` for an overland ambush, none on a crossing. The briefing and THE
JOB on CONTRACTS both show the story. The slip's head is now THE JOB's (`CareerContractsContent.JobHead`), so a crossing
or overland ambush heads AMBUSH on both pages, and a base defence's head drops the "$0" the board head gave it. New pose aids `career:briefing-raid`, `briefing-crossing` and
`briefing-overland`. Files: `CSVM/data/career_prose.py`, `CSVM/data/career_prose.json`,
`CSVM/src/Session/Career/CareerProse.cs`, `CSVM/src/UI/Menu/Original/CareerPoseAid.cs`, `CSVM.Tests/CareerProseTests.cs`,
`docs/architecture/Session.md`, `docs/architecture/UI.md`, `docs/org/menu-inventory.md`.

**Verified.** The complete battery on the plan branch with main merged in (b42fd6dff) passed: units 10233/0 (6 skipped), engine 615/0 (3 skipped), goldens 14 hash-identical. The item's targeted runs are in its commit message (`git log --grep=` its ID).

**Original approach (kept for reference).**

**Goal.** A base defence's and each ambush's briefing opens with a story in the contract stories'
tone, naming the raiding gang and where it struck.

**Evidence (confidence: lead-only).** #468: `career_prose.json` has neither `jobs.Defence` nor
`events.BaseDefence`, so `CareerProse.Story` returns null and the briefing falls back to the old
detail lines. #508 asks the same for the crossing and overland ambushes.

**Approach.** Write the cells through `career_prose.py` for the base defence, the crossing ambush and
the overland ambush; check the briefing no longer falls back.

**Model recommendation.** medium.

**Verify.** A test that each ambush kind's briefing reads a story; captures of the three briefings.

**⚠ Traps.** PLAN-career-logbook F72 changed the briefing slip (Employer, Target, numbered
objectives); read its Landed text first.

## C22 ☑ Pirate gangs as employers more often (#478)

**Landed.** A pirate gang is an employer kind of its own, `EmployerKind.Pirate`, appended after `Broker` and never drawn:
the board draws its employer kind over the first four values as before, then converts an offer of a gang's job (patrol,
strike, bounty, duel, zeppelin assault, cargo raid, read from `career_factions.json` through `Factions.Offers`) to a
pirate hire where its `ContractBoard.PirateStream` dice, keyed by the offer's id, fall under
`CareerTunes.PirateEmployerChance`. **0.25, orchestrator default, open to the user.** The hire keeps the offer's job,
threat, fee, expiry and seed; only the employer faction, its target and the double-cross roll move. `Factions.Assign`
picks a pirate hire's gang among the four gangs, a rival homed in the port's region weighing `HomeGangWeight` (3); no
other kind's pick changes. A gang never targets itself (its enemies exclude it). Pirate work draws the broker's heat and
double-cross chance, and standing moves with the gang and against its target as for any employer. Board census over
every port, 100 career seeds, 40 days (34,301 offers, with rivals): a gang employed 21.1 % of the offers before (20.4 %
to 22.4 % by region, all through militia and broker draws) and 32.8 % after (31.3 % to 35.4 %); on the six gang jobs
the gang share rose from 22 % to 32 % each to 40 % to 49 % each. 39 % of the pirate hires go to
a region's home rival. Pins: the stream's number keeps every pinned `--career-seed=` and suite career seed's first offer
unconverted at any chance up to 0.4, so no pinned sortie moves; full boards (the adaptive suites that search 1..500 or
1..20 seeds, the pose aids' boards) move where an offer converts, by design. Found beside it, not changed: a militia
escort, recon or smuggling run falls back to every faction of its kinds (`Assign`'s pool), so a gang already employs some
escorts, recons and smuggling runs through the militia and broker draws; tightening that would move pinned rolls'
employers. Files: `ContractBoard.cs`, `Factions.cs`, `CareerTunes.cs`, `Heat.cs`, `ContractModifiers.cs`,
`CareerPirateEmployerTests.cs` (new), `CareerReconTests.cs` and `CareerSmugglingTests.cs` (their stream comparisons
run with no pirate hire), `docs/architecture/Session.md`.

**Verified.** The complete battery on the plan branch with main merged in (b42fd6dff) passed: units 10233/0 (6 skipped), engine 615/0 (3 skipped), goldens 14 hash-identical. The item's targeted runs are in its commit message (`git log --grep=` its ID).

**Original approach (kept for reference).**

**Goal.** Pirate gangs hire the player's gang noticeably more often.

**Evidence (confidence: lead-only).** #478: `ContractBoard` draws `EmployerKind` evenly from Nation,
Corporation, Militia and Broker (ContractBoard.cs:230, per the issue); a gang employs only under
Militia and Broker.

**Approach.** <TODO: the issue's "Done when" was not read in the triage; read it and follow it.>

**Model recommendation.** medium.

**Verify.** A board census over many seeds before and after, gang employers' share named.

**⚠ Traps.** A change to the employer draw moves every pinned board seed; say which pins move and
re-pin only by design.

# Wave D, flight check, market and glyphs

## D31 ☑ REARM buys what the chosen loads are short of (#462)

**Landed.** The issue held: the flight check had no way to buy, and a plane's kept specialist round the hold no longer
covered flew slug (`CareerSortieDraft.Kept`) until the gang went to the Market tab. `Market.RearmLines(seats, cluster)` sums
each line's claims over the flying seats as `SortieOrder.Create` makes them (a gun group's full load, a pylon's rack, slug
never), rounds what passes the hold up to whole packages or racks (`RearmLine`), and prices them at `PackageBuyPrice` and
`RackBuyPrice`. A line the shelf, or the cash the lines before it left, cannot cover whole is named (`RearmLine.Short`, "the
shelf is short" or "the cash is short") and not bought; the rest is (orchestrator default, open to the user: a line is bought
whole or not at all, never the part that would arm some seats). `Market.Rearm` buys through `BuyRounds` and `BuyRockets`, so
price, `LedgerCategory.Ammunition` line and shelf are the Market tab's; `Market.RearmRefusal` ("The zeppelin is under way")
refuses it all while B14's `Voyage.Held` stands, the gang's only state away from a moored shelf. `CareerSortieDraft.RearmLines`
and `Rearm` ask, for each flying seat the machine edits, for its plane's kept rounds and racks (what `Kept` reads), and for any
other seat (a co-op guest's) for its pick as it stands; after the buy each such seat is seated again through `Kept`, so the
loads stand as chosen. A spare left aboard and a seat with no pilot are not rearmed. REARM stands on the armourer's chit, in the
free plaque slot beside BACK TO THE ROSTER, and buys for every flying seat, not only the chit's (orchestrator default, open to
the user). It reads "REARM $N", the cost of what it buys, and greys as plain REARM when nothing is short, when every short line
is uncovered, or while the trip is held (orchestrator default, open to the user). The chit's foot names in red the refusal, else
each uncovered line and why. A co-op guest has no REARM. New pose aid `career:flight-rearm`. No CareerTunes value. Files:
`CSVM/src/Session/Career/Market.cs`, `CSVM/src/UI/Campaign/CareerSortiePages.cs`,
`CSVM/src/UI/Menu/Original/CareerSortieFlightCheck.cs`, `CSVM/src/UI/Menu/Original/OriginalLogbookScreen.cs`,
`CSVM.Tests/CareerRearmTests.cs`, `CSVM.Tests/OriginalLogbookTests.cs`, `docs/architecture/Session.md`,
`docs/architecture/UI.md`, `docs/career-mode.md`, `docs/org/menu-inventory.md`.

**Verified.** The complete battery on the plan branch with main merged in (b42fd6dff) passed: units 10233/0 (6 skipped), engine 615/0 (3 skipped), goldens 14 hash-identical. The item's targeted runs are in its commit message (`git log --grep=` its ID).

**Original approach (kept for reference).**

**Goal.** One press on the flight check buys from the moored port's shelf exactly the packages the
seats' chosen loads lack, showing the cost before the press and naming what cannot be covered.

**Evidence (confidence: lead-only).** #462; purchases go through `Market` (`BuyPrice`, the ledger
category, the shelf stock), never a second price rule.

**Approach.** Compute the shortfall from the seats' chosen gun kinds and racks against the hold, price
it through `Market`, buy what the shelf and the cash cover.

**Model recommendation.** medium.

**Verify.** Tests: a short hold is filled exactly, a short shelf or purse names the line and buys the
rest, the ledger records it as a Market buy.

**⚠ Traps.** PLAN-career-logbook C38 sells in packages; buy whole packages.

## D32 ☑ A port sells its cheap goods (#465)

**Landed.** The issue held: `Market` had `SellCargo` and no buy, and crates reached the cargo hold only from captured
hulls and the hooked crate. Each port's shelf now stocks its `Port.Cheap` goods (`PortShelf.Goods`, `CratesOf`,
`TakeCrates`): `Restock` takes the port's cheap list and `RestockGoods` rolls 1 to `CareerTunes.MaxGoodsCrates` crates
of each on its own `goods` stream, keyed by the port's seed and the week as the shelf's own stream is, scaled by the
owner's `StandingStockFactors` like every shelf count. So the stock refreshes each payday and no other draw moves.
**`MaxGoodsCrates` 4, orchestrator default, open to the user**: the first hold level's cap, so a starting zeppelin can fill
its hold with one good. `Market.BuyCargo` buys crates into the cargo hold as a `LedgerCategory.Market` line ("2 x Liquor
crate"); it is refused past the shelf, past the hold's room (`CargoRoom`) and while `Voyage.Held` stands. **The buy price,
orchestrator default, open to the user**: `CargoBuyPrice` is the port's own crate price (`Cargo.PortPrice`, 0.8 of the
base at a cheap port) at `Market.BuyPrice` (the quartermaster's cut, the owner's standing, the economy's `CostScale`),
never under `CargoPrice`, what the port itself pays. The floor stops a skilled quartermaster from buying and selling back at
one port for a profit; it means the quartermaster's cut rarely lowers a crate's price. With the default tunes a crate costs
0.8 of the base and fetches 1.3 at a dear port, 0.5 of the base gained a crate (Kapuai's Liquor: $400 bought, $650 at
Hollywood). Even the Harsh economy at a hostile owner (1.25 x 1.2 x 0.8 = 1.2) stays under the dear 1.3. A bought crate
is a crate like a captured one: it sells at any port by `CargoPrice` and the save keeps it by goods name. The shelf's
crates save as the always-written `shelf.goods` (counts by goods name, a sold-out good at zero); an older file rolls the
week's. A lawless port sells its cheap goods as any port does, and neither a hunt nor a closure adds a rule: a closed port
refuses the mooring, so its market is out of reach anyway (orchestrator default, open to the user, the issue's open note).
The MARKET page lists the port's goods on the shelf beside the hold's crates in the same table (CARGO and EVERYTHING):
the Shelf cell now counts a crate, the price cell reads the buy price while the shelf has some, BUY and BUY ALL stop at
the hold's room, the refusal reads "The cargo hold is full", and a crate's facts add "Cargo hold: N of M crates". New pose
aids `career:market-goods` and `career:market-goods-bought`. Files: `CSVM/src/Session/Career/Market.cs`, `PortShelf.cs`,
`CareerTunes.cs` (`MaxGoodsCrates`, after `CrateAtOnceShare`), `CareerState.cs`, `CareerStore.cs`,
`CSVM/src/UI/Menu/CareerFeature.cs`, `CSVM/src/UI/Menu/Original/CareerMarketContent.cs`, `CareerMarketSpread.cs`,
`OriginalLogbookScreen.cs`, `CSVM.Tests/CareerCargoTests.cs`, `CSVM.Tests/CareerMarketContentTests.cs` (the "a crate is never
on the shelf" test rewritten by design), `docs/architecture.md`, `docs/architecture/Session.md`, `docs/architecture/UI.md`,
`docs/career-mode.md`, `docs/org/menu-inventory.md`.

**Verified.** The complete battery on the plan branch with main merged in (b42fd6dff) passed: units 10233/0 (6 skipped), engine 615/0 (3 skipped), goldens 14 hash-identical. The item's targeted runs are in its commit message (`git log --grep=` its ID).

**Original approach (kept for reference).**

**Goal.** A port's market sells its cheap goods by the crate, so a cargo run between a cheap and a
dear port pays.

**Evidence (confidence: lead-only).** #465: crates reach the hold only from captured hulls; each
port's cheap and dear goods (`career_ports.json`, `Cargo.cs`) set only a sale price.

**Approach.** Offer the port's cheap goods with a price and a stock limit; bought crates take hold
space and sell anywhere by that port's price; the Market page shows them beside the hold.

**Model recommendation.** medium.

**Verify.** Tests: a buy and a sale at a dear port gain money, stock limits hold, saves keep crates.

**⚠ Traps.** The stock limit per visit or per day is a tune; flag it.

## D33 ☑ Controller glyphs for the logbook's tab and filter commands (#463)

**Landed.** The issue held: nothing in the logbook drew a control. The shell takes seat 0's hints from the presentation
(`OriginalShell.Hints`, read by modules through `IOriginalScreenHost.Hint`), composed by `MenuInput.Hint` over the seat's
own keymap and last-pressed device, so a rebinding moves them and a handover redraws them (`DeviceMoved`). They name the
active side's binding alone (`otherSide: false`, new on `MenuInput.Hint`, `ControlLine.For` and
`ActiveDevice.PromptBinding`, default unchanged): the issue's trap says a keyboard player sees a key or nothing, and the
default fallback would have shown a keyboard seat LT and RT on the Market. The rail's two hints stand on the day's line
just outside the rail art's brass posts, the previous tab's ending at x 138 against the gang's pane and the next tab's
starting at x 893 before the cash, so no plate moves (`CareerLogbookChrome.ComposeRailHints`); they show on the sortie
steps' rail too, which steps on the same commands. A pad shows LB and RB, the shipped keyboard "Pageup" and "Pagedown".
The Market's LT and RT stand 6 px either side of its four filter tabs; the shipped keyboard binds no filter key, so a
keyboard seat sees none there. No other page uses the filter commands: `StepFilter` is the Market's alone (the Hangar's
HOLD and HANGAR bookmarks, the Aircraft's BUY and SELL, the Crew's lists and the flight check's and refit's clipboards are
pressed rows or sideways steps). A glyph draws at 1.6 times its line's size, centred on the line's capitals, since the
font's shoulder and trigger glyphs ink about half their height; a key's words draw at 0.75 of it on the line's baseline,
so "Pageup" clears a three-digit day. Orchestrator default, open to the user: the placement, both scales and the
words' colour (the rail's day ink). `--debug-pad-hints` makes the menu's first seat name its pad for a capture. Files: `CSVM/src/UI/Menu/Original/CareerLogbookChrome.cs`, `CareerMarketSpread.cs`,
`OriginalLogbookScreen.cs`, `OriginalShell.cs`, `OriginalScreenHost.cs`, `OriginalPresentation.cs`,
`CSVM/src/UI/Boards/MenuInput.cs`, `CSVM/src/Display/ControlLine.cs`, `CSVM/src/Bindings/ActiveDevice.cs`,
`CSVM/src/Spec/LabSpec.cs`, `CSVM/src/Launch/ProcessMenu.cs`, `CSVM.Tests/OriginalLogbookTests.cs`, `docs/cli.md`,
`docs/architecture/UI.md`, `Display.md`, `Bindings.md`.

**Verified.** The complete battery on the plan branch with main merged in (b42fd6dff) passed: units 10233/0 (6 skipped), engine 615/0 (3 skipped), goldens 14 hash-identical. The item's targeted runs are in its commit message (`git log --grep=` its ID).

**Original approach (kept for reference).**

**Goal.** The tab rail shows LB and RB at its ends, and the Market's filter tabs LT and RT, as
controller glyphs for the seat's device.

**Evidence (confidence: lead-only).** #463: `ControlGlyphs` and `MenuInput.Hint` exist; the logbook
does not use them.

**Approach.** Draw the glyphs through `MenuInput.Hint` so a keyboard seat sees its keys and a seat
with no binding sees none.

**Model recommendation.** medium.

**Verify.** A test of the rail's glyphs for a pad seat and a keyboard seat; a capture.

**⚠ Traps.** No hint lines on career screens: glyphs only, no sentences.

# Wave E, co-op and Legends

## E41 ☑ A downed co-op player with no relaunch gets a free camera (#480)

**Landed.** The view a downed co-op player gets was two paths. A Legends (story) mission runs the
campaign's co-op loss rule on every machine, a net guest's included: `CampaignDirector.OnPlayerDown`
hands a downed seat's pane to `SpectateHandoff`, whose `SpectatorCamera` already follows a plane still
up, flies free on any move key and locks back on with the target key. That path needed nothing. A
contract sortie's guest did not: its last down (`CareerDirector.HoldDown`, the relaunch used, refused or
expired) only held the wreck, leaving the pane on the crash camera. `HoldDown` now calls the session's
`BeginSpectate`, the same `BeginCampaignSpectate` hand-off, so the guest watches its copy of the captain
and gets the same free camera. The spectator is a local node with no reference to the wire, and the
wreck stays pinned, so nothing it does reaches the host or the sortie. Binding (orchestrator default,
open to the user): the spectator's existing camera map, a move key (WASD/QE, the left stick or the
shoulders) to go free and the target key (`F`, pad `X`) to lock back onto the nearest plane up and step
outward; no legend is drawn there today, so none was added. Files: `Session/Career/CareerDirector.cs`,
`Launch/GameSession.cs`, `Flight/Camera/SpectatorCamera.cs` (a test seam, `KeysForTest`),
`Testing/NetCoopCareerSuites.cs`, `Testing/CareerSuites.cs` (`Settle` made internal),
`analysis/headless-limits.json` (a `headlessPhotos` entry), `analysis/engine-suite-weights.json`
(`net-coop-career` measured 15 to 23 s alone, already release tier), `docs/architecture/Session.md`.
The test is `net-coop-career`'s `FreeCamera` leg: after the spare's crash, the guest's pane follows its copy
of the captain and the host's pane takes nothing; two seconds of the move keys (through `KeysForTest`, the
in-process stand-in for the keyboard) free it 360 m off; the guest sends the same 42 payloads it sends
in two idle seconds, and both directors' endings, the host's row for the guest's plane, the guest's report
words, the enemies and the wrecks read the same before and after; the target key then locks it back,
centred, onto a plane still up. With the `HoldDown` call removed the first check fails. A Legends guest's
path is the campaign's, unchanged and not re-tested here.

**Verified.** The complete battery on the plan branch with main merged in (b42fd6dff) passed: units 10233/0 (6 skipped), engine 615/0 (3 skipped), goldens 14 hash-identical. The item's targeted runs are in its commit message (`git log --grep=` its ID).

**Original approach (kept for reference).**

**Goal.** A downed co-op player with no relaunch can switch to a free camera and back to following a
plane; the camera sends nothing to the host.

**Evidence (confidence: lead-only).** #480.

**Approach.** <TODO: find the follow view a downed player gets today and the free camera the engine
already has.>

**Model recommendation.** medium.

**Verify.** The loopback co-op test the issue names: the guest is downed, its free camera moves, the
sortie runs on unchanged on both machines.

**⚠ Traps.** The camera must not reach the sortie's state.

## E42 ☑ The co-op guest sees the full debrief (#481)

**Landed.** No code: PLAN-career-legends-coop G69 (commits 731aece18 and 0fad8993d) built it before this plan began. The host sends the report its debrief shows (`CareerDebriefWord`) to its guests, who open the host's debrief with their own plane first; G70 adds the host's pencil and stamps to the guest's chart. The issue stayed open after G69 landed.

**Verified.** The complete battery on the plan branch with main merged in (b42fd6dff) passed: units 10233/0 (6 skipped), engine 615/0 (3 skipped), goldens 14 hash-identical. The item's targeted runs are in its commit message (`git log --grep=` its ID).

**Original approach (kept for reference).**

**Goal.** Each guest sees the host's debrief with its own plane and kills marked, and cannot act on
it.

**Evidence (confidence: lead-only).** #481; phase 6 decision 13 gave a guest a short result.

**Approach.** Send the host's settled result to the guests and compose the debrief from it on the
guest; the hangar, market and crew stay the host's.

**Model recommendation.** high: a new message on the co-op protocol.

**Verify.** The loopback test the issue names: the guest's debrief lines match the host's.

**⚠ Traps.** A protocol change; check the version handshake.

## E43 ☑ The co-op guest picks which AI wingman's seat it takes (#482)

**Landed.** The issue held: a guest's seat came only from the host's pilot list (`CareerSortieHost.SeatGuest`) or the
first free wingman's seat, and the guest's flight check edited its own seat alone. Now, on a guest's flight check, the
pilot cell of another AI wingman's seat it may take is live (`CareerSortieHost.TakesSeat`: a wingman's seat with a pilot
that `GuestRefusal` admits and no other guest flies, so never the captain's). A press asks the host for it
(`AskSeat`). The ask rides on the guest's career pick word (`CareerCoop.WriteGuestPick`'s optional `asks` and `seat`)
under a count of its own, kept on every later pick so a plane or load pick sent after it never hides it. The host's
`StepHost` settles the pick first (it was made for the seat the guest flew), then a new ask in join order (`TakeSeat`):
a seat `GuestRefusal` refuses or another guest flies is refused, the words "a guest already flies it" (`CareerSorties`'
own) on the guest's pilot cell. Otherwise every other guest is pinned where it flies, so an unplaced one does not slide
into the seat being left, and the asking guest is pinned on the new seat, as the host's pilot list pins one. The host's
roster names the guest there with that seat's pilot under it, and the host moves it back through the pilot list as
before; a host pin stands until the guest asks again, since the host settles an ask only when its count changes. A new
sortie (`Open`) counts each guest's last ask as settled, so an ask for the sortie before pins nothing on it. LAUNCH
carries the pinned seats as `GuestSeats`, unchanged. A Legends act's guest flies a spare and asks nothing. The look
(orchestrator default, open to the user): the pick is a press on the seat's pilot cell, live where it may be taken, with
no list and no hint; a guest's own seat still lifts its pilot list. Protocol: the field is additive JSON inside the
existing `CoopCareerMessage` pick (kind 2), so no message byte changes. The join's version handshake compares
`BuildVersion` major.minor (`docs/tooling.md`, "Which number to bump"), which the release that ships this raises as a
minor; nothing is bumped here. A build without the field sends no ask and reads one as absent. Poses:
`career:flight-coop:picked` (Nathan's ask for wingman 3 settled on the host) and `career:coop-guest-sortie:seat` (the
guest's cursor on wingman 3's live pilot cell). Files: `Session/Career/CareerCoop.cs`,
`UI/Menu/Original/CareerSortieHost.cs`, `UI/Menu/Original/CareerSortieFlightCheck.cs` (the pilot cell's press and
liveness, two small edits), `UI/Menu/Original/OriginalPresentation.cs`, `UI/Menu/NetDoorAid.cs` (`TellCareerPick`),
`CSVM.Tests/OriginalLogbookTests.cs`, `docs/architecture/UI.md`, `docs/career-mode.md`, `docs/org/menu-inventory.md`.
The test is `OriginalLogbookTests.ACareerCoopGuest_PicksAnAiWingmansSeat_TheHostSeesItAndCanMoveIt_AndTwoGuestsCannotShareOne`,
a host and two guest logbooks on a three-way loopback wire: the guest's roster offers wingman 3 and not the captain's or
the other guest's; its press reaches the host, whose roster names it on wingman 3 over that seat's pilot, and the other
guest keeps its seat; the host opens the sortie afresh and the guest is unplaced on wingman 1 until it asks for
wingman 3 again; both guests ask for the freed wingman 1 in one frame, the first joined takes it and the second is
refused, keeping its seat, with the refusal on its cell; the host moves the first back to wingman 3 and the standing ask
does not undo it; the second then takes wingman 1 by its own pick, and LAUNCH's `GuestSeats` are 3 and 1.

**Verified.** The complete battery on the plan branch with main merged in (b42fd6dff) passed: units 10233/0 (6 skipped), engine 615/0 (3 skipped), goldens 14 hash-identical. The item's targeted runs are in its commit message (`git log --grep=` its ID).

**Original approach (kept for reference).**

**Goal.** Before launch a guest picks one of the AI wingmen's seats in the co-op lobby; the host sees
and can override it.

**Evidence (confidence: lead-only).** #482; phase 6 decision 11 had the host assign it.

**Approach.** <TODO: find the co-op lobby's seat list and the flight order it reads.>

**Model recommendation.** high.

**Verify.** The loopback test the issue names: a pick reaches the host and launches the guest in that
seat; two guests cannot take one seat.

**⚠ Traps.** Runs after E42 (both touch the co-op messages).

## E44 ☑ A Legends briefing plays its narration and timed reveal (#474)

**Landed.** The issue held: `OpenLegends` loaded the briefing with no sound archive and kept only the reveal run to its
end. It now loads it with the install's `soundsh.zbd` (the game data, never a modding folder) and keeps the live
`CampaignBriefing` as `LegendsBriefing.Playing` where the archive holds the mission's narration wav; the end state stays for
the flight check, the debrief and a mission without its wav. No second timeline: the presentation's `TickBriefing` runs
`OriginalLogbookScreen.AdvanceBriefing` beside the campaign's, which plays `Playing` while the briefing step shows and
restarts it on each arrival, and begins the narration through `IMenuAudio.BeginNarration` whenever its `NarrationStarts`
rise. Any screen but the two briefings ends the narration, so another step, a tab, Back or launching stops it at once. The
map draws the reveal as it stands (`ComposeStory`'s `playing`), and the slip's OBJECTIVES writes the lines the reveal has
reached, as the campaign's note fills in. A REPLAY plaque stands between FLIGHT CHECK and BACK TO THE LOG on a playing
briefing (three plaques across the slip's foot). The pad and key binding reuses the existing `MenuPresets` action (`MenuCommands.Contents`, P and the pad's X),
which the Original shell read nowhere, rather than a new action: orchestrator default, open to the user. The
`career:legends-briefing:<seconds>` aid holds the reveal that far in for a capture. Files:
`CSVM/src/UI/Campaign/CareerSortiePages.cs` (`OpenLegends`, `LegendsBriefing.Playing`, `Frame`),
`CSVM/src/UI/Menu/Original/CareerSortieBriefing.cs`, `OriginalLogbookScreen.cs`, `OriginalPresentation.cs`, `OriginalShell.cs`,
`CSVM/src/UI/Menu/MenuCommands.cs` (doc), `CSVM/src/Testing/MenuOriginalCampaignSuites.cs` (new suite
`menu-career-legends-briefing`), `analysis/engine-suite-weights.json`, `CSVM.Tests/OriginalLogbookTests.cs`,
`CSVM.Tests/GameFilesData.cs` (`GameFilesFact.AlsoExtracted`), `docs/architecture/UI.md`.

**Verified.** The complete battery on the plan branch with main merged in (b42fd6dff) passed: units 10233/0 (6 skipped), engine 615/0 (3 skipped), goldens 14 hash-identical. The item's targeted runs are in its commit message (`git log --grep=` its ID).

**Original approach (kept for reference).**

**Goal.** A Legends mission's briefing in the career plays the original's timed reveal and narration
on the sortie window, can be replayed, and stops when the page is left.

**Evidence (confidence: lead-only).** #474: the career shows the reveal's end state
(`CareerSortieBriefing.ComposeStory`); the story campaign plays it (`CampaignBriefingPage.NarrationWav`,
`NarrationStarts`).

**Approach.** Reuse the campaign briefing's timeline and narration on the career's sortie window.

**Model recommendation.** medium.

**Verify.** The test the issue names; a capture mid-reveal.

**⚠ Traps.** Leaving the page must stop the narration.
