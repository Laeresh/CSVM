# Trains on the generated rails

**ACTIVE PLAN** (written 2026-12-09). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan delivers #496: a train of a locomotive and cars that runs a generated world's rail, and
two career jobs built around it, defending a client's train and attacking an enemy one. It first
builds the viaducts and tunnels the Plains and the desert record and leave unbuilt, so a train can
run the whole line in every biome that lays a rail. The ridge-and-valley biome's viaduct and tunnels
are already built (PLAN-appalachia-biome F17).

Out of scope: a train in the rescue job, which goes to a new issue (D31); the rolling stock's moving
parts and gun cars, which are #499 (the stack smoke is B13 here); the parked cars at coal towns, which stay scenery. #496
was re-verified in this session against the issue (open, labelled blocked) and the code: its
blockers are gone, since genworld landed on main (6b867de33), F17 built the ridge-and-valley spans
and #473's rescue job is closed. The `blocked` label is stale.

## Milestone goal

- The Plains and the desert build every viaduct and tunnel their rail records; no generated rail
  has a gap.
- A train runs a generated world's line from one end (or a siding) to the other end (or a siding),
  following its curves and grades, over its viaducts and bridges and through its tunnels. Each car
  is a target with its own damage pool and wreck; a destroyed locomotive stops the train.
- A port's board offers a defend-train job (won if the client's train arrives, lost if it is
  destroyed) and an attack-train job (won by stopping or destroying the enemy train before the end
  of its route) over a world with a rail.
- No existing roll moves: every pinned `--career-seed=` sortie keeps its job, threat and seed.

**The rolling stock stays the static models it is today, moved whole.** Turning wheels, rods,
smoke and gun cars are #499's; this plan moves each car as one body.

## Decisions (2026-12-09)

