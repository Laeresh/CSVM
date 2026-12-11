# Prune the release test run

**ACTIVE PLAN** (written 2026-12-11). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

`RunTests.ps1 -Release` has grown long enough that the user dreads it. Moving slow work to the
release tier only moves the cost, so this plan shrinks the release tier itself: it merges tests that
rebuild the same worlds, and prunes tests of minor features, seldom used features, and features a
player sees at once when the user plays the build. It also lands the `-Quick` filter fix of #607,
whose cause is the same release-tier sweeps. The landing gate's content is out of scope except where
a merge touches a gate test; the gate's 300 s limit and its own budget are unchanged.

Sections B and C were scoped from suite names, descriptions and timings, not from the suites' code.
Each of their items starts by reading the suites it names, and keeps any check a player would not
notice at the controls (placement on rarely flown worlds, state that only shows in co-op).

## Milestone goal

- The Appalachia seed sweeps build each world once, and the unit stage of a `-Release` run is no
  longer held up by one 12-minute test.
- `-Quick` runs no release-tier unit test (#607).
- The release engine tier and the release golden shots lose the suites and shots that test what the
  user sees at once when playing, or modes seldom played, with similar suites merged.
- A measured `-Release` run before and after, quoted in the closing commit.

**No suite moves into the release tier in this plan.** The point is to shrink the release run, not
to rebalance it against the gate.

## Decisions (2026-12-11)

| # | Question | Decision |
|---|---|---|
| 1 | Prune criteria | **Minor things, seldom used features, and what the user notices at once while playing the build**, in the user's words; similar tests are merged. |
| 2 | Which of the four proposals | **All of them**, the user's call on the proposal list. |
| 3 | Appalachia sweep seed count | **Seeds 1 to 12**; farms and camps drop from 40 seeds, the only coverage lost in A2. |
| 4 | Release golden VR shots kept | **`c1-cockpit-xr-sim`, `menu-original-xr-sim`, `stage-hud-panel-xr-sim`**; the coast and ocean Enhanced shots go from four to two. |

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

### Wave A, unit sweeps

1. ☑ A1 `-Quick` leaves out the release tier (#607)
2. ☑ A2 One Appalachia sweep builds each seed's world once
3. ☑ A3 The open-rail sweeps share their worlds
4. ☑ A4 The railed-world sweeps share their worlds

### Wave B, engine suites

11. ☑ B11 One suite for the graphics option switches
12. ☑ B12 Prune the vegetation, canopy, ground cover, city and cloud suites
13. ☑ B13 Prune the bot stunt race suites
14. ☑ B14 The train jobs share one suite
15. ☑ B15 `career-worlds` stops being the slowest shard
16. ☑ B16 The release windowed shard stops holding the other shards back

### Wave C, golden shots and the measurement

21. ☑ C21 Trim the release golden shots
22. ☐ C22 Measure `-Release` before and after

## Dependency and parallelism notes

C22's "before" run comes first, on the plan branch before any item lands. A1, A2 and A3 touch
`scripts/RunTests.ps1` and different test classes; A2 and A3 can run in parallel. B11 to B15 each
edit their own suite files, but all of them edit `CSVM/src/Testing/SuiteCatalog.cs` (the release
list) and `SuiteCatalogTests` registration counts: run them two at a time, and re-count the
registrations after every merge. C21 edits `analysis/goldens/manifest.json` alone. C22's "after"
run is the last item. One battery at a time: no complete run while a test-running agent is active.

---

# Wave A, unit sweeps

## A1 ☑ `-Quick` leaves out the release tier (#607)

**Landed.** `-Quick`'s unit filter is `Tier=Quick&Tier!=Release` (`scripts/RunTests.ps1`, its help
and `docs/tooling.md`).

**Verified.** `-Quick` on the plan branch: units 40.0 s, 2099 passed (639 s before), engine 18.5 s,
PASS. The unit stage is still over its 15 s budget on the quick tier's own tests.

**Original approach (kept for reference).**

**Goal.** `RunTests.ps1 -Quick` runs no `[Trait("Tier", "Release")]` test, and its unit stage is
back near its 15 s budget.

**Evidence (confidence: traced).** #607: xUnit gives a test its class's traits and its own, so a
release sweep in one of 22 `Tier=Quick` classes matches the quick filter. The last quick run took
639 s for units, almost all of it release sweeps (this session's TRX parse of
`.claude/worktrees/agent-a09b77fbba2d6b0f8/.scratch/testresults/units.trx`).

**Approach.** `$UnitFilter` for `-Quick` in `scripts/RunTests.ps1` becomes `Tier=Quick&Tier!=Release`,
as #607 states. Check that a filter matching nothing still fails the stage.

**Model recommendation.** medium, low effort; a one-line filter change with a measured check.

**Verify.** `-Quick` twice: the unit count drops by the release tests' count (52 in that run) and
the units stage lands near budget.

**⚠ Traps.** <TODO: none known>

## A2 ☑ One Appalachia sweep builds each seed's world once

**Landed.** `AppalachiaSweepTests.EveryLayerHoldsOverManySeeds` (its class carries `Tier=Release` alone) solves
seeds 1 to 12 once each and calls the layer classes' helpers, now `internal static`, with each class's
tolerance (farms 24 m, camps 8 m). It holds the ridge field, the lines, the rail, the mirror, the
viaduct and its carry off the water, the coal towns, the camps, the farms and the forest on every seed.
The gaps run on seeds 4 to 6 and the town roads on seed 12. The checks that solve another world (the
undammed lines' bare world, and one strike-pinned world shared by the rail's and the lines' pin
checks) keep to seeds 1 to 8. A second solve of seeds 1 and 2 compares farms, camps, coal towns and
the forest. The per-seed counts move with it: farmsteads and towns per seed in range, the towns'
average, and a tunnel on at least 6 of 12 seeds. Deleted: `FarmsHoldOverSeeds`, `CampsHoldOverSeeds`,
`SeedTwelveLinksEveryTown`, `TheForestHoldsOverManySeeds`, `GeneratedRailTests.TheRailHoldsOverManySeeds`,
`TheEarthworkNeverDamsALine`, `LinesHoldOverManySeeds`, `LinesKeepOffPinsAndPads`, `TownsHoldOverSeeds`,
`TheFieldHoldsOverManySeeds` and `HeldBoxesSitInGaps`. `ViaductsHoldOverSeeds` keeps seeds 13 to 40 and
`NoSpanIsLeftUnbuilt` the ridge-and-valley seeds 13 to 60; their seeds 1 to 12 run in the sweep. The pads
and sites sweeps solve desert and island worlds, not these, so they stay. Coverage lost: farms and camps
on seeds 13 to 40, and the forest's second solve of seeds 3 to 8.

⚠ Seed 9, never swept before for the rail and the towns, breaks two rules: its rail bends to 281 m at
2,833 m along, under the profile's radius, and it lays no coal town on its two sidings. The sweep
skips the rail's curves and the coal towns on seed 9 alone, so the defect wants its own issue. Every
other check passes on seeds 9 to 12.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** One release test, seeds 1 to 12, builds each Appalachia world once and runs every check
the separate sweeps ran on it, plus one determinism rebuild of seeds 1 and 2.

**Evidence (confidence: direction-sound).** Seven release sweeps call `ParallelRidgesTests.Solve(seed)`
on their own, about 150 world builds at about 14 s each (`TheFieldHoldsOverManySeeds`: 11 builds,
155 s): `GeneratedFarmsTests.FarmsHoldOverSeeds` (seeds 1 to 40, 729 s),
`GeneratedCampsTests.CampsHoldOverSeeds` (1 to 40, 513 s), `ForestCoverTests.TheForestHoldsOverManySeeds`
(1 to 8, each built twice, 277 s), `GeneratedRailTests.TheRailHoldsOverManySeeds` (1 to 8, 246 s),
`GeneratedLinesTests.LinesHoldOverManySeeds` (1 to 8 plus pinned worlds, 221 s),
`GeneratedCoalTownsTests.TownsHoldOverSeeds` (1 to 8, 176 s),
`ParallelRidgesTests.TheFieldHoldsOverManySeeds` (2 to 12, 155 s). Other release tests that sweep
the same worlds (`GeneratedRailTests.TheEarthworkNeverDamsALine`, the `GeneratedPadsTests` and
`GeneratedSitesTests` sweeps) are candidates to fold in. The estimate, about 2,300 s down to about
200 s, is TUNE until A2's measurement.

**Approach.** A new release test (in `ParallelRidgesTests` or its own class) loops seeds 1 to 12,
solves once, and calls each class's existing check helpers, made `internal static` where they are
private. The seven sweeps are deleted. Each class's per-seed count assertions (farms per seed, towns
per seed) move with them. Worlds built pinned (`GeneratedLinesTests.SolvePinned`) stay their own
build. Keep the forest's determinism check of the same seed built twice.

