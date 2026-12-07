# Career scenarios, an authored mission editor

**ACTIVE PLAN** (written 2026-12-06). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan builds career scenarios: single, authored missions that a player makes in an in-game
editor, flies as a test flight, shares as a file, and meets on a port's board as a paid contract.
The author of CSVM ships a set of them as game data; players make their own under
`<dataRoot>/Mods/Scenarios`. A scenario names its world (a chapter's ground or a generated biome
at a seed), its job, its placed targets, its briefing, the enemy and allied flights with their
skill, the zeppelins in the air, and the gang's seats. The design comes from a throwaway HTML
prototype on branch `prototype/scenario-editor` (`analysis/scenario-editor-prototype/index.html`,
last commit 77bbcf9c9), which the user steered through the decisions below. No `backlog` issue
feeds this plan; nothing here needed a still-open re-verification.

Out of scope: co-op flights of a scenario (the content hash lands here, the host/guest check
belongs to PLAN-career-legends-coop's co-op guests); a scenario sharing site or in-game browser
(players pass files); plane mods inside a scenario beyond naming one the player already has;
campaign-style chains of scenarios. The prototype itself is throwaway and is not ported; its
behaviour is the spec, its code is not.

## Milestone goal

- A scenario file format (`format: 1`) with a documented page in `docs/formats/`, read by a
  loader that checks every field and refuses with a named reason.
- Shipped scenarios load from game data, read-only; player scenarios load from
  `<dataRoot>/Mods/Scenarios`, a folder or zip each, found the way plane mods are found.
- A builder turns a scenario into a `MissionSpec`, placing authored markers on the ground or
  handing placement to the generator.
- Fly from the editor launches a test flight through a flight check where the player picks pilots
  and planes for the seats the scenario leaves open; `--scenario=<file>` launches one from the CLI.
- Scenarios appear on a port's board as unique contracts, paid by a threat the career computes
  from the opposition.
- An in-game editor in the chart-table design (layout C): the scenario list, the order sheet, the
  map with placement, seed and Reroll, Duplicate, Import, Export and Remove.

**A scenario file never sets money, standing or anything the career pays out.** Player files are
untrusted; every value with an effect on the save comes from the career's own rules.

## Decisions (2026-12-06)

| # | Question | Decision |
|---|---|---|
| 1 | Which editor layout? | **Layout C, the sortie order sheet** (chart left, order sheet right), over A (level editor) and B (stepper); A and B are in the prototype's history at 3f6e6cf8c. |
| 2 | How are maps chosen? | **One world list**: every chapter's ground is its own world, every generated biome is a world, no separate ground and chart pickers. |
| 3 | What comes before the editor? | **A scenario list** to select, add and remove scenarios. |
| 4 | How do generated worlds vary? | **A seed field with a Reroll button.** |
| 5 | What kind of flight is Fly? | **A test flight**: no fee, no damage, no losses, no standing change. Scenarios reach the career separately. |
| 6 | Who makes scenarios? | **The author ships some, players make others.** Shipped ones are read-only game data (Duplicate to edit); player ones live in `<dataRoot>/Mods/Scenarios`, shared as files, every loaded file untrusted. |
| 7 | Can scenarios pay in the career? | **Both shipped and player-made, capped**: the fee comes from the career's threat-from-opposition rule (as `UniqueContracts.ThreatOf`), never from the file. |
| 8 | Who picks the gang's planes and wingmen? | **The player, at the flight check**, for every seat the scenario leaves open. A seat plane the scenario fixes is a loan for that sortie. |
| 9 | Can the career's Instant Action presets be expressed in the format? | **Yes**: all 19 convert and round-trip in the prototype, with the gaps listed under "What the data actually ships". |

## ⚠ Read this before implementing anything

**⚠ Chart art is game data.** The prototype's `maps/` folder holds chart crops and generated-map
renders; it is gitignored and only ever went into a private artifact. The editor draws the chart
at runtime from the player's own game files (`MissionMap.Sheet`); never commit an exported chart
image, in a test fixture or anywhere else.

**⚠ The prototype's lists are placeholders.** Its target types (`PREFABS`), gang roster and
hangar are made up. Real target ids come from `SiteCatalogue`, the roster and hangar from the save.

| Confidence | Items | What that means for you |
|---|---|---|
| **Traced to an exact mechanism in code, with the data that proves it** | C22 (threat), C21 (seat cap) | Confirm the trace, then implement. |
| **Direction sound, magnitude a judgement call** | none | |
| **Leads only, no mechanism yet** | A1, A2, A3, B11 to B16, C21 (flight check), D31, D32 | The behaviour is settled in the prototype; the code path into the engine is not read yet. Budget for reading the module's architecture entry first. |

## What the data actually ships

**Instant Action presets.** `Mech3.InstantAction` (`CSVM/src/Mech3/InstantAction.cs`) carries 19
preset rows: name, mission type, chapter, player plane, wingmen, wingman plane, and waves (count,
militia, aircraft, skill). The career reads them through
`CSVM/src/Session/Career/UniqueContracts.cs`: `JobOf` (line 25) maps `dogfight_ace` to Duel,
`zeppelin_run` to ZeppelinAssault, `stunt_flying` to Exhibition and every other type to Patrol;
`SkillOf` (line 162) maps `novice` to Rookie, `ace` to Ace and the rest to Veteran. Wave 1 rings the
centre and later waves become the reserve (`EnemyWave` has only Initial and Reserve,
`CSVM/src/Session/Career/MissionSpec.cs:10`).

**What a preset loses in the career today**, found by converting all 19 in the prototype: waves 2
to 4 collapse into one reserve; the career flies a rolled ace, not the chapter's; an exhibition
uses the world's gamez danger zones; positions are generated; a preset's fixed player plane has no
career equivalent (no loaned planes); presets with 4 wingmen exceed the sortie's seats.

**Seats.** `SortieOrder.MaxSeats = 1 + MissionGenerator.MaxWingmen`
(`CSVM/src/Session/Career/SortieOrder.cs:65`), with `MaxWingmen = 3`
(`CSVM/src/Session/Career/MissionGenerator.cs:65`).

**Threat.** `UniqueContracts.ThreatOf` (`UniqueContracts.cs:77`, sum at line 86): each enemy is
`MissionGenerator.PlaneValue(airframe)` (`MissionGenerator.cs:76`: airframe cost + the middle
engine + stock armour units times 4, from `HangarEconomy`) times
`CareerTunes.SkillFactors` = {0.8, 1.0, 1.3, 1.8} (`CareerTunes.cs:916`); a zeppelin assault adds
`ZeppelinHullValue` 10,000; skulls are `ceil(value / BudgetPerSkull)` with 20,000 a skull, clamped
1 to 5. The prototype's port of this rates the 19 presets from 2 skulls (Sour Grapes, Hat Trick)
to 5 (the duels, Death of the Gemini, Manhattan Tea Party).

**Pilot skill.** `AiSkillVector` has 9 ratings, 0 to 9: DareDevil, NaturalTouch, SixthSense,
DeadEye, QuickDraw, SteadyHand, StunRecovery, Talker, Constitution. The prototype's tiers map to
flat ratings Rookie 3, Regular 5, Veteran 7, Ace 9. The career sets all nine to 3 + 2 x tier and its
difficulty shifts them by -2, 0 or +2, so the tiers fly at 1, 3, 7 and 9 (B13).

**Militias.** 13, each with the aircraft it may fly, from the `MilitiaRows` table in
`Mech3.InstantAction`.

**Maps.** A chapter's chart projects world to sheet through `EscapeMap.TryProject`:
u = (x - X0) / (X1 - X0), v = (-z - Y0) / (Y1 - Y0) (`CSVM/src/UI/Overlays/MissionMap.cs` draws
it). The prototype's 12 chapter worlds use the pause-screen charts' crops and world windows. A
generated map (`CSVM/src/Mech3/GeneratedMap.cs`) spans X and Z from -14336 to 2048; the islands
biome centres its grid elsewhere, so the prototype's islands coordinates are approximate.

**Mods folder.** Plane mods load from `<dataRoot>/Mods/Planes` through
`src/Flight/Hangar/ModPlanes.cs` (folder or zip, checked against stock, a content hash, skipped
mods with reasons); `--mods=<folder>` names the mods folder (`docs/cli.md`).

**The prototype's file format** (its `out()` and `fromFormat()`): `format`, `name`,
`world {map, seed}`, `job`, `briefing`, `placement` (`here` or `generated`),
`gang {captainPlane, wingmanSeats[]}`, `markers[] {kind, x, z, prefab?, site?}`,
`enemies {flights[], zeppelin, laterWavesJoinWhen, delaySeconds}`,
`allies {flights[], zeppelin}`, `gangZeppelin`; a flight is
`{plane, count, militia, skill | stats{…}, wave, ace?}`. Threat and pay are absent by design.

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

### Wave A, the scenario file

1. ☑ Scenario record and the `format: 1` file, with a loader that refuses field by field
2. ☑ Shipped and player scenario discovery, with skip reasons and a content hash
3. ☑ Instant Action presets read as scenarios

### Wave B, scenario to mission

11. ☑ The scenario-to-`MissionSpec` builder
12. ☑ Waves 3 and 4 with their own join triggers
13. ☑ Per-flight pilot skill, militia livery and named aces
14. ☑ Gang seats and loaned planes
15. ☑ Placed markers on the ground: target ids, headings, altitudes
16. ☑ Generated worlds at any seed

### Wave C, flying a scenario

21. ☑ Test flight: the flight check and `--scenario-flight=<file>`
22. ☑ Scenarios on a port's board, paid by computed threat

### Wave D, the editor and the shipped set

31. ☑ The in-game scenario editor (layout C)
32. ☑ The first shipped scenarios

## Dependency and parallelism notes

A1 blocks everything. A2 and A3 need A1 and can run in parallel. B11 needs A1; B12 to B15 extend
B11's builder and `MissionSpec` and all touch `MissionSpec.cs`, so run them one at a time. B16 is
independent of B11 to B15 (it is `GeneratedMap` work) and can run beside them. C21 needs B11 and
B14. C22 needs A2 and B11. D31 needs A1, A2 and C21; it is the largest item and touches only UI
files, so it can start against A1's record while wave B runs. D32 comes last.
File ownership: B11's builder is `CSVM/src/Session/Career/ScenarioMission.cs`. B12 owns the
wave mapping in `ScenarioMission.Flights` and the new waves and triggers in `MissionSpec.cs`; B13
owns the skill and ace reading in `ScenarioMission.Flights`/`Fly` and the AI skill path; B14 owns
seats (`SortieOrder.cs`, the flight check) and reads `Scenario.CaptainPlane`/`WingmanSeats`; B15 owns
`ScenarioMission.Placed` and `GroundPlacer`/`SiteCatalogue`. `Scenario.cs` is A1's and A2's;
`UniqueContracts.cs` is the preset side and only calls the builder.

---

# Wave A, the scenario file

## A1 ☑ Scenario record and the `format: 1` file, with a loader that refuses field by field

**Goal.** A scenario is a C# record that reads from and writes to one JSON file, and a file with
anything wrong in it loads to a list of named reasons instead of a scenario.

**Evidence (confidence: lead-only).** The format and its refusals are the prototype's
`out()` and `fromFormat()`; its test refused `{format: 2}`, unknown maps, jobs, planes and
militias, markers with no kind or position, and ratings outside 0 to 9, each by name, and escaped
an HTML name. A rating left out falls back to the airframe's own value.

**Approach.** A `Scenario` record in `Session/Career` (`CSVM.Session` ranks 12 in `FamilyOrderTests`,
above `Mech3` and `Extraction`, whose tables it checks against) with the fields listed under "The prototype's file format"; a reader
that returns the record or the reasons; a writer whose output reads back equal. Unknown keys are
refused, strings are length-capped, counts and ratings range-checked. Document the format in a new
`docs/formats/scenarios.md`.

**Model recommendation.** Opus.

**Landed.** `CSVM/src/Session/Career/Scenario.cs`: `Scenario` (flat record), `ScenarioFlight`,
`ScenarioMarker`, `ScenarioZeppelin`, `ScenarioRead`; `Scenario.Read(json)` and `Write()`. The
file's keys are the prototype's, less its derived ones (`world.chapter`, `world.biome`, `tasking`,
`objectives`, `instantAction`); zeppelin positions sit in each zeppelin's `at`, not among the
markers; marker kinds are spelt out (`waypoint`, `checkpoint`). Maps are chapters
(`ZbdManifest.Chapters`) and biomes (`BiomeProfile.Known`), one world per chapter, so the
prototype's per-chart worlds (`C1-M2`, `C1-M5`) are the editor's charts, not file values. The later
waves' trigger reuses `ReserveTrigger`, ratings reuse `AiSkillVector`. Target ids, headings and
heights are left to B15; the prototype's `prefab`/`site` placeholders are not in the format.
Strings and lists over their caps are refused, never truncated. Documented in
`docs/formats/scenarios.md`.

**Verify.** `CSVM.Tests/ScenarioTests.cs` (quick tier): a scenario with every field, and a chapter
one, write and read back to the same text; `format` 2, 0 and missing are each the one reason;
unknown maps, jobs (`AirRace` too), planes, militias, a militia flying a plane it does not,
markers with no kind or position, ratings outside 0 to 9, skill and stats both or neither,
unknown keys at top and nested, `threat`/`fee`/`standing`, name/briefing/ace-name caps, counts,
waves, seats, markers over 64, coordinates out of range, seed rules, the delay rule and zeppelin
types are each refused by name; `_` keys are skipped; several faults are all listed.

**⚠ Traps.** Threat, fee and standing must not be fields; a file that carries one is refused, not
ignored silently. Unknown keys are refused with the key named, and a `format` above 1 is refused
first with `format N is newer than this build`. A militia/aircraft pairing `MilitiaRows` forbids is
refused here (B13's decision).

**Verified.** The complete `RunTests.ps1` on the merged plan tree passed (build, 10531 units, 588 engine suites, 13 goldens, 215.8 s); the release-tier `career-shipped-scenarios` passed on its own.

## A2 ☑ Shipped and player scenario discovery, with skip reasons and a content hash

**Goal.** The game lists shipped scenarios from its data and player scenarios from
`<dataRoot>/Mods/Scenarios` (a folder or zip each), and logs every skipped file with its reason.

**Evidence (confidence: traced-to-code).** The pattern is `ModPlanes`
(`src/Flight/Hangar/ModPlanes.cs`): folder or zip, a content hash, skipped mods with reasons; the
mods folder follows `--mods`. Shipped JSON game data lives under `CSVM/data/` and reaches the export
through the presets' `data/*.json` include filter; `CourseLibrary` already reads a shipped
`res://data/courses` tree that way, through Godot's `DirAccess`.

**Approach.** `ScenarioLibrary` (`CSVM/src/Session/Career/ScenarioLibrary.cs`). `Open(shippedRoot,
playerFolder, mods)` reads `res://data/scenarios/<id>.json` and each folder or zip under
`ScenarioLibrary.FolderIn(dataRoot, modsFolder)` holding `scenario.json`, through `ModPlanes`' own
folder and zip listing (made internal, the zip's definition file a parameter). Each file is capped
at `MaxFileBytes` (256 KiB) while it is read. `Scenario.Read(json, mods)` accepts a loaded plane
mod's id as a plane and checks a militia against the mod's parent; a plane mod the player lacks is
`unknown plane "<id>", no stock plane or installed plane mod`. The hash is SHA-256 of the file's
bytes. A player id clashing with a shipped or earlier one is skipped. The launcher opens
`ScenarioLibrary.Current` after `BindGameData` (whose graft may skip a mod), the player folder under
the plane mods' rule (none under `--det`/`--run-tests` without `--mods=`). No `CSVM/data/scenarios`
folder is committed yet; an absent root lists nothing, and D32 adds the first files.

**Model recommendation.** Opus.

**Verify.** `CSVM.Tests/ScenarioLibraryTests.cs` (quick tier, temp roots only): a shipped file, a
player folder and a zip under one top folder load with the right `Shipped` flags and one hash; a
clashing id, a folder with no `scenario.json`, `format: 2`, a file over the cap, a scenario naming
an absent plane mod and a zip with two top folders are each skipped with their reason; a plane mod
that is installed loads, its militia checked against its parent; absent folders list nothing.

**⚠ Traps.** Tests never read the user's real modding folders; packs go in `ctx.ScratchDir` or a
temp dir. The res:// branch has no unit test (it needs the engine); it is `CourseLibrary`'s.

**Verified.** The complete `RunTests.ps1` on the merged plan tree passed (build, 10531 units, 588 engine suites, 13 goldens, 215.8 s); the release-tier `career-shipped-scenarios` passed on its own.

## A3 ☑ Instant Action presets read as scenarios

**Goal.** The 19 career presets are scenarios in the new format, so the board and the editor deal
with one kind of thing.

**Evidence (confidence: lead-only).** The prototype's `fromPreset` converts all 19 with no failing
checks; the conversion rules are `UniqueContracts.JobOf`/`SkillOf` (see the data survey).

**Approach.** Presets convert from `PresetRows` at load, so the original's table stays the
authority; no preset ships as a file.

**Model recommendation.** Any tier; the conversion is one function.

**Landed.** `UniqueContracts.ScenarioOf(InstantActionPreset)` returns the preset as the career flies
it today: the preset's name and chapter, no seed, no briefing, `generated` placement, the job
`JobOf`, each wave a flight of its own wave number (1 to 3) at `SkillOf`'s tier in its militia,
`HalfFirstWaveDown`, an enemy zeppelin with no type and no position on a zeppelin run, no allies.
The career ignores a preset's wingman count and planes (the sortie order seats 1 to
`SortieOrder.MaxSeats` of the gang's own planes), so every seat converts open (`null`): the captain,
and `min(NumWingmen, 3)` wingman seats. The four presets with 4 wingmen (The Angry Luau, Death of
the Gemini, Manhattan Tea Party, The Hollywood Brawl) get 3. `Fly` and `ThreatOf` still read the
preset; nothing reroutes through the scenario (B11, C22).
Lossy fields: `PlayerPlane` and `WingmanPlane` (dropped, the career flies neither); `NumWingmen` 4
(capped at 3); a duel's ace (the scenario names no flight and the generator rolls the ace, as the
career does, so the chapter's Instant Action ace is not in it); `MissionType` beyond `JobOf` (a
`dogfight_squadron` is a `Patrol`); the skill words (`novice`/`veteran`/`ace` become the tiers
`Rookie`/`Veteran`/`Ace`). Waves are kept by number, so From Russia with Hate's wave 3 is a wave 3
in the scenario while the career flies waves 2 and 3 as one reserve.

**Verify.** All 19 presets convert, write and read back equal (the prototype's round-trip assert).
`ScenarioTests.EveryPreset_ConvertsAndReadsBackTheSame` (quick tier): every preset reads back with
no reasons and the same text, its job is `JobOf`'s, its seats are capped at 3, its enemy count is
its waves', and only a zeppelin run carries an enemy zeppelin.

**⚠ Traps.** The gaps listed under "What a preset loses" must not change how the career flies a
preset today until B12 to B14 land; a conversion that changes current contracts is a regression.
When B11 or C22 routes presets through `ScenarioOf`, three readings must hold to keep today's
flight: open seats may not oblige the player to fill them (today a 0-wingman preset still lets the
gang bring 3, so the converted seat count is the preset's, not today's cap), waves 2 and up must
stay one reserve until B12, and an empty duel must leave the generator's rolled ace.

**Verified.** The complete `RunTests.ps1` on the merged plan tree passed (build, 10531 units, 588 engine suites, 13 goldens, 215.8 s); the release-tier `career-shipped-scenarios` passed on its own.

# Wave B, scenario to mission

## B11 ☑ The scenario-to-`MissionSpec` builder

**Goal.** A scenario becomes a `MissionSpec` the career's sortie flies: authored markers where
placed, the generator's placement when the scenario says `generated`.

**Evidence (confidence: traced-to-code).** `MissionSpec` is at `MissionSpec.cs:149`; the generator is
`MissionGenerator`. A preset's spec was built in one place: `MissionGenerator.Generate` generates the
contract's job, then calls `UniqueContracts.Fly(spec, contract, tunes)`, which swapped the generated
enemies for the preset's waves, then `ClearSpawns`. `CareerSorties.Generate` wraps it and skips
`WithSites`, `WithWaypoints` and `WithCrate` for a preset. That swap is the builder; it now reads a
`Scenario` instead of the preset.

**Approach.** `CSVM/src/Session/Career/ScenarioMission.cs`. `ScenarioMission.Fly(spec, scenario,
tunes)` is the old preset swap generalised: a `here` scenario is placed first (`Placed`), then its
enemy flights replace the generated enemies (a generated ace's flight is kept), wave 1 ringing the
centre or the enemy hull and waves 2 and up the one reserve, released by `LaterWavesJoinWhen` and
`DelaySeconds`. A patrol's and an exhibition's objectives are set as before; every other job keeps
the generator's (a strike keeps `DestroyTargets`). A scenario with no flight keeps the generated
enemies. `Placed` reads two marker kinds: the first `start` (at the generated start's height, nosed
at the centre) and the `target` markers (each a `TargetPrefabs[0]` dump at site 0, replacing every
generated target, pad and settlement; their middle is the centre). `ScenarioMission.Flights` values
every plane. `MissionGenerator.Generate` and `CareerSorties.Generate` take an optional
`Scenario? scenario`, refused when its job is not the contract's, and a scenario skips the further
sites, waypoints and crate as a preset does; `ClearSpawns` now clears the flown spec's start.
Presets reroute: `UniqueContracts.Fly` is `ScenarioMission.Fly(spec, ScenarioOf(preset), tunes)` and
`ThreatOf` sums `ScenarioMission.Flights(ScenarioOf(preset))`; the preset's private `Flights` is gone.

The seams the later items extend, each in `ScenarioMission.cs` unless named:
- **B12**: `Flights` maps wave 1 to `EnemyWave.Initial` and every later wave to `Reserve`; `Fly`
  sets one `ReserveTrigger`/`ReserveDelaySeconds`. Waves 3 and 4 need their own `EnemyWave` values
  and triggers in `MissionSpec.cs`, and the mapping changes in `Flights` alone.
- **B13**: landed; see B13 for stats flights, their valuation (`TierOf`) and the named ace.
- **B14**: the builder reads no seat. `wingmen` is the caller's, as the sortie order seats it today,
  and `MissionSpec.WingmanSeats` is the generator's; `Scenario.CaptainPlane`/`WingmanSeats` are unread.
- **B15**: `Placed` is the one place markers are read; entry, asset, waypoint, checkpoint and drop
  markers, target ids, headings, heights and ground checks extend it. Targets reach `GroundPlacer`
  at launch as any strike's do.
- **C21/C22**: the world (map, biome seed) is the launch's, not the builder's; the caller hands
  `CareerSorties.Generate` a contract of the scenario's job and chapter and the scenario.

**Model recommendation.** Opus; the work is reading the preset path and keeping it equal.

**Verify.** `CSVM.Tests/ScenarioMissionTests.cs` (quick tier).
`EveryPreset_FliesTheSameSpec_ThroughItsScenario`: for all 19 presets at three career seeds, the
rerouted `UniqueContracts.Fly` gives the same enemies, objectives and every other field as a frozen
copy of the pre-B11 `Fly` over the same generated spec. `APlacedStrike_StandsAtItsMarkers_WithItsFlights`:
a `here` strike has its targets at the target markers, its centre their middle, its start at the
start marker nosed at the centre, wave 1 on the defender ring, waves 2 and 3 one reserve, the
scenario's trigger and delay, and `DestroyTargets` kept; the same scenario `generated` keeps the
generator's targets and start; a contract of another job is refused. The engine suite that flies a
placed strike headless is not built here: no launch path carries a scenario before C21's
`--scenario=`, and adding one to `CareerSortieSpec` is C21's work, so C21's headless run per
scenario includes a placed strike.

**⚠ Traps.** A here-placed scenario with no flights keeps the generated enemies where the generator
put them, around the generated centre, not the placed targets (B15). The centre keeps the
generated centre's height, so the defender ring's height is the generated site's, not the placed
targets' ground (B15's heights). Raid jobs (defence, escort) ring wave 1 at the centre like a
patrol; a scenario of those jobs flies raiders already at the hull until B15 reads `entry`.

**Verified.** The complete `RunTests.ps1` on the merged plan tree passed (build, 10531 units, 588 engine suites, 13 goldens, 215.8 s); the release-tier `career-shipped-scenarios` passed on its own.

**Builder gaps.** What the landed items left unread, each closed or refused:
- Allied flights fly as the employer's support flight (`MissionSpec.ThirdParties`, `ThirdParty.Support`, the gang's team, from
  the start, in their militia's paint); the loader refuses an allied wave other than 1 and an allied ace, since a third party joins
  on a clock, not a wave trigger. The allied zeppelin is the world's client hull (a client defence's or an escort's own, else the
  catalogue's held on the gang's team where it is neither the enemy hull nor the mooring); the gang zeppelin seats the gang's hull at
  its `at` or the mooring however far, and null keeps the near-mooring rule; a duel's gang zeppelin is refused. A zeppelin's `type`
  stays unread, and an enemy zeppelin on a job with no enemy hull still flies none.
- An enemy hull's `at` places it, and where the hull is the centre the generated sortie moves with it; `CareerDirector.Hulls` starts
  a flown hull with no route at the spec's position.
- `PlacementResult.NoTargets` now has its caller: `GroundPlacer.Place` re-places a strike whose every target but flak dropped from
  the nearest `SiteCatalogue.GroundCandidates`, passed by `Site.PlaceTargets`.
- Heights: not feasible on a chapter. The build knows no chapter ground before the world stands (the catalogue's altitudes are route
  flying heights); a generated world already lifts a placed start and entries over its ground (`GeneratedSites.Lift`).
- The briefing gives a scenario's name and its author's lines after its first line (`MissionSpec.Scenario`). The flight check shows
  the employer's story instead where one exists (`CareerSortiePages`), which is C21's page.

## B12 ☑ Waves 3 and 4 with their own join triggers

**Goal.** A scenario's later waves join on their own trigger (the prototype offers a time delay or
a share of wave 1 down) instead of collapsing into one reserve.

**Evidence (confidence: traced-to-code).** `EnemyWave` had only Initial and Reserve for the opposing
waves (`MissionSpec.cs:10`). `Opposition.StepWaves` released every `Reserve` plane at once when
`CareerSorties.ReserveDue` held, measured against wave 1 from the start.

**Approach.** The format keeps one `laterWavesJoinWhen` and one `delaySeconds` for all later waves,
so each later wave joins on that trigger counted from the wave before it. No new `EnemyWave` value:
waves 2 to 4 stay `EnemyWave.Reserve`, so every objective, briefing count, hunt and spawn rule that
reads the reserve still covers them. `EnemyFlight.Stage` (default 0) orders the reserve, and
`ScenarioMission.Flights` sets it as the wave's rank among the scenario's later waves, so waves 1
and 3 alone fly wave 3 as stage 0. `CareerSorties.StageDue(mission, stage, enemies, joined, ...)`
is `ReserveDue` measured against the wave before (wave 1 for stage 0, stage `n - 1` after) from
`joined`, that wave's join (its sim second, targets destroyed and alerts):
- `TimeElapsed`: the delay after the wave before joined, or that wave all down.
- `HalfFirstWaveDown`: half of the wave before down (or all of it).
- `FirstTargetDestroyed` and `Alert`: a target destroyed, or an alert raised, after the wave before
  joined.

Past stage 0, the wave before all down also releases the stage on every trigger, so a later stage
always comes once the wave before is beaten.

`Opposition` releases one stage a step: `StagesReleased` counts them and `ReserveReleased` is
`StagesReleased > 0`. Stage 0's `joined` is the start with no target and no alert, which is the old
`ReserveDue` call exactly, and stage 0 is still released when empty, as the one reserve was. A later
stage exists only when a plane carries it. The briefing's reserve line counts stage 0 and names no
later stage (the user's call: too much information). A contract the generator builds has every reserve plane at stage 0 and
flies as before; of the 19 presets only From Russia with Hate has a wave 3, which now joins once
half its wave 2 is down instead of with it.

**Model recommendation.** Opus; the work is keeping stage 0 the old reserve exactly.

**Verify.** `CSVM.Tests/ScenarioMissionTests.cs` (quick tier).
`EveryPreset_FliesTheSameSpec_ThroughItsScenario` is amended for From Russia with Hate alone: its
reserve's stages are 0 0 0 0 1 1, and with the stages zeroed it equals the frozen pre-B11 spec; every
other preset is compared unchanged. `APlacedStrike_StandsAtItsMarkers_WithItsFlights` now pins waves
2 and 3 as stages 0 and 1. `LaterWaves_AreStagesByRank_AndAMissingWaveLeavesNoGap`: waves 1, 2 and 4
fly 4 as stage 1. `EachLaterStage_JoinsOnTheTrigger_CountedFromTheWaveBefore`: each trigger's stage 1
holds and joins counted from stage 0, not from wave 1 or the start, every trigger's stage 1 joins
with stage 0 all down, and stage 0 under `FirstTargetDestroyed` and `Alert` still holds with wave 1
all down. The existing `ReserveDue` tests
(`CareerSortieEndTests`, `CareerDefenceTests`, `CareerSmugglingTests`) are unchanged. No engine suite
is extended: none can fly a scenario before C21's `--scenario=`, and a generated contract never has a
stage past 0, so C21's headless run of a scenario with a wave 3 is the engine check of a later stage.

**⚠ Traps.** Existing contracts keep their two-wave behaviour; a scenario with waves 1 and 2 only
flies exactly as today. Stage 0 keeps the old rule, so under `FirstTargetDestroyed` or `Alert` it
still waits on its target or alert. Every stage spawns at the same reserve point
(`MissionGenerator.Reserve`); B15's `entry` markers are where a stage would get its own.

**Verified.** The complete `RunTests.ps1` on the merged plan tree passed (build, 10531 units, 588 engine suites, 13 goldens, 215.8 s); the release-tier `career-shipped-scenarios` passed on its own.

## B13 ☑ Per-flight pilot skill, militia livery and named aces

**Goal.** Each flight carries a tier or a full nine-rating vector, its militia's livery, and
optionally a named ace.

**Evidence (confidence: traced-to-code).** A tier becomes a pilot in `Opposition.SpawnEnemy`: every
slot takes the flat rating `3 + 2 * tier` (`AttackRating`, 3/5/7/9) with no `RosterSkills`, so
`AiFlightAssembler.PreparePilot` ignores the airframe def's ratings and flies the flat one on all
nine. The tier's `DifficultyOf` (Rookie and Regular Normal, Veteran Hard, Ace Hardest) then shifts
each rating by -2, 0 or +2 (`Difficulty.SkillRatingForSpawn`) and scales the hull. So the tiers fly
1, 3, 7 and 9 (the prototype's flat 3/5/7/9 is the unshifted rating). A career ace (`MissionSpec.Ace`,
a `RolledAce`) flies its four skills spread to nine (`CareerSorties.SkillsOf`) as `RosterSkills`,
exempt from the shift (`AiSpawn.Ace`), with its name on the readout, an objective marker, its
militia's paint and accent; a rival's ace is the same `RolledAce` with a roster id (`RolledAce.Of`).
Livery already flowed: `ScenarioMission` sets `EnemyFlight.Livery` to the flight's militia and
`Opposition.Spawn` paints each flight in it.

**Approach.** `EnemyFlight.Stats` (null by default) carries a stats-rated flight's vector.
`Opposition` flies it as `RosterSkills` at `Difficulty.Hard`, the unscaled tier, so the ratings fly
as written; a rating left out falls to the airframe def's (the assembler's existing precedence) and
then to the flat rating, the vector's `RepresentativeRating`. `ScenarioMission.TierOf` values a
stats flight: the tier whose flown rating (1, 3, 7, 9, from `Opposition.RatingOf` and
`DifficultyOf`) is nearest the rounded mean of the ratings set, the higher on a tie; no rating set
is 5, valued Veteran. `EnemyFlight.Skill` is that tier, so `Value`, the threat (C22) and the briefing
see a tier as before. The lead plane of the first flight marked `ace` is the sortie's ace: `Fly`
sets `MissionSpec.Ace` to a `RolledAce` of its `AceName` (`RolledAce.Unnamed` for `ace: true`),
airframe, militia (with none, the first militia flying the plane), its tier's rating as its four
skills, and its value at its tier, marks that plane `Ace`, and drops the generator's ace flight. It
then flies as the career's ace does; a stats-rated ace flies its own stats over the four skills.
A scenario with no ace flight keeps the generator's ace. Presets carry tiers and no ace, so they fly
exactly as before.

**Model recommendation.** Opus; the work is reading the AI's rating precedence.

**Verify.** `CSVM.Tests/ScenarioMissionTests.cs` (quick tier).
`EveryPreset_FliesTheSameSpec_ThroughItsScenario` passes unchanged. `APlacedStrike_StandsAtItsMarkers_WithItsFlights`
now pins the stats-only Fury `{deadEye: 9}` as an Ace carrying its vector, and each flight's livery.
`AStatsFlight_IsValuedAtTheTierItsMeanRatingFliesNearest` pins `TierOf`'s rule and its ties.
`AnAceFlight_LeadsWithItsNamedAce_InPlaceOfTheGeneratedOne`: a bounty's `Red Baron` flight leads
with one ace (name, airframe, militia, stats, livery) in place of the generated one, `DestroyAce`
kept; `ace: true` is `RolledAce.Unnamed`; with no ace flight the generated ace stays. No engine
suite: no launch carries a scenario before C21's `--scenario=`, so C21's headless run of a scenario
with a stats flight and a named ace is the engine check.

**⚠ Traps.** A militia may only fly its own aircraft (`MilitiaRows`): the loader refuses a pairing
the table forbids (A1, `"<militia> flies no <plane>"`), so the builder never sees one. A stats flight
is not shifted by difficulty while a tier flight is; a stats vector of 5s therefore flies harder
than a Regular (3) and is valued a Veteran. Only the first ace flight has an ace; a second flight
marked `ace` flies plain. A scenario ace is no roster ace: its down touches no rival's roster
(`EnemyDown.Ace` is null). The readout resolves a `MSG_` name through the string table; the
briefing prints the name as written.

**Verified.** The complete `RunTests.ps1` on the merged plan tree passed (build, 10531 units, 588 engine suites, 13 goldens, 215.8 s); the release-tier `career-shipped-scenarios` passed on its own.

## B14 ☑ Gang seats and loaned planes

**Goal.** A scenario seats the captain and up to three wingmen; a seat with a fixed plane flies a
loan that leaves the gang's hangar untouched.

**Evidence (confidence: traced-to-code).** `SortieOrder.MaxSeats = 1 +
MissionGenerator.MaxWingmen` (`SortieOrder.cs:65`, `MissionGenerator.cs:65`); the career had no
loaned plane. A seat is a gang plane index from `SeatPick.Plane` through `SeatOrder.Plane`,
`CareerSortieSpec.Seats` (`CareerSorties.SortieOf`) and the flight's `PlaneReport.Plane` to
`CareerState.CompleteSortie`, which indexes the gang's planes by it (`ApplyReports`, the repair
quote, the ferry fee, `LastPairing`, `Hands.RollInjury`, `Hands.SettleTraitor`), as do the debrief
page and the Ironman launch record (`CareerStore.ReadLaunch`). The flight itself reads only the
seat's `Build` and wear, and rolls a crash's injury from the build (`Relaunch.InjuryAtDown`). The
generator's wingmen are the order's (`ContractFor`), so a bound seat count reaches
`MissionSpec.WingmanSeats` unchanged.