| # | Question | Decision |
|---|---|---|
| 1 | A train cannot cross a stretch of line the Plains and the desert record as a viaduct or tunnel and leave unbuilt. How is a route chosen? | **Build the gaps first** (Wave A). Routes then run the whole line in every biome with a rail; no route avoids a gap. |
| 2 | A coal town's siding holds parked cars. A train that starts or ends there? | **Uses the main track beside the siding.** The parked cars stay scenery; coal towns are unchanged. |
| 3 | The rescue variant (#473's job)? | **A new issue, not this plan.** The campaign has two train pickups with their own animations; the new issue reuses those or builds its own version (D31). |
| 4 | The train's sound? | **The original's** (`snd_train`, `snd_train2`, `snd_train_derail`), read from the player's files like every other sound. |
| 5 | The stack's smoke? | **Our own**, from `GeneratedEffects`, as the generated rolling stock's death effects are. |
| 6 | What guards the enemy train in the attack job? | **An escort and a flak gun riding the train.** Fighters fly a zeppelin assault's escort ring, floor and reserve; a flak battery is carried on one of the cars, moving with it and firing as a chapter AA gun does. It is a stand-in until #499 builds real gun cars, so it stays small. |
| 7 | The attack job's pacing? | **As the defence's**: the same capped run of 4 to 8 minutes (`Train.Run`, `TrainRunMostMinutes` at `Train.Speed`), the train already under way. |
| 8 | An open-route viaduct whose bend no relay can straighten? | **The line is not laid there** and the route is planned again; a world whose every course needs such a span has no rail. |
| 9 | A tunnel stretch with no hill, or one too narrow for a full bore? | **Plain track** where the ground is flat or the stretch reaches the border block; **a short tunnel** where a hill stands inside the inner square. |
| 10 | Does the attack job's escort follow the train? | **Orbits the train: its circle moves with the locomotive.** |
| 11 | Does the attack job's escort wait at the train until the gang comes near? | **No: it starts awake** and engages at once, as a zeppelin assault's escort does; it circles the train while it has no one to fight. |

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

### Wave A, the Plains and desert spans

1. ☑ The open route builds its tunnels
2. ☑ The open route builds its viaducts

### Wave B, the moving train

11. ☑ A train runs a generated line, car by car, and stops when its locomotive dies
12. ☑ A train's route: line ends and sidings, the main track at a coal town
13. ☑ The train's sound and stack smoke

### Wave C, the train jobs

21. ☑ The board knows whether a port's world has a rail without solving it
22. ☑ The defend-train job
23. ☑ The attack-train job
24. ☑ The jobs' briefing, prose, factions and UI

### Wave D, close-out

31. ☑ File the train-rescue issue
32. ☐ Owed checks and closing #496

## Dependency and parallelism notes

Wave A blocks B11's whole-line verify outside the ridge-and-valley biome, but B11 can be built and
checked on that biome first. B12 needs B11. C21 is independent of A and B. C22 and C23 need B11, B12
and C21; they contend on `ContractBoard.cs`, `MissionGenerator.cs`, `CareerDirector.cs` and
`CareerBriefing.cs`, so run them in order, never in parallel worktrees. C24 follows C22 and C23. A1
and A2 both edit `GeneratedRail.cs`; run them in order. D32 is last.

---

# Wave A, the Plains and desert spans

## A1 ☑ The open route builds its tunnels

**Landed.** `PlanOpen` builds each recorded tunnel with `Tunnel` after the span-length check, so the
route a world takes is unchanged; the portals, cuttings, hill and drawn track follow from the shared
code. `PortalGround` lets a bore shorter than two hills (`HillReach` each) keep its hills at full
rise to its middle, where the 64 m ground between the two cut portals otherwise sagged under the
crown (desert 44's 104 m bore), and past a cutting floor's open end it holds the bed at the line's
height, where a 64 m quad leaning on the hill lifted the end wall over the track (desert coast 17). The desert builds two tunnels over seeds 1 to 60 (44 inland, 17 on
the coast); `GeneratedOpenRailTests.TheOpenRouteBuildsItsTunnels` holds them to
`GeneratedTunnelTests`' rules, which now also require the track drawn up to each face. Every stretch `Tunnel` returns null for is a real drawn hill
(31 to 67 m over the formation before the grade) too narrow to cover the bore's walls or too short
for two linings. Short ones (desert 53, 54, coast 15, ridge-and-valley 10) had been cut flat by the
grade's clamp with no track drawn. By the user's ruling the open route lays every such stretch as
plain track (`BuildTunnels`), which also cuts desert 2's and 11's border-block hills (31 to 36 m).
The river's line does so only where the graded ground already lies under the formation (`PlainTrack`),
which closes ridge-and-valley seed 10's 7,307 to 7,530 m gap without moving ground; ridge-and-valley
seeds 16, 19, 24 and 41 (two) kept an unbuilt tunnel over a hill standing 35 to 42 m over the
formation. At the user's ruling such a hill now takes a short bore (`BuildTunnels`, cover over the
line's middle alone, two portals and at least one lining), on both routes: ridge-and-valley 10, 16,
19, 24 and 41 (two), and on the desert 53, 54 and coast 15 in place of plain track. A stretch
reaching into the border block takes no short bore, since the folded ground there left desert 2's
two bores open from above at the mirror; desert 2 and 11 keep plain track there. Every tunnel built before is
unchanged over seeds 1 to 60 of every railed biome. `AShortBoreHolds` holds each new bore to
`GeneratedTunnelTests`' rules, and `NoTunnelStretchIsLeftUnbuilt` finds no unbuilt tunnel on any
railed world of seeds 1 to 60. The full bores' look passed at the user's review; the short bores' look passed too. Files: `CSVM/src/Mech3/GeneratedRail.cs`,
`CSVM.Tests/GeneratedOpenRailTests.cs`, `CSVM.Tests/GeneratedTunnelTests.cs`,
`docs/architecture/Mech3.md`, `docs/generated-biomes.md`, `CSVM/src/Session/Career/TrainWorlds.cs`
(ridge-and-valley 10 and desert coast 17 now give a route).

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** Every tunnel the Plains or desert rail records stands as a bore with portals and carries
the track, as the ridge-and-valley biome's do.

**Evidence (confidence: traced).** The open route records its tunnels with `SpanOf`, no pieces
(`CSVM/src/Mech3/GeneratedRail.cs:1200`, in `AddTunnels`, called from `PlanOpen` at `:1094`). The
river route turns each recorded tunnel into a built one with `Tunnel(s, h)` (`:779`); `Tunnel`
(`:1523`) is not river-specific. A span with `Pieces == null` draws no track (`Unbuilt`, `:194`;
`GeneratedTrack.cs:137`, `:231`).

**Approach.** Apply the `Tunnel(_tunnels[k], h) ?? _tunnels[k]` loop in `PlanOpen` after
`AddTunnels`, then check what the river route does around a built tunnel that the open route does
not: the portal faces (`_faces`), the cutting and the hill closed behind a portal (the F17 commits
015af4e6c, 98dd66813, e045fd344; #568's fix 31ad25adc). <TODO: which of the river route's grading
steps the open route lacks for a built bore.> None: `Grade`, `Keep`, the clamp, `AddImages`' faces and
`GeneratedWorld`'s portal quads all read `_tunnels`/`Faces` on either route. The one gap was a short
bore's middle (see Landed).

**Model recommendation.** High: terrain carving and a look the user judges.

**Verify.** ~~<TODO: the Plains and desert seeds whose rail records a tunnel (count them over seeds
1 to 60), a capture at each portal, `GeneratedOpenRailTests` extended to assert no built-tunnel
gap.>~~ Seeds 1 to 60: the Plains record no tunnel (41 railed); the desert inland records three
(44 built; 53 and 54 now plain track; 35 railed), the desert coast two (17 built; 15 now plain
track; 18 railed), counting the inner square only. The look is the user's (montage and AskUserQuestion).

**⚠ Traps.** A tunnel `Tunnel` cannot cover stays unbuilt (it returns null), which would leave a
gap; decide with the user what the route does there (relay the line, or no rail on that world).
Generated-world goldens move with this item by design; name them in the commit.

## A2 ☑ The open route builds its viaducts

**Landed.** `PlanOpen` builds every viaduct span it records with `Viaduct`, passing the span's lowest ground
as the water, so the arches spring over dry ground and no starling stands. The kit's deck is straight and level,
so each span is levelled at its mean height inside the grade's cone (at the mirror's height where it reaches
one), and a span the course curves over is relaid and the course planned again, up to three times
(`Relaid`): a gentle bend is nudged square onto its chord, easing out over 400 m (`Nudged`), else the chord
meets the line by arcs a tenth over `rail_radius` (`Path`), and a span near a mirror takes the straight lead on
back over it. A course whose bent span no relay straightens lays no rail, as one deeper than the piers reach
already does (an open question for the user, below). A span ending on the border block's mirror is laid by the
kit as the whole run through the mirror and keeps its own side, with no abutment, end fill or graded fill at the
mirror (`Span.Abutted`); its image stands the rest. Each span is levelled inside the grade's cone of the spans
levelled before it. The kit reads the drawn ground 10 m higher than it lies (`FillLiftsGround`: the end fill lifts
the 64 m quads at an abutment's pier line by up to 9 m) and, in the border block, the higher of the ground and its
image's; `FitPiers` then lengthens any pier short of the drawn ground. A span by a mirror whose bays there the kit
drops is carried on an embankment. Seeds 1 to 60: 23 worlds build 42 viaduct spans (images included), none
unbuilt (50 unbuilt before): plains 5, 11, 13, 27, 38; desert 16, 17, 22, 29, 34, 44, 46, 48, 49, 53, 54, 56;
coast 16, 27, 32, 33, 47, 53. Three worlds change course: desert 11's relaid course needs more than
1,200 m of span and every other course is refused, so it lays no rail; desert 56's relays cannot straighten
two spans, and its next course builds; plains 27, which laid no rail before, now lays one over a mirror span
levelled to 50.3 m deep, under the piers' 55 m. The ridge-and-valley biome's 60 viaducts and lines are identical before and after
(span dump). Files: `CSVM/src/Mech3/GeneratedRail.cs`, `RailRoute.cs` (`Barring` internal),
`SetPieceKit.cs` (`Pier`), `GeneratedTrack.cs`, `GeneratedSettlements.cs` (`Lays`), `GeneratedFences.cs`,
`CSVM.Tests/GeneratedTunnelTests.cs`, `GeneratedSettlementsTests.cs`, `GeneratedTreesTests.cs`, `GeneratedWorldTests.cs`, `CSVM.Tests/GeneratedOpenRailTests.cs`, `CSVM.Tests/GeneratedViaductTests.cs`,
`docs/architecture/Mech3.md`, `docs/generated-biomes.md`, `CSVM/src/Session/Career/TrainWorlds.cs`.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** Every viaduct the Plains or desert rail records stands as a viaduct and carries the track.

**Evidence (confidence: traced).** `PlanOpen` finds its viaduct runs (a run more than
`RailRoute.SpanDepth` over the ground, `ViaductDeep` at its deepest, two bays long), grades each
straight from end to end "as the kit's bays need" and records it with `SpanOf`, no pieces
(`GeneratedRail.cs:1069-1092`). The builder `Viaduct(ks, ke, water, width, h)` (`:1508`) builds on
"the straight, level run" between two points, its datum the first point's height; the river route
calls it at `:765` after relaying the line square to the river (`PlaceViaduct`, `:1386`).

**Approach.** ~~<TODO: whether an open route's viaduct run is straight in plan; if not, the route is
relaid straight over it as `PlaceViaduct` does, or the builder learns a graded or curved deck.>~~ Of the 34
distinct spans recorded before (images not counted), 19 were straight and 15 curved (1.2 to 72 m off their
chord, up to 45 degrees of turn); all but those at a mirror were graded (to 1.5 %). Plains 4 worlds, desert 13,
coast 6; none in the ridge-and-valley biome, whose route builds its own. The course is relaid straight and the
span levelled; the kit learns no curve or grade. The
open route's deck is graded, while `Viaduct` takes one datum; read `SetPieceKit.Viaduct` for what a
graded deck needs.

**Model recommendation.** High: geometry the kit does not yet do, and a look the user judges.

**Verify.** ~~<TODO: the seeds with an open-route viaduct, a capture of each, the end fills and
track meeting the deck at both ends.>~~ The seeds are listed under Landed; `TheOpenRouteBuildsItsViaducts`
holds each to `GeneratedViaductTests`' rules (track meeting the deck at each abutment included) and
`NoSpanIsLeftUnbuilt` finds none unbuilt. The look is the user's (captures of every new viaduct).

**⚠ Traps.** A dry-ground viaduct has no water: `Viaduct`'s `water` argument sets the arches'
springing over it (`datum - water`), so pass the ground's lowest point, as `PlanOpen` already
records (`under.Min(k => g[k])`). F17's decisions 87 to 90 (PLAN-appalachia-biome, read back from
git) record the user's calls on the end fills and the embankment's texture.

# Wave B, the moving train

## B11 ☑ A train runs a generated line, car by car, and stops when its locomotive dies

**Landed.** `CSVM/src/Session/Career/Train.cs` is the mover: `Train.Spawn(world, gamez, scene, rail, from, to, speed,
consist, number)` copies the consist through `SupplyDump.KitFor` (now internal), wires the cars in one
`GeneratedModels.Wire` (one pool and wreck each) and returns a self-stepping node; `PoseOf` stands each car with its
rear end on the crest (`GeneratedTrack.CrestHeight`, now internal) and its nose toward its front point, so a car follows
curves and grades on its own. A dead car stops where it is with every car behind it (`Coupled`), so a wreck never
moves; a dead locomotive sets `Stopped`, the head at `to` sets `Arrived`. Each moving car's pool carries its velocity.
`--debug-train[=from:to[:speed]]` (`LabSpec`, `GameSession`, `docs/cli.md`) runs one outside a contract and logs the head
entering and leaving each viaduct and tunnel. TUNE: speed 15 m/s, consist locomotive, two loaded hoppers, an empty
hopper, a boxcar and a caboose (the rolling stock's render train), 0.5 m between cars. Evidence confirmed by the code:
every reuse named below holds, with `GeneratedModels.Footprint` made internal for the car lengths. Seed: appalachia 1
(line 27,233 m, viaduct 17,271 to 17,593 m, tunnels 9,079 to 9,927 m and 16,670 to 16,822 m, all built); the verify is
`TrainTests` (unit) and a `--det` `--debug-train` probe, no engine suite. Co-op is not built: a guest would need the
host's head `along` and the dead-car cut replicated per step (a `ZeppelinReplica`-style replica posing the same
consist from `PoseOf`); a guest that spawns the same consist in the same order gets each car's pool synced by
`NetWorldLink`, which keys a pool on its registration index and its definition and anchor names.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** A locomotive and its cars move along a generated rail at a set speed, each car posed on
the track at its own point, and each a target with the model's damage pool and wreck. A destroyed
locomotive stops the train.

**Evidence (confidence: traced).** No code moves a placed generated model today. The rolling stock
is `GeneratedModels` `locomotive` (200 HP, a blast), `boxcar`, `caboose`, `hopper_empty`,
`hopper_loaded` (40 HP each), `log_car` (20 HP) (`Mech3/GeneratedModels.cs:116-216`). The recipe for a
destructible made at sortie time is `SupplyDump.Battery` (`Session/Career/SupplyDump.cs:134-151`)
with its `Kit`/`Own` template (`:232-282`) and `FlakBattery.Build` (`FlakBattery.cs:33-62`):
`BuildSubtree`, `GeneratedModels.StandAt`, `IndexNames`, `GeneratedModels.Wire` (`:385`), which
returns the pool. A car's pose on the line is `GeneratedLines.At(rail.Line, along)`
(`GeneratedLines.cs:92-104`), heading `atan2(d.Y, d.X)`, grade from the formation height
(`.Water`) over a short step; `PlacedObject(..., Pitch:).OriginTransform` (`GeneratedWorld.cs:2441`)
builds the basis. A mover writes the pose and `RenderPoses.Record` as `ZeppelinRuntime.Place` does
(`Session/World/ZeppelinRuntime.cs:791-796`) and writes `pool.Velocity` each step
(`StepPartVelocities`, `:754-770`; `DestructibleRegistry.cs:272`) for the gun's lead. Collision
bodies are children of the model (`SceneBuilder.AttachCollision`, `:1854`) and follow it.

**Approach.** A career-owned mover in the `Pickup.cs` shape (composed on the director, spawned at
`Begin`, stepped in `Step`). Each car stands at the head's `along` less its offset, so it follows
the curve on its own. Place the train on the formation plus the track's 0.35 m crest
(`GeneratedTrack.cs:25`). A car that dies stops where it is; the cars behind a dead car stop with
it. The train's speed and consist (which cars, how many): TUNE, set on first look. Co-op: how a guest sees the train (the zeppelin's `ZeppelinReplica` is the pattern). A CLI way to watch a train outside a contract, for the verify.

**Model recommendation.** High: new runtime mover touching damage, render poses and the sim step.

**Verify.** A unit test that the cars' poses lie on the line across a curve and a grade, and that a
dead locomotive's speed is zero next step. A `--det` run on a ridge-and-valley seed with a tunnel
and the viaduct, the train crossing both. The seed, and the suite that runs it.

**⚠ Traps.** A car's wreck effects (debris, topple, smoke) anchor at death, so a wreck must not move.
Runtime copies are not mirrored by `MapEdgeExtender` and not merged with the world, which is right
for a mover. A suite runs in one frame and may miss a collider;
settle collider claims in a live `--fly` session.

## B12 ☑ A train's route: line ends and sidings, the main track at a coal town

**Landed.** `Train.Route(grid, seed)` (`CSVM/src/Session/Career/Train.cs`) is the pure route picker: a pair of stops, metres along the main line, drawn on the contract's seed through its own `CareerDice` stream (`train-route`), the pair first and its direction second. A stop is a line end at the map's inner square (the first and last line point within `HalfExtent - BorderMetres` of the centre, where the player flies; the line runs on through the folded border, 21 to 32 km in all on appalachia) or a siding's middle. Every ordered pair at least `ShortestRoute` apart with no unbuilt span between them qualifies; null where none does or the world has no rail. The caller passes the pair to `Train.Spawn` as `from`, `to`. **A train always keeps the main track**, at a siding with a coal town or without one (`GeneratedCoalTowns.Lay` fills only `TownsMin..TownsMax` of the sidings): the siding is a spur, and the main track abeam its middle is the same stop either way. A siding's straight is 200 to 400 m (`siding_min`/`siding_max` in all three profiles), so the coal train (about 84 m, its footprints and `Train.Coupling`) stands wholly beside it when its head stops at the middle or its tail starts there. "Unbuilt" is a `Span` without `Pieces`: `GeneratedRail.Unbuilt(along)` is true over every viaduct and tunnel, built or not, so it would refuse appalachia's built viaduct. TUNE `ShortestRoute` 3,000 m: 200 s at `Train.Speed` 15 m/s, a quarter of the shortest inner-square run measured (12,149 m appalachia, 12,288 m plains, 12,400 m desert). Measured over seeds 1 to 60 (`TrainRouteTests`, Release tier, about 9 minutes for the 180 solves): appalachia 59 of 60 railed worlds get a route, plains 41 of 41, desert 30 of 35; routes run 3.0 to 28.8 km, median 14.9 km appalachia, 8.2 km plains, 9.3 km desert. The six without one: appalachia 10 (an unbuilt span at 7,307 to 7,530 m between its only stops) and desert 16, 29, 44, 53, 56 (Wave A's unbuilt spans split their stops); once Wave A lands those desert worlds should route.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** A train's start and end are each a line end or a siding; at a coal town's siding it stops
on the main track beside it (decision 2).

