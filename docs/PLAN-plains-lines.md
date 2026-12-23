# Plains lines: a river through the breaks, roads that connect

**ACTIVE PLAN** (written 2026-12-22). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan finishes issue #452 for the generated Plains. A world with breaks gets a wide sandy river
down their floor. The section-line tracks cross the rail and, on some lines, the breaks. The route
between the grain towns becomes a wider graded road that crosses the river on a timber trestle.
Missions may name the bridge, and a patrol may follow the river.

#452 was re-verified open on 2026-12-22 against the issue and the code. Its text is out of date in
one point: it lists the section-line tracks as missing, and the survey grid already draws them. What
is missing is their connection. The rail line it asks for also exists (`rail_route` `open`), and
trains run on it (#496).

Out of scope: truck convoys and a convoy raid (an issue of their own), rivers or roads for the desert
and the islands, the stone farm kit on the Plains (#613), and hand-designed set pieces (#439).

## Milestone goal

- Every Plains world with breaks has a river that runs from one map edge to the other and never
  flows uphill.
- Every section track that meets the rail crosses it.
- All grain towns of a world stand on one connected road network, and the road between them can be
  told from a farm track at 600 m.
- The town road crosses the river on a trestle bridge. Other tracks ford it.
- A strike can name the bridge, and a patrol can fly down the river.

**Nothing drives on the roads.** Convoys need vehicle models, movement along a road, co-op sync and a
job of their own, which is about a plan's worth of work.

## Decisions (2026-12-22)

| # | Question | Decision |
|---|---|---|
| 1 | What does the roads part build? | **Fixed gaps and a town road.** Level crossings, ways through the breaks, and a wider graded road between the grain towns with a picture of its own |
| 2 | What does the river look like? | **A wide sandy river**, as the Canadian or the Cimarron: a pale sand bed about 60 to 120 m across, one or two shallow channels winding between sandbars |
| 3 | How does a road cross it? | **The town road on a long, low timber trestle**, usually one or two a world. Ordinary tracks ford it |
| 4 | How much do missions use? | **The bridge as a landmark and strike site, and a river patrol.** Truck convoys get an issue of their own |
| 5 | May existing Plains seeds change? | **Yes.** The author has not been asked in so many words; this is the precedent of #613 and of every biome plan. A world without breaks keeps its ground and its settlements, and changes only in its roads |

## ⚠ Read this before implementing anything

| # | The wrong claim | How it died |
|---|---|---|
| 1 | The Plains have no roads, since their `roads` block is all 0 | The survey grid lays 167 to 242 km of track a world on quad edges (`Grid.LayFields`). The `roads` block is the curved-road module alone |
| 2 | A river can follow the breaks' floor as it stands | The floor follows the swell. Water that never rises downstream would cut a trench 18 to 81 m deep in all 15 worlds measured |
| 3 | The breaks run from edge to edge | The hold round a pinned set piece fills them in, in 4 of 15 worlds (seeds 1, 6, 7, 9), for 0.4 to 2.2 km |

| Confidence | Items | What that means for you |
|---|---|---|
| **Traced to an exact mechanism in code, with the data that proves it** | A1, A2, A4, B11 | Confirm the trace, then implement |
| **Direction sound, magnitude a judgement call** | A3, B12, B13, B14, C21 | The *what* is settled. Widths, shares and colours are TUNE and the author's to judge |

**⚠ Worktree hazard.** `git stash` is repo-global and shared across worktrees, never use it in a
worktree session here; use a local commit or a file copy.

## What the data actually ships

Measured on the solved worlds of Plains seeds 1 to 24.

| Fact | Value |
|---|---|
| Worlds with breaks | 15 of 24 (`breaks.seed_share` 0.7) |
| Worlds with a rail | 19 of 24 |
| Worlds whose towns all stand on one track network | 5 of 24 (seeds 2, 5, 17, 22, 24) |
| Separate track networks a world | 1 to 17 |
| Gaps at the rail | 8 to 12 a railed world, median 384 to 448 m, one world 1,408 m |
| Section-line metres with no track in the breaks | 15 to 33 km a world with breaks |
| Breaks' floor, lowest to highest along its middle | 21 to 100 m apart |
| Rail over the breaks' floor | 4 of 15 worlds (seeds 1, 7, 13, 14) |
| Section lines that meet the breaks' floor | 9 to 15 a world |
| Deepest cut or fill of a road held to 12 % on them | 0 to 30 m, about 10 m on the median line |

The census code is in `.scratch/census/` of the plan's worktree, and the pictures of worlds 1 and 7
before the plan in `.scratch/shots1/` and `.scratch/shots7/`.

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

Two rules of this plan:

- **Shared machinery.** Every feature is a profile group or key any biome can turn on, inert at 0
  elsewhere, with no biome named in code (`docs/generated-biomes.md`, "Adding a shared feature"). The
  desert's, the islands' and Appalachia's worlds must not move.
- **The author judges every look** on a montage at flying height, with Rich on and off, before the
  item lands on main.

## Checklist

Statuses: ☐ open · ◐ in progress · ☑ done · ❌ closed/disproven. **Keep this in sync as items land.**

### Wave A, the river

1. ☑ The breaks drain: a floor that falls one way, clear of the airfield
2. ☑ A river down the breaks' floor
3. ☑ The sandy bed: bars, shallow channels, its own pictures
4. ☑ The rail bridges the river

### Wave B, the roads

11. ☑ Level crossings: every section track crosses the rail
12. ☑ The town road: one wider graded road joining the grain towns
13. ☑ Ways through the breaks, and fords
14. ☑ The timber trestle bridge

### Wave C, use and close

21. ☑ The bridge as a landmark and strike site, and a river patrol
22. ◐ Steam Deck cost, the look round, the guide, close

## Dependency and parallelism notes

A1 → A2 → A3 is a chain, and A4 needs A2. B11 needs nothing and can run beside wave A. B12 needs B11,
B13 needs A2 and B12, and B14 needs B13. The bridge's model in B14 can be built early, since it touches only
`data/generated_models/`. C21 needs B14, and C22 comes last.

File contention: A1, A2, B11 and B13 all edit `GeneratedWorld.cs`. A2 and A4 share `GeneratedLines.cs`. Run
B11 in parallel with A1 only if it keeps to the survey section of `GeneratedWorld.cs` and a new file of its own.

The `plan-weather` branch adds one key to each biome profile and edits `BiomeProfile.cs`. Whichever
lands second merges those by hand.

---

# Wave A, the river

## A1 ☑ The breaks drain: a floor that falls one way, clear of the airfield

**Landed.** `Grid.PlanBreaks` draws the breaks' course again (hash layers 331 to 333, up to 256 draws)
until floor and walls clear every held box's fade, and keeps the first draw where it already does. The
floor is a level of its own that falls `breaks.floor_fall` (0.001) from edge to edge, level in the border
block. `BreaksAt` is the share of the way down to it. `Grid.BreaksMiddle` lists the middle downstream
with the floor's height, which is what A2 lays the river on. A mesa's talus stops halfway down the
walls, where it could otherwise dam the floor.

**Verified.** `GeneratedBreaksTests` over seeds 1 to 24. The floor falls 12 to 16 m over 14 to 19 km. The
least depth, against the plain 900 m to each side, is 17 to 55 m, under 25 m on seeds 1, 6, 9, 11, 13
and 18 for short stretches; the median is 36 to 82 m. Every other biome's worlds and the Plains' worlds without
breaks are byte-identical (seeds 1 to 6). 19 of 24 worlds keep a rail, as before.

**Original approach (kept for reference).**

**Goal.** Along the breaks' middle the floor falls gently from one map edge to the other, and no
pinned set piece interrupts it.

**Evidence (confidence: traced).** The breaks subtract `BreaksAt * depth` from a ground that already
carries the swell (`GeneratedWorld.cs`, the height loop after `_breaks` is drawn, about line 3006),
so the floor rises and falls with it. `Hold` then fades the cut round each held box, which fills the
draw in on seeds 1, 6, 7 and 9. `GeneratedLines.Fall` is the precedent: under a river it takes
the swell out of the valley and puts a constant fall in its place.

**Approach.** Inside the breaks' floor and walls, blend the ground from the swell to a level that
falls along the draw's length by a new key, `breaks.floor_fall`, the blend following `BreaksAt` so the
rim keeps its height. Draw the breaks' point and direction again, on further hash layers, until the
floor band clears every held box, and keep the first draw where it already does. Choose the side it
falls to so the regrade moves the least ground.

**Model recommendation.** High. It changes the shape of a signed-off landform.

**Verify.** A unit test over seeds 1 to 24: along the middle, no point rises more than 1 m over any
point upstream, and no held box lies in the band. Seeds without breaks keep their heights exactly.
A montage of the breaks on seeds 1, 7 and 15 beside today's.

**⚠ Traps.**
- The rim is where fields and farms stand. A blend that reaches past `band_metres` moves them.
- The depth under the rim now varies along the draw. If a stretch gets shallower than about 25 m it no
  longer reads as breaks, so report the least depth per seed.
- The border block mirrors the map's edge. The floor must be level there, or the river meets its image in a step.
- The butte and the mesas are placed by `BreaksAt`, so a moved draw moves them.

## A2 ☑ A river down the breaks' floor

**Landed.** `GeneratedLines.PlanBreaksRiver` lays the course as the author asked, like a spline river in a level editor:
control points on alternate sides of the floor, each with a width, joined by Bezier curves. The profile's key is
`lines.river_source` (`ridges` or `breaks`). `BiomeProfile.Parse` refuses `breaks` with no `breaks.seed_share` or with a rail on
the river route. The bed is carved before the open rail is planned, and a world with breaks keeps its river when it rolls no rail.

**Verified.** `GeneratedBreaksRiverTests` over seeds 1 to 40: 26 worlds with breaks, 26 rivers, each from mirror to mirror and
16 to 25 km long, falling 11 to 16 m and never rising. No field, pad or settlement stands on a bed. The desert, the
islands and Appalachia are byte-identical on seeds 1 to 6, meshes included.

**Original approach (kept for reference).**

**Goal.** Every world with breaks has a river along their floor, with water, a bed and colliders.

**Evidence (confidence: traced).** Three places tie a river to a ridge field.
`GeneratedLines.Plan` returns a river only with `parallel_ridges`, and on the `open` rail route it
plans no water at all. `GeneratedLines.Carve` returns after the rail on that route. `PlanRiver` reads
the ridge field throughout. The rest does not: `Settle`, `Cut`, `Index`, `AddBed`, `WaterAt` and
`Fold` work from a course's points, and `Fold` already has a branch for no ridges.

**Approach.** Add a second planner beside `PlanRiver` that lays the course along the breaks' middle,
swinging within the floor (`floor_metres`), its width from `width_min`, `width_max` and `width_swing`.
It carves before the open rail is planned. Name the source of a river in the profile (`lines.river_route`,
`ridges` or `breaks`), and let `BiomeProfile.Parse` refuse `breaks` where `breaks.seed_share` is 0.
A world with breaks and no rail still needs the line layer, so its roll no longer hangs on `rail_share`
alone. The course draws on hash layers of its own.

**Model recommendation.** High. It is the line layer's first course with no ridges.

**Verify.** Unit tests on seeds 1 to 24: the water never rises downstream, the river runs from mirror to
mirror, no field, farm, town or pad lies on its bed, and a world without breaks is unchanged. Then the
world hash of seeds 1 to 10 of the desert, the islands and Appalachia, before and after. Fly it once and
hit the water.

**⚠ Traps.**
- `GeneratedLines.Reach` grows with the width keys and sizes the index. The Plains' are 0 today.
- `SettleClear` reads carved ground, so a bed that reaches out of the breaks would drop fields.
- `Grid.Bed` (the dry washes) also cuts this ground. A wash that meets the river should run into it.
- `farms.lines` `rivers` and the forest's cut-overs ask for rivers by `parallel_ridges`. Leave their
  refusals alone; no biome needs them here.

## A3 ☑ The sandy bed: bars, shallow channels, its own pictures

**Landed.** `river_sand` and `river_sand_edge` (`plains_ground.py`, a group of its own, so the other pictures keep their bytes).
The bars could not split the water, so `lines.braid_share` lets the ribbon carry one thread or two
(`GeneratedWater.Threads`). The bed is 56 to 119 m wide, and about a third of it is wet.

Under a low sun the water mirrors the sky's dome (`GeneratedWater.MirrorLowSun`), since the horizon's colour alone is the
sand's and made it read as a dirt track.

**Verified.** The author passed the montage by day and asked for the dusk change. By night and at dawn it reads as water too.

**Original approach (kept for reference).**

**Goal.** From 100 to 600 m the river reads as a wide sand bed with one or two shallow channels
between bars.

**Evidence (confidence: direction-sound).** `GeneratedWater` already draws bars and a shelf from
`bar_share` and `shelf_share`, and its ribbon carries the line's frame. The bed and bank pictures come
from `bed_texture` and `bank_texture`, which `appalachia_ground.py`'s `gravel` writes for
Appalachia. Whether the bars can stand wide enough to split the water in two is untested.

**Approach.** Write a pale sand bed and its fraying edge in `plains_ground.py`, with names that carry no
biome. Tune the water group for shallow, slow, tan water. If bars at the shader's limit do not braid
the channel, let the ribbon carry a second channel as a key. Show the montage before going further.

**Model recommendation.** High. The look is the item.

**Verify.** A montage on seeds 1, 7 and 15 at 60, 200 and 600 m, by day and at dusk, Rich on and off and
Original graphics. The author's verdict closes it.

**⚠ Traps.**
- A natural edge that follows the 64 m quads shows as squares. The bed's edge follows the course and a noise.
- Shallow water over pale sand can wash out under Enhanced's reflections at a low sun.
- New noise in a ground recipe runs on its own generator, or the other pictures change their bytes.

## A4 ☑ The rail bridges the river

**Landed.** `GeneratedLines.Wash` gives the open route the river as a wash to bridge. A line 25 m over the floor crosses on a
viaduct. A lower one crosses on a girder trestle that runs on until the bank is within 8 m of the rail, since a fill that high ended in a
bare vertical face at the bridge.

**Verified.** Over seeds 1 to 40 the rail meets the river on seeds 1 and 38 on a trestle and on 5, 11, 13 and 14 on a viaduct.
No earthwork stands in the water, and 32 worlds keep a rail, as before.

**Original approach (kept for reference).**

**Goal.** Where the rail crosses the breaks, it crosses the river on a bridge or a viaduct, and its
earthwork never dams the water.

**Evidence (confidence: traced).** The open route knows dry washes (`RailRoute.WashBed`) and deep
ground (`SpanDepth`), and no water (`GeneratedRail.PlanOpen`). Over seeds 1 to 40 it meets the breaks'
floor on seven: on spans on seeds 5, 11, 13 and 14, and on a bank up to 24 m high that dams it on seeds 1, 32 and 38. The river route has the parts: `WaterGuard` keeps its earthwork off a line, and
`SetPieceKit.Viaduct` takes a water height.

**Approach.** Treat the river's bed as a wash with a higher cost, so the route prefers a square
crossing, and give the plan the water's width. A shallow crossing takes the girder bridge in whole spans, a
deep one the viaduct, its piers fitted over the water as the river route fits them.

**Model recommendation.** High.

**Verify.** `GeneratedOpenRailTests` and `RailedWorldSweepTests` stay green. A new test over seeds 1 to
40: no rail earthwork stands in the water, and the count of worlds with a rail is within two of
today's. Run a train over a crossing (`--debug-train`).

**⚠ Traps.**
- A crossing the plan refuses lays no rail, which silently takes the train jobs from that world.
- The rail is planned after A1 moves the ground, so its route changes on worlds with breaks.

# Wave B, the roads

## B11 ☑ Level crossings: every section track crosses the rail

**Landed.** `GeneratedCrossings` holds the rule for a legal crossing, which `GeneratedCamps` asks too, and lays
a road over each gap the rail alone leaves in a survey line. `Grid.Roads` is the roads' own place in the
grid; B12 and B13 add theirs to it. A road crosses straight where the rail lies within 6 degrees of square,
else it turns, else it runs beside the rail to the nearest legal crossing within 400 m.

**Verified.** `GeneratedCrossingsTests` on the railed worlds of seeds 1 to 8. Over seeds 1 to 24, with A1's breaks,
186 roads join tracks at both ends, and 13 worlds have all their towns on one network, against 4 without the
roads. Every other biome's worlds are byte-identical.

**Left open.** The ballast is drawn unbroken over the road, so from about 10 m up the road stops at it on both
sides. A gap stays where rock, breaks or the grid's edge also lie in it, where the ground is steeper than
`fields.track_slope`, or where a siding fills the reach. `Road.Pieces` draws a road's last sample at twice its width; only the
crossings' ribbons are put right, since Appalachia's roads hold it.

**Original approach (kept for reference).**

**Goal.** A track that reaches the rail runs on over it and joins the track on the other side.

**Evidence (confidence: traced).** `LayFields` lays a track only where `SettleClear` passes on both
sides, and `SettleClear` refuses a quad within 0.71 of its size of the rail's earthwork, on a 64 m
grid. That leaves about 200 m each side. `GeneratedCamps` already plans a road square over a rail on the
formation's level (`Flat`, `RailSide`), and `GeneratedRoads` draws the ribbon as plots the ground mesh cuts.

**Approach.** For each section line the rail cuts, build a small `GeneratedRoads.Network` from track end
to track end: straight along the line, turning to cross the rail square, and back. Give it the track's
picture and width, so nothing shows where the two meet. Move the crossing rule out of
`GeneratedCamps` so both use one. Where the rail runs near-parallel to a line for more than about 600 m,
one crossing at the better end is enough.

**Model recommendation.** Medium.

**Verify.** A unit test over seeds 1 to 24: every rail gap of a section line is joined, each crossing meets the
rail within 10 degrees of square, and no crossing lies on a siding, a span or a portal. A shot of seed 7's gap at
(-9536, -5856) beside `rail7.png`.

**⚠ Traps.**
- Plots live in `Grid.Farms` today, and the Plains lay no valley farms. Roads need a place of their
  own in the grid, which the mesh, the map, the plants and the lamps then read.
- The formation stands above or below the ground. The road needs a ramp on both sides, or the track
  ends at a step.
- The telegraph poles stand along the rail. Keep one from standing in the road.

## B12 ☑ The town road: one wider graded road joining the grain towns

**Landed.** `GeneratedTownRoads` picks the cheapest tree over the tracks and crossings that joins the towns, a turn and
a crossing costing extra. `fields.town_road` names its picture: 9 m of gravel between grass ditches, 14 m in all. In a
town the ditches stop, because the stores stand 6 m from the street's middle, and the lamps stay by the gravel. A gravel
junction covers the ditches where the road bends or a track meets it. Every reader of a track's width reads the road's
(`Grid.TrackHalfAt`). Under Rich, bushes keep off every track and road. Each town also has side streets, so that every
building has a street at its door, and the gravel covers all its built-up streets.

**Verified.** `GeneratedTownRoadsTests` on seeds 1 to 24: towns that tracks join are joined by the road, all of them on
every world with no breaks, with no loop and no end away from a town. Every door in every town opens on a track or a
street, no street touches a wall, and no lamp or tree stands in one. Pictures of worlds 3, 5, 6, 7, 16 and 23. Every
other biome's worlds are byte-identical on seeds 1 to 6.

**Left open.** In Original graphics a bush can stand on a road, since the original stamps are never thinned.

**Original approach (kept for reference).**

**Goal.** From a grain town a wider road leads along the section lines to the next, and it can be
told from a farm track from the air.

**Evidence (confidence: direction-sound).** Towns stand on section crossings (`GeneratedSettlements.Lay`),
so a route between two towns can follow section lines all the way. In 11 of 24 worlds the tracks and
crossings do not join all the towns, and all eleven have breaks.

**Approach.** Find the cheapest tree over the section grid that joins the towns, a crossing of the rail
or the river costing extra, so the route takes few of each. Draw it with a new picture, a crowned gravel
road about 9 m wide between shallow ditches, in place of the track on those sides. `TrackPicture` allows one
picture for tracks and roads, so the town road gets a key of its own.

**Model recommendation.** Medium for the network, high for the picture.

**Verify.** A unit test: all towns of seeds 1 to 24 stand on one network once B13 lands, and until then on every
seed without breaks. A montage at 100, 300 and 600 m for the author.

**⚠ Traps.**
- Farm lanes and the towns' street meet the track's width. A wider road needs its junctions drawn again.
- The town's street lamps stand 5 m off the street's middle, in the ditch of a 9 m road.
- Everything that keeps off a track keeps off by the track's width (`TrackNear`, belts, fences).

## B13 ☑ Ways through the breaks, and fords

**Landed.** `GeneratedDescents` opens the cheapest third of the section lines that cross the breaks
(`breaks.crossing_share` 0.34), two to four a world and never two next to each other, at 12 % at most
(`breaks.crossing_grade`). Each is graded into the ground before the fields and the towns are laid, so the tracks, the
town road and the settlements find it there. The town road needed no line of its own: one network joins the towns on
every seed from 1 to 40. A track's ruts cross the river's bars and pass under its water. A track that met a cutting's or a
fill's side runs on to the descent.

**Verified.** `GeneratedDescentsTests` on seeds 1 to 24 (grade, side slopes, tracks, fords, bed level) and
`GeneratedTownRoadsTests` (one network a world). On seeds 1 to 40, a world with no breaks keeps every ground corner and
every settlement. Montages of seeds 5, 7 and 15.

**Left open.** A ford is as deep as the river's bed, 1.6 m, against the 0.6 m asked for below. The bed is flat at that depth
and must keep its level, and nothing drives there. The town road crosses on B14's trestle. The deepest breaks (80 m) take a
cut or fill of up to 40 m. Three side tracks on seeds 15 and 21 stop short of a descent, where the wall itself is too
steep. The author's word on the look is owed.

**Original approach (kept for reference).**

**Goal.** The town road and about one section track in three go down through the breaks, over the floor
and up the other side.

**Evidence (confidence: direction-sound).** Every section line that meets the floor can be held to a
12 % grade with a cut or fill of at most 30 m, and the median line needs about 10 m. The cheapest third of
the lines needs 12 m or less on 13 of the 15 worlds with breaks. `track_slope` (0.15) and the carve rule in `SettleClear`
stop the tracks today.

**Approach.** Rank the section lines over the draw by their earthwork and open the cheapest share
(`breaks.crossing_share`), never two next to each other, plus whatever the town road needs. Grade the ground
to the road's profile as `GeneratedRail.Grade` does, with cut slopes in the breaks' earth. A track fords the
river: it runs under the water at the bed's level, and the water's surface covers it.

**Model recommendation.** High. It cuts a landform the author signed off.

**Verify.** The one-network test of B12 on every seed. A test that no road is steeper than its grade key and no ford deeper
than 0.6 m. A montage of a descent on seeds 7 and 15, whose breaks are 80 m deep.

**⚠ Traps.**
- The mesh is 64 m, and a cut narrower than a quad does not show or shows as facets. The rail's `rail_core`
  and `rail_ease` are the sizes that work.
- The river's bed must keep its level where a road crosses. Grade the road to the bed, never the bed to the road.

## B14 ☑ The timber trestle bridge

**Landed.** `GeneratedTrestles` stands a timber trestle at each ford that is all town road: a level deck 4 m over the water and
a ramp down to the ground at each end, 230 to 330 m long. It is made of two models, a bay and a ramp section, each
with a far stand-in and a wreck, 40 hit points in the timber class. The ground is cut at the feet, and no road picture runs under
the deck. The river's bank picture closes to whole sand at the bed, which had shown a hard edge.

**Verified.** `GeneratedTrestlesTests` and `SetPieceKitTests`: the town road never lies in the river off a deck. Eleven of the
worlds 1 to 24 have a trestle. A plane flown into the deck crashes and takes one bay with it, which leaves a clean gap.
Montages of worlds 6, 14 and 15 in Enhanced and 14 in Original.

**Left open.** The author's word on the look. A bay's destruction in co-op takes the
generated buildings' path and has no test of its own.

**Original approach (kept for reference).**

**Goal.** The town road crosses the river on a long, low timber trestle a plane can be seen against and
bombs can break.

**Evidence (confidence: direction-sound).** `SetPieceKit` builds the rail viaduct from bays fitted to
ground and water, and each piece can be a destructible with a wreck and a far stand-in
(`docs/generated-biomes.md`, "The reference").

**Approach.** Model a deck bay with its bent, an end ramp and a wreck of each in `setpieces.py`, on
`model_kit`, with names that carry no biome. Lay whole bays from bank to bank, the deck about 4 m over the
water, square to the road. Hit points come from a comparable chapter destructible.

**Model recommendation.** High for the model, medium for the placement.

**Verify.** `--debug-models` at the pad first, then on two worlds. Destroy a bay and look at the gap. A plane that flies into the
deck crashes. The author judges the model.

**⚠ Traps.**
- The bed is 60 to 120 m wide plus its banks, so a bridge has about 10 bays. Count its draw calls before
  giving each bay its own material.
- In co-op a destroyed bay must match on every machine, as the generated buildings do.

# Wave C, use and close

## C21 ☑ The bridge as a landmark and strike site, and a river patrol

**Landed.** `GeneratedSites` names the trestle as a landmark with a circuit 500 m round it, and its three or four bays over the
water as a strike's site. The river's stretch round the trestle, or round the map's middle, is one more lane after every
other and a landmark, so a patrol draws it as it draws an elevator's circuit. `valley_clearance` stays 0. The
target reads "Bridge" in flight.

**Verified.** `GeneratedSettlementSitesTests` on worlds with a trestle, with a river alone and with neither. In the game on
world 1, strike seed 4 takes three bays and four flak batteries as its site, and the bays' loss meets the job's primary and
releases the reserve. Patrol seed 20 flies the river's lane.

**Left open.** Two more landmarks and one more kind of strike site move the draw on worlds with breaks, so a patrol or a strike already on
a saved Amarillo board can name another place there. Worlds without breaks keep theirs. About half the patrols fly waypoints
drawn over all lanes, as before, so those do not follow the river.

**Original approach (kept for reference).**

**Goal.** A contract can name the bridge as its target, and a patrol can fly down the river.

**Evidence (confidence: direction-sound).** `GeneratedSites` offers a viaduct as a landmark and its works
as a strike's site, but only where `valleys` is set, which needs `valley_clearance` above 0 and valley
lines. The Plains have neither.

**Approach.** Add the bridge to the landmarks with a circuit, and its bays as a site a strike names. Add
the river's course as one more lane beside the tile lanes, at `lane_clearance` over the rims. Leave
`valley_clearance` at 0. Setting it would turn every patrol of the Plains into a valley patrol.

**Model recommendation.** Medium.

**Verify.** Unit tests on the catalogue of a world with and without breaks. One probe each of a strike on the bridge
and a patrol on the river, from the Amarillo board.

**⚠ Traps.**
- New landmarks and sites change the seeded draw, so contracts already on a saved board can name
  another place. Put new entries on a stream or at an end where they move the fewest.
- The mission text needs the bridge's name in `data/text/en`.

## C22 ◐ Steam Deck cost, the look round, the guide, close

**Done.** The guide's features table, its refusals and its worked example name the roads, the ways down, the trestle and the river
patrol. `MixedBiomeTests` lays the breaks' river, two ways down, a town road and a trestle in the desert (`MixedBiomes.RiverMix`).

Every pose on the Deck stays under 16.6 ms. Median frame times in ms before the plan and with it, Steam Deck, Desktop
Mode, 1280x800, the Deck's default options, three alternating rounds for Enhanced and two for Original. Repeats differ by
0.12 at most.

| Pose | Before | With the plan |
|---|---|---|
| World 14, over the trestle's approach | 12.30 | 13.82 |
| World 14, beside the trestle | 9.48 | 12.31 |
| World 14, at the trestle's foot | 9.93 | 11.70 |
| World 14, from 550 m above | 9.61 | 11.11 |
| World 14, a leg along the road over the river | 10.07 | 11.00 |
| World 16, three towns | 10.55, 10.77, 11.43 | 10.62, 10.85, 11.47 |
| World 16, a town from afar, and a leg past it | 13.39, 11.30 | 13.47, 11.34 |
| World 14, Original, the same five | 3.07, 2.48, 2.56, 1.81, 2.70 | 3.40, 3.15, 2.84, 2.28, 2.92 |

The frustum holds about 100,000 more primitives at the river's Enhanced poses. The runs do not separate the river's share from
the trestle's.

**Open.** The author's word on the fords, the cuts and the trestle. The truck convoy issue, filed once the roads are on
main. Landing.

**Goal.** The cost is known, every look has the author's verdict, and the guide says what exists.

**Evidence (confidence: direction-sound).** The Plains' worst Deck pose is 12 ms. The river adds a flowing
surface and the roads add ground cuts.

**Approach.** Measure the Deck at the same poses before and after, in interleaved rounds. Collect the open looks
into one round. Bring `docs/generated-biomes.md` up to date (the features table, "Roads", "Rivers and creeks",
"The Plains, the worked example") and `docs/architecture/Mech3.md`. Add one mixed biome to `MixedBiomes`
that lays the breaks' river in a biome other than the Plains. File the truck convoy issue, close #452, delete this
file.

**Model recommendation.** Medium.

**Verify.** The complete `RunTests.ps1` through `Land.ps1`, under the 300 s limit, and the Deck table.

**⚠ Traps.**
- Tell the author before and after a Deck run.
- One complete battery at a time on this machine.