**Approach.** `SortieOrder.Loans(scenario, stock)` is the seat model: one entry a seat, seat 0
the captain's, a loaned build where the scenario fixes the plane and null where the gang picks.
`SortieOrder.Loan(plane, stock)` builds a loan: the airframe's `CareerState.Starter` build under
the scenario's plane name, unworn, a plane mod on its stock parent with `ModAirframe` set.
`SortieOrder.Create(..., loans: loans)` refuses any other seat count ("This sortie flies N
seats"), checks only the open seats' planes and every wingman seat's pilot, and orders a loan seat
with its build in `SeatOrder.Loan` and the plane index `SortieOrder.LoanPlane(seat)` (negative, one
a seat), which names no gang plane all the way to the `PlaneReport`. A loan loads ammunition and
rockets from the hold like any seat. `CompleteSortie` settles a loan's flier (experience, kills,
injury) and the stock it fired, and nothing of the plane: no wear, wreck, repair quote, expenses
repair share, ferry fee or `LastPairing`. A loan's pilot never turns traitor (`Hands.Turncoat`
skips loan seats), so `SettleTraitor` never removes one. The debrief prints a loan as "Loaned plane"
with no repair line, the Ironman launch record reads a negative plane back, and the career launch
host flies a loaned captain's build.

Presets keep today's seating with no code: only a caller holding an authored scenario passes
`loans`; a preset's contract passes none, so `Create` seats 1 to `MaxSeats` as before whatever the
preset's `NumWingmen`. The duel rule (no wingman seat, no allied flight or zeppelin) is the
loader's (`Scenario.Read`, faults `gang.wingmanSeats: a duel has no wingmen` and `allies: a duel
has no allies`), since a player's file reaches the career only through it; the editor's own copy
of the check is gone and its order sheet shows the loader's reasons.

What C21 calls: `SortieOrder.Loans(scenario, stock)` for the rows (count = seats, null = open,
a build = loan, its `Name` the label); a `SeatPick` per row with the pilot and loads, any `Plane`
on a loan row; `SortieOrder.Create(career, picks, cluster, out refusal, loans: loans)`. C22 does
the same for a board scenario. The flight check's own helpers still read `State.Planes[pick.Plane]`
for every row (`CareerSortiePages`: loads, rockets, `Market.RearmLines`' claims); a loan row must
read its build there instead.

**Model recommendation.** Opus; the work is finding every place a seat's plane index meets the
gang's plane list.

**Verify.** `CSVM.Tests/SortieOrderTests.cs`: `AScenarioFliesExactlyItsSeats_AFixedPlaneOnLoan`
(the seat model, a wrong count refused, a loan seat ordered with `LoanPlane` and its build, the
unseated gang planes kept as spares, the launch seat an unworn `Fury`, an open seat's grounded
plane still refused, no loans seating as before);
`ALoanLostOrDamaged_CostsTheGangNothing_ItsPilotStillCredited` (a crashed, damaged loan leaves
cash, every gang plane and `LastPairing` as a sortie without it, and credits its pilot's kills).
`ScenarioTests` faults: a duel with wingman seats and with allies. No engine suite: no launch
carries a scenario before C21's `--scenario=`.

**⚠ Traps.** A duel has no wingmen and no allies (the prototype's check). A loaned plane lost in
a career sortie must not cost the gang a hangar plane, and its damage costs nothing either
(decided). A bound scenario's open seats must be filled: a gang with fewer fit planes or pilots
than open seats cannot fly it. `LoanPlane` indices are negative; any new code that indexes the
gang's planes by a seat or report plane must skip them. A loan's fallback injury roll (a result
with no roll at the down) reads no heavy damage, since its build is not on the report; the
flight always rolls one at the down.

**Verified.** The complete `RunTests.ps1` on the merged plan tree passed (build, 10531 units, 588 engine suites, 13 goldens, 215.8 s); the release-tier `career-shipped-scenarios` passed on its own.

## B15 ☑ Placed markers on the ground: target ids, headings, altitudes

**Goal.** Start, entry, target, asset, waypoint, checkpoint and drop markers land on buildable ground
through the existing placement code, targets use real target ids, and starts and entries carry a
heading and a height.

**Evidence (confidence: traced-to-code).** `GroundPlacer.Place` (`GroundPlacer.cs:44`) stands every
`MissionSpec.Targets` entry at launch (`Site.PlaceTargets`): a spot must be dry, flat and clear of the
original's nodes, searched outward in rings to `MaxPlacementShift` (1000 m); a target with no spot is
dropped with a log line, never floated. The career's ground targets are `MissionGenerator.TargetPrefabs`
(`supply_dump`) and `FlakPrefab` (`flak_battery`), each a world model per chapter
(`CareerSorties`' model table); `SiteCatalogue` names places, not target types. Waypoints are reached
on the ground plane (`Site.StepRoute`), and a checkpoint's ceiling is measured over the built ground,
so a placed route point's height only sets where nets and HUD marks fly. The cockpit compass reads 0
north (-Z), 90 east (+X) (`FlightController`), and the spawn yaw is its negative (`HeadingTo`).

**Approach.** Engine side and editor side, below.
- Format: optional marker keys `id` (target, asset; one of `SiteCatalogue.TargetIds`, absent
  `supply_dump`), `heading` (start, entry; compass 0 to 359), `height` (start, entry; 50 to 5000 m
  over the world's zero) and `wave` (entry; 1 to 4, absent 1). They are part of `format: 1`: no
  scenario has shipped, so the format number does not move. `docs/formats/scenarios.md` documents
  them with a table of what each job reads.
- Loader: `Scenario.Reads(job, kind)` is what each job reads (start: every job; entry: all but the
  duel; target: strike; asset: ground defence; waypoint: patrol; checkpoint: recon and smuggling;
  drop: smuggling). A kind the job does not read, a second start or drop, a second entry for one
  wave, an entry for a wave no flight flies (1 or 2 with none), an unknown id, a heading or height
  out of range, a key the kind does not take, and a strike whose placed targets are all flak are
  each refused by name. An unknown job skips these checks so it stays the one fault.
- Builder (`ScenarioMission.Placed`, then `Arrive` after the flights): targets and assets by id;
  waypoints, or checkpoints with the drop last, as `Waypoints`, each a `ReachWaypoint` primary in file
  order (a recon's `LeaveArea` kept last). Their middle is the centre, and the generated start,
  enemies and flak move with it (a recon's nets and flak to their checkpoint by index). A placed
  patrol's first wave waits on its waypoints' legs (`MissionGenerator.OnLegs`, now internal). An
  entry brings its wave in abreast across its line to the centre; wave 2 and up is the reserve stage
  that wave flies as, so B12's stages each get their own entry. `ClearSpawns` still holds a raid's
  first wave out for its head start, so an entry nearer than that is pushed out along its bearing.
- Heights: a start or entry flies at its `height`; any placed point without one flies at the
  nearest `SiteCatalogue.GroundCandidates` altitude, floored at `MinStartAltitude` (`Generate`
  passes its catalogue to `Fly`, and `UniqueContracts.Fly` passes it on), else at the generated
  height. This closes B11's two traps: a here scenario with no flights now takes the generated
  enemies along to the placed centre, and the centre's height is the placed area's, not the
  generated site's.
- **A marker on ground that cannot hold a building: the builder moves it.** The loader cannot judge
  the ground (the world is not built at load), so a target or asset goes to `GroundPlacer` at launch
  as any strike's does: moved to the nearest spot that fits within 1000 m, then onto clear ground on
  a chapter (`SupplyDump.Settle`), dropped with a log line where there is none. Refusing would need
  the world at load; snapping in the editor would need the built ground in the editor.
- Not done: zeppelin `at` positions and allied flights are still unread by the builder; the
  prototype's per-target `site` number is not in the format (every placed target is site 0, one
  `DestroyTargets`); an exhibition reads no waypoint (its zones are IA1's danger zones, placed at
  launch); `GroundPlacer.PlacementResult.NoTargets` is still read by no caller, so a placed strike
  whose every target is dropped flies with nothing to destroy.

**Editor (`ScenarioEditorScreen`).**
- The marker tools are the kinds `Scenario.Reads(job, kind)` allows; switching the job drops a tool
  the new job does not read, and a leftover marker stands as a loader reason in the sheet's words
  (`Marker 3: a patrol reads no target marker`, the job by its title).
- The picked marker's fields sit under the chart beside X and Z: a target or asset picks its id from
  `SiteCatalogue.TargetIds` in words (Supply dump, Flak battery; the first written as no `id`); a start
  or entry takes Heading and Height as whole numbers that may stay empty (the loader judges the
  range, so 400 reads `Marker 1, heading: ...`); an entry picks its wave among the waves the hostile
  flights fly. The first marker opens picked. The tools lie on the table's wood, so their labels are
  in the paper's colour and their fields on paper.
- One start and one drop; one entry a wave: a new entry takes the first flown wave with none, and
  with every wave entered it moves the first wave's. Moving a held marker keeps its fields. An
  entry's pin reads E and its wave.
- A strike's all-flak targets are the loader's refusal, as every other rule here; the editor holds no
  copy of the loader's rules.
- An allied flight row has no wave picker and no ace toggle (the builder-gaps loader refuses an
  allied wave other than 1 and an allied ace).
- The flight check's open seat starts on the scenario's captain's plane where it fixes one, else
  `ScenarioTestFlight.OpenSeatPlane`, the Fury (a common fighter; the Autogyro, the first stock
  plane, was the old default).
- C22's loose end: `CareerSortieDraft.Open` passes `SortieOrder.Loans(contract, career.Stock)` (a
  new overload over `UniqueContracts.ScenarioOf`; `CareerFeature.Stock` exposes the stock loadouts),
  so a board scenario that fixes seat planes seats as B14 rules; a preset's or a generated contract
  passes none. A scenario contract's briefing skips the employer's story (`Contract.Scenario`), so
  `CareerBriefing.Lines` stands, which names the scenario and prints its briefing once the
  builder-gaps change lands.

**Model recommendation.** Opus.

**Verify.** `CSVM.Tests/ScenarioTests.cs` (quick tier): the full scenario now carries a start with
heading and height, a flak target and an entry for wave 2, and reads back to the same text; each new
refusal is a named fault. `CSVM.Tests/ScenarioMissionTests.cs` (quick tier):
`PlacedTargets_WithNoFlights_TakeTheGeneratedSortieAlong_AtTheirIdsAndFlyingHeight`,
`EntryMarkers_BringTheirWavesIn_AndAStartTakesItsHeadingAndHeight` (a client defence's wave 1 at its
entry, wave 3 as reserve stage 0 at its own, compass 90 as yaw -90) and
`PlacedRoutes_AreTheWaypointsAndCheckpoints_EachAPrimaryInOrder` (a patrol's legs, a smuggling run's
drop last, a recon's nets and flak re-homed onto two checkpoints). The preset equality and
`ScenarioContractsTests` are unchanged (presets fly `generated`). No engine suite: C21's
`--scenario=` headless run of a placed strike is where a placed target first stands in a built world.
Editor side: `ScenarioContractsTests.ABoardScenarioThatFixesSeats_SeatsByItsLoans_APresetByNone` (a
board scenario's contract gives its loans, a preset's and a generated contract none, the order
refuses a third seat and seats the captain on the loan); `ScenarioTestFlightTests` (the open seat's
first pick). Captures through `RunProbe.ps1` (hidden desktop) of `--scenario-editor=` on two C1
strikes on `career_land_sites.json` points, `.scratchKeep/career-scenarios/b15e/`: the order sheet
with a flak target picked (`orders-target.png`), with the start's heading 45 and height 600
(`orders-start.png`), the tools only Start, Entry and Target, and the flight check's two Fury seats
(`flight-check.png`), the scenarios beside them.

**⚠ Traps.** `height` is over the world's zero, not over the ground: on a chapter a low height
under a hill puts the plane in it (a generated world lifts its start and enemies over the ground,
`GeneratedSites.Lift`). An entry nearer the centre than a raid's head start is pushed out. A
generated scenario's markers are never read.

**Verified.** The complete `RunTests.ps1` on the merged plan tree passed (build, 10531 units, 588 engine suites, 13 goldens, 215.8 s); the release-tier `career-shipped-scenarios` passed on its own.

## B16 ☑ Generated worlds at any seed

**Goal.** The editor shows a generated world's map for any seed Reroll picks, not only the cached
ones.

**Evidence (confidence: traced-to-code).** `GeneratedMap` (`CSVM/src/Mech3/GeneratedMap.cs`) renders
the map; `--dump-generated-map` launched a flight instead of dumping during the prototype's map
extraction; the islands biome centres its grid elsewhere, so its world-to-map window is
approximate. Traced: the window was already exact in code. `GeneratedMap.ExtentOf(grid)` is the
square about `GeneratedWorld.CentreOf(profile)`, which is C3's -16384..0 for the islands (its
profile borrows C3) and -14336..2048 for the C2 biomes; only the prototype's copy was approximate.
The dump works when its arguments arrive whole. The flag only parsed as `--dump-generated-map=<path>`,
so a bare `--dump-generated-map` went unrecognised and the `--stage=` beside it flew; an unquoted
`--stage=generated:<biome>,<seed>` in PowerShell is split at its comma and ignored.

**Approach.** `GeneratedMap.MapOf(biome, seed, coast, pins)` solves the grid and returns the map
file (`Ensure`, rendering what the cache lacks) with its `ExtentOf` window; `Dump` calls it. A world
point projects with `GeneratedMap.MapPixel(extent, x, z, pixels)`, or through
`CareerSortieDraft.GeneratedChart(sheet, file, extent)` for an `EscapeMap` and its cropped
`BoardPicture`. The dump flag is kept and accepts the bare form, writing
`.scratch/generated-map-<biome>[-coast]-<seed>.png`; `docs/cli.md` says to quote the stage in
PowerShell.

**Model recommendation.** Any tier; the change is a small wrapper and a flag form.

**Verify.** `GeneratedMapTests.EveryBiomesMapCoversItsGrid`: every known biome at two seeds, the
map's extent is the grid's own square, its corners land on pixels 0 and 1024, the islands' is
-16384..0 and the rest -14336..2048. Probe runs: `--stage=generated:islands,7` with the bare flag
and `--fly --stage=generated:desert,3 --dump-generated-map=<path>` both wrote a map and exited 0.

**⚠ Traps.** `MapOf` renders off-screen, so it runs from a frame or a deferred call, never in the
launch's own setup (a render there reads back black and is refused); with no renderer
(`--headless`) it returns null. A first render of a new seed takes a moment; Reroll should not block
the page on it.

**Verified.** The complete `RunTests.ps1` on the merged plan tree passed (build, 10531 units, 588 engine suites, 13 goldens, 215.8 s); the release-tier `career-shipped-scenarios` passed on its own.

# Wave C, flying a scenario

## C21 ☑ Test flight: the flight check and `--scenario-flight=<file>`

**Goal.** Fly from the editor (or `--scenario-flight=<file>` from the CLI) opens a flight check,
then launches a test flight with no fee, damage, losses or standing change.

**Evidence (confidence: lead-only).** The prototype's flight check: one row per seat, a pilot from
the gang's roster per seat, a hangar plane per open seat, a fixed plane shown as a loan; refusals
"Another seat has that pilot" and "Another seat flies that plane"; Launch disabled while the
scenario has open checks.

**Approach.** The flag is `--scenario-flight=<file>`, not `--scenario=`: `--scenario=` is already
Instant Action's spawn list (`WorldSpec`). It opens `ScenarioEditorScreen` on the file's flight
check, BACK going to the list; FLY on the list or the order sheet opens the same check for that
scenario. The test flight has no career behind it, so the check is the smallest one that flies the
scenario as written (`Session/Career/ScenarioTestFlight.cs`): a row a seat, the captain the player
and each wingman an unnamed AI pilot flying the airframe's own stats, a fixed plane shown loaned,
and an open seat a pick of any stock plane or installed plane mod. Every seat is a loan
(`SortieOrder.Loan`, `LoanPlane(seat)`), so the prototype's two refusals cannot arise there: no
roster pilot is picked and no hangar plane is shared. They stay the career draft's (C22's path).
LAUNCH greys while the file has reasons. `ScenarioTestFlight.SpecOf` builds a career launch over
the CLI spec (`SessionSpec.FromCareer`): the scenario's chapter, or its biome's borrowed chapter
at its seed; threat 1; a contract seed from the SHA-256 of the scenario's text; and that text in
the new `CareerSortieSpec.ScenarioText`, which `CareerDirector.TryCreate` reads back through
`Scenario.Read` and hands to `CareerSorties.Generate`, rolling no weather, ambush or bonus. The
launch is not menu-driven, so `CareerSortieEnded` is null: no fee, damage, loss or standing is
applied and nothing is saved. The launcher keeps the editor instance: LAUNCH takes it off the tree,
and leaving the flight (its Esc quit, or a failed build) frees the session and puts the same
editor back with its state. B14's warning is fixed: `CareerSortieDraft` takes `loans`, seats a
loan row on `LoanPlane(seat)` with the next spare fit pilot, and every reader of a seat's build
(loads, rockets, ammo page, the flight check's plane cell and chit, `Market.RearmLines`' claims)
reads it through `BuildOf` / `SortieOrder.LoanSeat`; C22 passes its scenario's loans there.

**Model recommendation.** Opus.

**Verify.** `ScenarioTestFlightTests` (quick tier): every seat a loan with the fixed plane the
scenario's and the open seat the pick, no pilots, the scenario's text round-tripping and the same
file flying the same seed; a biome scenario on its borrowed chapter at its seed; a wrong seat
count and an unknown plane refused. `OriginalCareerTests.ADraftWithALoanSeat_ReadsTheLoansBuild_WhereAGangPlaneWouldBe`:
a career draft with a loan seat reads the loan's build for its loads, refuses seating a gang plane
there, orders with the loan, and prices REARM without the crash. The `career-scenario-flight`
suite (about 4 s, gate tier) launches a placed C3 strike through `SpecOf` as LAUNCH does: every
target at its marker, four enemies spawned with waves 2 and 3 as reserve stages 0 and 1 and wave 1
flying, the ratings-only flight's ratings, the ace named Bianca, the wingman in the loaned Fury,
and no file under the user's `Careers` or `Profiles` changed. Captures through `RunProbe.ps1`
(hidden desktop), `.scratchKeep/career-scenarios/c21/`: the list, the order sheet and the flight
check of the D31 scratch scenarios.

**⚠ Traps.** The test flight must not write to the save at all: it never takes a career, and the
suite checks the save folders. With no career loaded the check offers no roster and no hangar; a
named pilot or a gang plane belongs to C22's board path. A placed target marker must stand on land
the placer fits (C3's `career_land_sites.json` points do; open ground near the island's middle
dropped both dumps).

**Verified.** The complete `RunTests.ps1` on the merged plan tree passed (build, 10531 units, 588 engine suites, 13 goldens, 215.8 s); the release-tier `career-shipped-scenarios` passed on its own.

## C22 ☑ Scenarios on a port's board, paid by computed threat

**Goal.** Shipped and player scenarios appear as unique contracts on the board of the port whose
world they use, each offered once per save, paid by a threat the career computes from the
opposition.

**Evidence (confidence: traced-to-code).** `UniqueContracts.ThreatOf` and the constants in the data
survey. The board path for presets: `ContractBoard.Refresh` adds `UniqueContracts.Offer(OfferAt(...))`
last when no unique stands, `OfferAt` returning the first preset of the port's world not in
`Jobs.FlownPresets` from `UniqueFameThreshold` fame and none at a biome port; `Jobs.Accept` records
the preset; `Contract.Preset` rides the save, `CareerSortieSpec` and the co-op word, and
`MissionGenerator.Generate` flies it through `UniqueContracts.Fly`.

**Approach.** `ThreatOf(Scenario, tunes)` is the old rule over `ScenarioMission.Flights` of the
enemy flights alone (a zeppelin assault adds the hull; no enemy flight, the generator's opposition,
is 5); `ThreatOf(preset)` is `ThreatOf(ScenarioOf(preset))`. Allied flights never enter it. The
board keeps one unique place: a preset as today, else `ScenarioAt`, the first scenario of
`ScenarioLibrary.Current` (shipped, then the player's, in id order) of the port's world not in
`Jobs.FlownScenarios`, from the same fame line, whose job the port's world can fly (`CanFly`, an
exhibition aside, as for presets). `Offer(LoadedScenario, ...)` prices it with the preset's fee rule
and carries `Contract.Scenario` (the id) and `ScenarioHash`, on ids `ScenarioIdBase - KeyOf(id)` and
a seed on `"board-scenario"` keyed the same (`KeyOf` is a SHA-256 of the lower-cased id, mod 10^6).
`Contract.Unique` (preset or scenario) replaces every `Preset != null` test: no weather, third party,
camera plane, rival take or neighbour count. `MissionGenerator.Generate` flies it through
`UniqueContracts.Fly`, which reads `ScenarioOf(contract)`. The id and hash ride the save (optional
keys `scenario`, `scenarioHash`, `flownScenarios`), `CareerSortieSpec` and the co-op word.
Decisions:
- **Weak scenarios** are not refused; a one-rookie scenario pays the 1-skull floor.
- **Generated worlds**: a biome scenario is offered at the port whose `Port.Biome` is its map
  (Barstow desert, Waimea islands, Amarillo plains), flying `Contract.Generated` = its biome at its
  seed, no coast (the editor draws it without one). A chapter scenario is offered at its world's
  original port only, never at a biome port borrowing that chapter. A biome with no port offers its
  scenarios nowhere (test flight only).
- **Changed or removed after its offer**: `ScenarioOf(contract)` answers the scenario only while the
  library holds that id with the offer's hash and job. The next `Refresh` withdraws a stale offer; a
  changed file, still not taken, is offered afresh at its own threat. A contract taken before the
  change flies as a generated contract of its job and threat (the fee was priced for that threat).
  Taken is keyed by id, so editing a flown scenario does not re-offer it.
- A plane mod in an enemy flight is valued and flown as its stock parent
  (`ScenarioMission.AirframeOf`); before, `Flights` threw on it.

**Model recommendation.** Opus.

**Verify.** `CSVM.Tests/ScenarioContractsTests.cs` (quick tier, a collection run alone since it sets
`ScenarioLibrary.Current`). `EveryPreset_RatesTheSameSkulls_ThroughItsScenario`: all 19 presets rate
3 2 5 4 2 2 5 5 3 3 5 3 4 5 5 4 5 3 5 through `ThreatOf(ScenarioOf(preset))`, through
`ThreatOf(preset)` and through a frozen copy of the pre-B11 rule over the preset's waves.
`AScenariosThreat_IsItsEnemiesValue_AlliesLowerNothing_AndAWeakOnePaysTheFloor`.
`APortOffersItsWorldsScenarios_AfterItsPresets_EachOnceTaken`: the fame line, a chapter's port, a
biome's port with its seed, Hollywood's presets first and its own offers unmoved, the offer's id,
hash, threat and fee, taken once (case-insensitive). `AScenarioChangedOrRemovedAfterItsOffer_IsWithdrawn_AndFliesNoneOfIt`.
`ACareer_TakesAScenarioOnce_AndSavesIt_AndAnOlderSaveLoads`. `UniqueContractsTests` and
`ScenarioMissionTests` pass unchanged. No engine suite: none flies a career scenario contract
before D32 ships one.

**⚠ Traps.** Every preset rates the same skulls and is offered as before (the test above, and the
board test's own offers against a board with no unique). A scenario is seen only once its port's
world has no preset left (C1C's Astoria and biome ports at once; Hollywood after three presets).
The briefing names no scenario and prints no scenario briefing yet (`CareerBriefing` reads
`MissionSpec.Preset`, which a scenario contract leaves null); the board heads it `Unique: <name>`.
Co-op guests receive the id and hash but the host/guest file check is PLAN-career-legends-coop's.

**Verified.** The complete `RunTests.ps1` on the merged plan tree passed (build, 10531 units, 588 engine suites, 13 goldens, 215.8 s); the release-tier `career-shipped-scenarios` passed on its own.

# Wave D, the editor and the shipped set

## D31 ☑ The in-game scenario editor (layout C)

**Goal.** A career screen in the chart-table design: the scenario list (Yours, Shipped), the order
sheet beside the chart with placement by click and drag, seed and Reroll, and Duplicate, Import,
Export, Remove and Fly.

**Evidence (confidence: lead-only).** The prototype is the spec
(`prototype/scenario-editor`, `analysis/scenario-editor-prototype/index.html`; private artifact
fa678eeb-1f29-421c-ad2f-a10f26a6ef9a). Shipped scenarios open read-only.

**Approach.** For now the editor is launched by `--scenario-editor[=<id>]` alone, in the menu's
place, with no career save; no career screen opens it. `ScenarioEditorScreen`
(`CSVM/src/UI/Menu/Original/`) draws the logbook's pieces with no career state: the table, the
sortie sheet (`CareerSortiePage.ComposeSheet`, its title card the world's place) and a still
clipboard (`CareerClipboard.LayBoard`). The chart lies under the sheet's paper, framed whole at its
aspect: a chapter's escape-dialog sheet from the player's game files, cut to
`CareerSortieDraft.ChartFrame` (CHART n/m steps a chapter's several sheets), or
`GeneratedMap.MapOf` through `CareerSortieDraft.GeneratedChart`, rendered in a later frame and
cached by biome and seed. Pins are `CareerSortieBriefing.Pin`s, the route its `Dashes`. The fields
are Godot controls laid over the board through its `BoardFit`, in the logbook's inks. Every edit
reads the scenario back through `Scenario.Read`, and the editor adds the duel's rule (no wingmen,
no allies); the reasons stand in red at the sheet's top and grey SAVE and FLY. Save, Import and
Remove are `ScenarioLibrary.Save`, `Import` and `Remove` over `PlayerFolder`; Export writes
`Scenario.Write` to a file the player picks. FLY opens C21's flight check, whose LAUNCH calls
`ScenarioEditorScreen.TestFlight`, set by the launcher. The look ruling at the controls kept the
layout and changed three things: the labels and refusals are in plain words (a job by
`CareerBriefing.Title`, the triggers spelt out, a loader reason's field path named as the sheet
names that field, so `gang.wingmanSeats: a duel has no wingmen` reads `Wingman seats: a duel has
no wingmen`); every button wears the career's plaque art (`CareerLogbookChrome.PlaqueLook`, a
pressed tool darker, an off button greyed); and the table art's compass, which stood under the
plaques, is covered with plain wood from its plank and laid again beside the marker tools, the
tools row narrowed to clear it.
Not matched from the prototype: the marker tools are not filtered by job (every kind is offered;
B15 settles what each job reads); the list shows no threat skulls (C22's `ThreatOf` for a
scenario) and no "gaps" notes; the 19 presets are not listed as shipped (the Shipped group is
`ScenarioLibrary.Current`'s files, empty until D32); target markers carry no prefab or site (B15);
Import takes a file through the system's file dialog, not a pasted text; Export is from the list
for the player's own scenarios, as the prototype's; switching the job does not rewrite the flights.

**Model recommendation.** Opus.

**Verify.** `ScenarioLibraryTests` (quick tier, temp roots only): Save mints an id from the name,
counts past a taken one, rewrites its own and refuses a scenario that would not load, a shipped id
and no player folder; Import copies a `.json` and a zip's `scenario.json` unchanged under ids from
their file names and refuses a `format: 2` file and a `.txt`; Remove deletes a folder and a zip and
refuses a shipped file. Captures through `RunProbe.ps1` (hidden desktop) of scratch scenarios under
`--mods=`: the list, a C1 strike with its markers, a desert world at seed 7, and a duel listing its
refusals (`.scratchKeep/career-scenarios/d31/`, with the scenarios). After the look ruling, the
list, the order sheet and the flight check again (`.scratchKeep/career-scenarios/c21/`). No new suite.

**⚠ Traps.** Career screens carry no hint lines (labels, figures and refusals only). The chart is
drawn from game files at runtime, never from a bundled image. A `--screenshot` of the editor names
an absolute `--mods=` folder from PowerShell; Git Bash's argument conversion splits `Z:\...` at its
colon, and the shot then lands in `CSVM/Z`, a file already tracked there.

**Verified.** The complete `RunTests.ps1` on the merged plan tree passed (build, 10531 units, 588 engine suites, 13 goldens, 215.8 s); the release-tier `career-shipped-scenarios` passed on its own.

## D32 ☑ The first shipped scenarios

**Goal.** The author's first scenarios ship as game data, each loading and flying a headless test
flight in the battery.

**Evidence (confidence: lead-only).** Decision 6.

**Approach.** An agent drafted three small scenarios under `CSVM/data/scenarios/`, which the author
reviews and rewrites in the editor later:
- `backlot-fire`: a placed strike on Hollywood (C2), two supply dumps east of the harbour on
  `career_land_sites.json` ground (the second where the placer stood it), the start at the C2
  mooring, a Medusa Brigand pair and a Veteran Kestrel pair as wave 2 on the default trigger, one
  open wingman seat. Offered at Hollywood after its presets.
- `windward-watch`: a patrol on Kapuai (C3) over three waypoints, Black Hat Brigands, then
  Warhawks as waves 2 and 3 on `TimeElapsed` 90 s, each later wave with its own entry (wave 2 off
  the north shore, wave 3 from the south), two open wingman seats. Offered after Hawaii's presets.
- `mojave-tanks`: a generated strike on the desert at seed 1937, three Medusa Kestrels, the
  generator placing the depot. Barstow offers it at once.
Every plane and militia pairing is one `MilitiaRows` allows; the briefings are original. The
export's `data/*.json` filter packs `data/scenarios/*.json` (Godot's `*` crosses folders, as for
`data/courses`).

**Model recommendation.** Sonnet for a further scenario: it is data, checked by the tests below.

**Verify.** `ScenarioLibraryTests.EveryShippedScenario_LoadsWithNoReason` (quick tier) opens the
shipped folder and asserts no file is skipped. The `career-shipped-scenarios` engine suite flies
each shipped file through `ScenarioTestFlight.SpecOf` with its open seats on Furies: its job and
world, every non-flak target standing on a strike, and every specced enemy spawned (4, 6 and 3).
It costs about 8 to 9 s for three, so it sits in the release tier; `career-scenario-flight` keeps
the launch path in the gate. Captures of each order sheet, from a player copy under `--mods=`
since a shipped file opens read-only on the list: `.scratchKeep/career-scenarios/d32/`.

**⚠ Traps.** Shipped files hold only references to maps, planes and militias, no game assets. A
land site is ground the career found once, not a guaranteed stand: the placer moved the first
draft's dumps 300 to 400 m, so a placed target is best written where the flight log stands it.

**Verified.** The complete `RunTests.ps1` on the merged plan tree passed (build, 10531 units, 588 engine suites, 13 goldens, 215.8 s); the release-tier `career-shipped-scenarios` passed on its own.