**Evidence (confidence: traced).** `rail.Sidings` (`GeneratedRail.cs:180`), each
`Siding(From, To, Side, Middle, Heading, Length)` (`:1835`); coal towns stand at sidings
(`Grid.CoalTowns`, `GeneratedCoalTowns.Lay`, `:74-135`). The line's length is
`rail.Line.Points[^1].Along`; it runs downstream as the river does.

**Approach.** A route is a pair of `along` values on the main line, drawn on the contract's seed.
~~TODO: siding with no town~~ (answered under Landed: always the main track).
~~TODO: the shortest route~~ (answered under Landed: `Train.ShortestRoute`, 3,000 m).

**Model recommendation.** Medium.

**Verify.** A unit test over solved grids of each biome that every route's ends are line ends or
sidings and its whole length is built (no `Unbuilt` along it, once Wave A lands).

## B13 ☑ The train's sound and stack smoke

**Landed.** A running locomotive carries the original's `snd_train` loop and smokes from its stack; at a stop (arrived or
dead) the loop goes off and the smoke ends within a second, and its death plays `snd_train_derail` once
(`CSVM/src/Session/Career/Train.cs`). The loop is a `WorldSounds` emitter attached to the locomotive's root at `StackTop`
(4.3, 4.58, 0), the stack's lip in `appalachia.py` `locomotive()` (`cylinder(body, 4.3, 0, 0.4, 4.3, 4.58, ...)`, +X the
pilot); `WorldSounds.PlayOneShot` gained `once`, which plays a LOOPED definition through once (the swap block's
`PlayedOnce` copy), since all three train sounds are LOOPED. `GameSession` prewarms both on a generated world, because a
train spawns after the sound archive closes. Which loop: both `snd_train` and `snd_train2` are running loops in the
original, neither a one-shot: C1's `train.zrd` attaches `snd_train` to `passenger_trengine` (`SOUND_NODE`,
`OBJECT_ACTIVE_STATE ACTIVE`, `OBJECT_ADD_CHILD`), C4's `rockyxpress.zrd` attaches `snd_train2` to `enjun` the same way;
`snd_train_derail` is in no chapter's data. `snd_train` is a 4.5 s ADPCM loop, `snd_train2` a 0.9 s PCM one; the train
plays `snd_train`, the longer loop. `StackSmoke` is a factory chimney's slow 3 to 4 m plume, so the smoke is a new
`GeneratedEffects.TrainSmoke`: dark puffs of 1.2 to 1.8 m thrown up at 7 m/s every 0.12 s, growing fivefold over 3.5
to 5 s, one call emitting `TrainSmokeEvery` (1 s), ten copies. `Train.Step` calls it every second through
`AnimRuntime.ExternalEffect` riding the locomotive (follow), and the puffs, world-space particles, stay where they were
thrown. `--debug-train` now builds the world-effects runtime a plane-less freecam lacks, as `--destroy` does. A generated biome's sky dome (`Session/World/BiomeSky.cs` `Dome`) drew last among the transparents, sorted by its centre at the camera, and painted the sky over every puff in front of it, so the plume was cut along the ridge line and vanished against open sky; the dome now draws at the minimum render priority. Every puffer of a generated world stood behind its sky the same way. TUNE: every `TrainSmoke` number, `TrainSmokeEvery`. Co-op is not built (as B11).

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** A running locomotive is heard where it is and smokes from its stack; a destroyed one plays the derail sound.