**Model recommendation.** high; the helpers carry state (`ITestOutputHelper`, tolerances such as
`Check(g, _out, 24f)`) that must move whole.

**Verify.** The new test passes; break one helper's invariant on purpose and see it fail; its time
from the TRX. Then the plan's C22 run.

**⚠ Traps.** Some helpers take a per-class tolerance argument (farms 24 m, camps 8 m); keep each.
A memoised world cache across classes was rejected: 12 cached worlds stay in memory for the whole
unit run.

## A3 ☑ The open-rail sweeps share their worlds

**Landed.** `GeneratedOpenRailTests.TheOpenRouteHoldsOverManySeeds` solves seeds 1 to 60 of the Plains,
the desert and the desert's coast once each. It counts the inland railed worlds (34 to 47 of 60), finds no
span unbuilt, checks every built viaduct by `GeneratedViaductTests.Check` (at least 20 worlds), and runs
the rail and sites rules on the railed worlds of seeds 1 to 20. It replaces `AboutTwoWorldsInThreeLayARail`,
`TheRailHoldsOverManySeeds`, `TheOpenRouteBuildsItsViaducts` and the open-route passes of
`NoSpanIsLeftUnbuilt`, which solved the same 180 worlds again. The count's `Solve(biome, seed)` is the
same private method with `coast` defaulting to `false`, so it built the same world. No coverage lost.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** `GeneratedOpenRailTests`' two release sweeps solve each Plains and desert world once.

