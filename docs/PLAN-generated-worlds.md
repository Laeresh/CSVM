# Generated worlds, seam tiles to career missions

**ACTIVE PLAN** (written 2026-11-27). It sits in `docs/` on the `genworld` branch, which by this
repo's convention makes it a live plan there; when the plan moves onto the career branch, that
branch's PROJECT_CONTEXT.md "Current status" names it. When every item lands, the closing commit
deletes this file, records the completion in its message, and clears the "Current status" pointer;
any live prose linking this file by path is unlinked in the same commit.

This plan takes the generated desert from a CLI prototype to a world the career's generated missions
fly in. The prototype is built and judged: `--stage=generated:desert,<seed>` swaps C2's ground for
pre-built 1 km seam tiles (`desert_tiles.py`, `SeamTiles`, `TileSolver`, `GeneratedWorld`), with
world-scale tone, bare patches and a swell over them. The user's verdicts: "could work for various
mission types", "flat areas for bases", and after the tile rework "overall it looks good". The plan
runs on `genworld`, takes the career branch's patrol and strike in by a merge, and moves onto the
career branch when it is done.

Out of scope: a second biome (the user left it out), multiplayer for generated worlds (the direction
is recorded in Decisions, the build waits for the career's own multiplayer), and endless streaming
past 32 x 32 cells. No `backlog` issues are drawn.

## Milestone goal

- A patrol or a strike from the career's generator flies over a generated desert, reached by
  `--career-seed=` with `--stage=generated:desert`, and later from the port's board.
- The solver places tiles of any cell shape and tiles a mission pins first, such as a flat base.
- Coasts step down to C2's sea at y = 0 or end in cliffs, and the sea repeats past the map edge.
- Tiles carry objects (chapter nodes by name or our own models) and AI path pieces that join across
  seams into patrol routes and roads.
- Each tile has a top-down image, rendered by the game and cached, and the briefing map is built
  from them.
- The ground gains normal maps, stones and denser clutter under the density noise.
- A mission saves its solved grid by tile name and rotation.

**The desert is the only biome.** A second tile set waits until this one carries missions; the tool
and solver are kept biome-neutral, but no second set is built to prove it.

## Decisions (2026-11-26 to 2026-11-28)

| # | Question | Decision |
|---|---|---|
| 1 | Cell size | **1 km cells**, the partition cell and chunk; a tile spans one or more |
| 2 | World size and when it is solved | **Fixed per mission, solved at mission generation and saved with it**, up to 32 x 32 cells, all built at flight start |
| 3 | Where tiles come from | **Our generator, offline**, writing data files the game reads |
| 4 | What a seam is | **A fixed, directed edge profile**: height and ground along the edge plus any crossing feature; the same name meets exactly |
| 5 | Rotation | **90 degree steps**; seams read in the edge's walk, so a neighbour reads the reverse |
| 6 | Multi-cell tile shapes | **Any cell shape**, so a river can be one shaped tile |
| 7 | The world's edge | **The outer 2 cells repeat**: a strip's outer seam matches its inner one (`[A-B][B-A]`, water `A-A`), and `MapEdgeExtender` repeats the block as it does C2's |
| 8 | How a mission gets its ground | **Pinned tiles first, the solver fills around**; a failed pin layout moves the pins |
| 9 | Guaranteed solve | **Every corner-consistent set of four seams has a tile**, replacing the base-seam rule: transition tiles alone cannot fill a cell with mixed neighbours. The restart stays for multi-cell sets |
| 10 | Biomes per world | **One biome per world, a shared sea** |
| 11 | Loading | **Build every cell at flight start**, capped at 32 x 32 until a mission needs more |
| 12 | Objects | **Both**: chapter nodes by reference first, our own models replace or add to them |
| 13 | Tile data | **Height and ground grids** for basic tiles; **finished meshes** for modelled tiles |
| 14 | Map images | **The game renders each tile top-down and caches it** in user data; a stylised offline map is explored too |
| 15 | AI paths | **Tiles carry path pieces** ending at fixed seam points |
| 16 | Look of the relief | **Mixed**: seams may carry mesas but never straight cliffs; basin tiles carry features inside |
| 17 | Ground variety, first step | **Large-scale tone and density variation**, then normal maps and stones (both in this plan) |
| 18 | Where the work lands | **On `genworld` until the plan is done, then onto the career branch**; the career branch is merged in now for patrol and strike |
| 19 | Order | **Missions on the desert first**, then the world pieces |
| 20 | Coasts | **A coastal plain stepping down to the sea, and cliff coasts too**, as C2 has |
| 21 | Saves against tile changes | **The save names tiles and rotations**; a reshaped tile shows its new form, a missing one is solved again from the seed |
| 22 | Multiplayer | **The host will send the grid and a tile-set hash**, a mismatch refused at join; **not built in this plan** |
| 23 | Extra scope | **Normal maps, stones and denser clutter, the stylised offline map**; no second biome |
| 24 | How the first missions are reached | **CLI first** (`--career-seed=` with `--stage=generated:desert`), the board last |
| 25 | Where desert contracts appear in the career | **Both**: a desert port of its own, whose board offers only generated contracts, plus an occasional desert contract on neighbouring ports' boards |
| 26 | The desert port | **Barstow, in the Hollywood region** (34.90, -117.02), so the career map needs no new region |
| 27 | How often a neighbouring board offers a desert contract | **About 1 in 6 offers** on the other Hollywood-region boards (Hollywood, Catalina), TUNE |
| 28 | Coastal desert contracts | **About 1 in 3** desert contracts fly the coastal variant, TUNE |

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

### Wave A, missions on the desert

1. ☑ Merge the career branch into `genworld`
2. ☑ Patrol and strike fly over the generated desert (`--career-seed=` with `--stage=generated:desert`)
20. ☑ Zeppelin jobs fly over generated worlds

### Wave B, world pieces

3. ☑ Multi-cell tiles of any shape, and pinned tiles
4. ☑ Coasts and the shared sea
5. ☑ Objects in tiles
6. ☑ AI path pieces joined across seams
13. ☑ Break the grid cues the top-down map shows in the desert tiles
14. ☑ Polish the tiles' remaining grid cues and the shore
15. ☑ An airfield tile with a runway
17. ☑ Assets from other chapters, and a painted runway
18. ☑ Upper mesas on the plateaus
19. ☑ Rolling hills
21. ☑ Plant-lined channels on the plateaus

### Wave C, look

7. ☑ Normal maps for the desert's textures
8. ☑ Stones and denser clutter under the density noise
9. ☑ Tile map images and the briefing map
10. ☑ A stylised offline map (exploration)

### Wave D, career

11. ☑ A mission saves its solved grid
12. ◐ The board offers desert contracts, and the work moves onto the career branch

## Dependency and parallelism notes

A1 blocks A2 and every career-facing item (A2, B5's prefabs, B6, C9, D11, D12). A2 comes before B3,
whose pinned base tile is what a strike asks for. B3 before B4 (a coast may span cells) and before B6
(a river is a multi-cell tile carrying a path piece). B6 replaces A2's simple patrol lanes. C7, C8
and C10 depend on nothing in Waves A and B and can run beside them; C9 needs B5, so its images show
the objects. D11 needs B3 (pins are part of what is saved); D12 is last. File contention:
`GeneratedWorld.cs` is touched by A2, B3, B4, B5, C7 and C8, and `desert_tiles.py` and `desert.json`
by B3, B4, B5, B6, B14, B15, B17 and B18, so none of those run in parallel worktrees; B15 follows B14, B17 follows B15. One test battery at a time across
the machine; the career session runs batteries too.

---

# Wave A, missions on the desert

## A1 ☑ Merge the career branch into `genworld`

**Landed.** The career branch merged in, with three conflicts where main had moved
`HeadLockedQuads` and `SplitScreen` into `Display` while the career branch added lines beside the
old names; both sides kept. Two career files still named the old namespaces
(`SessionSpec.cs`, `OriginalCareerScreen.cs`) and were pointed at `Display`. The career branch keeps
moving (its phase 4); merge it again before D11 and D12.

**Verified.** The whole engine-free unit suite on the merged tree: 9,114 passed, 6 skipped. The
engine battery was not run, since the career session runs batteries on this machine.

**Original approach (kept for reference).**

**Goal.** `genworld` carries the career branch's work, so the career's `MissionSpec`,
`MissionGenerator`, `GroundPlacer`, `WorldGroundProbe` and `--career-seed=` are available.

**Evidence (confidence: lead-only).** The user's instruction: "You can merge career in to get the two
procedural generated mission types". At writing, the career branch (`ccr-8016035e-a2d0lf`) was 81
commits ahead of `genworld`'s base and `genworld` 45 ahead of it.

**Approach.** `git merge ccr-8016035e-a2d0lf` in the `genworld` worktree. Resolve conflicts in
`GameSession.cs`, `SessionSpec.cs` and the architecture docs, which both branches edit. Never touch the
career worktrees or commit onto the career branch.

**Model recommendation.** <TODO: tier>

**Verify.** The generated world's tests and the career's tests pass after the merge:
`dotnet test --filter "FullyQualifiedName~TileSolverTests|FullyQualifiedName~GeneratedWorldTests|FullyQualifiedName~MissionGeneratorTests"`.
<TODO: the full battery, run only when no other battery is active>

**⚠ Traps.** The career session keeps committing; merge from its branch, never from its worktree.

## A2 ☑ Patrol and strike fly over the generated desert

**Landed.** `--career-seed=<n>` with `--stage=generated:desert,<seed>` generates and flies a patrol
or a strike over the desert. `Session/Career/GeneratedSites.cs` fills a `SiteCatalogue` from the
solved ground through `SiteCatalogue.Build` and `WithGround`, so the catalogue, `MissionSpec` and
`CareerDirector.Generate` keep their shapes. Its routes are flight lanes until B6: a ring of 8
points of 800 m radius over each 2 km block of the solved middle (36 lanes inside the 2-cell border
the map edge repeats), every lane 150 m over the world's highest ground (500 m on seed 1). Its
ground candidates are the lane points on ground that is not rock and that `GroundPlacer.Fits` passes
for a supply dump, read off the grid (255 on seed 1). `GeneratedWorld.Solve` lays the same seed's
grid with no mesh (the world build solves it again; the solve is about 100 ms), and its `Grid` now
answers `HeightAt` (the chunk mesh's 64 m vertices) and `RockAt`. The targets are still stood by
`WorldGroundProbe` on the built chunks, which are ordinary terrain sheets, so the probe needed no
change. `SessionSpec` gives a career sortie on the stage no 600 m spawn override, which would beat its start.

The TODOs, settled against the code:

- **Where the catalogue plugs in.** Per chapter, `CareerDirector.TryCreate` runs `HarvestSites`
  (the chapter's `AiNets`, then each campaign mission's and `IA1`'s player start and zeppelins) and
  filters it with `CareerLandSites.OnLand`. On a generated stage `TryCreate` takes
  `GeneratedSites.Desert(seed)` instead and skips the land filter, whose C2 list names C2's old
  positions. `ResolveSpec` keeps the borrowed chapter (`GeneratedWorld.Chapter`, C2) rather than the
  contract's, so the world build still swaps C2's ground.
- **Which prefabs a strike copies.** C2's `PrefabModels` row: `supply_dump` is `grasshut`, and C2
  ships no gun model, so `CanFly(C2, Strike)` holds and `Generate` buys no flak. The table is
  unchanged. The hut survives the swap because `GameZ.FindByName` searches every node and only the
  partition entries are dropped. Flak over the desert waits for a gun model (B5's objects, or the
  remake-owned model set the table's comment names).
- **What a career mission keeps of C2's markers.** Nothing it reads. The generated catalogue holds
  no C2 net, start or zeppelin, so there is no mooring and every desert sortie is far. The spawn
  list is the sortie's start, and no Instant Action director runs (that needs `--ia=`), so no IA1
  AI flies C2's paths: the only aircraft are the gang and the sortie's enemies. C2's 52 world
  emplacements are placed by data and none is alive, their geometry having left the partition. The
  markers stay in the gamez, unread.

**Verified.** Unit tests (`GeneratedSitesTests`, 4): on a hand-made ground (flat west of x = 0, a
30 degree ramp east, rock in the north) every candidate stands on flat non-rock ground inside the
area and every lane is a closed 8-point ring at the lanes' height; patrol and strike both generate
over it for five seeds, the strike's targets on candidates and with no flak; on the shipped desert
(seed 1) 36 lanes, more than 36 candidates, all inside the solved middle and off rock, and
`Grid.HeightAt` equal to a built chunk's vertex heights; a seed launch on the stage keeps C2, its
generated seed and no spawn override. With the existing tests: `dotnet test --filter`
`GeneratedSites|GeneratedWorld|TileSolver|Career|MissionGenerator|GroundPlacer|WorldGroundProbe|SiteCatalogue|SessionSpec`,
615 passed. Probes through `RunProbe.ps1` at 1600x900, `--graphics=enhanced`, `--stage=generated:desert,1`:
`--career-seed=7` is a threat 5 strike, three `grasshut` dumps placed at heights 89 to 95 m around
(-8000, -11400), no flak, three defenders and one reserve; `--career-seed=3` is a threat 3 patrol on
`gen_lane_4_2`, its three first-wave fighters spawned on the lane's points at 500 m. The captures
(`.scratch/orch-genworld/a2/`): the strike's start in chase view over flat sand with a wingman
alongside; a nose view from 100 m above a dump showing a small thatched hut standing on the sand
under its Supply Dump marker; a nose view over the patrol's lane showing mesas and a basin, with one
first-wave fighter head-on about 200 m ahead under its marker. No `ERROR` in any probe's
`.out` or `.godot.log`; each `.err` ends with the render thread's `finalize` error at exit, which the
same probe without `--career-seed=` prints too. Not run: the engine battery, and no engine suite
pins the generated sortie yet.

**Original approach (kept for reference).**

**Goal.** `--career-seed=<n>` together with `--stage=generated:desert,<seed>` builds and flies a
patrol or a strike over the generated desert, the way the career's B14 does on C3.

**Evidence (confidence: lead-only).** From the career plan's prose (`docs/PLAN-career-loop.md` on the
career branch, items B12 to B14): the generator draws from a site catalogue, AI net routes for a
patrol and ground candidates for a strike. `GroundPlacer` puts targets on land under an 8 degree slope,
searching outward in 50 m rings, through `IGroundProbe`. The prefabs are copies of C3 models
(`unit*`, `aagun*`), and strikes place supply dumps. None of this has been read in code this session.

**Approach.** Build the site catalogue from the solved world: strike candidates from flat basin
quads (the tiles' ground and heights), patrol routes as simple flight lanes over the grid until B6
brings path pieces. Point `WorldGroundProbe` at the generated ground. <TODO: how the catalogue is
built per chapter on the career branch, and where a generated one plugs in> <TODO: which prefabs a
strike copies when the world borrows C2, not C3>

**Model recommendation.** <TODO: tier>

**Verify.** Probe captures of a strike's targets and flak standing on generated ground, and of a
patrol's first wave on its lane; then the user flies one of each at the controls.
<TODO: the engine suite that pins it, after CareerSuites>

**⚠ Traps.** The generated stage keeps C2's mesh-less markers (spawns, AI paths, danger zones) at
C2's positions, and IA1's AI still flies C2's paths over the new ground; decide what a career
mission keeps of them. <TODO: settle against the code>

## A20 ☑ Zeppelin jobs fly over generated worlds

**Landed.** The zeppelin jobs and the base defences build their hulls over a generated world.

- **Which hulls.** A generated stage still harvests the borrowed chapter (`HarvestSites` over
  `GeneratedWorld.Chapter`) and hands its zeppelin records to `GeneratedSites.From(grid, hulls:)`;
  `SiteCatalogue`'s own rules pick them as on the chapter (on C2: the mooring `piratezep` of M02,
  the cargo `cargozep2` of M05, the client and assault `multiplayer1zep` of IA1). Only the cargo
  hulls carry the side crane's `hookpoint`, and a transport from a mission other than IA1 is posed by
  that mission's reset states, so the record's own mission folder stays with it. No record name is
  written in code: a biome borrowing another chapter gets that chapter's records.
- **Where.** `GeneratedSites.Hulls` keeps a record's node, mission and team and places one hull per
  node on a lane route of its own: loops only (a zeppelin's follower halts for good at a dead end),
  lowest-flying first, `HullLook` (400 m) off a pinned box, starts `HullSpacing` (3 km) apart, the
  start at the route's most open point. The route flies level at `LaneClearance` over the highest
  ground within `HullLook` of every point, and within `MooringLook` (1 km) of the start. All TUNE.
- **The hull flies its own route, never the chapter's net.** `ZeppelinSite.Route` and
  `CareerHull.Route` carry it (`gen_zep_<x>_<z>`), and `OppositionStage.BuildZeppelins` finds it
  ahead of the chapter's nets; a chapter site has none, so chapter hulls are unchanged.
- **Lift.** `GeneratedSites.Lift` raises the mooring, client and enemy hulls to `Clear` within
  `HullLook`, the hunt's navy hull included.

**Verified.** Seed 1: on the desert the mooring starts at (-10473, 419, -11153) over ground at 186 m,
the cargo hull on a 12.4 km route, the client and assault hull on 6.7 km; on the coast the cargo
hull flies 150 m over the sea. A throwaway suite (`zz-desert-zep`, reverted) through `RunProbe.ps1
--run-tests`, 28 sessions on `desert,1` and `desert-coast,1`: client defence, escort, cargo raid
(boarding on `cargozep2`'s crane hook through the docking film), assault, and the ambush, collectors
and hunt base defences each end in a win and a loss; every enemy spawns at least 150 m over its
ground; flown hulls kept 230 to 308 m over the desert and within 63 to 174 m of their route. Hull
placement adds about 130 ms to a Debug catalogue build. Tests `TheZeppelinJobsFlyOverTheGrid`,
`AGeneratedHullFliesItsOwnRoute`, and `AStrikeFliesOverItsPinnedBase` and
`GeneratedSpawnsClearTheirGround` extended. Captures `.scratch/orch-genworld/a20/`. Not run: an
engine suite pinning the generated zeppelin jobs, the briefing's generated branch in-engine. The
look and the jobs at the controls are the user's.

**Original approach (kept for reference).**

**Goal.** Cargo raid, escort, client defence and zeppelin assault fly over the generated desert, and
over a later biome's generated world without new work per biome.

**Evidence (confidence: measured).** `GeneratedSites` builds no zeppelin sites, so `SiteCatalogue`'s
Cargo, Client and Assault are null and those four jobs log "cannot host" and fly without a sortie.
Patrol, strike, bounty, duel and ground defence fly and resolve on `desert,1` and `desert-coast,1`.
First seeds per job after the career merge: client defence 1, escort 5, cargo raid 7, zeppelin
assault 30.

**Approach.** Zeppelin sites built from the solved grid, as the lanes and ground candidates are,
never from a biome's own tiles: a hull from the borrowed chapter's zeppelin record (C2 IA1's
`multiplayer1zep`), its start over open ground at a height clear of the terrain, its route from a
lane. <TODO: whether the record's own net is flown over ground the generated world no longer has>

**Model recommendation.** <TODO: tier>

**Verify.** Each of the four jobs loads, spawns its hull and enemies clear of the ground, and ends
in a win and a loss on `desert,1` and `desert-coast,1`; then the user flies one of each.

**⚠ Traps.** Waits on the career branch's zeppelin fight fixes; merge them into `genworld` first, so
this builds on their hull and wave shapes rather than the ones they replace.

# Wave B, world pieces

## B3 ☑ Multi-cell tiles of any shape, and pinned tiles

**Landed.** A tile may cover any footprint of 1 km cells, the solver places tiles a mission pins
before it fills the rest, and a career strike over the desert pins a flat base and puts its targets
on it.

- **The footprint format** (the TODO). A tile may carry `"cells": [[x, z], ...]`, its footprint's
  cells from its bounding box's low corner; a tile without it is the one cell `[[0, 0]]`, so the 204
  basic tiles read unchanged. `heights` and `ground` cover the whole box, row-major from -z then -x
  as before ((w * 32 + 1) x (d * 32 + 1) heights, (w * 16) x (d * 16) quads; box cells outside an
  L-shaped footprint are filler). `edges` holds one seam per outer unit edge, the cells in their
  listed order and each cell's sides in walk order +x, +z, -x, -z, skipping sides another footprint
  cell covers (`outer_edges` in the tool, `SeamTiles.Parse` in C#). Each unit edge is pinned to its
  seam's profile and relief exactly as a one-cell tile's edge is, so it meets any one-cell neighbour.
- **Turning.** A multi-cell tile turns as one box: a quarter turn carries cell (x, z) to (d - 1 - z, x)
  and side k to k + 1, the 1 x 1 rule with the box's own extents. `SeamTiles.EdgeOf(tile, rotation,
  side, dx, dz)` answers for a cell of the turned box (null on an inner side), `CellsOf` and `SizeOf`
  give the turned footprint, and `HeightOf` and `GroundOf` read the whole turned box.
- **The solver.** A multi-cell tile is one option per turned footprint cell (`Placement` gains `Dx`,
  `Dz`). Its inner edges get names no seam uses, which only the same turned tile's next cell
  matches, so the existing collapse and propagation keep a placement whole. The border rule: no
  multi-cell option stands in the outer `repeat` cells, so the map-edge repeat links only ever see
  one-cell tiles; a pin there is a failed layout. A weight-0 tile is never picked freely, only
  pinned. `Pin(tile, rotation, col, row)` puts the turned box's low corner at a grid cell; pins are
  laid before the first propagation, and a pin off the grid, in the border or on another pin fails
  the attempt. After `PinTries` (3) failed attempts, each attempt moves every pin from where it was
  asked by a seeded step that grows by one cell every three attempts, clamped to where its footprint
  may stand. The restart stays (50 attempts). `Solve` returns a `Solution`: the cells and the pins
  where they landed.
- **The base tile.** `desert_tiles.py` writes `base-flat` after the 204 basic tiles (whose bytes are
  unchanged): 2 x 2 cells, `LL` on all eight outer unit edges, a pad of radius 650 m (ragged by
  about 12 %) at exactly 120 m, easing over 220 m into the basin's gentle relief (112.5 to 125.6 m),
  all sand. Weight 0: it appears only when pinned, so every unpinned world is the grid it was
  (`AnUnpinnedSolveIgnoresTheBase`). The world swell (about 25 m over 2.5 km) would tilt the pad by
  up to 38 m, so `Grid` holds the swell at a pinned tile's centre value within 0.7 of its half-width
  and fades back by the box's edge midpoints; it stays a function of position, so seams still meet.
- **How a strike's pin reaches both reads.** `GeneratedSites.PinsFor(contract, tiles)` gives a strike
  one pin: the base turned by a draw from `CareerDice.For(contract.Seed, "generated base")` and placed
  anywhere its box fits inside the 2-cell border; any other job, none. `CareerDirector.TryCreate`
  calls `GeneratedSites.Desert(seed, contract)`, and `GameSession.LoadArchives` passes
  `PinsFor(CareerDirector.ContractFor(spec)?.Contract, tiles)` to `GeneratedWorld.Apply`. Both solve
  the same seed with the same pins, so any move lands the same. `Grid.Pinned` reports the pinned
  boxes, and `GeneratedSites.From` then offers ground candidates only on a 400 m lattice within
  `BaseRadius` (600 m) of a base's middle, carried by a `gen_base_<k>` net. `CareerDirector.Generate`,
  `MissionSpec` and `SiteCatalogue` keep their shapes. A strike's world differs from the plain seed's,
  since the pin changes the solve; a patrol's does not.
- **Solve time.** Over 16 x 16 cells and 205 tiles, unit timing (10 runs each, loaded machine): a
  solve 13 to 20 ms in Release and 17 to 28 ms in Debug, with or without the pin; a border pin that
  must move 8 to 19 ms. The game's `solve ms` (material lookup, solve and grid) logged 173 ms without
  pins and 229, 376 and 121 ms with the strike's pin over four probes, against B13's 104 ms. The
  unit timing shows no solver cost from the pin, so the spread reads as machine load; it is not
  measured both ways on an idle machine.

**Verified.** `python desert_tiles.py`: 205 tiles, 1,432,625 bytes; the first 204 tiles equal the
committed file's. `desert_map.py 1` fills and draws its map (it skips multi-cell tiles, since its
own fill pins nothing). `dotnet test --filter` `TileSolverTests|GeneratedWorldTests|GeneratedSitesTests`:
17 passed, among them `MatchingSeamsMeetAtOneHeight` over every outer unit edge of every turned
tile (the base's eight included), `TurnedFootprintsReadCorrectly` on a hand-made L of three cells,
`APinnedTileStaysWhereItWasPinned` (each rotation at (5, 7): the pin unmoved, its four cells its
own parts, every link matching, the same grid twice), `AnUnsolvablePinLayoutMovesItsPins` (a pin in
the border and two overlapping pins), `AnUnpinnedSolveIgnoresTheBase` and `AStrikeFliesOverItsPinnedBase`
(seeds 1 to 5: one pin inside the border, at least four candidates all within 600 m of the base's
middle and level within 0.5 m, the strike's targets on them, and every built chunk vertex equal to
the catalogue grid's `HeightAt` with the pins). The wider filter of A2
(`GeneratedSites|GeneratedWorld|TileSolver|Career|MissionGenerator|GroundPlacer|WorldGroundProbe|SiteCatalogue|SessionSpec`):
621 passed. Probes through `RunProbe.ps1` at 1600x900, `--graphics=enhanced`,
`--stage=generated:desert,1 --career-seed=7`: the threat 5 strike logs `a pinned tile covers x
-3072..-1024 z -5120..-3072`, 7 of 7 candidates, and three `grasshut` dumps at (-2600, 111, -4200),
(-2200, 111, -4200) and (-2200, 111, -4600), all on the pad. The captures (`.scratch/orch-genworld/b3/`):
`strike7_start.png`, the strike's start in chase view over sand with a wingman alongside;
`base7_dumps_nose.png`, a nose view from 80 m over the base looking at the dumps, a level sandy plain
with scrub and small plants, a Supply Dump marker at the right and mesas on the horizon;
`base7_overview.png` and `base7_high.png`, freecam views over the base (no targets, which freecam does
not place), where the pad reads as an open basin floor among mesas; `nopin_same_view.png`, the same
view of the unpinned seed-1 world. No `ERROR` in any probe's `.out` or `.godot.log`; each `.err` ends
with the render thread's `finalize` error at exit, as A2's did. Not run: the engine battery. The look
of the base is the user's call: it carries the clutter and plants any sand quad does, since the
ground's material and clutter code is not this item's.

**Original approach (kept for reference).**

**Goal.** The tile set holds tiles whose footprint is any shape of cells, and a mission can pin tiles
(a flat base, later a city) before the solver fills the rest.

**Evidence (confidence: lead-only).** Decisions 6, 8 and 9. `TileSolver` today places 1 x 1 tiles
only, with a restart on a dead end (`CSVM/src/Mech3/TileSolver.cs`).

**Approach.** A footprint is a set of cells with a seam per outer unit edge; a placement covers all
its cells at once and constrains every outer edge. Pins are placed before the first collapse. When
a pin layout does not solve, move the pins and try again. The offline tool writes a flat base tile
first, the one A2's strike pins. <TODO: the footprint format in the tile file and the tool>

**Model recommendation.** <TODO: tier>

**Verify.** Unit tests: a pinned tile stays where pinned, multi-cell footprints meet their neighbours
on every outer edge, and an unsolvable pin layout moves its pins. A probe render of a pinned base.

**⚠ Traps.** The corner rule (decision 9) guarantees a solve only for 1 x 1 tiles; multi-cell tiles
can dead-end, so the restart is needed here.

## B4 ☑ Coasts and the shared sea

**Landed.** `--stage=generated:desert-coast,<seed>` flies the desert with a sea along its -z edge;
`generated:desert` stays landlocked.

- **Seams.** A corner is basin `L`, mesa `H` or sea `S`. A coast seam names its shore's position from
  the land corner: basin to sea at 5 or 6 tenths (`LS5`, `LS6`, read `SL5`, `SL4` from the sea), mesa
  to sea at 5 (`HS5`); sea to sea is `SS`. A beach needs room: its profile holds the basin for 160 m
  from the corner and must reach the sea by the shore, and a shore at 3 or 4 tenths made it rock.
  `desert_tiles.py` writes a tile for every corner-consistent set of seams with a sea corner (176)
  after the base, so the 205 older tiles keep their seeds and heights. `EveryCornerPatternHasATile`
  derives its seams from the set, so it now covers `S`.
- **Coast tiles.** A coast seam's profile is the land under the coast (the land corner's height all
  along); `coast()` then cuts the land down to a sea floor 8 m below y = 0 by a sea mask (the sea
  corners' share, bent to pass its shore at each seam's position, warped like the corner mask). Near
  an edge the cut follows the mask, unwarped there, so it depends on the seam alone; 300 m in, it
  follows the distance to the sea instead (beach 380 m, cliff 140 m), since the warp packed the mask's
  beach as steep as rock. Land at mesa height drops in a cliff, basin land steps down to a beach. Only
  sea joined to a sea corner counts, so the warps raise no pond inland. A sea corner reads its land
  neighbours' mean in the mesa mask, so a mesa runs out to its cliff. Ground 3 is a quad wholly
  under the sea.
- **Where the sea goes** (the stage option). The sea corners are laid by `GeneratedWorld.SeaAllowed`,
  not drawn by the solve: the 2-cell -z border is open sea (`SS-SS-SS-SS`, which the map edge repeats
  outward, water `A-A`), and inside the coast cells `SeaCorners` lays the bays and headlands (B14,
  issue 4). `TileSolver.Solve` takes an `allow` per cell and turned placement; a cell takes
  only the placements whose sea corners match the laid ones. So every sea joins the open sea, there is
  no lake, and nothing landward of `CoastCells` (6) cells has a sea corner. A landlocked world
  allows no sea corner, which is the set it had (`AWorldWithoutSeaIsTheGridItWas`). Weights drawing the
  sea in the solve were tried first: the sea filled the coast zone to its limit in a straight line and
  left sea-level lakes. A strike's base stands landward of the coast cells (`PinsFor(..., coast)`).
- **Water.** The sea is C2's own: the most-used material whose texture the Enhanced ocean takes for
  the sea-level sheet it replaces (`SceneBuilder.IsOceanBaseTexture`), on C2 `wtr00000.tif`, at the
  repeat and mean vertex colour C2's own sea polygons draw (measured: 64 m, tint 0.59, 0.60, 0.60).
  Every sea quad, and every land quad dipping below y = 0, gets a flat quad at y = 0 on vertices of
  its own; the land below shows only through the waves, so the water's edge follows the slope, not
  the 64 m quads (a first build stopped the land at y = 0 and drew a stair-stepped shore). The world
  swell fades out below 60 m of tile height, so the sea stays flat and landlocked worlds (lowest land
  99 m) keep theirs. `Grid.WaterAt` (a sea quad or ground below y = 0) feeds the career's ground probe
  as water, so `GroundPlacer.Fits` refuses it; stones take none on a sea quad; the Rich picks key on
  the sand and scrub textures, so the sea grows nothing.
- **The ocean** (the TODO). It needs triangles textured as an ocean base (`water1` or `wtr*`) within
  0.5 m of y = 0; nothing more. On the coastal stage it builds over the generated sea: `base=wtr00000.tif
  tile=64.0m base_tris=34844` (16,932 sea quads and 490 shore quads), its shore distance from the land
  triangles. No cliff spray: `CoastSpray` fires only off painted coasts, and bare sites only with
  `--coast-spray=…,quays`. B14's shore cuts the land at y = 0, lays a surf ring and sprays the bare sites.
- **Weights against lattice dots.** `WEIGHT_BY_MESA` is `{0: 3.0, 1: 0.2, 2: 0.9, 3: 0.1, 4: 2.0}`
  (was 0.6, 0.8 and 1.0 for two to four mesa corners), the all-mesa interiors as shares of the
  four-corner weight. Over `TileSolver` seeds 1 to 20 at 16 x 16, interior lattice corners (196 a map,
  a temporary test since deleted): a basin corner with all eight neighbours mesa 0.20 to 0.00 a map, one
  with its four edge neighbours mesa 3.10 to 1.90, a lone mesa corner 0.10 to 0.00, and 48.2 to 45.8
  mesa corners. Lower three-corner weights cut the pits further but shrank the mesa share, since
  three-corner tiles are a plateau's inner corners. A coast tile's weight is `WEIGHT_BY_MESA` over its
  land corners (all-mesa land as a plateau); coastal worlds count 0.00 lone sea and lone land corners
  (laid), 0.00 and 0.90 for the two pit counts, 0.10 lone mesa, 47.1 mesa corners. The heights of the
  205 older tiles are unchanged, but the weights change every landlocked world: seed 1 now holds no
  mesa (49 mesa corners before). Mesa counts per seed spread wide at both weights (0 to 171 of 256 cells).
- **Sizes and times.** 381 tiles, 2,548,653 bytes (205 tiles, 1,432,625 bytes before); the tool runs in
  about 6 s. `GeneratedWorld.Solve` in a Debug unit run, seeds 1 to 5: 100 to 124 ms coastal, 106 to
  132 ms landlocked. In game: coastal `solve ms` 122 to 230 and `meshes ms` 182 to 302 over five probes,
  landlocked seed 1 131 and 222 (B13: 104 and 231).

**Verified.** `python desert_tiles.py`: 381 tiles, 2,548,653 bytes, the first 205 tiles' names, heights
and grounds equal to the committed file's. Over the 176 coast tiles: no water joined to no corner;
beach slopes (land between 0 and 110 m in tiles with no mesa corner) p50 0.43, p90 0.59, p99 0.84, and
6 % of their land quads rock. `desert_map.py 1` fills its landlocked map and passes its seam asserts
(it draws ground 3 as sea and keeps coast positions out of its cliff crossings); its contact sheets now
draw 381 tiles and take minutes. `dotnet test --filter`
`GeneratedSites|GeneratedWorld|GeneratedStones|TileSolver|Career|MissionGenerator|GroundPlacer|WorldGroundProbe|SiteCatalogue|SessionSpec`:
631 passed, among them `EveryCornerPatternHasATile` and `MatchingSeamsMeetAtOneHeight` over the coast
seams, `AWorldWithoutSeaIsTheGridItWas`, `ACoastalSolveKeepsTheSeaInItsZone` (seeds 1 to 8: open sea
in the border, no sea corner past the coast cells, every link matching, the sea past the first coast
row somewhere, the laid depths in range, folded and with no lone column),
`ACoastalWorldDrawsItsSeaAsTheChaptersSea` (on a hand-built world: every sea polygon in the sea
material, flat at y = 0, at the measured repeat and tint, more of them than sea quads, open sea across
the -z strip and none past the coast cells) and `ACoastalDesertKeepsItsSitesOnLand` (no candidate on
water, a strike's base landward of the coast for five contracts, the stage spec carrying the coast).
Probes through `RunProbe.ps1` at 1600x900, `--stage=generated:desert-coast,1 --freecam`, captures in
`.scratch/orch-genworld/b4/`: `coast1_overview.png` (`--graphics=enhanced --no-fog`, from 6.5 km over
the land looking -z: the waved sea along the far side running to the horizon, a ragged shore with
two plateaus near it); `coast1_beach_enhanced.png` (35 m over the sea looking at a beach: sand and
scrub falling gently to a smooth waterline, a mesa behind, a sandspit to the right, a pale band on the
water along the shore); `coast1_cliff_enhanced.png` (45 m over the sea: a mesa's rock face standing
straight out of the water, a beach running off to the left); `coast1_beach_original.png` (the beach
view under `--graphics=original`: the same shore against C2's dark flat sea texture);
`coast1_past_edge_enhanced.png` (250 m over the open sea looking -z past the map edge: open waves to
the horizon, no seam). The landlocked `generated:desert,1` probe logs `ocean: no sea-level base sheet,
not built` and `landlocked1_overview.png` is its B13 view, now a basin with scattered buttes and no
plateau. No `ERROR` in any probe's `.out` or `.godot.log`; each `.err` ends with the render thread's
exit message, as before. Not run: the engine battery. The look of the coasts, the shore's pale band
and the landlocked worlds' new weights are the user's call.

**Original approach (kept for reference).**

**Goal.** Land meets C2's sea at y = 0 through coast tiles: a coastal plain stepping down from the
basin, or a cliff where a mesa meets the sea. An open-sea tile fills the water, and the edge
continuation repeats it.

**Evidence (confidence: lead-only).** Decisions 7, 10 and 20. The basin sits at about 120 m
(`desert_tiles.py`, `BASIN`). Probe logs of the generated stage report "ocean: no sea-level base
sheet, not built".

**Approach.** Add a sea corner class (`S`) to the seams and a complete set of coast tiles over the
corners, so the corner rule still holds; a mesa corner beside a sea corner gives a cliff coast. Build
the sea sheet the ocean expects in a generated world. What the ocean needs: triangles textured as an
ocean base (`water1`, `wtr*`) within 0.5 m of y = 0 (see Landed).

**Model recommendation.** <TODO: tier>

**Verify.** `EveryCornerPatternHasATile` extended to the sea class; a probe render of both coast kinds;
the user's judgement at the controls.

**⚠ Traps.** A coast that spans a cell may belong to B3's multi-cell tiles; keep the first coasts 1 x 1.

## B5 ☑ Objects in tiles

**Landed.** Tiles place chapter nodes by name. The base tile is a small airfield outpost and two
basin tiles carry a homestead. Our own models (`kind: "model"`) are not built; such an entry is
skipped with the missing-name warning until they are.

- **The format.** A tile may carry `"objects"`: each `{"kind": "node", "name", "x", "z",
  "heading", "radius"}`, `x` and `z` metres from the tile box's low corner, `heading` degrees from
  +x toward +z (the way a tile turns, default 0), `radius` the ground the object covers (default
  20 m). `desert_tiles.py` writes them from its own `OBJECTS` table through `add_objects`, which
  refuses an object off its box, on rock, or on ground rising more than 10 % across its radius. The
  tile's heights, grounds and seams are untouched. `SeamTiles.ObjectsOf(tile, rotation)` turns them
  with the box: a quarter turn carries (x, z) to (depth - z, x) and adds 90 to the heading.
- **Placement.** `Grid` lists `Objects` (`PlacedObject`: kind, name, world position, heading,
  radius) once per placed tile, from its turned box's low corner, the height `HeightAt` under the
  point. `Apply` copies each `node` object from C2's node of that name (`GameZ.FindByName`, which
  meets the chapter's own node before any copy) with `GameZ.CopySubtree`, the helper
  `ModAirframes` used privately, now shared. The copy drops the source's own transform (many C2
  nodes are authored in world coordinates with no transform), and `Stand` puts the middle of its
  footprint (the subtree's bounds in its own frame) on the object's point, turned by the heading,
  its lowest vertex on the lowest ground under the footprint's corners and middle. The copy enters
  the partition cell under it, so `WorldBuilder` builds it as any world content: solid by its
  nodes' collision flags, and destructible where a chapter definition anchors on one of its node
  names, as the anim bootstrap anchors by name. The mission-target word is not copied, so no copy
  is a mission structure. A name the decode lacks is skipped with one `WARN` per name
  (`no C2 node 'x' with geometry`). This is how a strike's prefab copy works too
  (`CareerDirector.PlaceCopy`), but at the world build rather than at the sortie's setup.
- **Strike targets.** The catalogue's `GridProbe.Occupied` is true where a target's footprint
  meets an object's radius, so no ground candidate stands on a building; in flight
  `WorldGroundProbe`'s rays hit the copies' colliders and the placer's ring search moves a target
  off them, as it does off any original node. On seed 7's base 5 of 7 candidates remain.
- **The content (C2 node names, read off the decode).** C2 is Hollywood: studio sets, an airport,
  houses, a Tarzan village. The base (`base-flat`, round the pad's middle): two `filmbuild08.flt`
  (60 x 102 m sound stages, read as big hangars), two `filmbuild01.flt` (31 x 65 m quonset
  hangars), `radiofarm` (the airport's three lattice radio masts), three `apbuild03.flt` (8 x 6 m
  airport sheds, a healthy/destroyed pair) and two `resbuild04.flt` houses as quarters.
  `LL-LL-LL-LL-butte1` carries `resbuild06.flt`, `grass_hut3.flt` and an `apbuild03.flt`;
  `LL-LL-LL-LL-ridge2` carries `resbuild11.flt` and `grass_hut2.flt`. Seed 1 places six
  homesteads over 256 cells. Rejected after a look: `twr` (the Eiffel tower and Notre Dame film
  set), and C2 has no fuel tank, water tower or windmill node.
- **The map (C9).** Each object is a dark disc of its radius drawn over the assembled map, after the
  tone, and the objects join `MapKey`, not `TileKey`: a picture holds only its ground, so pictures
  stay shared between placements of the same ground, and an object crossing a cell edge draws
  whole. A disc rather than the node's mesh, since the briefing builds no chapter decode and a
  hangar is 4 px across at 16 m a pixel.

The TODO, how a missing chapter node is reported without reading game data in tests: one `WARN`
per missing name at the world build, and the unit test builds its own gamez with a hand-made node
and a name it lacks.

**Verified.** `python desert_tiles.py`: 205 tiles; every tile equals the previous file's but for the
three that gained `objects`. Unit tests: `GeneratedWorldTests.TileObjectsTurnWithTheirTile` (an
object on a 2 x 1 tile lands on the same height sample under all four turns and its heading gains
90 a turn; an object off its box is refused), `ANodeObjectIsCopiedOntoItsTile` (a pinned, turned
tile on a hand-built world: a 10 x 4 m node authored in world coordinates is copied once into the
partition cell under its point, centred on it, its 10 m turned onto z, its lowest vertex at or under
the ground at every footprint corner and less than 1 m under the middle; the missing name adds
nothing), `GeneratedSitesTests.AStrikeFliesOverItsPinnedBase` now also asserts the base's objects
stand on the pinned box and no candidate lies within an object's radius plus the dump's footprint
(seeds 1 to 5, still at least four candidates), and `GeneratedMapTests` keys objects and a turned
heading apart. `dotnet test --filter`
`Generated|TileSolver|Career|MissionGenerator|GroundPlacer|WorldGroundProbe|SiteCatalogue|SessionSpec|ModAirframe|ModPlane|GameZ|Cli|FamilyOrder`:
808 passed. Probes through `RunProbe.ps1`, `--stage=generated:desert,1 --career-seed=7`, 1600x900
`--graphics=enhanced`: the build logs `objects=25 of 25` and each object's position, the base's ten
at 110.5 m on the pad round (-2048, -4096); the anim bootstrap registers 156 destructible instances
on 48 node groups against 36 on 36 before: 12 more groups, by count the six huts and six sheds,
the 120 instances fitting each hut anchored by all 18 of C2's `grasshut` definitions, as a strike's
dump copy already is (inferred from the counts, not read per node). The strike
logs 5 of 5 candidates and its three dumps at (-1800, -4600), (-2200, -4600) and (-1800, -4200), all
on open pad. The captures (`.scratch/orch-genworld/b5/`): `base7_overview.png`, freecam from 700 m
over the base; `base7_low.png`, freecam from 170 m: two quonset hangars, two large hangars, three
sheds, a house and the three radio masts on the sand, mesas behind; `homestead.png`, freecam at
30 m over a butte1 homestead: a white house, a thatched hut and a shed on the basin under a mesa
wall; `strike7_start.png`, the strike's start in chase view with the base far ahead; and
`base7_dumps_nose.png`, a nose view from 80 m with a Supply Dump marker on open sand in front of
the hangars. `--menu=career:briefing-desert` at 1600x1200 (`briefing_desert_seed1.png`, the map file
`briefing_map_seed1.png` and `briefing_map_base_crop4x.png`, the base 4x): the base reads as a small
cluster of dark marks under the pins. `--dump-generated-map` of seed 1 (`map_seed1.png`). No
`ERROR` in any probe but the exit-time render-thread `finalize` line. Not run: the engine battery
and the chapter regression (chapters' own builds change only by `CopySubtree` moving out of
`ModAirframes`). Not measured: a copy's collider at the controls, and whether a hut copy burns once
or once per definition. The look of the outpost and the homesteads is the user's call.

**Original approach (kept for reference).**

**Goal.** Tiles place buildings and other objects: chapter nodes copied by name from the player's
data, or our own models.

**Evidence (confidence: lead-only).** Decision 12. The career plan's B13 records the user's long-run
direction of a remake-owned set of placeable models that is not chapter-specific, with prefab ids as
the seam.

**Approach.** A tile lists placements (node or model id, position, heading); the loader copies chapter
nodes from the decode, the way strikes copy prefabs. <TODO: how a missing chapter node is reported
without reading game data in tests>

**Model recommendation.** <TODO: tier>

**Verify.** <TODO>

**⚠ Traps.** Nothing from the game's files goes into the repo: a tile stores names, never geometry
taken from the game.

## B6 ☑ AI path pieces joined across seams

**Landed.** Tiles carry flight-lane pieces, the solved grid joins them, and a generated patrol flies
the joined lanes instead of A2's rings. Ground roads are not built (below); they wait for a job that
drives vehicles.

- **The port rule.** A path crosses an edge at the middle of its low span, a function of the seam
  name alone (`port_at` in `desert_tiles.py`): 0.5 when neither corner is mesa (`LL`, `LLw*`, `SS`,
  `LS*`), d/2 for `LHd` or `SHd`, (1 + d)/2 for `HLd` or `HSd`, none for `HH`. `port_at(reverse(n))`
  is `1 - port_at(n)`, so two tiles meeting on an edge put the port on one point. No seam name or
  profile changed.
- **The format.** A tile may carry `"paths"`: polylines `[[x, z], ...]` in box metres, each from
  its port (exact, on the edge) to its piece's hub, a point every 4 height samples (128 m) along a
  shortest-path tree from the hub, so spokes sharing a tail share its points. `add_paths` runs after
  every other step and changes no height, ground, seam, weight or object (checked against the
  previous file: every tile equal but for `paths`). A piece is the ports joined through ground under
  `PATH_LOW` (basin + 50 m); the path cost rises with height over the basin and near high ground, so
  lanes keep to arroyos and valley middles, off mesa tops and cliffs. A lone port leads in up to
  `PATH_STUB` (400 m). 373 of 381 tiles carry 1,436 spokes; the file is 2,653,760 bytes and the tool
  runs in about 30 s (6 s before; the Dijkstra is pure Python, no new dependency).
- **Base and sea.** The base's eight `LL` edges join at one hub near the pad's middle, so a lane
  crosses the outpost at lane height. Sea counts as low ground: `SS` tiles carry a cross, and lanes
  cross the sea at `LaneClearance` over y = 0.
- **Joining and routes.** `SeamTiles.PathsOf` turns the pieces with the box, `Grid.Paths` lays them
  in world (x, z), and `GeneratedSites.Join` makes one network, a point per position to half a metre.
  Per window of `RouteCells` (3) cells, stepping `RouteStepCells` (2) over the solved middle (25
  windows), a route is the longest connected part of the lanes inside it, its dead ends pruned when
  loops of `MinRouteMetres` (3 km) remain, else kept open (the net follower turns back at a dead
  end). The patrol's first wave spawns on a route's points in node order, as on a chapter's net,
  whose nodes run along its path. So the order (junctions first, nearest the window's middle first)
  leads with `Wave` (3) points walked along one lane from the first junction, each a neighbour of the
  one before, and the wave starts as a group on one leg, about 128 m apart. Only the node
  order changes, never the nodes or edges; `AiNetFollower` seats on the nearest node and walks the
  edges, so nothing reads node 0 as a start. `SiteCatalogue.Build`, `MissionSpec` and `CareerDirector.Generate`
  are unchanged; the routes are `AiNet`s as before (`gen_lane_<x>_<z>`), branching graphs.
- **Heights.** Each point flies `LaneClearance` (150 m) over the highest chunk-mesh vertex within
  `LaneLook` (160 m) and one vertex more, or over sea level, and points are raised so no leg climbs
  steeper than `LaneGrade` (0.25). By construction a lane over a basin (about 120 m, the swell aside) flies about 270 to 300 m, about
  the mesa tops' height; near a cliff it rises over the mesa. Every leg is at most 320 m, so the
  vertices read bound the ground under it.
- **Wander.** After joining, every lane point moves by smooth world noise (`LaneWander` 500 m along x
  and z, lattice step `WanderMetres` 3 km, channels 4 and 5), a function of position alone so welded
  ports stay one point; a leg stretched past `MaxLeg` (320 m) is split at its unmoved middle first. A
  third channel lifts a point up to 500 m over its clearance and never lowers it under. So lanes leave
  the half-cell lattice the tile paths run on and may cross mesas. Seed 1: heights over the ground from
  151 m to 803 m, median 457 m.
- **Roads** (the TODO on ground vehicles): deferred. The career spawns no ground vehicle on a route:
  `MissionGenerator` puts only the patrol's first wave on a route, and a strike's targets and flak
  are static prefabs. Roads wait for a job that drives vehicles.

The TODO, the AI net format: an `AiNet` of nodes (position) and undirected edges, which
`AiNetFollower` walks by edges, picking among onward edges at a junction and turning back at a dead
end; `CareerDirector.NetOf` rebuilds it from the `RouteSite`.

**Verified.** `python desert_tiles.py`: 381 tiles, every tile equal to the committed file's but for
`paths`. `dotnet test --filter` `GeneratedSites|GeneratedWorld|TileSolver|MissionGenerator|SiteCatalogue|GeneratedMap`:
47 passed, and the wider A2 filter (`Generated|TileSolver|Career|MissionGenerator|GroundPlacer|WorldGroundProbe|SiteCatalogue|SessionSpec|FamilyOrder`):
642 passed. New or changed: `PathPortsAgreeAcrossSeamsAndJoin` (over every outer unit edge of every
tile, a seam name has one port position, its reverse the complement, and `HH` none; on seed 3's
landlocked and coastal solves every port inside the grid starts exactly two pieces, joined on one
network point); `CandidatesStandOnFlatGroundAndLanesStayInside` (hand-made lanes over the flat and
ramp ground: 9 routes of loops only, the clearance over 100 m in the west and climbing up the ramp);
`TheDesertsSitesLieInsideItsMiddle` (seed 1: at least 15 routes, each connected, at least 3 km, no
leg over 320 m, and every leg, sampled at twentieths, at least `LaneClearance` over `HeightAt`;
most points under the world's highest ground); `TheDesertsRoutesLeadAlongOneLane` (seed 1: every
route's first three points are joined by its edges in turn). The
filter `GeneratedSites|GeneratedWorld|Career|MissionGenerator|SiteCatalogue|AiNet|TileSolver|GeneratedMap`:
381 passed. A probe through `RunProbe.ps1` at 1600x900, `--graphics=enhanced
--stage=generated:desert,1 --career-seed=3 --debug-spectate=enemies --debug-ainets`: the catalogue
logs 25 routes and 274 of 274 candidates; the threat 3 patrol flies `gen_lane_2_1` (73 nodes), its
three first-wave fighters spawned in a column at (-7348, 782, -8046), (-7220, 782, -8044) and
(-7092, 782, -8048), 128 m apart. No `ERROR` in its `.out`. The capture
`.scratch/orch-genworld/b6/patrol3_lane.png` (frame 240) shows the nets overlay with "3 plane(s)
flying it", so the follower walks the reordered net. Not run: a top-down picture of the network and the
engine battery. The look and the patrol at the controls are the user's.

**Original approach (kept for reference).**

**Goal.** Tiles carry AI path pieces (flight lanes, roads, river courses) ending at fixed points on
their seams, and the solved grid joins them into a network that patrols and ground vehicles use.

**Evidence (confidence: lead-only).** Decision 15.

**Approach.** Each seam name fixes where a path crosses it, so pieces meet across seams. The joined
network replaces A2's simple lanes as the patrol catalogue. The AI net format the generator
and AI read is answered under Landed.

**Model recommendation.** <TODO: tier>

**Verify.** <TODO>

**⚠ Traps.** <TODO>

## B13 ☑ Break the grid cues the top-down map shows in the desert tiles

**Landed.** `desert_tiles.py` writes 204 tiles (1.4 MB) where it wrote 25 (172 KB). A cliff or
arroyo seam carries its crossing's position as a digit in tenths of the walk: cliffs cross at 3, 5
or 7 (`LH3`, `HL5`), arroyos at 3 or 7 (`LLw3`); `LL` and `HH` carry none. `SeamTiles.Reverse`
swaps the corners and reads d as 10 - d, and the tool's `reverse` and `desert_map.py`'s match it.
The tool emits a tile for every corner-consistent assignment of four seam names up to rotation
(187), and a pattern's weight is shared among its position variants. Weights per mesa corner
count are 3.0, 0.2, 0.6, 0.8 and 1.0 for none to four, so a lone mesa corner, a blob on a lattice
point, is rare and mesa corners cluster. Basin features (mesa, butte, twin, ridge, dunes) are
smaller and sit 40 to 100 % of their room off the middle on each axis. Inside a tile, u and v are bent (`bend`) so the corner mask
passes 0.5 at each edge's position. The square raised tier is gone; the all-mesa pattern has eight
variants sharing its old weight: plain, two winding box canyons, a sunken hollow, two sets of
buttes and two ragged cap rocks. Arroyos leave an edge at a slant and curve to a meeting point up
to 256 m off the middle, with a 200 m meander over 400 m bends. The relief no longer fades 300 m in
from the edges: the seam profiles pin only the landforms, and the gentle relief (basin and mesa top
alike) is a 2-D field per seam name that both neighbours read (`seam_relief`), handed over to the
tile's own field across 640 m with weights that keep its spread even. `TileSolver` interns seam
names as ints once per solve, since building reversed names in its inner loop took most of a solve
over 204 tiles. `TileSolverTests` derives its seam list from the tile set.

**Verified.** `python desert_tiles.py`: 204 tiles, 1,406,109 bytes. `dotnet test --filter
"FullyQualifiedName~TileSolverTests|FullyQualifiedName~GeneratedWorldTests"`: 8 passed, including
`MatchingSeamsMeetAtOneHeight`, `EveryCornerPatternHasATile` over the derived seams and a new
`ReverseSwapsCornersAndMirrorsTheCrossing`. `desert_map.py`'s fill and seam asserts pass for seeds
0 to 49. The probe `--freecam --graphics=enhanced --vegetation-quality=rich --frames=90
--stage=generated:desert,1 --no-fog --pos=-6144,4500,1500 --lookat=-6144,150,-7000` at 1600x900
logs `from 204 kinds ... solve ms=104 meshes ms=231` (25 kinds: 108 and 210; 376 ms before the
interning). A relief measurement over 300 random tiles gives a mean step of 0.57 to 0.74 m per 32 m
sample at every distance from the edge; a 160 m handover had doubled it 64 to 128 m in. Over
`TileSolver` seeds 1 to 20 at 16 x 16, a map holds 73.5 mesa corners of 289 (68.3 at the old
weights), 3.1 of them lone (9.9), and 40.0 basin-feature tiles (45.5). Before and after maps for
fill seed 1 and the probe overview are the user's look call.

**Goal.** The top-down map no longer shows the 1 km lattice: no square tiers on plateaus, no cliff
crosses at edge midpoints, no arroyo rectangles along tile mid-lines, no frame in the hill shading.

**Evidence (confidence: direction-sound, from the C10 maps).** C10's `map_a.png` and `map_b.png` for
seed 1 showed the all-mesa tile's tier as a field of square pillows, every cliff crossing a seam at
s = 0.5, arroyos running from edge midpoints to one meeting point, and the basin relief faded to zero
300 m in from each edge (`inner`).

**Approach.** Position-coded seam names over a complete set, interior variants for the all-mesa
tile, slanted and curved arroyos, and relief shared across seams instead of faded at them; see
Landed. The lone-corner blobs and the centred basin features had lined up 1 km apart in the probe
overview; the weights and the off-centre placement break that up.

## B14 ☑ Polish the tiles' remaining grid cues and the shore

**Landed** (issues 1 to 4: the plateau terraces, the shore, and the coast's bays and headlands).
Closed with the limits under "What still shows" and "What the plateau edge still shows" kept: no bay
behind a headland, bay floors and headland fronts along cell mid-lines, and long cliffs along runs of
two-corner cells. Coast set pieces are the route past the first two. The coast band stays at
`CoastCells` 6.

- **Plateau terraces.** Mesa-heavy landlocked maps drew a maze of plateau strips 1 km apart. Measured
  over `GeneratedWorld.Solve` seeds 1 to 40 (a temporary test and script, deleted): a plateau turns
  only through a one- or three-corner tile (its outer or inner corner) or a saddle, two mesa corners
  facing across a cell. At 0.2 and 0.1 the corner tiles lost to the saddle's 0.9, so 45 % of mesa
  corners stood in a stripe one corner wide, and a map's inner 12 x 12 cells held 14.8 saddles
  against 9.9 outer and 1.2 inner corners. Two-corner cells carried 75 % of the plateau edge, each
  cliff within about 180 m of the line between its crossings, so cliffs ran along the cell
  mid-lines. `WEIGHT_BY_MESA` is now `{0: 3.0, 1: 0.5, 2: 0.9, 3: 0.5, 4: 8.0}`, a saddle takes
  `WEIGHT_SADDLE` 0.1 (`class_weight`), and a coast tile whose land is all mesa keeps 2.0
  (`COAST_PLATEAU`): at 8.0, 82 % of the shore had a cliff behind it (67 % before). Inside a tile the
  corner mask takes a second warp, `SWING` 1.6 at a 900 m wavelength from a generator of its own,
  so a cliff swings across most of its cell. The sea mask keeps the plain warp: swung, it turned
  23 % of the beach quads to rock (14 %). Tile names, order and count are unchanged; 271 tiles'
  heights and 242 weights change, so every world, landlocked and coastal, is drawn again.
- **Tried and dropped.** Tongue seams (`LLm4`, read `LLm6`: a spur of plateau crossing a basin seam,
  so an edge can leave its strip) needed 399 more tiles (782, 5.5 MB). The solver's fewest-options
  collapse then raised the mesa corners from 40 to 62 a map and straight runs from 37 to 52 %, and
  spurs meeting in open basin drew square bars on the lattice. A 1500 m swing held a cliff level
  across its cell and stepped it at each lattice line; 600 m looked much as 900 m does.
- **Plateau dots.** The dots on mesa plateaus sit at cell middles, not lattice corners: 90 % of
  all-mesa cells carried an interior feature (canyon, sink, buttes, caprock) within about 150 m of the
  middle. `MESA_PLAIN` is 0.85 and the features share 0.15: at 0.4 the broad plateaus the terrace fix
  makes still drew the dots. A plateau corner does sit at exactly 270 m, its relief zero where every
  seam weight fades, against +1.8 m 64 to 160 m out on the one `HH` field. No dot shows there on
  the map, so the profiles are unchanged.
- **One feature per basin cell.** Single features take 0.55 of their weight, two `group` tiles
  (`LL-LL-LL-LL-group1`, `2`) hold three or four buttes round one point, and the plain basin tile
  gains `BASIN_OPEN`, keeping the pattern's total weight. The groups come after the coast tiles, so
  every older tile keeps its seed and heights. The solve's options change, so every landlocked
  world is drawn again: seed 1 now holds mesas.
- **The shore** (issue 2, and the user's verdict on `desert-coast,1`: "coast: we need a beach. Waves dont reach
  beach and cliffs (should be animated). There are trees and bushes in the water. Shape of the coastline is ok.").
  - *Waves.* A shore quad's land ran on under the water to the sea floor. The ocean mask reads every texel a
    solid triangle covers as land, shore distance 0, so the water over the drowned land drew calm in the shore's
    look: the pale band. C2's sea ramps its swell in from 8 to 32 m of shore distance, so the waves began only
    past the drowned land, up to a quad out. C2's own ground never dips below y = 0 (its lowest ground vertex
    stands at 0.0), so no chapter shore has the band. A shore quad's two triangles are now cut at y = 0
    (`AboveSea`), and the sea beyond the waterline reads its exact distance to it.
  - *Surf.* The ocean breaks its surf (a wash against the land and lines running at it) only over the mask's
    surf coverage. A chapter shore takes it from its painted coasts (C2's `beach1`, coverage 1 at the painted
    waterline falling to 0 one fade, 21 m, seaward; `cliff01_trans2`, 13.5 m) or a `srf` ring (C2's
    `srf0001` rings one rock); a generated shore had none (`surf_tris=0`). Over each sea quad within
    `SurfRingMetres` of the waterline now lies a ring in C2's own surf material at priority 1, U from 0 at the
    waterline to 1 seaward, read off each corner's signed `Grid.ShoreDistance`. At 20 m, C2's own fade, the
    mask's coverage across a beach matched C2's (25, 53, 76 against 34, 63, 76 over the last three texels)
    but the wash drew thinner than C2's: C2's flat painted beach also takes the swash, wet sand under a foam
    film within 12 m of the line at sea-level fragments (|y| < 0.5 m), which a sloped beach leaves within a
    metre or two. `SurfRingMetres` is 40 m (TUNE).
  - *Cliff spray.* A generated coast paints no coast, so its cliff feet are bare spray sites, which drew only
    with `--coast-spray=…,quays`. `OceanStage` adds `quays` on a generated coast.
  - *Beach.* Sand and scrub quads whose lowest corner stands below `BeachTop` (20 m, TUNE) are `Ground.Beach`,
    marked by the `Grid` (no tile file code), drawn in our own `desert_beach` (sand's three palest colours
    lifted 0.3 toward white, from a generator of its own, so the older textures keep their bytes) and edged
    onto the sand and scrub above by `desert_beach_edge`; rock keeps its quads to the water. C2's beach
    texture, `beach1`, is a strip that paints its sand and its water in one, profiled by name as a painted
    coast, so it cannot tile a sloped beach. The coast's heights and shape are unchanged.
  - *Plants and stones in the water.* C2's clutter templates (spruce, palm, brush) and the Rich added bushes
    stamp the sand and scrub textures wherever a triangle wears them, and a shore quad's sand ran under the
    sea; stones placed on every quad, rock and shore quads included. No land triangle lies under the water
    now, every land quad dipping under it is beach or rock, and no clutter template or Rich pick keys on
    the beach. The stones take none on the beach and none where the ground stands below `DryAbove` (0.5 m).
- **Bays and headlands** (issue 4, and the user's "Shape of the coastline is ok", then "If we can have bays or
  peninsulas would be cool too").
  - *What held the coast straight.* Each lattice column's sea reached its own depth of corners past the open-sea
    strip, 0 to 3, and a column deeper or shallower than both neighbours was levelled. So the shore was one depth
    per column within three corner rows: nothing reached more than 3 km in or out, nothing reached behind a
    headland, and the levelling removed every bay and headland 1 km wide.
  - *The sea corners from 2D noise.* `GeneratedWorld.SeaCorners` lays them. Noise on the corner lattice, knots
    every 3 corners (`SeaKnotCorners`), linear between them and stretched 2.0 about 0.5 (`SeaNoiseGain`), makes a
    coast-cell corner sea where it passes a threshold rising from 0 at the open-sea strip to 1 at the coast
    cells' landward edge. One majority pass turns a corner with fewer than four of its eight neighbours alike,
    which cuts a block's corners so bays narrow toward their head. `TidySea` then settles the corners until they
    hold: the end columns fold as the map edge repeats; no corner stands one corner wide across x or z, nor two
    opposite corners alone in a cell (each drew a 1 km notch); sea not joined to the open sea turns land and land
    not joined to the inland row turns sea, so there is no lake and no island (an island of whole corners is a
    2 km block, and none is kept). `SeaDepths` and its levelling are gone.
  - *Room.* `CoastCells` is 6 (was 4). With nothing one corner wide, three variable corner rows left a bay or
    headland at most 3 km, and a bay behind a headland needs four. A strike's airfield stands from cell row 8
    (was 6), leaving rows 8 to 11 or 12 for it.
  - *Tried.* Smoothstep between the knots, as the column depths had it, counted within noise of linear; linear is
    kept since it holds no plateau at a knot. Before the majority pass, knots every 2 corners (gain 1.6) gave
    1.05 bays and 1.38 headlands a map, and every 4 corners (gain 2.0) 1.63 and 1.58 but flooded some maps to
    the zone's edge. `CoastCells` 5 gave 1.00 and 1.25. The noise lattice turned 23, 30 or 45 degrees left the
    corner lattice's longest straight runs as long or up to 0.3 km longer.
    Earlier, column depth knots every 2 columns instead of 3 moved the longest shore within a 128 m band from
    1021 to 1005 m over 20 seeds, and the swing in the sea mask cost the beaches.
  - *What still shows.* No bay reaches behind a headland on any of 200 seeds: the threshold rises inland faster
    than the noise turns back, and four rows of land then sea rarely survive the one-corner rule. Bay floors and
    headland fronts run straight along a cell mid-line, the longest 4.6 km a map, and some headlands stand 3 km
    wide with straight sides. The coast tiles put the shore at 5 or 6 tenths of a seam, so 55 % of it lies within
    128 m of a cell mid-line whatever the corners are; breaking that needs the shore off the seam, such as a coast
    set piece (a multi-cell tile laid as B18's `TileSolver.Overlay` lays the upper mesas) with its own shoreline.
- **What the plateau edge still shows.** The seams hold their profiles for 160 m from each lattice
  line, so 2 % of the plateau edge runs within 128 m of one (25 % uniform). A run of two-corner
  cells, such as a basin channel one corner wide, still reads as one long cliff with a narrow
  waist at each crossing.

**Verified.** Plateau terraces: `python desert_tiles.py`: 383 tiles, 2,672,251 bytes, about 45 s on
a loaded machine. Over `GeneratedWorld.Solve` seeds 1 to 40, inner 13 x 13 corners and 12 x 12
cells, before to after: mesa corners 42.7 to 40.0 a map; mesa corners in a stripe one corner wide
45.3 to 13.4 %; basin corners in one 11.1 to 1.7 %; lone mesa corners 4.1 to 0.7 a map, lone basin
pits 2.2 to 0.03; saddle cells 14.8 to 1.0, outer corners 9.9 to 12.0, inner corners 1.2 to 4.8,
all-mesa cells 9.5 to 19.7. The plateau edge (the 195 m contour), placed along its normal: within
128 m of a cell mid-line 43.4 to 33.3 % (25 % uniform), within 64 m 23.2 to 15.2 % (12.5 %); its
normal, over 200 m, within 15 degrees of an axis 46.0 to 33.8 % (33.3 % uniform). Boundary unit
edges in straight runs of three or more 36.0 to 36.7 %, where a smooth noise field thresholded on
the same lattice gives 33 to 38 %. Coast tiles with no mesa corner, quads between 0 and 110 m:
slope p50 0.52, p90 0.75, 14.1 % rock, as before. `desert_map.py`'s fill and seam asserts pass
for seeds 0 to 19. `dotnet test --filter`
`Generated|TileSolver|Career|MissionGenerator|SiteCatalogue|GroundPlacer|WorldGroundProbe|SessionSpec`:
639 passed. Maps through `--dump-generated-map` (`.scratch/orch-genworld/b14b/`):
`map_seed<N>_before.png` and `map_seed<N>_after.png` for seeds 1, 9, 20, 22 and 31 (a new world
each), `map_coast1_before.png` and `map_coast1_after.png`. The look is the user's call.

Issues 1 and 3: `python desert_tiles.py`: 383 tiles, 2,563,810 bytes, about 5 s (381 tiles, 2,550,022
bytes before). Over `GeneratedWorld.Solve` seeds 1 to 20, the 12 x 12 inner cells (a temporary
test, deleted): plateau cells with a feature 91.7 to 42.6 %; basin cells with a feature 30.9 to
25.3 %; basin cells with no feature in their 3 x 3 neighbourhood 17.9 to 26.3 %; 6.1 group cells a
map; relief, metres above 130 m summed over basin cells, 142.0 to 118.9 (84 %); 84.2 to 79.2 basin
cells. `dotnet test --filter` `Generated|TileSolver|Career`: 310 passed.
`AWorldWithoutSeaIsTheGridItWas` compares placements by name and turn, since the groups follow the
coast tiles. Maps through `--dump-generated-map` (`.scratch/orch-genworld/b14/`): `map_seed9_before.png`
and `map_seed9_after.png` (issue 1 alone, the same cliffs, the plateaus' lattice of dots gone);
`map_seed9_after_all.png`, `map_seed1_before.png` and `map_seed1_after.png` (a new world each).
The look is the user's call.

The shore: `python desert_ground.py` writes the beach and its edge (and their HD and normal maps); every
older texture keeps its bytes. On `desert-coast,1`, before to after: stamps standing below 1 m (a temporary
log, removed) 238 of C2's templates (158 of them drawn under Rich) and 329 added bushes to 0, 0 and 0; no
template keys on `cliff01`, so the cliffs grew none. Stones 256,037 to 244,482. Clutter placed 47,429 to
46,769, added bushes kept 129,423 to 128,281. 596 beach quads. Ocean mask (`--dump-ocean-mask`): sea texels
at shore distance 0, 29,108 to 17,299, those 7 or more texels out from the mask's land 11,449 to 2,140 (a shore
quad's sheet spans the whole quad, so its land above the water still covers sea texels); `surf_tris` 0 to 1,594; spray sites `bare=52 drawn=0` to
`bare=111 drawn=111`. `meshes ms` 202 to 321. `dotnet test --filter`
`Generated|TileSolver|Vegetation|Clutter|Ocean|Coast|SceneBuilder|GraphicsMode|ShaderTwins|Career|SessionSpec|FamilyOrder|GroundPlacer|WorldGroundProbe|SiteCatalogue|MissionGenerator`:
1,012 passed, among them `ACoastalWorldsLandStopsAtTheWaterlineUnderItsSurf`, `ACoastsLowSandIsBeach` and
`ACoastsStonesStayOutOfTheSea`. C2 under Enhanced, before and after, decoded pixels hash alike: the beach
(`--pos=-2600,60,-1500 --direction=-1,-0.3,0`) `8fbbf15f0feea91d`, the cliff (`--pos=-9400,60,-4500
--direction=1,-0.3,0`) `77eca1989a4afc62`. Probes at 1600x900, `--freecam --graphics=enhanced`, frames 120
and 150 (half a second apart), in `.scratch/orch-genworld/coast/`, each `before_` and `after_`: `beach_a`/`_b`
(35 m over the sea, 270 m off a beach, `--pos=-5208,35,-10950 --direction=0,-0.1,1`), `cliff_a`/`_b`
(`--pos=-5976,45,-10150 --direction=0,-0.05,1`), `overview` (6.5 km, `--no-fog`), `beach_orig`
(`--graphics=original`); after only, `close_a`/`_b` (60 m, `--pos=-5208,60,-10900 --direction=0,-0.3,1`) and
`air` (700 m, `--pos=-5208,700,-11700 --direction=0,-0.7,1`); C2's `c2_beach`, `c2_beach_b` and `c2_cliff`.
Mean luminance change between the two frames in the band along the waterline: beach 0.43 to 1.15, cliff foot
0.20 to 5.26 (the spray); C2's beach band 1.21, the generated close view's 2.07. Not run: the engine battery.
The look of the beach, its width and the surf's is the user's call.

Issue 4: over coastal `GeneratedWorld.Solve` seeds 1 to 40 (a temporary test, deleted), before to after. A bay is
a run of 64 m columns where the sea joined to the open sea reaches 1.5 km or more inland of the mean shore line
(the mean first land from -z); a headland a run where the first land stands 1.5 km or more seaward of it. Bays
0.55 to 1.48 a map, headlands 0.80 to 1.40, maps with either 19 to 34 of 40; deepest bay to furthest headland
2,541 to 3,922 m; mean shore line 4,168 to 5,132 m from the -z edge; shore 25.4 to 27.8 km a map. Shore within
128 m of a cell mid-line 56.6 to 55.0 % (25 % uniform), of a lattice line 5.4 to 6.4 %. Longest run of columns
whose first land stays within a 128 m band 1,109 to 1,213 m (most 1,984 to 2,112 m). On the corner lattice over
seeds 1 to 200: the longest straight shore along x 5.44 to 4.62 km, along z 1.25 to 1.82 km; sides 3 km or
longer along z 0.00 to 0.25 a map. Lakes 0 and 0. Islands (land samples not joined to the inland edge, 64 m)
156 to 170 over the 40 maps, none of 16 samples or more: rocks the coast tiles leave standing in the water, as
before. Every solve took one attempt, before and after; 120 to 145 ms a solve in a Debug unit run, and
`solve ms=143` in game on `desert-coast,24`. `dotnet test --filter`
`Generated|TileSolver|Career|MissionGenerator|SiteCatalogue|GroundPlacer|WorldGroundProbe|SessionSpec|AiNet|Ocean|Coast`:
910 passed, among them `ACoastalSolveKeepsTheSeaInItsZone` (seeds 1 to 8: open sea in the border, no sea corner
past the coast cells, every link matching, the sea past the first coast row somewhere),
`TheSeaCornersDrawBaysWithoutNotches` (seeds 1 to 200: folded, nothing one corner wide, no two opposite corners
alone, no lake and no island, and a bay or headland 3 km past another on more than half),
`AWorldWithoutSeaIsTheGridItWas` and `ACoastalDesertKeepsItsSitesOnLand`. Maps through `--dump-generated-map`
with `--stage=generated:desert-coast,<seed>` (`.scratch/orch-genworld/bays/`): `map_seed<N>_before.png` and
`map_seed<N>_after.png` for seeds 1 (a broad bay west of a headland), 6 (a headland with a small bay and a
stepped shore), 7 (a headland 3 km wide reaching 4 km out, with straight sides) and 24 (a V-shaped bay 4 km
deep). Probes through `RunProbe.ps1` at 1600x900, `--stage=generated:desert-coast,24 --freecam
--graphics=enhanced`: `bay24_overview.png` (`--no-fog`, 1.5 km up over the sea, `--pos=-7500,1500,-12000
--direction=0,-0.42,1`: the bay's mouth, cliffs along both sides and a beach at its head) and `bay24_low.png`
(60 m over the bay, `--pos=-7600,60,-9400 --direction=0,-0.06,1`: cliffs on both sides closing on a beach). No
`ERROR` in their `.out`; each `.err` ends with the render thread's exit message, as before. Not run: the engine
battery. The look of the bays and headlands is the user's call.

**Goal.** The tiles show no 1 km lattice: no feature on every plateau cell, basin features in
clusters with open ground between, plateau edges that wander rather than terrace on the lattice, a
shore with no pale band, and a coast that wanders.

**Evidence (confidence: direction-sound, from the captures).** C9's `briefing_after_b3.png` shows
rows of dots on plateaus; B4's `coast1_beach_enhanced.png` a pale band on the water along a beach,
`landlocked1_overview.png` small buttes about one a cell. B4 notes long straight coast runs. The
B14 maps `map_seed1_after.png` and `map_seed9_after.png` show mesa-heavy worlds as plateau strips.

**Approach.** Rebalance the interior weights and add clustered basin tiles (see Landed). The
terraces: weights that favour a plateau's corners over saddles, and a swing of the cliff inside
each tile, with no new seam names. The band:
the y = 0 sheet hides wherever the ocean mask (8 m cells, threshold 0.02) reads sea, so an unhidden
sheet is unlikely; the ocean's own shore surf, which keeps a band at a distance, is the lead to A/B.
The coast: more shore wander inside coast tiles and in `SeaDepths`, within the sea-corner scheme.

## B15 ☑ An airfield tile with a runway

**Landed.** `desert_tiles.py` writes `airfield` after every other tile (whose bytes are unchanged):
3 x 2 cells, `LL` on its ten outer unit edges, weight 0. A career strike pins it in place of
`base-flat` (`GeneratedSites.BaseTile`), which stays in the file and is still what the solver's pin
tests use.

- **What C2 offers by name** (read off the C2 decode's node names and bounds, as B5 did). No runway,
  apron, taxiway or control tower node. The airport pieces are `apbuild03.flt` (an 8 x 6 m shed),
  `radiofarm` (three lattice masts, 130 m tall), `fuel_truck01` and `sghangar`, the Spruce Goose
  hangar (243 x 259 m, a terrain-flagged node). `parklot1`/`2` are 16 x 32 m lots, and `terpat*` and
  `parkpat` are ground patches. `twr` is the Eiffel tower film set, as B5 found. So the paving is our
  own ground, and the masts stand where a tower would.
- **The runway is ground, not an object.** Ground code 4 (`Ground.Paved`) takes our own texture,
  `desert_paved` (`desert_ground.py`: rock's palette at 0.62, faint stains and grit, its own
  generator so the older textures keep their bytes). The quads are already the world's unit, so a
  ground code needs a material slot, a stone rule and a map slot. An object would need our own model
  kind (`kind: "model"`, not built), a mesh, a material and a collider. Paving's material name is one
  no clutter template or Rich pick keys on, as the `_bare` grounds are, so nothing grows there, and
  `GeneratedStones.PerHectare` gives it none. Scrub's edge overlay never lies on it; rock's would.
  The texture is world-mapped like sand, so it carries no markings.
- **The layout** (box metres, x 0..3072, z 0..2048, before any turn): a level pad over x 640..2432,
  z 320..1664 at exactly 120 m, its ragged rim (`AIRFIELD_RAG` 50 m) easing out over 220 m to zero
  before every edge, so the seams' relief reaches the edges whole (the tool asserts it). Paved: a
  runway one 64 m quad wide and 1280 m long (x 896..2176, z 1536..1600), a taxiway from its middle-east
  down to a 512 x 128 m apron (x 1664..2176, z 1280..1408). South of the apron stand B5's set: two
  `filmbuild08.flt` large hangars, two `filmbuild01.flt` quonset hangars, three `apbuild03.flt`
  sheds and two `resbuild04.flt` houses; `radiofarm` stands past the apron's east end. `add_objects`
  now refuses an object on paving. `add_paths` gives the tile its lane hub near the middle unchanged.
- **Level runway.** The world swell is held over a pinned box on both axes now, within 0.7 of its
  half-size, rather than a circle of 0.7 of the shorter half. The circle left the runway's ends in the
  fade on a 3 x 2 box. Only pinned worlds change.
- **Strike targets.** The candidate lattice stays `BaseRadius` (600 m) round the box's middle, which
  the pad covers. `GridProbe.Occupied` is also true where a footprint meets a paved quad
  (`Grid.PavedNear`), so dumps stand on open ground beside the apron, never on any paving. The
  runway sits 512 m north of the middle, the hangars north-east, so the south half stays open.
- **The map dump.** `--dump-generated-map` with `--career-seed=` solves with the strike's pins
  (`GeneratedMap.Dump`), so the dump shows the airfield; `GeneratedMap` draws paving in its own slot.

**Verified.** `python desert_tiles.py`: 384 tiles, 2,714,339 bytes; the first 383 tiles equal the
committed file's (parsed and compared). `python desert_ground.py`: the existing pictures and normal
maps are byte-identical (`git status` lists only the four new `desert_paved` files). `dotnet test
--filter` `Generated|TileSolver|Career|MissionGenerator|SiteCatalogue|GroundPlacer|WorldGroundProbe|SessionSpec|AiNet|FamilyOrder`:
700 passed. `AStrikeFliesOverItsPinnedBase` now asserts, over seeds 1 to 5: the pin is the
airfield, 3 x 2 cells; at least 20 paved quads, all inside the pinned box, every corner within
0.5 m of every other; no candidate within the dump's footprint of paving, and no tile object on
paving. `MatchingSeamsMeetAtOneHeight` covers the airfield's ten edges under every turn. The
`TileSolverTests` pin tests keep `base-flat` by name; `AnUnpinnedSolveIgnoresTheBase` drops both
multi-cell tiles. Probes through `RunProbe.ps1`, `--stage=generated:desert,1 --career-seed=7`,
1600x900 `--graphics=enhanced`: the threat 5 strike logs `a pinned tile covers x -3072..-1024 z
-4096..-1024`, 7 of 7 candidates, `8 of 8 ground textures, 6 with normal maps`, `objects=23 of 23`,
and three dumps at (-2200, -3000), (-1800, -3000) and (-2200, -2600), on open pad. No `ERROR` in any
probe's `.out` or `.godot.log`. The captures (`.scratch/orch-genworld/b15/`): `strike7_start.png`,
the strike's start in chase view with the runway, hangars and masts ahead; `airfield7_overview.png`,
freecam from about 700 m: runway, taxiway and apron as a dark H beside the hangar row on the
sand, mesas beyond; `airfield7_low.png`, freecam from 150 m over the quonsets, the apron and runway
bare of plants and stones while the sand round them carries scrub; `map_seed1_strike7.png` and
`map_seed1_strike7_airfield_crop4x.png`, the strike's map dump and the airfield 4x;
`map_seed1_nopin.png`, the same seed unpinned; `ground_sheet.png`, the texture sheet with
`desert_paved` fifth. Not run: the engine battery and a landing on the runway (no AI or player
landing is built). The look (paving colour, width, layout) is the user's call.

**Original approach (kept for reference).**

**Goal.** A multi-cell set-piece tile, about 3 x 1 or 3 x 2 cells, that reads as an airfield: a
level runway strip, a taxiway and apron, hangars and a tower. A mission pins it as it pins today's
base, and it replaces the bare base pad as the strike's base.

**Evidence (confidence: lead-only).** The user's choice: larger tiles with unique content, an
airfield first. B3's footprints and pins and B5's node objects carry it; today's only set piece is
`base-flat`, a 2 x 2 pad with C2's hangars and no runway.

**Approach.** Write the tile in `desert_tiles.py` after the existing ones, so every older tile keeps
its bytes: a footprint with `LL` outer edges, a pad levelled along the runway's length, the swell
held flat over it as `Grid` does for a pin. The runway surface is our own generated texture in
`desert_ground.py`, or C2 airport nodes by name if the decode holds a runway. <TODO: whether C2's
decode has a runway or apron node, read off the decode> <TODO: whether the runway is a ground
material (a new ground code) or a flat object> Objects from B5's table (hangars, sheds, radio
masts) plus a tower if C2 has one. `PinsFor` pins the airfield for a strike; the base's lane hub
(B6) and candidate lattice (B3) follow its footprint.

**Model recommendation.** opus.

**Verify.** Unit tests: the tile's outer edges meet their neighbours, the runway is level along its
length within 0.5 m, a strike pins it and its candidates keep off the runway and the objects. A
probe capture of the airfield from the air and a `--dump-generated-map`; the look is the user's.

**⚠ Traps.** It touches `desert_tiles.py` and `desert.json`, so it starts after B14 lands. Nothing
from the game's files goes into the repo: the tile names C2 nodes, never their geometry.

## B17 ☑ Assets from other chapters, and a painted runway

**Landed.** A tile object may name the chapter its node comes from, and a tile may paint its paved
quads with a chapter's textures. The airfield's runway, taxiway and apron wear C1's tarmac as C1 lays
it, and C1's airport buildings stand beside C2's two big hangars.

- **What C1 offers (read off C1's decode: node names, subtree bounds, the textures each polygon
  wears; confidence traced-to-data).** C1's airport is not a node. Its runway, taxiways and apron are
  polygons of the terrain tiles `a3` to `a6` (1024 m cells) at y = 160, wearing the tarmac textures:
  `tarmac01` is the runway, a strip exactly 64 m wide, one repeat across (sand bands at both edges, a
  dashed centre line), u along the length at 64 m a repeat; `tarmac_lines` (piano-key stripes) lies
  across it near an end, `tarmac_skid01` (an alpha decal of tyre streaks) along it; `tarmac_road01`
  is a 64 m taxiway (yellow centre line, sand verges), u along it at 64 m; `tarmac04`/`tarmac05` close
  the runway's end; `tarmac06` is plain apron at 64 m a repeat, under `tarmac_planespot` (an alpha
  decal of oil spots, 128 m a repeat) in front of the terminal; `tarmac08` and `tarmac_road02` are
  junction pieces. The airport nodes under `a_detail1`/`a_detail3`: `aphngr02.flt` (a 60 x 31 x 10 m
  hangar, checkered roof), `aphngr01.flt` (31 x 20 x 10 m), `apbuild01.flt` (20 x 15 x 9 m), each a
  `m_bld_healthy`/`m_bld_destroyed` pair; `ap_radiotwr` (the control tower, a 25 m lattice with a
  glazed cab); `ap_h2otwr.flt` (a 14 m water tower); `ap_transmitter` (a 45 m radio mast);
  `ap_lightpole.flt` (a 5 m lamp, C1 lines them 32 m apart); `fuel_station.flt` (a 292 x 202 m depot
  of small tanks and pipes, under `fueldepot`); `fuel_truck01`; `terminal` (206 x 116 x 65 m, its
  south face hangs 16 m below the apron into the railway cutting, so `Stand` would float it: not
  used); `hangar3` (305 x 408 x 80 m, the airship hangar: too big for the pad without costing strike
  candidates, not used). `apbuild03.flt` is the same 8 x 6 m shed C2 has.
- **C3 and C5 (confidence traced-to-data).** C3's `sub_runway` is a 27 x 123 m part of the
  submarine (`sub01`/`sub02`), and C5's `zt_airport` a 176 x 41 m rooftop pad at y = 217 (`zterminal01`,
  `gyrotarmac`), its `b_runstrobe1..8` green flares at y = 388. Neither is a ground runway, so painted
  quads are the smaller complete change.
- **Objects from another chapter.** An object's optional `"chapter"` (default the borrowed C2) names
  the world its node is copied from. At the world build `Apply` reads each named chapter's gamez once
  through `GameData.ReadChapterGamez` (the same reader a chapter launch uses, modding folder first,
  never `LoadChapter`, so the held chapter stays) and copies with `GameZ.CopySubtreeFrom`, which
  appends each donor mesh and material once, rewriting the taken meshes' material indices; the donor
  is let go when `Apply` returns. Collision flags (`IntersectSurface`) come with the copy as in B5.
  Destructibles: the anim program is C2's, so a copy is destructible only where a C2 definition
  anchors on its node names. The five C1 hangar copies are: the bootstrap registers 139 instances on
  49 node groups against 134 on 44 without them, 222 anchored definitions against 221, so one C2
  definition anchors on the shared `m_bld_*` names five times (inferred from the counts). C1's own
  definitions (its hangar doors, its depot burn and tower falls) do not load. The water tower, control
  tower, depot, truck and lamps build solid but not destructible, and the safety net hides their
  uncovered destroyed states (`safety net hid 6 uncovered destroyed subtree(s): destroyed,
  h2twr_destroyed, ...`). C1's polygon patches are not applied to a copy.
- **Textures.** `Grid.Borrowed` lists each borrowed texture (an object copy's materials and cycle
  frames, a paint's texture), and `AddTextures` reads each chapter's texture archive through
  `GameData.ReadChapterTextures`, takes those records with `TextureArchive.AddBorrowed`, and lets the
  set go. A name C2 also ships keeps C2's record for an object copy: of the 50 textures the airfield's
  C1 nodes and paints use, 25 C2 also ships, 23 byte-identical; `tarmac01` is the same artwork at half
  C1's resolution, and `oildock1` (on the depot) the same layout, rustier in C2, which the copy draws.
  A paint's texture takes its name over, since C2's 64 px `tarmac01` drew the runway pale and blurred. An HD pack is asked for a borrowed record under the
  donor's archive name (`c1/rtexture15/<name>`), then the bare name, so a pack's C1 entries reach it.
- **The painted runway.** A tile's `"paint"` lists `{chapter, texture, rect, u, repeat, overlay}`
  rectangles in the unturned box, which `desert_tiles.py` checks lie on paving only. A paved quad whose
  middle a paint covers takes that texture (an overlay paint adds an overlay pass), and its UVs are read
  in the tile's own frame (`Grid.PaintsAt`, `SeamTiles.Unturn`), so the markings turn with the tile;
  tiles only turn, never mirror. The airfield paints as C1 lays it: `tarmac01` along the runway's inner
  18 quads with `tarmac_lines` thresholds on the two end quads and `tarmac_skid01` over the four quads
  after each threshold, `tarmac_road01` along the taxiway, `tarmac06` over the apron under
  `tarmac_planespot`. A paint from a chapter the install lacks leaves B15's world-mapped
  `desert_paved`, and its objects are left out with a `WARN`.
- **The set** (TUNE, the look is the user's). South of the apron: C2's two `filmbuild08.flt` big
  hangars, then C1's `aphngr02.flt`, `aphngr01.flt`, two `apbuild01.flt` and a second `aphngr02.flt`,
  under a row of eight `ap_lightpole.flt` along the apron's edge; past the apron's east end C1's
  `ap_radiotwr` control tower and `ap_h2otwr.flt` water tower, then C2's `radiofarm`; C1's
  `fuel_truck01` west of the apron; C1's `fuel_station.flt` at the pad's south-west, 900 m from the
  runway. C2's quonsets, sheds and houses left the airfield.
- **Cost** (`--career-seed=7`, the 150 m view, with and without C1, the second by naming a chapter
  the install lacks). Reading C1's gamez: 77 to 88 ms, allocating 35 MB; reading C1's texture archive:
  81 to 90 ms, allocating 69 MB (all 881 textures, of which 27 are kept). The startup's `gamez` phase
  takes 714 ms against 592 ms, `total` 10977 ms against 10576 ms (one run each, noisy), and the first
  hitch line's `mem_mb` reads 1096 against 1074.

**Verified.** `python desert_tiles.py`: 384 tiles, 2,716,350 bytes; the first 383 equal the committed
file's (parsed), the airfield differs only in `objects` and the new `paint`. Unit tests:
`GeneratedWorldTests.APaintTurnsWithItsTile` (a 2 x 1 tile pinned under each of four turns: a point of
the tile reads the same base and overlay texture coordinates, a point off the base rectangle only the
overlay), `ANodeAndAPaintComeFromAnotherChapter` (a hand-built donor gamez: each chapter read once, the
copy shares the donor mesh and keeps its texture through a new material, `Borrowed` lists the copy's
texture and the paint's, a missing chapter leaves its object out and its quads on `desert_paved`),
`TextureArchiveTests.ABorrowedTextureFillsOnlyWhatTheArchiveLacks` (a borrowed record and its `_1`
level come in, a shared name keeps the archive's record, a paint's takes it over). `dotnet test
--filter`
`Generated|TileSolver|Career|MissionGenerator|SiteCatalogue|GroundPlacer|WorldGroundProbe|SessionSpec|AiNet|GameZ|TextureArchive|SceneBuilder|FamilyOrder|ModAirframe|GameData`:
765 passed. Probes through `RunProbe.ps1`, `--stage=generated:desert,1 --career-seed=7`, 1600x900:
the build logs `objects=33 of 33`, `read C1's world in 77 ms allocating 35 MB, took 82 meshes, 44
materials, 50 textures` and `took 27 of 50 textures from C1's archive c1/rtexture15`; the career
catalogue keeps 6 of 6 ground candidates. No `ERROR` in any probe's `.out`, `.err` or `.godot.log`
but the exit-time render-thread `finalize` line. The captures (`.scratch/orch-genworld/b17/`):
`airfield7_700m.png` (from 700 m: the striped runway with white thresholds, the yellow-lined taxiway,
the apron, the hangar row), `airfield7_150m.png` and `airfield7_150m_original.png` (the same view
under Enhanced and Original graphics), `airfield7_lowpass.png` (28 m over the runway's south
threshold, looking along it), `airfield7_hangars.png` (C1's hangars along the apron),
`airfield7_towers.png` (the control tower, water tower and C2's masts), `airfield7_150m_noC1.png`
(the fallback: B15's plain paving, C2's hangars only), and `nodes/` (each C1 candidate node in
`--viewer`). Not run: the engine battery, the chapter regression, an HD pack, a landing.

**Original approach (kept for reference).**

**Goal.** The user: "Airfield: can we use pieces from C1? Would be good if we can take assets from
other chapters. A painted runway would be looking a lot better."

**Evidence (confidence: lead-only).** A name grep of C1's decode lists airport nodes and tarmac
textures; C3's `sub_runway` and C5's `zt_airport` are leads for a whole runway node.

**Approach.** Let a tile object name its chapter and copy it at the world build from that chapter's
decode; paint the paved quads with C1's tarmac through tile-local UVs that turn with the tile; keep
`desert_paved` as the fallback; rebuild the set from C1's airport pieces.

**Model recommendation.** opus.

**Verify.** Unit tests on hand-built gamez for the cross-chapter copy and on the paint's turn; probe
captures from 700 m, 150 m and a low pass, Enhanced and Original; the cost with and without C1.

**⚠ Traps.** Nothing from the game's files goes into the repo: tiles store chapter, node and texture
names. A copied node's anim definitions belong to its own chapter and do not load with it.

## B18 ☑ Upper mesas on the plateaus

**Landed.** `desert_tiles.py` writes twelve `upper-<w>x<d>-<k>` tiles after the airfield (every older
tile keeps its bytes): all-mesa boxes of 2 x 1, 2 x 2 or 3 x 2 cells, `HH` on every outer unit edge,
each carrying a second tier. `TileSolver` lays them after its fill, over plain plateau.

- **The tiles** (`UPPER`, `build_upper`; TUNE). A tier is the union of two to five ragged lobes
  (`mesa_at`, rough 0.3) at one rise of 80 to 120 m above the plateau, each lobe after the first
  overlapping an earlier one; three variants put a cap on the first lobe. A lobe whose talus would
  reach within `UPPER_ROOM` (192 m) of an outer edge is drawn again, so every seam stays plain `HH`,
  and a tier that crosses no inner cell edge is drawn again whole. Starting the first lobe on an inner
  edge was tried and dropped: it put 9.8 % of the tiers' tops in the cells' middle quarters (25 %
uniform), so the tiers sat on the lattice lines.
  The faces are rock by the slope rule every cliff uses. Only rectangles: in an L the relief's seam
  fields (`unit_frame`'s span) stop short at the concave corner, which would step the relief along its
  diagonal, and `Grid` keys a tile's objects and paths by its box's low corner, which an L's filler cell
  shares with the one-cell tile under it. `add_paths` skips a tile with no port, since the distance
  field over a whole all-mesa box costs gigabytes.
- **Placed in the fill, tried first and dropped.** At weight 0.1 as ordinary options, the solve never
  dead-ended (one attempt on every seed), but a tier picked in open ground forced `HH` on its
  neighbours and grew a plateau round it: inner all-mesa cells rose from 19.7 to 29.4 a map, and every
  world was drawn again.
- **Laid after the fill** (`TileSolver.Overlay`). The fill picks one-cell tiles only; pins are
  unchanged. Each cell, in a seeded order, is a box's low corner, and takes a turned upper mesa whose
  every outer seam repeats the seam already there (outside the repeated border, off pins, through
  `allow`), with the chance their weights (`UPPER_WEIGHT` 0.175 each) have against the one-cell tiles
  that fit the cell's seams. Every link still matches and every cell outside the blocks keeps its
  tile, so no world is drawn again: unpinned, strike and coastal worlds keep their corners, cliffs and
  basin features, and gain tiers on their plateaus. A corner wholly inside a block is the tile's, so a
  basin pit inside a plateau (B14: 0.03 a map) can be covered.

**Verified.** `python desert_tiles.py`: 396 tiles, 3,021,579 bytes, about 36 s; the first 384 tiles
equal the committed file's (parsed). Over `GeneratedWorld.Solve` seeds 1 to 40, landlocked, the inner
12 x 12 cells (a temporary test, deleted), before, with the tiers in the fill (seven variants at 0.1),
and after: solve 39.7, 59.9 and 40.7 ms (Debug, loaded machine); attempts 1.00 in all three; tiers 0,
1.15 and 1.73 a map; inner all-mesa cells 19.7, 29.4 and 19.9; plateau cells under a tier 0, 15.6 and
28.2 %. The tiers' tops (samples above 320 m) in a cell's middle quarter: 9.8 % in the fill version,
whose first lobe started on an inner edge, and 27.0 % after (25 % uniform), so no dots at cell middles. The tiers' rim (the 320 m contour) within
128 m of a cell mid-line 31.6 % and of a lattice line 17.0 % (25 % uniform each; B14's plateau edge
reads 33.3 % for the mid-lines). Seed 22, 130 plateau cells, holds 16 tiers; with twelve variants in
four turns the same variant still recurs on one big plateau (`upper-2x1-8` unturned three times
there). Placements over the 40 seeds: 2 x 1 tiles 36, 2 x 2 23, 3 x 2 10. `dotnet test --filter`
`Generated|TileSolver|Career|MissionGenerator|SiteCatalogue|GroundPlacer|WorldGroundProbe|SessionSpec|AiNet`:
699 passed. `MatchingSeamsMeetAtOneHeight` covers the new tiles' outer unit edges under every turn;
`AnUnpinnedSolveIgnoresTheBaseAndOverlaysUpperMesas` (seeds 1 to 8) checks no weight-0 tile is laid,
every one-cell cell equals the fill of the set without multi-cell tiles by name and turn, the tiers
show only `HH` outer seams, every link matches, and some tier is laid. The captures
(`.scratch/orch-genworld/b18/`): `map_seed<N>_before.png` and `map_seed<N>_after.png` for seeds 9, 20,
22 and 23 (the same world each, rings of rock cliff on the plateaus after); `upper_tiles_sheet.png`,
the twelve tiles hill-shaded with their cell lines in red and rock tinted blue;
`upper22_300m.png`, freecam over `upper-3x2-6` on seed 22 (the tier's top and its rock rim, a sink and
two more tiers beyond); `upper22_low.png`, the same tier from 30 m over the plateau, about 900 m off
(a rock face about 100 m tall over an orange talus apron, plants on its rim). Not run: the engine
battery and the chapter regression. The look (size, rise, count, repetition) is the user's call.

**Goal.** The user, after flying B14: "one thing to get more variety on the plateaus. There could be
mesas on the plateaus too. Else desert looks good. enough variety."

**Evidence (confidence: direction-sound, from the user's flight).** B14 left plateaus plain in 85 %
of their cells (`MESA_PLAIN`), since features near cell middles drew a lattice of dots; B13 removed a
square raised tier that drew square pillows.

**Approach.** Multi-cell all-mesa tiles carrying a tier whose outline crosses their inner cell edges,
so it keeps off the 1 km lattice; see Landed for why they are laid after the fill.

## B19 ☑ Rolling hills

**Landed.** Hill country is a world-space height field `Grid` adds to the tile heights beside the
swell, so seams meet exactly and no tile or solve changes. Hill tiles laid by `TileSolver.Overlay`
(branch `gw-hills-tiles`, b703b32a3) were dropped: a box needs plain `LL` seams, so they covered 15 % of
basin cells at most, drew round clusters centred near lattice corners and replaced buttes.

- **Shape** (`Grid.Hill`; TUNE). Crests follow the middle contour of a two-octave value noise of
  1100 m a lattice step, its domain warped by up to about 110 m, with a cosine profile out to flat
  valley floors (`HillRidgeWidth` 2.6) and 130 m at the crest. A third octave or a 250 m warp put the
  slope's p90 past 0.45; ridge-squared profiles put it past 0.4.
- **Regions.** A 3.5 km noise channel of its own (channel 7, the warp 8 and 9, the ridges 10; the lanes'
  wander holds 4 to 6) passing `HillRegionAbove` 0.51, eased over 0.04, makes hill country. Every noise
  read is folded first (`FoldBorder`), the warp after the fold, so the repeated border meets.
- **Mesas and cliffs.** A hill banks against a rise and stops short of its cliff. The rise share (`BoxShare`) is the
  share of tile ground over `HillBasin` (135 m) within 600 m along both axes (a separable box sum, read
  through the fold); hills thin out to none where it reaches 0.4, so a butte or plateau in hill country
  keeps its cliff and flat top. What a lone small rise still meets, `HillWeight` lays on the tile height:
  all of it up to the basin, then less by one over the hill's own height and 30 m, so the drawn ground
  still climbs with the tile and no trench opens at a cliff's foot. A first build with the weight
  alone buried the cliffs of seed 1's plateaus into rock-coloured slopes. Hills lie over arroyos and
  basin features as over the basin.
- **Pins, sea and border.** A pinned tile holds the hills flat within 0.7 of its half-size, fading out
  600 m past its box (`HillHoldBeyond`): faded inside a one-cell box, a full hill would make a slope of
  1 in its last 150 m. Toward the sea the hills fade with the tile height from 100 m down to `BeachTop`
  (20 m), so land at or below the beach line, the cut at y = 0, the beach and the surf are unchanged.
- **Ground.** The tiles' ground codes stay. A sand or scrub quad in hill country whose corners spread
  more than the tool's rock rule (0.7 over 64 m) is rock at runtime (`Grid.SteepQuads`), as the tool
  would have drawn it; outside hill country nothing changes, so the swell flips none. Rich plants and
  clutter key on the sand and scrub textures, so the new rock grows none and hill slopes grow what the
  basin does; stones take the rock rate there and keep their own slope limit.
- **The map.** `GeneratedMap.Ensure` reads the drawn and the tile heights at every chunk vertex; `Tone`
  scales each by the drawn shade over the tile picture's baked one, so the assembled map shows the hill
  country under the same sun. `MapKey` hashes the drawn vertex heights, so a hill change assembles the
  map again while the tile pictures stay cached. The new rock quads keep the tile's ground in the
  pictures.

**Verified.** Over `GeneratedWorld.Solve` seeds 1 to 40, landlocked (a temporary test, deleted), hill
country (the region and the thinning at 0.5 or more) is 31.8 % of the middle on average, 0.2 to
64.3 % a map, under 5 % on one seed. On hill ground against C2's hills: relief within 512 m windows
37/77/121 m p10/p50/p90 (C2 72/113/184), peaks over the lowest ground within 1.5 km 125/151/180 (C2
96/153/222), crest to crest along rows and columns 960/1280/1792 m quartiles (C2 576/896/1232), slope
over 64 m on quads that were flat basin 0.12/0.30/0.51 p50/p90/p99 (C2 0.13/0.31). So the slopes and
peaks match C2 and the hills are broader and lower in a 512 m window: raising the relief or narrowing
the spacing at this profile steepens the slopes past C2's. 0.49 % of those quads pass 0.7; 235 quads a
map turn rock. Mesa tops (above 240 m) under raw hills: lift 0 m at p50 and p90, 68 m at most. Cliff
quads (a 45 m spread) under raw hills over 30 m keep 0.37/1.00 of their drop at p10/p50, against
0.20/0.41 with the height weight alone. The border's outer samples equal those a block in exactly. The
airfield pinned at cell (6, 6), each seed turned another way: its paving spans 0.000 m on every seed, with
raw hills over 50 m within 300 m of its box on 37 seeds. Coastal seeds 1 to 40: sea quads unchanged
(810,391), beach quads 20,766 to 18,456, since a hill raises land whose tile stands between 20 and 100 m.
`dotnet test --filter`
`Generated|TileSolver|Career|MissionGenerator|SiteCatalogue|GroundPlacer|WorldGroundProbe|SessionSpec|AiNet|Ocean|Coast|Vegetation|Clutter`:
1046 passed; `HillCountryIsHeldOverAPinAndFoldedAtTheBorder` (seeds 1 to 6 with the airfield pinned:
hill country between 2 and 90 % of the quads, the paving level within 0.5 m, hills over 50 m near some
box, the border folded, no sand or scrub in hill country past 0.7) and a `MapKey` case for the heights.
Solve time: Release unit timing 148 ms a solve, 31 ms of it the hill noise (before the thinning). The
game's `solve ms` (Debug) 227 to 238 with the field computed but switched off, 354 to 409 with it on,
747 on the strike probe. Probes through `RunProbe.ps1` at 1600x900, `--graphics=enhanced`:
`--stage=generated:desert,1 --career-seed=7` is the threat 5 strike, 6 of 6 ground candidates, the
airfield at x -3072..-1024 z -4096..-1024 and its objects at 122.4 m. No `ERROR` in its `.godot.log`; the
`.err` ends with the render thread's `finalize` error at exit, as before. The captures
(`.scratch/orch-genworld/b19/`, the `field_` files; the others are the dropped tiles'):
`field_map<N>_before.png` and `field_map<N>_after.png` for seeds 1, 7, 9 and 15 and
`field_mapcoast24_*` for `desert-coast,24`, where the after maps show ridged relief in the basins and
the buttes and cliffs unchanged; `field_hills1_1km(_before).png`, `_300m` and `_50m`, seed 1 from the
same spots (the after views shot with the thinning, the before with the field off): a basin among
plateaus rolls up to them while their cliffs stand; `field_hills7_1km.png`, `_300m` and `_50m`, seed 7's
hill country, low broad swells running on (the 1 km view half in a cloud bank); `field_c2_1km.png`,
`_300m` and `_50m`, C2's hills from the same heights, whose ridges read higher and sharper;
`field_airfield7_300m.png`, the strike's airfield level on the sand with hills and buttes rising
beyond; `field_coast24_beach.png`, from 45 m over a bay: waves, a cliff coast and a beach with low dunes
behind it. Not run: the engine battery and the chapter regression. The look (height, spacing, share,
how hills meet cliffs and coasts) is the user's call.

**Goal.** The user, after flying C2: "can you add some rolling hill tiles too?"

**Evidence (confidence: direction-sound-magnitude-TUNE, from C2's decoded terrain).** C2's hill
country, rasterised from its terrain-material polygons at 16 m: relief within 512 m windows 72/113/184 m
(p10/p50/p90), peaks 96/153/222 m over the lowest ground within 1.5 km, crest to crest 576/896/1232 m
(quartiles), slope over 64 m 0.13 p50 and 0.31 p90; its hills are ridgy and run on continuously.

**Approach.** A world-space hill field added as the swell is, gated by a regional noise, held over pins,
faded at the sea and folded at the border; see Landed.

## B21 ☑ Plant-lined channels on the plateaus

**Landed.** Plateau tops carry a network of shallow channels marked by plants, so a plateau no longer
reads empty. The user, after flying B18's upper mesas: "we have the shallow channels with different
vegetation texture on the low ground that we could use on the plateaus too. else the plateaus feel
kind of empty."

- **Shape** (`Grid.Channel`; TUNE). The kept edges between the cells of a jittered lattice
  (`ChannelMetres` 1600 m, 0.6 of the edges kept by a hash of each cell pair) give Y-junctions,
  branches, joins and dead ends; a three-octave warp (200 m over 1400 m bends) curves them, with the
  width corrected for the warp's stretch. 10 m deep and 45 m half-width with a smoothstep profile, as
  the basin's arroyos (`ARROYO_DEPTH`, `ARROYO_HALF_WIDTH`). Contours of a noise were tried first and
  drew closed rings and boxy runs along the axes.
- **Where.** Tile ground between 240 and 310 m whose surroundings within 320 m are all plateau top
  (`BoxShare`, shared with the hills' rise share), fading in from 0.75 of that share: off cliff rims,
  sinks, the upper mesas, the basin, the cliffs and the sea. Held off pins with the hills' hold. In the
  border block each sample is paired with its mirrored twin and a bed stands only where both are
  plateau top, so the repeated edges meet.
- **Ground stays the tile's.** Plateau tops are already scrub (`desert_tiles.py` draws scrub over
  `BASIN + MESA_TOP_RISE`), so a scrub bed changed nothing seen; sand beds drew square-edged patches on
  the 64 m quads and were invisible from 430 m. The user chose plants along the bed instead.
- **Plants** (`GeneratedWorld.BedPlants`, `ClutterBuilder.Along`; TUNE). Two added sets stamped on
  every ground the field reaches, each candidate kept by its weight at its own point, on a random
  stream of their own so every other stamp keeps its draws: C2's sand bushes by the bed weight
  (density 40) and its spruce and palms by `smoothstep(0.5, 1, w)` (density 60), so 80 bushes and 120
  trees a hectare at a bed's middle. Bushes vanish from 430 m; the trees carry the line.
- **Map.** `GeneratedMap`'s `Tone` darkens a pixel by 0.3 of the bed weight (`BedShade`), so the beds
  show as thin dark lines.

**Verified.** Over seeds 1 to 20 (landlocked, inner cells) channels lie 22.4 % in a cell's middle
quarter, 24.7 % within 128 m of a mid-line and 26.6 % of a lattice line (25 % uniform; the basin's
arroyos 38.6, 18.3 and 1.4 %). On `desert,22` with `--perf --frames=600`: `mem_mb` about +131 MB
(1,281 against 1,147), stored added stamps 512,589 against 420,518 (bed bushes +60.1k, bed trees
+32.0k), prims +4.6 %, `gpu_ms` 0.90 against 0.89, clutter startup about +1.2 s on the quieter pair,
Debug `solve ms` 527..550 against 358..486. `desert-coast,22`: kept stamps +32.9k, water and beach
quads unchanged. Tests `PlateauChannelsKeepToPlateauTopsOffPinsAndFoldAtTheBorder` and
`BedPlantsThickenTowardABedsMiddle`. Captures `.scratch/orch-genworld/plateau_channels/plants_*`.
Not measured: the Steam Deck or an integrated GPU, the Original-mode look, a lab rebuild with along
sets.

# Wave C, look

## C7 ☑ Normal maps for the desert's textures

**Landed.** `desert_ground.py` writes a tangent-space normal map beside each ground,
`<name>_normal.png.bin` at 256 px and at 1024 px under `hd/`, from the field its picture was painted
from: sand's drifts and grain with its olive speckles raised as tufts, scrub's bushes over its ground
swell, rock's blotches with its cracks cut in as grooves. Each map is scaled to an RMS slope
(`RELIEF`, TUNE: sand 0.25, scrub 0.4, rock 0.5), and the pictures come out byte-identical. The
edge overlays take none, since they blend over a ground that has its own. `GeneratedWorld.AddTextures`
loads each map with its picture and `TextureArchive.AddGenerated` keeps it, answered by `NormalOf`;
the bare grounds share the sand and scrub maps. Where world materials are built:
`SceneBuilder.BuildMaterial` makes every world surface a `ShaderMaterial` on the generated bias
shader (no `StandardMaterial3D`), under Original and Enhanced alike. It now asks `NormalOf` for
each textured material, and only a generated ground answers, so only an opaque, unscrolled, dry one
takes a new key bit (2^30) and the `ground_normal_tex` uniform. The shader text adds
`GroundNormalLines` in the Enhanced lit world arm alone, after `ALBEDO`, and rewrites `NORMAL`, which
the terrain-shadow `light()` reads. The Original text, and every chapter surface's key and text,
are unchanged. Mirrored UVs: the frame is not the mesh's tangents (the chunks carry none) but the
gradient of u and v across the surface, built per pixel from `dFdx`/`dFdy` of the view position and
UV and signed by the screen's orientation. A repeat mirrored in u or v therefore turns its frame with
its UVs, and a mirror line falls on quad edges, never inside a triangle. Rock's top-down mapping,
stretched down a face, stretches its frame the same way. Strength `GroundNormalStrength` is 2.5
(TUNE), a factor on the stored slopes; 1.0 changed little at 110 m (`try10_low_enh.png`). Size: the
six maps add 6.98 MB, 0.43 MB at 256 px and 6.55 MB at 1024 px.

What it does not reach: a face in the terrain shadow or turned from the sun is lit by the flat GI
floor (`EMISSION`) and ambient, which read no normal, so its relief does not show. Perturbed normals
face the sun a little less on average, so lit ground reads slightly darker. Original mode is
unshaded and shows no relief.

**Verified.** `GraphicsModeTests.AGroundNormalMapIsEnhancedOnly`: the Original text with the arm
equals the plain ground's, and the Enhanced text is the plain ground's plus exactly the sampler line
and the fragment lines. `desert_ground.py` asserts that a height rising along +u leans the normal
toward -u. `dotnet test --filter`
`GraphicsModeTests|GeneratedWorld|TextureArchive|SceneBuilder|XrUnderInterior|ShaderTwins|GeneratedSites|TileSolver`,
62 passed. Probes through `RunProbe.ps1` at 1600x900, `--freecam --frames=90`, seed 1, before and
after (`.scratch/orch-genworld/c7/`): low at `--pos=-4900,230,-5500 --lookat=-4125,170,-6250`
(about 110 m over sand, facing a mesa cliff) and 300 m at `--pos=-6400,420,-5200
--lookat=-5600,140,-6600`, Enhanced with Rich vegetation. The log reads "7 of 7 ground textures, 5
with normal maps". Low: the sunlit cliff faces show streaks of relief running down the slope with
the stretched rock, the shadowed face is unchanged, and the sand in front shows its tufts as a
faint speckle; 24 % of pixels changed, mean 2.1 of 255. 300 m: the scrub patches read darker and
more contrasted, the sand barely changes; mean 2.0. HD pack (`--hd=Z:\CSVM\HD`, the 1024 px set):
the same, finer, mean 2.9. `--graphics=original` low: pixel hash unchanged (`b40b018d2046087629b11580ed332697`). C2
regression at the 300 m pose: Enhanced `c4cd7075a11f668dc11901bafcfc4e92` and Original
`f6dd34627c55b4c8b8a24d8c0d45b9e4` before and after, the
Enhanced one stable on a second before run. No `ERROR` in any probe but the exit-time render-thread
`finalize` line every probe prints. Not run: the engine battery. The look is the user's call at the
controls.

**Original approach (kept for reference).**

**Goal.** The desert's sand, scrub and rock show relief close up.

**Evidence (confidence: lead-only).** No `.gdshader` or source file under `CSVM/` mentions a normal map,
so the world's ground shader takes none today (a grep in this session).

**Approach.** Generate a normal map beside each texture from the same noise in
`desert_ground.py`, and add a ground-shader path for the generated materials. <TODO: where world
materials are built, and how one material gains a normal map>

**Model recommendation.** <TODO: tier>

**Verify.** Low-level probe renders with and without; the user's judgement at the controls.

**⚠ Traps.** Expect little effect from a few hundred metres up; it is a low-flight improvement.

## C8 ☑ Stones and denser clutter under the density noise

**Landed.** Both are Rich only, like every added kind, and both read the density channel through one
rule, `GeneratedWorld.DensityFactor`: 0 at and below `BareBelow` (0.45, where quads already go
bare), 1 halfway to `DenseAbove` (0.65, TUNE) and 2 from there up. `Apply` leaves its `Grid` on the
gamez (`GameZ.Generated`), which is how `WorldSession` knows the world is generated.

- **Denser scrub: the existing added-stamp pipeline.** The bushes are C2's own card kinds with
  their 3D look-alikes, and `VegetationScatter` already scatters them per texture with a density and
  a brush mask, so nothing new was needed but the inputs. `GeneratedWorld.Vegetation` copies C2's
  entry with its sand set (`terpat04`) at `SandStamps` (6 a hectare, was C2's 2.9) and the same
  bushes picked onto scrub (`terpat01`, which had no pick) at `ScrubStamps` (14), both TUNE.
  `GeneratedWorld.DensityMask` is the noise as the brush mask (512 texels a side, 32 m each, the byte
  `DensityFactor` times neutral). An added stamp is kept with share factor / 2, so the bushes thin to
  none toward the bare patches and reach twice the set's density in the densest; C2's own stamps
  thin below neutral and are never multiplied. Chapter C2 keeps its own entry and no mask. The
  vegetation lab is off on the generated stage, since its Save would write the desert's entry and
  mask over C2's.
- **Stones: a module of their own, `GeneratedStones`.** Added kinds are listed card kinds of the
  chapter's templates, and a stone has no card, so stones are not a Rich kind. They are four faceted
  icosahedra pushed in and out per corner, built in code as gamez meshes on the desert's rock
  material (no data file), so `SceneBuilder.SharedMesh` in its clutter-fade variant gives them the
  rock texture, its normal map, the world's light and fog; vertex tone 0.6 to 0.8 (TUNE). `Place`
  (pure) walks the 64 m quads: none on a quad steeper than `MaxSlope` (tangent 0.7, 35 degrees),
  `ScreePerHa` 100 on a non-rock quad with rock among its eight neighbours (the cliff feet and the
  mesa rims), `RockPerHa` 15 on gentle rock, and `ScrubPerHa` 8 or `SandPerHa` 3 times
  `DensityFactor` on open ground, so none on bare ground. Sizes across: open 0.25 to 1 m leaning
  small, scree 0.5 to 3.5 m; a stone sinks by half its size per unit of slope. Every draw is an
  integer hash of the seed, the quad and the draw. One MultiMesh per partition cell and shape,
  ranged like a stamp's cell at the clutter fade scale, fade band near 90 to 120 m and far 130 to
  170 m authored (TUNE; the default View Distance scales it by 4). `VegetationStage` follows them
  (built on the first follow with Rich on, hidden otherwise), and `MapEdgeExtender.SetStones` gives
  each extension cell `Copy` of its source cell, as it does the clumps. Never solid, and a crater
  leaves them.
- `Grid.HeightAt` now reads the chunk's own triangles (each 64 m quad split from its low corner to
  its high one) rather than a bilinear blend, so a stone stands on the drawn ground; at the vertices
  it reads as before.

Counts on seed 1: 350,522 stones (270,495 scree), placed in about 90 ms and drawn in about 300 ms;
added stamps 269,140 candidates and 159,852 kept, against 66,498 and 32,323 before. New data: none
(the stones are built in code).

**Verified.** Unit tests: `GeneratedStonesTests` (5: the factor's mapping, a quad's rate, every
stone on the shipped desert against its quad's ground, slope, size and sink with scree crowding its
quads over three times open ground's and an exact repeat, the mask equal to the factor at its texel
centres to a byte, the desert's entry) and `GeneratedWorldTests.TheGridAndItsStonesRideTheGamez`
(the grid on the gamez, the four shapes with 20 outward faces, `HeightAt` on the chunk's triangles
inside each quad). `dotnet test --filter`
`Generated|TileSolver|Vegetation|Clutter|Canopy|GroundCover|MapEdge|GraphicsMode|SceneBuilder|Career|SessionSpec`,
868 passed. Probes through `RunProbe.ps1` at 1600x900, `--freecam --graphics=enhanced
--vegetation-quality=rich --frames=90`, seed 1, before and after (`.scratch/orch-genworld/c8/`); the
before of the boundary pose came from this tree with `gamez.Generated` unset, which reproduced the
first before hash at the 30 m pose. 30 m at a cliff foot (`--pos=-4700,155,-5800
--lookat=-4300,125,-6150`): stones of a hand's breadth to about 2 m lie on the sand and the scrub
band in front of the cliff, darker than the sand with the rock's grain on their faces; the palm and
two bushes there are gone, since that ground is near bare. 30 m across a bare and dense boundary
(`--pos=-6188,164,-5608 --lookat=-5740,145,-5657`): the bare scrub patch in front is unchanged and
the sand beyond carries more bushes than before. 110 m at the C7 pose: nearly the same, a few
bushes fewer in front, no stone readable at the cliff foot from there. 300 m at the C7 pose: the
bushes gather in a band across the middle and thin in front and to the left. Pixels changed: 4.6,
2.4, 1.7 and 2.1 %. Past the map edge (`--pos=-14500,330,-9000 --lookat=-14900,120,-9300`): stones
stand on the copied mesa top along its rim. `--graphics=original` at 110 m: pixel hash unchanged
(`b40b018d2046087629b11580ed332697`). C2 regression at the 300 m pose: `c4cd7075a11f668dc11901bafcfc4e92`
before and after. Cost, `--perf --frames=600`, before and after: at 30 m GPU 1.10 to 1.31 ms,
render CPU 0.65 to 0.72 ms, primitives 164,000 to 612,000; at 110 m GPU 0.82 to 0.96 ms, render CPU
0.65 to 0.77 ms, primitives 157,000 to 443,000; memory 688 to 1,056 MB, most of it the added
stamps (about 1.2 KB each in the clutter's layouts). Startup on quiet runs 8.3 to about 10 s: the
clutter 1.6 to 2.7 s and the stones 0.4 s. No `ERROR` in any probe but the exit-time render-thread
`finalize` line every probe prints. Not run: the engine battery. The look is the user's call at
the controls, and the densities, sizes and fade are TUNE.

**Original approach (kept for reference).**

**Goal.** Busy and bare areas show near the ground: our own rock models and denser scrub, scattered
where the density noise is high.

**Evidence (confidence: lead-only).** The `_bare` patches strip clutter and Rich plants, but C2's
scrub clutter is sparse, so the contrast barely shows in a low render (this session).

**Approach.** <TODO: our rock models (the vegetation_models pipeline is the precedent) and how they
are scattered>

**Model recommendation.** <TODO: tier>

**Verify.** <TODO>

**⚠ Traps.** <TODO>

## C9 ☑ Tile map images and the briefing map

**Landed.** `Mech3/GeneratedMap.cs` renders and caches the tile pictures and assembles the map;
the career briefing draws it over a generated world, and `--dump-generated-map=<path>` writes it.
The approach's TODOs (the render path, the cache key, where the briefing draws its map) are
answered in the bullets below, and Verify's in the record after them.

- **The render path.** Each placed tile renders as it lies turned, read through `CellOf` (the
  placement's `HeightOf`/`GroundOf`, the one place B3's tile shapes reach), so the baked sun stays
  fixed in the world on every cell; a turned picture would turn its shading with it. Every picture
  the cache lacks renders in one off-screen pass: a `SubViewport` with its own world, an orthographic
  camera straight down, the missing tiles laid out as an atlas, two `RenderingServer.ForceDraw`
  calls, then each 64 px picture cut out (the `ModPlaneArt` pattern). A tile is meshed at the
  chunks' 64 m quads, each quad unshaded on its ground's texture times the chunks' baked corner
  shade under `GeneratedWorld.SunDir`, with the scrub and rock edge overlays blended where a
  neighbour inside the tile calls for one. That is Original mode's look of the ground, with no fog
  and no global uniform, so it reads the same from the menu as from flight. Enhanced's lit arm and
  normal maps are left out: from overhead at 16 m a pixel they add nothing a map shows. The
  textures are the desert's own (`data/generated_ground`, the `hd/` set while an HD pack is loaded).
  The assembled map (16 x 64 = 1024 px for 16 km, north up) takes the world-scale tone and hue over
  it, `GeneratedWorld.ToneAt` read at the chunks' vertices and blended, so it is the world's, not a
  tiled pattern.
- **The cache.** `<user data>/generated_maps/` (`OS.GetUserDataDir()`): `tile_<key>.png` per
  picture, the key a SHA-256 of the turned heights and grounds, the texture set's key (the HD flag
  and every ground file's bytes, so a regenerated texture renders again) and the render's version
  and size; and `desert_<seed>_<mapkey>.png` per world, the map key the seed and every cell's
  picture key. Two placements showing the same ground share one picture (seed 1: 157 pictures for
  256 cells; seed 2 then rendered only 53 more). A black read-back is refused, never cached.
- **Where the briefing draws it.** `CareerBriefingPage` draws the chapter's sheet whole at the
  origin and pins marks through `EscapeMap.TryProject` on `OnSheet(map)`. `CareerSortieDraft.Open`
  takes a `generated` seed: the sites are `GeneratedSites.From` the solved grid, as a launch's, the
  sheet is C2's (its frame, compass and legend), and `GeneratedChart` builds the window and a
  `Loose` picture of the cached map. The picture fills the sheet's chart frame (`ChartFrame`,
  213,19 to 780,580, TUNE, measured off a capture), wider than the pause screen's 573 x 500 crop,
  whose strips would show C2's own map and sea round the desert. The window is the world's middle
  at one scale filling the frame (16.4 x 16.2 km), and the page's pins and start icon go through it
  unchanged. No board offers a desert contract yet (D12), so the screenshot aid
  `--menu=career:briefing-desert` poses it, seed 1; it opens the sortie deferred, since a render
  inside the launch's own setup reads back black.
- **Not drawn:** the swell, the bare patches (the same pictures), an overlay across a tile seam
  (each tile is meshed alone), and B5's objects, which do not exist yet; a tile picture will need
  its objects in the key when they come.

**Verified.** Unit tests, `GeneratedMapTests` (4): a placement reads its tile turned (a quarter
turn carries sample (i, j) to (j, last - i)); the keys (same ground alike, a turn of an uneven tile,
the HD flag, a texture byte, the seed and the cell order each key apart); every cell of seed 1
lands at the pixel its middle's world position maps to; the briefing window projects three points to
the frame pixel the cropped map draws them at, and a point past the window draws nothing. With the
neighbours: `dotnet test --filter`
`Generated|TileSolver|Career|SessionSpec|MissionGenerator|GraphicsMode|Cli|FamilyOrder`, 705 passed.
Probes through `RunProbe.ps1`: `--stage=generated:desert,1 --dump-generated-map=...` with an empty
cache rendered 157 pictures in one pass in 243 to 445 ms (about 2 ms a tile) and assembled the map
in 250 ms; the same run again read the cached map, keyed in 16 ms, byte-identical. Seed 2 rendered
53 new pictures in 222 ms. `--hd=Z:\CSVM\HD` rendered all 157 again under a new texture key. With
`--headless` the dump exits 1 with "no renderer". The map (`.scratch/orch-genworld/c9/map_seed1.png`):
a khaki desert, mesas with dark cliff rims and grey rock edges, a large
mesa field in the south-west, scattered small knobs, the tone's darker and warmer patches over it,
no grid lines and no break in any outline at a cell edge. `--menu=career:briefing-desert` at
1600x1200 (`briefing_desert_seed1.png`, and `briefing_desert_seed1_firstuse.png` from an empty cache):
the strike's briefing with the map filling C2's chart frame, the two dump pins among the south-west
mesas 3 km from the start icon, which the text says ("3.0 km south of your start, bearing 190").
The first capture, before the deferred open, showed a black chart and cached black pictures; the
refusal and the deferral are the fix. No `ERROR` in any probe but the exit-time render-thread
`finalize` line every probe prints. Not run: the engine battery. The look against C10's paper maps
is the user's call.

**Original approach (kept for reference).**

**Goal.** Each tile has a top-down image, rendered by the game with the player's data on first use
and cached in user data, and the mission's briefing map is assembled from them, turned per placement.

**Evidence (confidence: lead-only).** Decision 14.

**Approach.** <TODO: the render path, the cache key (tile, HD state), and where the career briefing
draws its map>

**Model recommendation.** <TODO: tier>

**Verify.** <TODO>

**⚠ Traps.** A shipped image of a tile with chapter buildings or textures in it would carry the game's
pixels into the repo; render on the player's machine only.

## C10 ☑ A stylised offline map (exploration)

**Landed.** `CSVM/data/generated_tiles/desert_map.py` (`python desert_map.py [seed] [out_dir]`)
draws `desert.json`'s tiles as a paper map from our own data only: the tile heights and ground
grids, and the ground palettes in `desert_ground.py`. It writes a contact sheet of every tile,
unturned and named with their seams, and a 16 x 16 map (16 km at 1024 px, +x right, -z up) in two
styles. The map's grid is filled by the script itself, not by the game: basin or mesa corners from
a smooth random field, arroyo flags on a third of the basin edges, and per cell a tile and quarter
turn whose seams read those corners, turned the way `SeamTiles` reads a tile. It is not the game's
seed-N world. Style a, survey: pale flat tints per ground type (scrub from its two darkest shades,
since its mean is close to sand's), light hill shading, 20 m contours with a heavier line every
100 m, hachured cliffs, washes as a blue channel line over a stippled tint. Style b, briefing:
khaki paper, strong hill shading, 50 m contours, cliffs as a dark rim with ticks down the face,
washes as a dotted blue line, a lettered 1 km grid. Contour levels sit off 120 m and 270 m, the
heights of the flat seam profiles, where a level would trace the tile grid. Arroyo channels are
read off the heights as a narrow trough, because a 64 m ground quad passes its wash threshold
mostly where a seam pins the arroyo; a dune field's troughs show as wash too. Buildings wait for B5.
What the maps show of the tiles: the one all-mesa tile's raised tier is a rounded square that
repeats as a grid across a mesa plateau, the basin's relief fades to a square frame about 300 m
in from each edge, and arroyos running from edge midpoints form rectangular networks. B13 breaks
these cues.

**Verified.** The script writes `contact_a.png`, `contact_b.png`, `map_a.png` and `map_b.png` for
seed 1 in about 20 s. `assemble` asserts that every seam two cells share agrees in height and
names each other's reverse; fills for seeds 0 to 49 pass, and turning every cell one more quarter
turn fails at the second cell, so the check bites. The look is the user's call against C9's render.

**Original approach (kept for reference).**

**Goal.** Try a paper-map look drawn by the offline tool (ground colours from our textures, buildings
as outlines), for the user to compare with C9's render.

**Evidence (confidence: lead-only).** Decision 14.

**Approach.** <TODO>

**Model recommendation.** <TODO: tier>

**Verify.** The user's choice between the two looks.

**⚠ Traps.** <TODO>

# Wave D, career

## D11 ☑ A mission saves its solved grid

**Goal.** A generated mission stores its grid (tile name and rotation per cell, and its pins), and
loading it rebuilds the same world.

**Evidence (confidence: lead-only).** Decisions 2 and 21.

**Approach.** The grid goes into the mission's saved data; a reshaped tile shows its new form, and a
cell naming a tile that no longer exists is solved again from the mission's seed. A contract carries
its world as `Contract.Generated` (`GeneratedStage`: biome, seed, coast, grid). `SavedGrid` names each
cell's tile, turn and place in its turned box, and each pin; `CareerStore` writes it in the contract's
optional `generated` key, so no version bump. The grid is kept the first time the briefing solves it
(`CareerSortieDraft.Open` through `Jobs.KeepGrid`): not at the offer, which would solve every offer
with tiles that need the engine, and not at the accept, which is engine-free. FLY always opens the
draft first. `GeneratedWorld.Solve` and `Apply` lay a saved grid as named; one naming a missing tile,
a turn past 3 or a cell outside its turned box solves the seed again. A contract or save without a
grid solves from its seed.

**Model recommendation.** Top tier; it threads the store, the spec and the world build.

**Verify.** Unit tests: a save round-trips the grid, and a missing tile is solved again to a matching
fill.

**⚠ Traps.** `SavedGrid` compares by value: `CareerFeature.CompleteSortie` compares the active
contract with the flown one across a restored snapshot. `SeamTiles.LoadDesert()` crashes the test
host; tests read `TileSolverTests.Desert`.

## D12 ◐ The board offers desert contracts, and the work moves onto the career branch

**Goal.** The career's board offers contracts flown in the generated desert, and `genworld` moves
onto the career branch.

**Evidence (confidence: lead-only).** Decisions 18 and 24.

**Approach.** Decision 25: a desert port whose board offers only generated contracts, each with a seed
of its own, plus an occasional generated contract on neighbouring ports' boards. `CareerPorts.All`
holds one port per world of the install (the career's own decision 4). That rule was written for the
original maps; the user widens it, since procedural and more designed maps follow: a port flies an
original world or a generated or designed one, and Barstow is the first of the second kind. A save keys
each port by `Port.Id`, so the new id is fixed once chosen. The port is Barstow in the Hollywood
region (decision 26); Hollywood's and Catalina's boards offer a desert contract about once in six
offers (decision 27); about one desert contract in three flies the coastal variant (decision 28).
Moving onto the career branch stays the user's call at the time.

- **The port.** `Port` gains `Biome` and `Place`; `World` stays the borrowed chapter, so the threat
  floor, weather, `CanFly` and `Factions.Assign` work unchanged. Barstow is the last row: Hollywood
  region, (34.90, -117.02), no shipyard, the Nation of Hollywood, biome `desert`, place "the Mojave
  desert". The file refuses a biome other than the desert over C2, or one without a place.
- **The world seed and coast** are draws on the contract's seed (`Port.StageFor`, stream
  `generated world`), so a contract always flies the same world; `GeneratedCoastShare` is 1/3.
- **The boards.** Every offer of Barstow's board is generated. Hollywood's and Catalina's add a
  Barstow contract after each own offer on a stream of its own, at `NeighbourGeneratedChance` (0.25,
  about one offer in six), at most two at once, on ids below 0. No own offer's slot, id, draw or place
  moves, and rivals never take a generated offer, so the pinned seeds and the original boards stand.
  A base defence and an event sortie at Barstow fly its world too.
- **The menu sortie.** `CareerSorties.SortieOf` carries `Contract.Generated` on
  `CareerSortieSpec.Generated`; `SessionSpec.FromCareer` sets `GeneratedSeed` and `GeneratedCoast`
  from it, and `ContractFor` hands the saved grid to the world build and the catalogue. A
  `--career-seed=` launch keeps its flags.
- **The text.** The board's terms line ends "Over the Mojave desert" (" coast" for a coastal one) and
  the briefing's second line is "Over the Mojave desert." The wording is the user's to change.

**Model recommendation.** Top tier; it touches the career's dice, store and launch.

**Verify.** Unit tests (`CareerGeneratedWorldsTests`): Barstow in the table and its nation, its board
all generated over every C2 job, the neighbours' share near 1/6 and the coastal share near 1/3, every
own offer of every board unchanged against the draw switched off, the stable world seed, the store's
round-trip of a grid, a missing tile solved again, an older save loading. Probes: the map with
Barstow, `--menu=career:contracts-barstow`, `contracts-hollywood`, `briefing-desert` and
`briefing-desert-coast`; a desert contract flown the menu's way, inland and coastal; `--career-seed=70`
over `desert,1` unchanged.

**⚠ Traps.** Moving onto the career branch is the user's call at the time; until then nothing from
`genworld` is committed there. A neighbour offer that took one of the board's own slots, or drew on
its streams, would move every pinned seed's offers; it stands after them on streams of its own.