**Evidence (confidence: traced).** The original's global sound banks hold `train.wav`, `train2.wav` and
`train_derail.wav` (`extracted/soundsh/`, `extracted/soundsl/`), registered as `snd_train`, `snd_train2` and
`snd_train_derail` (`extracted/zrdr/sounds.zrd.json:1749-1774`). Our own effects are `GeneratedEffects`
(`CSVM/src/Mech3/GeneratedEffects.cs`), which already has a standing stack smoke (`StackSmoke`, `:38`) and the death
effects the rolling stock uses.

**Approach.** Sound from the original (decision 4): the running loop on the locomotive at its position while it moves,
`snd_train_derail` at its death. ~~TODO: which loop~~ (answered under Landed: both
are running loops; `snd_train`). Smoke of our own (decision 5): a stack smoke at
the locomotive's stack, emitted while it runs and left behind as it moves, from `GeneratedEffects`. ~~TODO: the stack's
position; StackSmoke or a train smoke~~ (answered under Landed: `StackTop`, a `TrainSmoke` of its own). The rolling stock's moving parts
and gun cars stay #499's.

**Model recommendation.** High: a positional loop on a mover and a look the user judges.

**Verify.** A recording through `--write-movie` of a `--debug-train` run (the sound needs `--volume=1.0`), and
captures of the smoke from the side and from behind. The look and the listen are the user's.