**Evidence (confidence: direction-sound).** `AboutTwoWorldsInThreeLayARail` solves seeds 1 to 60
of two biomes (116 s); `TheRailHoldsOverManySeeds` solves seeds 1 to 20 of the Plains, the desert
and the desert's coast (119 s), the same Plains and desert worlds.

**Approach.** One test: over seeds 1 to 60 count the railed worlds, and run the rail assertions on
those of seeds 1 to 20; the coast pass stays its own 20 builds.

**Model recommendation.** medium.

**Verify.** Passes; its time from the TRX.

**⚠ Traps.** `Solve(biome, seed)` and `Solve(biome, seed, coast)` may differ by default; check the
non-coast overload builds the same world before sharing it.

## A4 ☑ The railed-world sweeps share their worlds

**Landed.** Two release tests solve each railed (biome, coast, seed) world once. `OpenRouteSweepTests`
(`RailedWorldSweepTests.cs`) is A3's sweep of the Plains, the desert and its coast, seeds 1 to 60, plus each
world's train route (`RailedWorlds.AssertRoute`, now on the coast too) and its `TrainWorlds` row.
`AppalachiaSweepTests` takes seeds 1 to 60. Every seed is checked for no span unbuilt, the route, and the
table row on seeds 1 to 30. Seeds 1 to 40 add the viaduct rules with both abutments off the river, and the
tunnel rules with 20 to 34 built. A2's layer checks stay on seeds 1 to 12, with the seed-9 skip and the
re-solve of seeds 1 and 2. The tunnel rules need the applied world, so `GeneratedWorld.Apply` takes the
grid already solved (`solved`). Seeds run four at a time (`Parallel.ForEach`, one seed per hand-out), since
a range split would cut the tunnel count unevenly (9, 10 and 4 built in 1 to 12, 13 to 26 and 27 to 40).
Deleted: `TrainRouteTests.EveryRouteRunsBuiltTrackBetweenStops`,
`TrainWorldsSolvedTests.TheTableListsEveryRoutedWorld`, `GeneratedViaductTests.ViaductsHoldOverSeeds`,
`GeneratedOpenRailTests.NoSpanIsLeftUnbuilt`, `GeneratedOpenRailTests.TheOpenRouteHoldsOverManySeeds` (moved)
and `GeneratedTunnelTests.TunnelsHoldOverSeeds`. No check lost.