**⚠ Traps.** A probe's recording may be silent if the volume is not set; read its peaks before judging the sound.

# Wave C, the train jobs

## C21 ☑ The board knows whether a port's world has a rail without solving it

**Landed.** `CSVM/src/Session/Career/TrainWorlds.cs` is a committed table of the generated worlds a train job may fly: per row (a biome and its coast layout) the seeds of 1 to `TrainWorlds.Seeds` (30) whose solved world gives `Train.Route` a route. `TrainWorlds.WorldsOf(biome)` lists them in table order (appalachia 29 worlds, plains 23, desert 15 landlocked and 7 on a coast; the islands none), as `GeneratedRaceCourses.WorldsOf` lists a biome's race worlds. **A train job takes one of these as its `Contract.Generated`, as the air race takes a course's world** (`ContractBoard.cs`, `Generated: raced`), drawn on its own stream; the board's gate is `WorldsOf(port.Biome).Count > 0`. A world with no route is never offered, so no job falls back at build time. `TrainWorldsSolvedTests` (Release tier, 120 solves, 4.6 min) solves every row and fails on drift, printing the fresh rows to paste over the table; `TrainWorldsTests` (Quick) checks the table's shape. Wave A or any change to the rail, the ground or `Train.Route` reruns it and regenerates the table (Wave A should add desert worlds, not drop any).

Why a table and not the line rolls: a contract's own world seed is `dice.Range(0, 0, int.MaxValue)` (`Port.StageFor`), an open space, so a table of the offer's own worlds is impossible; but the hash-only predicate (layer 800 against `seed_share`, 850 against `rail_share`, 700 for the river route's ridges) was built and measured against solved grids over seeds 1 to 60, and it admits far too much. It never refused a railed world, but the desert's rolls admitted 52 worlds of which 35 lay a rail and 30 route; on a coast 52 admitted, 18 railed, 16 routed. `GeneratedRail.LayOpen` fails on solved heights, which no roll predicts. The job therefore flies a listed world, not the offer's rolled one, and the predicate was dropped.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** The board offers a train job only where the port's generated world has a rail, decided
without building the world.

**Evidence (confidence: traced).** Whether a world has a rail is decided in two steps: the line
layer's hashes (`GeneratedLines.cs:290-307`: layer 800 against `seed_share`, then for an open route
layer 850 against `RailShare`), then `GeneratedRail.Lay`/`LayOpen` succeeding
(`GeneratedRail.cs:387-400`), which may still return null. Profiles: appalachia `rail_share` 1,
river route; desert 0.85 and plains 0.67, open route; islands 0. The air race gates on a
precomputed list (`GeneratedRaceCourses.WorldsOf`, `GeneratedRaceCourses.cs:33`). An unhostable
job today is caught late: `MissionGenerator.Generate` returns null and `CareerDirector.TryCreate`
(`:426-430`) flies without a sortie.

**Approach.** ~~TODO: a cheap predicate from the hashes alone, or a precomputed list~~ (answered
under Landed: a precomputed list; the hashes admit a third of the desert's worlds wrongly).

**Model recommendation.** Medium.

**Verify.** A unit test comparing the predicate with `GeneratedSites.Solve(biome, seed)` over seeds
1 to 60 of each biome.

**⚠ Traps.** Do not solve a grid on the board: a board rolls many offers.

## C22 ☑ The defend-train job

**Landed.** `JobType.TrainDefence`, last in the enum. A port whose biome has a train world (`TrainWorlds.WorldsOf(port.Biome)`, so Barstow, Amarillo and Bluefield and their neighbour offers, never Waimea or an original world's port) converts an own or neighbour offer that is neither recon, smuggling run nor rescue at `CareerTunes.TrainDefenceChance` on `ContractBoard.TrainDefenceStream` (`"board-train-defence"`), after the rescue in the chain; the air race skips it as it skips the rescue. `ContractBoard.WorldOf` gives the offer one of the biome's train worlds on `TrainWorldStream`, as the air race takes a course's world, and every other job its port's `StageFor`. The fee is the client defence's factor. Every pinned `--career-seed=` first offer is the start port's, which has no biome, so none can convert: `CareerTrainDefenceTests` rolls every pinned seed's board at a chance of 1 and gets `FirstOffer` back. `CareerSorties.CanFly(chapter, TrainDefence)` is true on a chapter some railed biome borrows (C2), false on C3 (the islands'), so `CareerGeneratedWorldsTests`' four 200-day boards hold it on the plains, desert and appalachia and not on the islands. `SiteCatalogue.Train` (set by `GeneratedSites.From` on a railed grid) turns a contract seed into a `TrainRun` (`Train.Run`: `Train.Route`'s pair and each end on the formation), which `MissionGenerator` carries as `MissionSpec.Train` under the raid's two waves at the run's start. A run lasts at most `CareerTunes.TrainRunMostMinutes` (8) at `Train.Speed`, 7.2 km: `Train.Run` moves a longer route's start along the main track to that far before its end, which stays a line end or siding, so the train starts already under way and C21's `TrainWorlds` table is unchanged. A route under `TrainRunLeastMinutes` (4) runs as it is, down to `Train.ShortestRoute`'s 3 km (3.3 minutes); raising `ShortestRoute` to 3.6 km instead would change which worlds qualify. **The train is an `ObjectiveKind` of its own, `TrainSafe`**: met by the train's arrival or, as `EscortHull` is, by every raider down (both waves, an empty opposition not counting), with the locomotive alive; `EscortHull`'s clock does not apply. `Site.PlaceTargets` spawns the train (`Train.Spawn`, consist and speed B11's) with every car's pool on the player's team (`ClientTrain`), and `Site.TrainState` is what the director reads, so a unit test with no engine sets its own. The director steps the raiders through `Opposition.StepRaiders`, which hands each the nearest live car after a pursuer (`ZvzBotObjective.Pick` over the cars as parts), gates the gang's rounds off the cars (`Site.GateSiteFire`), and loses the sortie (`HullLost`, "THE TRAIN IS LOST") the step the locomotive is dead or no train built. The raiders fly their stock fit with `Train.BiasPattern` as a ground defence's do with the site's. Every C24 switch is handled for this job: briefing lines with the run's km and minutes, title, primary and objective, the briefing chart's pin at the run's end, the fee factor, no finish-time bonus, no ambush or double-cross, the defence jobs' pirate target and rival nation (`Factions`), `TrainDefence` beside `Escort` in every faction offering it (`career_factions.json`: the corporations, the security companies and the nations), and the prose (`career_prose.py` gained the job; its five cells written by the generator). TUNE `TrainDefenceChance` 0.05, `TrainRunMostMinutes` 8 and `TrainRunLeastMinutes` 4 (the user's 4 to 8 minutes); a railed port's drawn jobs each take about 8 % of its offers (nine jobs over what recon, smuggling, rescue and the air race leave), so 5 % shows the job without making it common. Co-op is not built; see the report. Files: `ContractBoard.cs`, `CareerTunes.cs`, `CareerSorties.cs`, `MissionGenerator.cs`, `MissionSpec.cs`, `SiteCatalogue.cs`, `GeneratedSites.cs`, `Train.cs`, `Site.cs`, `Opposition.cs`, `CareerDirector.cs`, `CareerBriefing.cs`, `ContractModifiers.cs`, `Factions.cs`, `CareerSortiePages.cs`, the career data, `CareerSuites.cs` (`career-train-defence`, release tier), `CareerTrainDefenceTests`.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** A client's train runs its route under raider attack; the job is won if it arrives and
lost if it is destroyed.

**Evidence (confidence: traced).** The analogue is `JobType.Escort` (a client zeppelin on a route,
`ContractBoard.cs:36-38`): `MissionGenerator.Generate` builds two raider waves with `Raid`
(`:905-936`) and `Objectives = EscortHull` (`:215-217`); the director loses on the client hull
(`CareerDirector.cs:1009-1014`) and `Finish` writes `SortieResult.HullLost` (`:1195-1300`). The
GroundDefence raiders' gunner rating (`Opposition.cs:599-611`) is the pattern for raiders that
attack a ground target. A job appended after `Rescue` is never drawn by `JobOf` (`ContractBoard.cs:280-306`)
and reaches the board only through a conversion stream (`:158-176`, chain `:307-312`, air-race
exclusion `:320`). Every place a new `JobType` member must be handled is listed in C24.

**Approach.** Append `TrainDefence` to `JobType`. Convert offers on its own stream, gated on C21 and
`CareerSorties.CanFly`. Carry the rail on the `SiteCatalogue` (built in `GeneratedSites.From`,
which already reads `grid.Lines?.Rail` at `:201-216`) and the train's route on `MissionSpec` beside
`Client`. ~~TODO: the conversion chance~~ (answered under Landed: `TrainDefenceChance` 0.05). ~~TODO: an `ObjectiveKind` of its own or `EscortHull`'s rule~~ (answered under Landed: its own, `TrainSafe`).

**Model recommendation.** High: many files, and the pinned-seed rule.

**Verify.** The pinned-seed tests: `CareerRescueTests.cs:23-69`'s pattern (every other offer rolls as
before with the chance at 0; every pinned seed keeps its first offer's job), and
`CareerFactionsTests.cs:176-193` (job, threat, seed). A `career-train-defence` suite in
`CareerSuites.cs` as `career-escort` (`:1534-1549`).