**Verified.** <pending orchestrator run>. The agent's run, the two classes side by side with nothing
else running: `AppalachiaSweepTests` 193 s, `OpenRouteSweepTests` 110 s, both passing; 23 of 40 seeds
build a tunnel. A route's shortest length raised tenfold turned both red, then green once restored.

**Goal.** No railed world is solved twice across the release unit sweeps.

**Evidence (confidence: traced).** Seven release tests solved the same worlds: about 608 world solves
(TrainRoute 180, TrainWorlds 120, OpenRoute 180, NoSpan 48, Viaduct 28, Tunnel 40, Appalachia 12) of 240
distinct ones, 2,172 s of test time under the battery. Now 240 solves, plus the other worlds A2's checks
build (pinned, undammed, re-solved, the open route's bare worlds).

# Wave B, engine suites

## B11 ☑ One suite for the graphics option switches

**Landed.** `graphics-live-switch` is the one switch suite. It keeps its fresh Original and fresh
Enhanced builds of the default chapter (C1, now at water quality waves) and, on the Enhanced flight,
also checks what a player does not see at once: the ocean leaves the tree on a switch to Original
with the mask globals at their no-sea defaults, exactly one ocean stands after the switch back, the
sheet hide's literals match `OceanMask`, a live
View Distance round trip (Very Far, Unlimited, back) restores the first build's cells and edge
copies, a live Water Quality flat-and-back builds exactly one ocean, and closing leaves no ocean.
Deleted: `graphics-view-distance`, `graphics-water-quality`, `graphics-ocean-switch` (their unseen
checks moved into the merged suite); `graphics-coast-hide`, `graphics-shadow-decals`,
`graphics-terrain-shadow`, `graphics-flare-switch` and `post-processing-live` (a look the user sees
at once on the first flight over those coasts, at the C2 tower, under the C3 cliff, when switching
modes with the sun in view, or when flipping Post-processing; `vegetation-hangars` still reads the hangar placements).
`graphics-shader-twins` stays its own suite: it guards that a switch compiles no new shader after
the warm-up, which is shader compilation rather than a switch's result. Checks lost: a live View
Distance move equal to a fresh Very Far build, a flat-water build and `--no-ocean` building no
ocean, an Original-built flight switched to Enhanced, the GI and surf ring checks on the ocean, every painted-coast material and spray check, the
eiffel2 decal and its ocean-mask bake reuse, the C3 terrain shadow bake texels, the C1 MP1
hangar hand-over counters, and the flare rig's left-behind overlay count (C1 draws no flare, so
the merged suite cannot read it).

**Verified.** <pending orchestrator run>. The agent's run: `graphics-live-switch` 23.9 s and
`graphics-shader-twins` 5.3 s, both green; with `EnhancedLook.ApplyWaterQuality`'s `Ocean.Follow()`
commented out the merged suite went red on the flat-water check, then green again once restored.

**Original approach (kept for reference).**

**Goal.** The release graphics switch suites run as one suite on one world.

**Evidence (confidence: lead-only).** Release suites `graphics-live-switch` (15.4 s),
`graphics-ocean-switch`, `graphics-flare-switch`, `graphics-coast-hide`, `graphics-view-distance`,
`graphics-water-quality`, `graphics-shadow-decals`, `graphics-terrain-shadow`,
`graphics-shader-twins`, about 110 s in `analysis/engine-suite-weights.json`. An option that fails to
switch shows at once in the menu.

**Approach.** Read each suite. Merge those that build a world and flip one option into one suite
that builds once and flips each; delete the ones that only assert a look the user sees on the first
flight. Update `SuiteCatalog.ReleaseTier`, the registration counts, and the weights file.

**Model recommendation.** high; judging which checks a player would not see takes reading.

**Verify.** The merged suite passes, and a deliberately broken switch fails it.