**⚠ Traps.** A new stream must leave every pinned seed's first offer unconverted;
`RescueStream` was renamed until it did. `CareerRescueTests.cs:54` counts open offers as
`Job is not (Recon or Smuggling)`; place the new conversion after Rescue in the chain or update it.
`CareerGeneratedWorldsTests.cs:88/129/189/262` require every job `CanFly` allows to appear on each
biome's board within 200 days, and `CareerSuites.cs:1777` flies every job on the islands and the
desert; the islands have no rail, so `CanFly` must say no there.

## C23 ☑ The attack-train job

**Landed.** `JobType.TrainAttack`, appended after `TrainDefence`. It converts an own or neighbour offer the train defence leaves at `CareerTunes.TrainAttackChance` on `ContractBoard.TrainAttackStream` (`"board-train-attack"`), gated as C22 is (`TrainWorlds.WorldsOf(port.Biome)`, `CareerSorties.CanFly`), and flies one of the biome's train worlds through `WorldOf`; no air race takes it. The start port has no biome, so every pinned `--career-seed=` first offer keeps its job, threat and seed (`CareerTrainAttackTests` at a chance of 1). By the user's rulings (decisions 6 and 7): `MissionGenerator.TrainAttack` is the zeppelin assault's `Escorted` template, now taking a centre and a cost, on the start of the contract's `TrainRun` (C22's capped run, 4 to 8 minutes): its escort ring at `DefenderRing`, the escort floor of threat plus `MinHullEscortOverThreat` and the reserve, with `FlakBatteryValue` off the budget for the gun the train carries. The assault's draws are unchanged. One primary, the new `ObjectiveKind.StopTrain`, met as the locomotive dies (`Train.Stopped`); the director loses the sortie, "THE TRAIN GETS THROUGH", unpaid and without `HullLost`, the step the train arrives or when no train built. `Site.PlaceTrain` spawns it as `EnemyTrain`, every car on the enemy team and so in the gang's structure list, its rounds not gated. The flak gun rides the roof of `Train.GunCar` (the boxcar): a holder under the car's root at its footprint's top, holding the biome's own battery (`Profile.Sortie.Battery`, appalachia's `flak_pit`, through `SupplyDump.Battery`) or ours (`FlakBattery.Build`), adopted and woken on the enemy team as a strike's flak. **A battery moves as a child of a moving car with no change to the turret code**: `TurretController` reads its yaw base from the parent's global basis each step, and a world emplacement's `PlatformVelocity` is the decoded moving-platform estimate (its own position differenced per step), which its lead and the aim candidates use. The gun's platform for its own rounds is its holder (`PlatformOf` takes the site's parent), so its rounds are not owned by the car under it. Destroying a car other than the locomotive pays nothing: a cargo raid's spoils need a prize and a boarding, which a train has neither of, so it stays out. Every C24 switch is handled: briefing lines (the run's km and minutes, the escort line), title "Train attack", primary and objective, the chart pin at the train's start, the fee band at 1.0 (no factor: no torpedoes are needed), the finish-time bonus and an ambush allowed as on an assault, `Factions.RivalJobs`, and `TrainAttack` in the jobs of every faction hiring a zeppelin assault or a cargo raid (the pirate gangs, the corporations, the Hollywood Knight militia and the nations; the security companies hire neither), and the prose (`career_prose.py` gained the job; its five cells written by the generator). TUNE `TrainAttackChance` 0.05, `Train.GunCar` the boxcar. Co-op is not built (as B11). Files: `ContractBoard.cs`, `CareerTunes.cs`, `CareerSorties.cs`, `MissionGenerator.cs`, `MissionSpec.cs`, `Site.cs`, `Train.cs`, `CareerDirector.cs`, `CareerBriefing.cs`, `Factions.cs`, `CareerSortiePages.cs`, the career data, `CareerSuites.cs` (`career-train-attack`, release tier), `CareerTrainAttackTests`, docs.

The escort orbits the train (decision 10): `Opposition.SpawnEnemy` gives a train attack's escort and reserve an awake `Orbit` of `DefenderRing` about the centre whose `AiNet.Trailer` rides the locomotive (`Opposition.Locomotive`, the anchored-net offset `AiNetFollower` already applies to a trailer net), so the ring moves with the train and stays where the locomotive last stood once it is freed. A generated assault's escort has no orbit or leash (its `EnemyFlight.Ring` and `Leash` are 0): it spawns awake and engages on its gunner's pick, so there is no wake rule to move, and the escort keeps it. `career-train-attack` holds the escort off the captain on a zero tether, so it flies its circle, and checks every escort within 1.5 rings of the locomotive a minute into the run. Generation is unchanged. Files: `Opposition.cs`, `CareerSuites.cs`, `docs/architecture/Session.md`.

The locomotive is marked in flight for both train jobs: `Site.Sites` lists a `TrainSite` objective key standing on the locomotive's root (its marker is the engine's mesh box, re-read every frame, so it moves with the train), on the enemy team reading "Destroy" for the attack and on the player's reading "Defend" for the defence, shown while the train runs and gone once it stops, arrives or the sortie ends; `Site.MarkTrain` selects it once for the first pane's plane, as a patrol's waypoint is. The AI-net overlay (`--debug-ainets`, F13) drew only the loaded nets, so the escort's ring, built at the spawn, was never drawn and its leashes were filtered out; it now also draws every net an AI flies that it did not load, each frame where its follower carries it (`AiNetRide`, `InspectionLabs.BuildAiNetsOverlay`'s `CollectRides`). `career-train-attack` and `career-train-defence` check the marker on the moving locomotive, selected, and gone at the ending; the attack suite notes the escort's distance to the locomotive every 10 s of its minute. Files: `Site.cs`, `CareerDirector.cs`, `AiNetsOverlay.cs`, `InspectionLabs.cs`, `CareerSuites.cs`, docs.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**


**Goal.** An enemy train runs its route under escort or flak; the job is won by stopping or
destroying it before the end of its route.

**Evidence (confidence: traced).** The analogue is `JobType.ZeppelinAssault`: `MissionGenerator.Escorted`
(`:700-735`) builds the escort ring and buys the hull's value out of the budget; the objective is
`DestroyZeppelin` (`Site.IsMet`, `Site.cs:387-403`). Flak is a `TargetPlacement(FlakPrefab, …)`
bought out of the budget (Strike `:1204`); the ridge-and-valley biome names its own battery in its
profile's `sortie` group (`Site.PlaceBattery`, `:872-898`), elsewhere `FlakBattery.Build`.

**Approach.** Append `TrainAttack`, on its own stream as C22. Won when the locomotive is dead or the
train stopped before its end. ~~TODO: escort, flak or both~~ (answered under Landed: both, decision 6; the flak rides the boxcar).

**Model recommendation.** High.

**Verify.** As C22: the pinned-seed tests and a `career-train-attack` suite as
`career-zeppelin-assault` (`CareerSuites.cs:1382-1400`).

## C24 ☑ The jobs' briefing, prose, factions and UI

**Landed.** Every `switch`, `is JobType.` and `== JobType.` over the enum in `CSVM/src` handles `TrainDefence` and `TrainAttack` on purpose; C22 and C23 had reached every place but one comment. The default arms that take them read right: no prize, boarding or capture (`CaptureInsteadOfDestroy`, `CodeBreakingJobs`, `CivilianJobs`: a train is armed and nothing is robbed, so neither job breaks a Loyal hand's code nor counts as a civilian job; heat comes from the target faction as on an assault), no gasbag bonus (`NoTransportLost`), no loop (`WithLoop`), the default fee and pay (`CareerState`, the debrief's fee and bonus rows), third parties as on every job, and no rival take (`Rivals.Take` skips a generated world's offer). The debrief, contracts list and sortie pages name both jobs through `CareerBriefing.Title`, `Primary` and `Objective`, and the chart pins through `CareerSortiePages.Sites`. The scenario editor offers neither job (`Scenario.Jobs`, whose comment now says why: a train runs only on a listed world), so `ScenarioMission` and `UniqueContracts` never see one. Which factions offer them (`career_factions.json`): a train defence the corporations, the security companies and the nations, each with a train of its own or a client's to guard; a train attack the pirate gangs, the corporations, the Hollywood Knight militia and the nations. A train defence's target is a pirate gang where the employer has one; a train attack's is any enemy of the employer, so a pirate gang's train can be the target, as a gang's zeppelin is on an assault. Files: `Scenario.cs`.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** Both jobs read right everywhere a job is named, and every switch over `JobType` handles
them.

**Evidence (confidence: traced).** The places a new member must reach: `CareerSorties.CanFly`
(`:137-143`); `MissionGenerator` (`Generate` `:201-224`, default Strike; `IsRaid` `:309`; `WithLoop`
`:461/475/487`; `ClearSpawns` `:248`; guards `:360/376/500/557`); `CareerBriefing` (`:44-79`,
`Title` `:144`, `Primary` `:173`, `Objective` `:188`); `CareerDirector` (flags `:246-268`,
`Raid`/`Guarding` `:346-349`, `Begin` `:750`, loss checks `:951-1023`, facts `:1165`); `Opposition`
(`:124`, `:558`, `:580`, `:602-611`, `:776`); `Site` (`:181`, `:184`, `:193`, `:329-383`, `:387`);
`CareerTunes` (`FeeFactor` `:1528-1537`, `BonusJobs` `:383-388`, `BonusSuits` `:1587-1590`,
`CodeBreakingJobs` `:139`, `CivilianJobs` `:1366`); `ContractModifiers` (`:183`, `:229`);
`Factions` (`RivalJobs` `:49-51`, `:182`); `Heat` (`:40-91`); `Jobs` (`:107-111`, `:289`);
`Scenario` (`:111-114`, `:130`); `ScenarioMission` (`:64-65`, `:102`, `:188`); `UniqueContracts`
(`:34-39`); `Rivals` (`:260`, `:518`); `Articles` (`:85`); `Pickup` (`:171`); UI
`CareerDebriefPage.cs:85-170`, `CareerSortiePages.cs:356,417`, `CareerContractsContent.cs:49,126`,
`CareerPoseAid.cs`; data `career_prose.json` (generator `CSVM/data/career_prose.py`) and
`career_factions.json`. Tests that enumerate `JobType`: `CareerProseTests.cs:54` (story and tail for
every job and faction kind), `CareerSpawnRulesTests.cs:24`, `CareerSmugglingTests.cs:91`,
`CareerLegendsTests.cs:55`, `CareerNationRivalsTests.cs:107`. These line numbers are from one read
of main at 8a57169bb; re-find each before editing.

**Approach.** Handle each place in the commit that adds the member it concerns (C22 or C23); this
item is the sweep that nothing was missed, plus the prose. ~~TODO: which factions offer train jobs~~ (answered under Landed).

**Model recommendation.** Medium.

**Verify.** The unit tests above, green.

# Wave D, close-out

## D31 ☑ File the train-rescue issue

**Goal.** A `backlog` issue for a rescue job whose pickup is a train (decision 3).

**Approach.** The body names the campaign's two train pickups and their animations as the thing to
reuse, or the choice to build a version of our own, and #473's rescue job as the base. The two are CM07's rope-ladder
pickup off the caboose (`train_on_track` calling `pickup_timing`) and CM16's armoured-car pickup
off `train01`.

**Landed.** Filed as #604.

**Model recommendation.** Medium.

**Verify.** The issue exists and #496's close comment names it.

## D32 ☐ Owed checks and closing #496

**Goal.** #496 closes with its "Done when" met.

**Approach.** The at-the-controls checks owed by A1, A2, B11, C22 and C23 run as one batch at the end.
C22 and C23 are flown with `--career-seed=1 --career-job=train-defence` (or `train-attack`) on
`--stage=generated:appalachia,1`, the flag `--career-job=` turning the seed's first offer into the train job.
Then close #496 through the `close-backlog-item` skill, naming #499
for the rolling stock's moving parts.

**Model recommendation.** Medium.

**Verify.** #496's three "Done when" lines, each with its evidence in the closing commit.