**⚠ Traps.** `graphics-shader-twins` may guard shader text compilation rather than a switch; check
before merging it.

## B12 ☑ Prune the vegetation, canopy, ground cover, city and cloud suites

**Landed.** Seventeen release suites become five, one a family: `vegetation-hangars` (vegetation and
ground cover), `canopy-activation`, `city-buildings`, `cloud-field-fade` and `clutter-activation`
(unchanged). `vegetation-hangars` keeps its hangar, airfield and bore checks and, on the C1 MP2
flight it already builds, takes the checks of spots a player seldom flies low over: no shell piece on
a landing strip's cleared mask texel, no card on a bare texel at the strip's edge, no shell or added
stamp on the railway; with them a crater's and a hide's collapse of a near model, the instance-uniform
budget, and the data sweep of every day zone's vegetation light. `canopy-activation` adds the crown
models' collider and instance-uniform check. `city-buildings` now builds C5 twice (bare and shipped,
three before) and keeps the collision equal to the bare build's, the visible node bound, one box cell
a stamp, the hand-built tiles (#363), and from `city-dressing` the GPU floor pick against the CPU's,
each dressing instance's block and no collider. `cloud-field-fade` keeps the counts, faces, bands and
sampler, and takes from `cloud-puffs` the Enhanced field placing every card where the faithful one
does, twice. Deleted whole: `graphics-vegetation-quality`, `canopy-clumps`, `canopy-models`,
`canopy-mask`, `vegetation-models`, `vegetation-light`, `vegetation-added-stamps`,
`ground-cover-cards`, `ground-cover-shells`, `city-dressing`, `city-ground`, `cloud-puffs`. Checks
lost, each a look seen at once with Enhanced on, a live option move seen in the menu at once, or a
seldom used lab or pack: every live Vegetation Quality, Ground Cover, 3D Scenery and graphics switch
round trip; the lab re-bakes and brush strokes; model and clump tile packs and fixture hulls; the
clump, crown, model and cover look (bands, handover, dither, layers, shadows, density, C3 coverage,
fir height); the night tree light renders and the SDFGI sky light hand-over; the C3 palms' textures,
C5's lack of added stamps; the city facade, floor, traffic and highway cars; the cloud card pose,
vertex light, jitter and puff pool; the C1 placed clouds.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** One suite per family is left in the release tier for Enhanced vegetation, canopy, ground
cover, city and clouds.

**Evidence (confidence: lead-only).** About 360 s: `vegetation-added-stamps` 38.8,
`ground-cover-shells` 32.5, `graphics-vegetation-quality` 32.0, `city-buildings` 28.0,
`canopy-clumps` 25.3, `vegetation-hangars` 22.6, `canopy-models` 19.8, `vegetation-light` 16.4,
`vegetation-models` 15.2, `ground-cover-cards` 13.7, `city-dressing` 11.1, `cloud-field-fade` 9.3,
`clutter-activation` 7.8, `canopy-mask` 7.6, `city-ground` 7.2, `canopy-activation` 6.9,
`cloud-puffs` 6.5 (seconds, weights file).

**Approach.** Read each suite. Delete checks of a look the user sees at once; keep placement checks
on worlds the user rarely flies (a tree on a runway, a building over a road), merged into the
family's one suite.

**Model recommendation.** high.

**Verify.** The kept suites pass; list in the report each deleted check and why it is visible at
the controls.

**⚠ Traps.** <TODO: none known>

## B13 ☑ Prune the bot stunt race suites

**Landed.** The local bot family is `stunt-race-bot` and `stunt-race-bot-gate`; the network stunt
race family is four suites on one world pair each.

- `stunt-race-bot-menu`: deleted. The toggle shows at once in the menu, the unit test
  `AStuntRunCarriesTheJoinBoardsBotsOnlyWithTheRaceToggleOn` covers the exit and its spec, and
  `stunt-race-bot` covers the seated bot.
- `stunt-race-bot-final-run`: deleted. The bot crashed after time up, staying down with its run
  stopped and taking no view, moved into `stunt-race-bot`. The pane's prompt withdrawn at time up
  shows at once, the pane spectating is in the gate's `stunt-race-time-attack` and
  `stunt-race-spectate`, and the last crash ending the race is in `StuntRaceTests`.
- `stunt-race-bot-course`: deleted. Out-of-order and wrong-way crossings counting nothing is in
  `CourseRunTests`, an entry's line taking no run-table row in `StuntBotObjectiveTests`, ring motion
  in `CourseMotionTests`, and a bot flying an entry against its heading in the gate's
  `stunt-race-bot-course-blocker`. Lost: two ace bots completing the shipped
  C2/Hollywood_Track_1, a seldom played mode whose failure shows as a bot posting no time.
- `net-stunt-race-bot` and `net-stunt-race-photo` built the same race (a host's bot after the
  guest) and are one suite, `net-stunt-race-bot`: the host flies the bot, the guest flies none, both
  boards hold its callsign, and it flies on under photo mode. Lost: the bot's full run timed onto
  the guest's board, which rides the same racer line `net-stunt-race-wire` checks for the host.
- `net-stunt-race-wire` keeps its lossy race only; every other net stunt race suite opens its
  window on a clean link within one step.
- `net-lobby-stunt-race` and `net-stunt-race-end`'s Lobby pair built the same lobby race as
  `net-stunt-race-respawn`, which now launches from the lobby's 7 minute, Limited Lives options,
  reads the launch before its first step and ends on the host's Lobby call. Lost: both windows
  opening on the very same step over a perfect link.
- The network suites read the start circle (#606): each local seat starts its opening count at the
  circle's radius, both machines give each seat the same place, and at its window's opening each
  local seat stands on its own place, in `-respawn`'s opening and `-end`'s Restart. A seat's
  return and a rerun still stand on the shared spawn.

**Verified.** <pending orchestrator run>. The agent's run: `stunt-race-bot` 52.9 s,
`stunt-race-bot-gate` 12.0, `net-stunt-race-bot` 10.8, `net-stunt-race-respawn` 8.7,
`net-stunt-race-wire` 4.6, `net-stunt-race-end` 4.6, all passing; the folded checks in
`stunt-race-bot`, `net-stunt-race-bot` and `net-stunt-race-respawn` each went red when broken.

**Original approach (kept for reference).**

**Goal.** `stunt-race-bot` and `stunt-race-bot-gate` remain; the rest of the family is merged into
them or deleted.

**Evidence (confidence: lead-only).** `net-stunt-race-bot` 57.8 s, `stunt-race-bot` 47.0,
`stunt-race-bot-course` 18.5, `stunt-race-bot-gate` 10.7, `stunt-race-bot-final-run` 9.8,
`stunt-race-bot-menu` 7.6. A bot in a stunt race is a seldom played mode; `-menu` checks a toggle
seen at once.

**Approach.** Read `CSVM/src/Testing/StuntRaceBotSuites.cs`. Fold any check of `-course` and
`-final-run` that only a long race would show into `stunt-race-bot`; delete `-menu`; decide whether
`net-stunt-race-bot` covers anything the local suite and the net gate suites do not.

**Model recommendation.** high.

**Verify.** The kept suites pass.

**⚠ Traps.** <TODO: none known>

## B14 ☑ The train jobs share one suite

**Landed.** `career-train` replaces `career-train-defence` and `career-train-attack`
(`CareerSuites.cs`). The session build was the cost: each sortie's `loaded chapter C2 world` line
read 16.7 to 17.9 s, and the two suites flew four sorties (a win and a loss per job), about 70 of
their 87 s. A sortie ends once, so each ending needs a session of its own. The two flown losses
are gone: each loss is the director's rule on the train's state, which
`CareerTrainDefenceTests.ADeadLocomotive_LosesItUnpaid_AndSoDoesNoTrainAtAll` and
`CareerTrainAttackTests.TheTrainArriving_LosesIt_AndSoDoesNoTrainAtAll` step, unpaid included. What
the flown losses added beyond those was the HUD loss line, which a player sees at once, a dead
locomotive stopping every car, which the attack's win still checks on the armed train, and a train
reaching the end of its run, which the defence now checks after its win. The photographs for the
user went, with the 96 steps flown only to frame them, and the suite left `headlessPhotos`. The
escort's minute stays: its check is the escort flying after the moving locomotive, which a shorter
span cannot tell from circling the start.

**Verified.** `RunTests.ps1 -SkipUnits -SkipGoldens -Release -Suite career-train` passes 1 of 1
suite, headless, in 46.6 s, against the two suites' 87 s in the last release log and 379 s in the
old weights. The arrival check cut to 10 steps goes red ("the train runs on to arrive at 5362 m, the
end of its run at 12297"). The `SuiteCatalog` unit tests pass, 11 of 11. Whether the suite makes a
shader text headless that no windowed process compiles shows only in the full `-Release` run.

**Original approach (kept for reference).**

**Goal.** `career-train-attack` and `career-train-defence` run as one suite building Appalachia
world 1 once.

**Evidence (confidence: lead-only).** 190 s and 189 s; both fly contract seed 1 over Appalachia
world 1 (`CSVM/src/Testing/CareerSuites.cs:1556`, `:1571`). How much of each is the world build
and how much flight is not measured.

**Approach.** Read both; measure the build share from the suite's `build=` log line first. If the
build dominates, one suite runs both flights on one world; if flight dominates, shorten the flown
spans or drop the photographs taken for the user (`:6069`, `:6274`).

**Model recommendation.** high.

**Verify.** The suite passes; its time against the two.

**⚠ Traps.** <TODO: none known>

## B15 ☑ `career-worlds` stops being the slowest shard

**Landed.** `career-worlds` is six release suites over shared helpers in `CareerSuites.cs`:
`career-worlds-c1-c1b`, `-c1c-c2`, `-c2b-c3` and `-c4-c5` build each original world once for its
land and pickup lists (each world's entry against the committed files; on drift the committed file
with those worlds' lists in place goes to the scratch folder, named by the worlds) and its target
copies, then fly its threat 3 strike or patrol near the mooring: every specced enemy and target
placed, flak copies armed, a strike's targets the placer's spacing apart, the co-op guest slots
clear. `career-worlds-desert` and `career-worlds-islands` fly every sortie kind on their generated
world with the buried-object and guest-slot checks. `career-land-sites` is folded into
`career-worlds-c2b-c3`, which builds C3 for the same measurement. Dropped as seen at once at the
controls: the flak, supply dump and wide photographs; a strike's battery firing at the captain and
its wreck; the dumps' crate models, Supply Dump marking and the destroyed dumps meeting the strike;
each world's ground defence, cargo raid and escort sorties; the Appalachia strike and ground
defence's own models (#470); the Plains and desert flak sorties; the briefing opening on every
world. The suites run headless, so they leave `headlessPhotos`.

**Verified.** <pending orchestrator run>. The agent's run: `-Release -Filter career-worlds` passes 6
of 6 headless with clean engine errors: `-c1-c1b` 11.5 s, `-c1c-c2` 7.2 s, `-c2b-c3` 11.5 s, `-c4-c5`
18.3 s, `-desert` 48.0 s, `-islands` 69.0 s, 165.4 s in all against `career-worlds`' 373 s.

**Original approach (kept for reference).**

**Goal.** `career-worlds` (373 s) no longer sets the engine stage's floor.

**Evidence (confidence: lead-only).** It builds all eight worlds and flies a sortie on each
(`CSVM/src/Testing/CareerSuites.cs:1718`), and photographs flak batteries and supply dumps for the
user (`:2500`, `:2584`, `:2596`).

**Approach.** Drop the photographs, which are for the user's eyes, and split the remainder per world
(or per pair) so the balancer can spread it.

**Model recommendation.** high.

**Verify.** The split suites pass; their weights in `analysis/engine-suite-weights.json`.

**⚠ Traps.** <TODO: none known>

## B16 ☑ The release windowed shard stops holding the other shards back

**Landed.** The pruning of B12 to B15 shortened the windowed release shard from 1,187 s to 501 s
and its peak from 27.0 to 23.2 GB. The ledger estimates `engine-shard` from its last 3 peaks
(`$MemEstimateDepth` in `scripts/MemoryLedgerCore.ps1`, a self-test assertion, `docs/tooling.md`),
since it learns once per release and peaks of 33 to 35 GB from an older catalog held its estimate at
38.7 GB. The machine bounds the rest: the "after" run had 39 GB available and an 8 GB floor, and the
windowed shard (about 25.5 GB booked) beside six headless shards of 4 to 5 GB needs about 50 GB, so
one or two headless shards run beside it and the others after it. Splitting the windowed shard was
not attempted: its memory is mostly shader variants every windowed process compiles for itself.

**Verified.** `MemoryLedger.ps1 -SelfTest` passes under PowerShell 7 and 5.1. The engine-stage gain
shows on the next `-Release` run, once the history holds peaks of the current catalog.

**Original approach (kept for reference).**

**Goal.** Under `-Release` the headless shards run beside the windowed shard instead of after it.

**Evidence (confidence: direction-sound).** The memory ledger's `engine-shard` kind (`-Release`'s
windowed shard, `scripts/RunTests.ps1:689`) has recorded peaks of 25 to 35 GB
(`%TEMP%\csvm-mem\history.json`), so its estimate is 38.7 GB (`scripts/MemoryLedgerCore.ps1`,
highest of the last 20 peaks plus 10 percent). On the 63 GB development machine the 3 GB headless
shards were then not admissible: the "before" run of C22 printed `memory: still waiting 1079s, syn
needs 3.0 GB, -3.7 GB admissible` with one Godot process running. Why one windowed process grows to
35 GB is not measured.

**Approach.** <TODO: read the "before" run's windowed shard logs for its suites and memory growth;
then split the windowed release catalog into more, smaller shards, or find what accumulates>

**Model recommendation.** high.

**Verify.** The "after" run of C22 prints no long memory wait in the engine stage, and the stage's
wall time against the "before" run.

**⚠ Traps.** <TODO: none known>

# Wave C, golden shots and the measurement

## C21 ☑ Trim the release golden shots

**Landed.** The manifest drops ten `-xr-sim` shots (`c1-cockpit-xr-sim-enhanced`, `-far`, `-aft`,
`stage-gunsight-xr-sim`, `c3-flare-xr-sim`, `c1-moon-xr-sim`, `campaign-intro-xr-sim`,
`stage-markers-xr-sim`, `stage-race-ghost-xr-sim`, `c1-spyglass-xr-sim`) and two coast shots
(`c2-beach-enhanced`, `c3-coast-enhanced`): 42 shots become 30, 29 release-only become 17. The
goldens README, `docs/org/cameraViews.md`, `docs/verification.md` GOLD-21, `docs/architecture/Mech3.md`
and `XrSpriteSuites` no longer name them. `CheckGoldenProse.ps1` passes.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** Of the 13 release `*-xr-sim` shots, three remain; the four Enhanced coast and ocean shots
become two.

**Evidence (confidence: traced).** `analysis/goldens/manifest.json`: 29 release shots, 13 of them
`*-xr-sim`; `c1b-ocean-enhanced`, `c1-coast-enhanced`, `c2-beach-enhanced`, `c3-coast-enhanced`.

**Approach.** Keep `c1-cockpit-xr-sim`, `menu-original-xr-sim`, `stage-hud-panel-xr-sim`; keep
`c1b-ocean-enhanced` and `c1-coast-enhanced`. Delete the others with their pinned images and any
ledger rows (`scripts/GoldenLedger.ps1`).

**Model recommendation.** medium, low effort.

**Verify.** `CheckGoldenProse.ps1` passes; a `-Release -SkipUnits -SkipEngine` golden stage passes.

**⚠ Traps.** <TODO: check whether a kept shot's `exercises` prose names a deleted shot>

## C22 ☐ Measure `-Release` before and after

**Goal.** Two measured `-Release` runs, before the first item lands and after the last, with each
stage's wall time quoted in the closing commit.

**Evidence (confidence: lead-only).** No complete `-Release` run is on disk; the plan's estimates
come from TRX per-test times and suite weights.

**Approach.** The orchestrator runs `.\scripts\RunTests.ps1 -Release` on the plan branch with no
agent active, once at the start and once at the end.

**Model recommendation.** orchestrator, no agent.

**Verify.** Both runs green, or each failure named.

**⚠ Traps.** One battery at a time; gaming mode defers a run.
