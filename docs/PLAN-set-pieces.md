# Set pieces: designed places in the generated worlds

**ACTIVE PLAN** (written 2026-12-26). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan gives the generated worlds places a person designed: a dam with its lake, a cargo
harbour, a militia fort and one ruin per biome. The world's seed decides which of them a world
holds, and the career's strike, ground defence, recon and patrol jobs can name them. It carries
#439 and takes in #618, the dam. Both issues were read on 2026-12-26 and are open, and the code
agrees: `SetPieceKit.Dam` builds a dam's pieces and nothing in a world places them, and
`GeneratedSites.PinsFor` pins only the airfield, for a strike.

Towns, coal towns, camps, pirate bases and the pads on caldera floors exist already and are not
part of this plan. Ships that sail, naval guns, a hilltop fort, a fort with an owner of its own and
new job types are out of scope.

## Milestone goal

- About half of the Appalachia worlds hold a dam with its lake, its works and a creek that runs on
  to the river.
- About half of the worlds with a sea (the desert's coast worlds and the islands) hold a cargo port
  whose freighters can be sunk at their berths.
- About a third of all worlds hold a fort, and about half hold their biome's ruin.
- A strike or a ground defence can be set at the harbour, the fort or the dam's works, and a recon
  or a patrol can be sent past any piece. Such a contract always gets a world that holds the piece.
- Every share is a profile value the biome lab can tune.

**The seed alone decides what a world holds.** A contract never forces a piece into a world, so a
world is the same in every job and every game mode, and a co-op guest builds what the host built.

## Decisions (2026-12-26)

| # | Question | Decision |
|---|---|---|
| 1 | Which kinds? | **Dam, harbour, fort and landmark ruins**, at most one of each in a world |
| 2 | How does a job get its piece? | **It draws a world known to hold one**, from a tested table of seeds, as `TrainWorlds` does for the train jobs |
| 3 | What does the career do with them? | **The existing jobs name them**: strike and ground defence at the harbour, the fort or the dam's works, recon and patrol past any piece. No new job type |
| 4 | Whose models? | **Our own**, from the Blender scripts, with their own wrecks |
| 5 | Which harbour? | **A cargo port of about 2 x 2 km with ships moored**: a quay, a finger pier, warehouses, cranes, fuel tanks, and two or three freighters that can be sunk and do not sail |
| 6 | Which fort? | **A 1930s militia compound on flat ground**, 200 to 300 m across, laid as a kit in any biome: gun towers, barracks, a magazine, a radio mast, flak and machine-gun positions |
| 7 | Which ruins? | **One per biome**: an adobe mission (desert), a stone temple (islands), a burnt-out grain town (Plains), an abandoned ironworks (Appalachia) |
| 8 | How often? | **Common, not everywhere**: dam about half of Appalachia's worlds, harbour about half of the worlds with a sea, fort about a third, ruin about half |
| 9 | When is a piece hostile? | **Only when the job involves it.** A strike makes it hostile, a ground defence puts it on the player's side with its guns helping, and any other job leaves it silent scenery |
| 10 | What is hit or protected? | **The piece's own buildings**, in a strike and in a ground defence. The dam itself cannot be destroyed |
| 11 | In which order? | **Plain ground for the dam and the harbour first**, judged by the user, then shared placement and seed tables, the harbour's models, the fort, the ruins, the jobs |
| 12 | New seams? | **None.** Both ground blocks meet their neighbours on seams the biome has. If the harbour cannot, the user decides before any seam is added |
| 13 | Shipped worlds? | A seed that gains a piece changes, and its goldens are re-pinned. Race courses and saved contracts are checked first |
| 14 | Is the harbour joined to the land behind it? | **By a dirt road, not by rail** (D17), once the fort and the ruins give it somewhere to lead. A port with nothing in reach has no road |
| 15 | Landing? | The work stays on branch `set-pieces` until the user says to land it |
| 16 | What if the port's road reaches no fort or ruin? | **They move.** In a world with a harbour the fort and the ruin first look for ground the port's road reaches (D17) |

## ⚠ Read this before implementing anything

| # | The wrong claim | How it died |
|---|---|---|
| 1 | The airfield is laid after the fill by `TileSolver.Overlay` (#439's body) | It is a pin. `TileSolver.TrySolve` puts pins down before the fill. `Overlay` lays the weighted multi-cell tiles, the desert's upper mesas, and `Lay` lays the large base pad after the fill |
| 2 | A dam can stand in the valleys the generator makes | Tried and parked (branch `ap-f17`, dcb787735; #618). On the river a lake drowns the rail on every world; on a side creek 3 of seeds 1 to 40 had a site, and the valley floor there made it a 620 m long, 17 m high levee |

| Confidence | Items | What that means for you |
|---|---|---|
| **Traced to an exact mechanism in code** | B3, B5, D9, E13 | Confirm the trace, then implement. |
| **Direction sound, magnitude a judgement call** | A1, B4, C6, F16 | The *what* is settled; sizes and shares are TUNE. |
| **Leads only** | A2, C7, C8, D10, D11, D12, D17, E14, E15 | Budget for investigation. A2 may end in a disproof. |

**⚠ Worktree hazard.** `git stash` is repo-global and shared across worktrees, never use it in a
worktree session here; use a local commit or a file copy.

## What the data actually ships

| Biome | Tiles | Seams | Multi-cell tiles | Sea |
|---|---|---|---|---|
| desert | 396 | 17, among them `SS`, `LS5`, `LS6`, `SL4`, `SL5`, `SH5` | `airfield` 3 x 2, `base-flat` 2 x 2, 12 upper mesas | on coast worlds, along -z |
| islands | 92 | 8: `LL`, `LLa`, `LLb`, `LS5`, `LS6`, `SL4`, `SL5`, `SS` | `airfield`, `base-flat` | an archipelago |
| plains | 29 | 3: `PP`, `PPa`, `PPb` | `airfield`, `base-flat` | none |
| appalachia | 29 | 3: `VV`, `VVa`, `VVb` | `airfield`, `base-flat` | none |

- `TileSolver.Lay(set, solved, n, repeat, tile, count, seed, allow)` lays any multi-cell tile over a
  solved grid. It needs a ring of free one-cell tiles round the block and re-seams that ring.
  `GeneratedWorld.SolveFresh` calls it once, for `base-flat`, on a random stream of its own.
- A multi-cell tile already holds its footprint, edge seams, heights, ground codes, objects and paint
  (`tile_core.py`, `BASE_*` and `AIRFIELD_*`). It does not hold which biomes it fits, a placement
  rule or a site kind.
- `SetPieceKit.Dam` and the `dam`, `powerhouse`, `transformer_yard` and `pylon` models exist.
  `GeneratedLines.Flood`, `Lakes`, `LakeAt` and `WaterAt` hold a level lake, shown by `--debug-lake`.
- No harbour, ship or fort model exists among the generated models. `flak_battery`, `flak_pit` and
  `mg_nest` do, and so do `radio_mast` and `bunkhouse`.
- `SavedGrid` names its tiles, and a saved grid that names a tile the set lacks is solved again.
- `CSVM/src/Session/Career/GeneratedRaceCourses.cs` ties race courses to exact generated worlds.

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

### Wave A, ground prototypes

1. ☑ A1 The dam's ground: a valley, a lake basin and a dam line in one block, shown on several seeds
2. ☑ A2 The harbour's ground: a shoreline block with a basin, shown on several seeds

### Wave B, shared placement

3. ☑ B3 A set-piece group in the profile, and a placer that lays a block by rule after the fill
4. ☑ B4 The dam's lake and its creek down to the river
5. ☑ B5 Seed tables: which worlds hold which piece

### Wave C, the dam and the harbour complete

6. ☑ C6 The dam assembled: its models, works and forest on the block
7. ☑ C7 Harbour models: quay, pier, warehouse, crane, fuel tank, freighter, with wrecks
8. ☑ C8 The harbour assembled on its block

### Wave D, fort and ruins

9. ☑ D9 The fort as a kit: models, layout and gun positions
10. ☑ D10 The desert's adobe mission and the islands' stone temple
11. ☑ D11 The Plains' burnt-out grain town and Appalachia's abandoned ironworks
12. ☑ D12 The ruins laid as landmarks, one kind per biome
13. ☑ D17 A dirt road from the harbour inland to the nearest fort or ruin

### Wave E, jobs

14. ☑ E13 The pieces in the site catalogue, with circuits for patrols
15. ☑ E14 Strike and ground defence at a piece, on a world that holds it
16. ☑ E15 Recon and patrol past a piece, and the board, briefing and story lines that name it

### Wave F, close

17. ◐ F16 Shares, frame cost on the Steam Deck, documentation, and the closing of #439 and #618

## Dependency and parallelism notes

A1 and A2 come first and each ends at the user's look. A rejected prototype stops only its own
piece. B3 waits for whichever prototype is accepted, B4 for A1 and B3, B5 for B3. C6 needs B4, C8
needs B3 and C7. C7, D9, D10 and D11 write models in separate scripts and may run in parallel. E13
needs B5, E14 and E15 need E13. D17 needs C8, D9 and D12.

File contention: B3, B4, C6, C8, D12 and D17 all edit `GeneratedWorld.cs`, so they run one after another.
E13 to E15 all edit `GeneratedSites.cs` and `MissionGenerator.cs`. Two agents never write the same
biome's `<biome>_tiles.py` and `<biome>.json` at once, since the JSON is generated whole.

---

# Wave A, ground prototypes

## A1 ☑ The dam's ground

**Goal.** A block of plain ground with a narrow valley, a line for the dam across its mouth and a
lake basin behind it, standing in Appalachia worlds and shown to the user on several seeds.

**Evidence (confidence: direction-sound).** Appalachia has one corner class, `V`, and the airfield
meets its neighbours with `VV` on every outer edge, so a block that does the same needs no new seam.
The ridges are a world-space field held off pinned blocks. Both are stated in #618 and were read in
`appalachia_tiles.py` and `docs/generated-biomes.md`. That a block with its own hills looks right
among ridges that run at any heading is untested.

**Approach.** Append a `dam` tile of about 3 x 3 cells to `jobs()` in `appalachia_tiles.py` with
weight 0, so no solve picks it. Its hills fall to floor height at the block's edge on every side.
Lay it with a debug pin and no models. Show it from downstream, from above the lake and from high up.

**Model recommendation.** High: the shape is a look judgement and later items stand on it.

**Verify.** A montage on at least four seeds passes the user's look. The tile file is unchanged apart
from the one added tile, and worlds without the pin hash as before.

**Verified.** The user accepted the ground on seeds 2, 4, 5 and 7 as built. `dam` in `appalachia_tiles.py` over `tile_core.dam_basin`, 3 x 3 cells: a 315 m crest,
46 m over the valley floor, a lake of about 1 km2. Three findings hold for B3.

- `ParallelRidges` shifts the whole ridge set and bends each ridge away from a held box, so a block
  held as a pin stands alone in the plain and reads as a crater. The dam's box must steer no ridge and
  only fade them, over the lake, the wall and the valley mouth.
- The forest must keep off the wall and the works alone, not off the block.
- The best sites have a ridge on two sides and an open valley mouth. Each of seeds 1 to 12 has at
  least three of them, with the ridges read from the world without the block.

**⚠ Traps.** Blocks turn in 90 degree steps and ridges do not, so a straight valley may look turned
against the land; a rounded basin hides it better. The ridge field fades out round a held block, so
the block's hills may stand alone in a ring of flat floor. Sizes are TUNE.

## A2 ☑ The harbour's ground

**Goal.** A block of plain ground with land on one side, water on the other, and a sheltered basin
with a straight quay line, standing on a desert coast and on an island.

**Evidence (confidence: traced).** A 2 x 2 block with `SS` on its sea side, `LL` on its land side and
the existing seams `LS5` and `SL5` between fits real coasts. Counted over seeds 1 to 40 on free cells
off the border, by the class of the two side points (land and land is a bay, sea and sea a cape):

| Biome | any | bay `LL` | `LS` | `SL` | cape `SS` |
|---|---|---|---|---|---|
| Desert coast | 29 | 17 | 19 | 11 | 16 |
| Islands | 40 | 40 | 38 | 34 | 40 |

So no new seam is needed, and a share of half the worlds is in reach in both biomes. The desert reaches
it only with all four tiles. Whether `TileSolver.Lay` can re-seam the ring round a block is untested.

**Approach.** Count first: over seeds 1 to 40 of the desert's coast worlds and the islands, how many
grids hold a legal place for a 2 x 2 block with such edges, in each of its four turns. If too few do,
try 2 x 1 and 3 x 2 before drawing anything. Then write the tile in both biomes from one shared
function in `tile_core.py`, lay it with a debug pin, and show it.

**Model recommendation.** High: it decides whether the harbour is possible without new seams.

**Verify.** The count is reported per biome. A montage on at least two seeds of each biome passes the
user's look. Both tile files are unchanged apart from the added tile.

**Verified.** The user accepted bays and capes in both biomes. `harbour-LL`, `-LS`, `-SL` and `-SS` in both biomes over `tile_core.harbour`: a straight
quay line 1,024 m long, a paved apron 384 m deep and 5 m over the sea, and land rising behind it.

**⚠ Traps.** The islands' reefs are a field of their own and cross the basin on some seeds, so B3 has
to hold them off the block's sea side. The sea corners are laid before the fill
(`GeneratedWorld.SeaAllowed`), so the block has to fit the coast a seed has. On the islands `IslandCorners` keeps a strike's block of land free, and
a harbour must not take it. The islands' ground rises inland in a world-space field, which has to be
held off the block. If no legal place exists often enough, stop and ask the user before adding a seam.

# Wave B, shared placement

## B3 ☑ A set-piece group in the profile, and a placer

**Landed.** `GeneratedSetPieces` and the profile group `set_pieces`, at share 0 in every shipped biome
until C6 and C8 stand their models. `TileSolver.LayAt` tries a list of sites in order, `Grid.SetPieces`
holds what lies, and `Grid.Blocks` is what the other features keep off. `--debug-biome=set_pieces.dam_share:1,apply`
shows a dam, and `harbour_share` a harbour.

**Verified.** With every share at 0, 80 worlds of the four biomes match the code before the change in
heights, objects, farms, camps, towns, lines and rail, 16 of them with a pinned airfield. With shares
at 1, seeds 1 to 40 lay 40 dams, 40 island harbours and 29 on the desert coast, as many as A2 counted,
and every dam world keeps its river and rail. A dam adds no solve time. Six placed blocks were looked
at in the game.

**Original approach (kept for reference).**

**Goal.** A biome's profile names its set pieces with a share of worlds and a placement rule, and a
seeded pass lays them.

**Evidence (confidence: traced).** `TileSolver.Lay` takes any multi-cell tile and is called once, for
`base-flat` (`GeneratedWorld.SolveFresh`). Its site search has no notion of shore, height, river or
rail. `docs/generated-biomes.md`, "Adding a shared feature", holds the rules a new group must follow.

**Approach.** Add a profile group that is inert at share 0. Give the placer the clearances a piece
states: the map border, the airfield, the large pad, the river, the rail and other pieces. Lay blocks
before camps, towns and farms, on a random stream of their own. Enter the ground through `Grid.Taken`.

**Model recommendation.** High: it touches every generated world.

**Verify.** With every share at 0, seeds 1 to 40 of all four biomes hash as before. With shares on, a
sweep finds every block on legal ground and clear of everything it must keep off.

**⚠ Traps.** A new tile goes last in `jobs()`, or older tiles change their seeds. A world that is
offered a piece and has no room lays none and must say so in its result, because B5 reads it. Never
name a biome in code. A piece must not land on a race course's gates. `SeaAllowed` gives a tile of
several cells the corner mask of all land, which a harbour laid by `Lay` breaks; a pin passes it by.


## B4 ☑ The dam's lake and its creek

**Landed.** `Grid.LayDam` floods the lake from the wall's own line. A gravel rim runs round it and fades
into the meadow, no tree or stone stands on it, and its reflection no longer ends in a hard line. A creek
runs from the wall's foot to the next lower water: `GeneratedLines.PlanDamCreeks`, planned on the carved
ground. The river takes a course that passes the dam's block where the seed has one. Without that rule
the block pushed it up a flank on 13 of 40 seeds, through cuttings up to 6 km long and 270 m deep.
The woods' leaf litter runs on under the lake and darkened the water in a straight-edged wedge. It now
sorts behind every other blend (`GeneratedForest.LitterSort`). A creek's water now runs on into its
river, where a dry strip lay across the mouth, on the shipped worlds' creeks too.

**Verified.** Seeds 1 to 40 all have the creek and a rail. Its water never climbs, starts 41 m under the
lake, and ends in the river, in another creek or off the map, the last where the dam's own valley falls
away from the river. The longest river cutting is 1.4 km. With the share at 0, 80 worlds of the four
biomes have the same ground as before the change. Their creek mouths and the litter's draw order do
change. The look was captured on seeds 9, 22 and 24.

**Finding.** Ground stands through the water of the shipped creeks on about a quarter of their length,
since their beds are narrower than a 64 m ground quad (#737). The dam's creek has a level channel against it.
The shipped creeks are unchanged, as that would move every Appalachia world.

**Original approach (kept for reference).**

**Goal.** The block holds a level lake with a natural shore, and a creek leaves it and joins the river.

**Evidence (confidence: direction-sound).** The lake code exists (`GeneratedLines.Flood`, `LakeAt`,
`WaterAt`). Lines only keep away from held blocks today, so a creek that starts at one is new. On
`ap-f17` the lake drew as a dark sheet with a hard grey line at its edge (#618).

**Approach.** The block names an outlet on its edge. The line layer starts a creek there and routes it
to the river. Give the lake a shore as the rivers have.

**Model recommendation.** High.

**Verify.** Over seeds 1 to 40 every dam's creek reaches the river, and no lake reaches the border or
the rail. The shore passes the user's look.

**⚠ Traps.** The AI's routes and the zeppelins' heights read the ground, so the block's hills must be
in it before routes are planned.

## B5 ☑ Seed tables

**Landed.** `SetPieceWorlds.WorldsOf(kind, biome)` lists the seeds of 1 to 30 that hold a block. The rows
stay empty until C6 and C8 raise the shares. The railed-world sweeps check the biomes with a rail,
`SetPieceWorldsTests` the islands. The share draw is hashed: a seeded `Random`'s first draw gave runs of
neighbouring seeds the same answer, and would have tied the fort and the ruins to the dam. A landlocked
world no longer searches for a harbour.

**Verified.** With the islands' harbour share at 0.5 the sweep failed and printed the row, and passed with
the row pasted in. At shares of 0.5 the dam stands on 18 of 30 Appalachia worlds, the harbour on 15 of 30
island worlds and 12 of 30 desert coasts. Every one of the 18 seeds that draws a dam has room for it.

**Original approach (kept for reference).**

**Goal.** A job can draw a world that holds a given piece without solving any world.

**Evidence (confidence: traced).** `TrainWorlds` does this for rails: a table of seeds 1 to 30 per
biome and coast, checked by `RailedWorldSweepTests`, which prints a fresh row when one drifts.

**Approach.** The same shape for the four kinds. Share the table code with `TrainWorlds` if that makes
it smaller.

**Model recommendation.** Medium: the pattern exists.

**Verify.** The release tier's sweep agrees with the table, and a changed row is seen to fail it.

**⚠ Traps.** Every later change to placement or shares moves the table, so regenerate it last.

# Wave C, the dam and the harbour complete

## C6 ☑ The dam assembled

**Landed.** Half of all Appalachia worlds hold a dam (`dam_share` 0.5), 17 of seeds
1 to 30. The draw's salt is one that gives no shipped course's world a block, which a test holds, so
Ridge Run on seed 7 flies as it did. The powerhouse, the transformer yard and the two pylons are a site a
strike names, each marked in flight by its own name. The wall has no hit points.

**Found while building, and fixed.**

- The yard stood on the hillside with its transformers under the ground. It now stands on the level floor
  between the tailrace and the outflow, dry and level to 0.3 m on all 17 worlds.
- The tailrace drew as a black sheet with an open end. Its water is lighter and a sill closes it.
- In 16 of the 17 worlds the block pushed a valley's creek up a ridge, through a slot 200 to 340 m deep
  and 1.6 to 7.3 km long. B4 had checked the river and the dam's own creek only. Such a creek now springs
  below the block, from a tapered head.
- Patrol lanes climbed the block's hills to 170 m over a valley lane. Crest and valley lines now stop at
  the block.
- The first course past the block could be short, so seeds 10 and 25 had one siding or none and no coal
  town. It could also cross a ridge in the border block or leave along the border, which laid the rail
  on the mirror line. The longest course with the most gaps that does neither now goes first.
- Where the river stands higher than the dam's foot, the dam's creek cannot join it. On seed 17 it ran
  beside the river for kilometres, under the rail. Its way now keeps off such a river's banks.

**Verified.** The Appalachia sweep passes on seeds 1 to 40, as do the 1,010 tests of the 43 classes that solve
Appalachia and `RunTests -Quick`. The user accepted the look on captures of seeds 3, 9 and 21. A Steam Deck
frame cost is not measured.

**Checks changed.**

- The sweep held the river to under 5 % of dry points anywhere. Every dry point lies in the border block,
  with a dam and without, so it now holds the map itself to none.
- A crest beside a designed block is excused as one beside a pinned tile is. A crest point is also excused
  where a rail's cut within 200 m takes the ground away under it, as the valley points were.
- A creek's mouth is measured against its river's own point. The former check folded the mouth a second
  time and read 79 m of error near the border's mirror line.
- The tunnel check reads untouched ground 300 m before a face. It skips a point in the next tunnel's own
  cutting, which seed 39 has.

**Open.** The sweep holds every layer on seeds 1 to 12, and the rail's route and spans on 1 to 40. Of the
28 dam worlds in seeds 1 to 60, two (28 and 39) lay about 100 m of rail embankment through water beside
a river gap. Of the same worlds without their dam, one (seed 33) fails that check too. Seeds 39 and 55 lay
no creek below the dam.

**Original approach (kept for reference).**

**Goal.** The dam, its powerhouse, transformer yard and pylons stand on the block, with forest on its
hills and none in the lake or on the works.

**Evidence (confidence: direction-sound).** The models and `SetPieceKit.Dam` exist. The works of
viaducts and tunnels are already strike sites (`GeneratedSettlements.Works`).

**Approach.** Assemble the dam on the block's own line. Offer the powerhouse, yard and pylons as works.

**Model recommendation.** High.

**Verify.** #618's montage: from downstream, above the lake and along the shore, on several seeds.

**⚠ Traps.** The dam cannot be destroyed (decision 10). The closed forest clears ground by keys, and
the lake and the works need theirs.

## C7 ☑ Harbour models

**Landed.** `harbour.py` bakes the quay and pier kit (`quay_bay`, `pier_bay`, `pier_head`)
and four works with wrecks: `transit_shed`, `harbour_crane`, `oil_tank` and the 100 m steamer `freighter`.
Her wreck lies on the harbour's bed, down by the stern, with the burnt upperworks over the water.
`SetPieceKit.Harbour` lays the port and `Grid.LayHarbour` stands it on the block, both ahead of C8, so the
models are judged in place. The block takes no swell and no hill's level (`harbours`, `Quayed`): with them
the deck stood 7.5 m to 8.5 m over the sea on the islands, and the steamers floated clear of the water. The
breakers' run-up no longer draws on steep faces (`SceneBuilder.GroundSwashLines`).

**Verified.** The user accepted the look on a contact sheet, on the port in two island worlds and one desert
coast, and on the burning wrecks. The deck is 5.00 m over the sea in all three worlds. The engine suite
`generated-models` destroys every model without an error, and `RunTests -Quick` passes. The goldens have not
run since the run-up changed, and a Steam Deck frame cost is not measured.

**Original approach (kept for reference).**

**Goal.** A quay, a finger pier, a warehouse, a crane, a fuel tank and a freighter in our own style,
each destructible one with a wreck.

**Evidence (confidence: lead-only).** The generated model scripts (`coal_town.py`, `setpieces.py`) are
the pattern. No harbour or ship model exists.

**Approach.** A script of its own in `CSVM/data/generated_models/`, photo materials from
`MATERIALS.md`'s sources, footprints in `GeneratedModels.Specs`.

**Model recommendation.** High: the look is judged.

**Verify.** A contact sheet per model and a montage in a world pass the user's look.

**⚠ Traps.** Nothing from the original game's files goes into the repo. A sunk freighter needs a wreck
that sits in water, which no wreck does yet.

## C8 ☑ The harbour assembled

**Landed.** Half the desert coasts and half the island worlds hold a harbour
(`harbour_share` 0.5). Behind the quay lies a gravelled yard with two streets, sidings with wagons, a second
row of sheds, a tank farm, a timber yard, quarters, offices and a powerhouse. The kit gained `yard_street`,
`yard_track` and `buffer_stop`. The seed draws two or three steamers and which side the pier is on
(`SetPieceKit.Harbour(ships, mirrored)`). The yard is `grounds.yard`, not paving, so its edge is a farmyard's.
At night the street lamps, some windows and a green light on the pier's end are lit. No sortie's ground site
stands on a designed block. `SetPieceWorlds` lists 15 island worlds and 12 desert coasts of the first 30 seeds.

**Verified.** The user accepted the port on six worlds of both biomes, by day and by night. The surf meets the quay wall with no ring on it, and breakers draw on the beaches beside it alone. No
shipped race course's world holds a block. `HangarFootprints` clears one hull per mesh of a stood model: at one per
mesh piece a harbour made 227,682 outlines and half a second of each build, now 2,648 and under 0.1 s. That moves some
Rich plants beside the generated models of every biome. The goldens have not run, and a Steam Deck frame cost is not
measured.

**Original approach (kept for reference).**

**Goal.** The port stands on its block on desert coasts and on the islands.

**Evidence (confidence: lead-only).** Rests on A2.

**Approach.** Place the models as the block's objects. The quay's edge follows the block's own line.

**Model recommendation.** High.

**Verify.** A montage on several seeds of both biomes, by day and by night, passes the user's look.

**⚠ Traps.** The surf ring follows the drawn waterline, so check it against a vertical quay wall.

# Wave D, fort and ruins

## D9 ☑ The fort as a kit

**Landed.** A fort of 256 x 192 m stands in about a third of the worlds of every biome (`fort_share` 0.35).
`fort.py` builds five models: a 16 m wall bay, the gate, a corner tower with a twin machine gun, a barracks and an
earth-covered magazine, each with a wreck. `SetPieceKit.Fort` lays 46 wall bays, four towers, five barracks and
the magazine. The camps' cookhouse, radio mast, water tower, tents, `flak_pit` and `mg_nest` fill the rest.
`GeneratedSetPieces.Stand` finds flat ground for a kit of any size, turns its front to the lower side and levels it,
so D12 can lay the ruins with it. The fort stands on `grounds.yard`, which Appalachia gained beside its coal towns'
`grounds.waste`. On the Plains it takes the middle of one field and leaves every section track. Its guns belong to no
team and sleep (`OppositionStage.PlaceEmplacements`), so a job that does not name the fort sees no target there.
`SetPieceWorlds` lists 11 of the first 30 seeds in each biome and 6 on the islands, where flat ground is rarer.

**Verified.** Forts stand apart from every other feature on all four biomes and the desert's coast. No shipped race
course's world holds one. `career-piece-fort` flies past the fort of Plains 11 and finds its eight guns
neutral and asleep, none of them a target. The goldens have not run, and a Steam Deck
frame cost is not measured.

**Original approach (kept for reference).**

**Goal.** A walled militia compound stands on open ground in any biome that turns it on.

**Evidence (confidence: traced).** Kits are layouts over the model catalogue (`GeneratedKits`), and
the hideouts already find open ground by a seeded walk (`Grid.SeededSites`, `Grid.OpenAt`).

**Approach.** New models for walls, a gun tower, a barracks and a magazine. Use `flak_battery`,
`flak_pit`, `mg_nest` and `radio_mast` as they are. Find the ground as the hideouts do.

**Model recommendation.** High.

**Verify.** A sweep over all four biomes finds forts apart from every other feature
(`MixedBiomes.AssertApart`). A montage per biome passes the user's look.

**⚠ Traps.** Its guns stay silent unless the job involves the fort (decision 9).

## D10 ☑ The adobe mission and the stone temple

**Landed.** `ruins.py` builds twelve models. The mission has a church with one whole and one broken tower, a standing
and a fallen bay of its ranges, a wall, a well and a cross. The temple has a pyramid 35 m high with one corner slumped,
a paved way, a gate, an idol, a shrine and a wall. The pyramid and the paving stand for good; the rest have hit points
and a wreck, and fall in dust with no fire. `SetPieceKit.Ruins` holds the two layouts, on 128 x 128 m and
128 x 192 m. The part of D12 they need came with them: `ruin_share` and `ruin` in the profile, and a second call of
`GeneratedSetPieces.Stand` that levels the ground and leaves its growth. `SetPieceWorlds` lists the same 16 of the first
30 seeds for the desert, its coast and the islands.

**Verified.** Each ruin stands apart from every other feature on the desert, its coast and the islands. No shipped race
course's world holds one. The goldens have not run, and a Steam Deck frame cost is not measured.

**Original approach (kept for reference).**

**Goal.** One ruin for the desert and one for the islands.

**Evidence (confidence: lead-only).** The kinds are decision 7. Nothing exists.

**Approach.** Each a small model family and a kit.

**Model recommendation.** High: each has to be recognised from the air.

**Verify.** A contact sheet and a montage each pass the user's look.

**⚠ Traps.** <TODO: none known yet>

## D11 ☑ The burnt-out grain town and the abandoned ironworks

**Landed.** `derelicts.py` builds sixteen models on `ruins.py`'s walls. The town has a gutted concrete elevator, a charred
timber one, brick stores and a bank with no roofs, a church's ribs, house chimneys, a rusted water tower and its street.
The works has a blast furnace with its stoves, blowing engine and foundry, coke ovens, two chimneys, an older stone stack
and a slag heap. The street and the slag heap stand for good. The rest have hit points and a wreck and fall in dust, and
the tank and the chimneys tip over whole. The town borrows the farms' derelict bin and windmill, and both borrow the
harbour's siding. Each layout takes 192 x 128 m.

**Verified.** Contact sheets of both families and montages of both ruins in their worlds.

**Original approach (kept for reference).**

**Goal.** One ruin for the Plains and one for Appalachia.

**Evidence (confidence: lead-only).** The Plains' elevators and town houses, and the coal town's
`tipple_ruin` and wreck pictures, may serve as parts.

**Approach.** Reuse the existing families' wreck states where they read as old ruins, and add the rest.

**Model recommendation.** High.

**Verify.** As D10.

**⚠ Traps.** A wreck made for a fresh kill may smoke or look new; a ruin is old.

## D12 ☑ The ruins laid as landmarks

**Landed.** Every biome's profile names its ruin at a share of 0.5. All 16 of the first 30 seeds that draw one find room
for it, the same 16 in every biome, and `SetPieceWorlds` lists them. No ruin breaks a section track on the Plains.

**Verified.** The world sweeps of Appalachia and the Plains, and the placement tests of both biomes. A ruin sets no
strike site and holds no gun.

**Original approach (kept for reference).**

**Goal.** About half of the worlds hold their biome's ruin on open ground, clear of everything else.

**Evidence (confidence: lead-only).** The same open-ground walk as the fort.

**Approach.** One feature with a kit per biome, named by the profile. It lays the desert's and the islands' since D10,
so the Plains' and Appalachia's kits, shares and `SetPieceWorlds` rows are left.

**Model recommendation.** Medium.

**Verify.** The same sweep as D9.

**⚠ Traps.** A ruin is no target and offers no strike site.

## D17 ☑ The harbour's road

**Landed.** `GeneratedPortRoad` lays a dirt road from an end of the port's back street to the front of the nearer fort or
ruin, and evens the ground along it. A fort and a ruin in a harbour world first look for ground that road reaches. Of the
27 harbour worlds in `SetPieceWorlds`, 17 hold a fort or a ruin and 13 of those have a road: all eight on the desert's
coast (02, 10, 11, 18, 19, 21, 22, 30) and five on the islands (08, 10, 11, 22, 30). It is 1.0 to 5.9 km long. On
islands 02 and 21 every way found holds a corner or a pitch too sharp, and on 20 and 27 no level ground is in reach.
Islands 11 holds a fort it had no room for before. Both biomes have a track picture of their own, and the islands' jungle
crowns keep 5 m off the road.

**Verified.** `GeneratedPortRoadTests` on four worlds. The islands' and the railed worlds' sweeps hold every road they
meet to its two ends, a 15 m radius, a pitch of one in five over any 16 m, and open dry ground off rock, washes, pads and
lines. The user accepted the look on a montage of both biomes.

**Original approach (kept for reference).**

**Goal.** A dirt road runs from the port's back street inland to the nearest fort or ruin. A port with
none in reach has no road, so no road ends in open country.

**Evidence (confidence: lead-only).** The yard's two streets stop at the edge of the gravel, and neither
biome has a road, a town or a farm. `GeneratedRoads` plans curved roads and knows no biome, but it finds
no way: its callers give it the nodes. Straight inland from the port the land rises 94 m to 300 m in the
first 2 km, measured on the 12 desert coasts in `SetPieceWorlds`. The rail is no way out either. The
islands have none, none of those 12 coasts lays one, and `rail_grade` climbs 30 m in 2 km. The port is
not what keeps the rail away: `TrainWorlds`' coast row is the same with and without harbours.

**The count.** On a 32 m lattice at 8 % with 4 m of cut or fill, 7 of the 27 harbour worlds in `SetPieceWorlds` have a
way from the port to a fort or a ruin. Desert coast 11 and 21 and islands 10 and 11 need 1.0 to 5.7 km; desert coast 10
and 18 and islands 30 need about 10 km. The same 7 connect at 12 % and at 16 %, so the grade is not what decides it. Ten
worlds hold no fort or ruin, and in ten the sea or rock parts it from the port. Within 6 km of road, all 12 desert coasts
have level ground for a fort and 14 of the 15 islands worlds have some for the temple.

**Approach.** Count first: how many of `SetPieceWorlds`' harbour worlds have a way to a fort or a ruin
at a grade a road can take, and how long it is. Report that before drawing anything. Then find the way
on a coarse lattice, as `RailRoute`'s corridor is found, hand its corners to `GeneratedRoads`, and give
both biomes `roads` values and a track picture.

**Model recommendation.** High: the way finder is new, and the look is judged.

**Verify.** The count per biome. A sweep holds the road's grade and keeps it off the sea, the reefs,
washes, pads and rock. A montage on several seeds of both biomes passes the user's look.

**⚠ Traps.** The airfield is no destination to count on: `GeneratedSites.PinsFor` pins it for a strike
alone. A biome with `roads.width` above 0 turns on every feature that asks for it, so read
`docs/generated-biomes.md`'s feature table first. The vegetation needs the road's clearance key.

# Wave E, jobs

## E13 ☑ The pieces in the site catalogue

**Landed.** `GeneratedSites.From` lists each piece as a landmark of its own kind with a circuit, on valley worlds as on the
others. A dam's, a harbour's and a fort's works are also a settlement of that kind, which only a job about the piece names.
The dam's works are no longer among the works a plain strike draws.

**Verified.** `SetPieceJobsTests` finds one landmark, on its piece and with a circuit, for every piece of every world in
`SetPieceWorlds`.

**Original approach (kept for reference).**

**Goal.** `SiteCatalogue` lists each piece by kind with a circuit a patrol can fly.

**Evidence (confidence: traced).** `GeneratedSites.From` does this for elevators, viaducts, tunnel
portals and trestles, as landmarks with a ring and, for some, a strike site.

**Approach.** Add the four kinds beside them.

**Model recommendation.** Medium.

**Verify.** Catalogue tests on a seed that holds each kind and on one that holds none.

**⚠ Traps.** A catalogue without the piece must draw as before.

## E14 ☑ Strike and ground defence at a piece

**Landed.** The piece a contract is about rides on its `GeneratedStage`, so the save, the launch and the co-op word carry it.
`ContractBoard.WorldOf` turns three in ten strikes, ground defences, recons and patrols at a biome port into a job about a
piece (`CareerTunes.SetPieceChance`, TUNE), keyed by the contract's own seed. The offer keeps the coast it rolled. The targets are
the powerhouse, transformer yard and pylons; the steamers and oil tanks; or the magazine and five barracks. A fort's eight guns stand in for the placed flak at its price.
`--career-piece=` flies one from the command line.

**Verified.** `career-piece-dam`, `-harbour` and `-fort` win a strike and a defence and lose a defence at each. A raider in
reach goes for the works. `net-coop-career-piece` finds the same targets, teams and guns on host and guest. With
the share on, a board's offers differ from the same board's without it in their worlds alone. The loss share is the
placed buildings' own. A strike's loss is any strike's and is not flown here. Nobody has flown one of these jobs by hand.

**Original approach (kept for reference).**

**Goal.** A contract names the harbour, the fort or the dam's works, flies a world that holds it, and
can be won and lost there.

**Evidence (confidence: lead-only).** A strike on a pirate base already takes the site's own models as
its targets (`MissionGenerator.OwnTargets`). A ground defence places the sortie's own buildings today,
so defending a piece's own buildings is new.

**Approach.** Convert a share of offers on a random stream of their own, as the train jobs do. Team
the piece's models and guns by the job.

**Model recommendation.** High: rules, co-op and balance meet here.

**Verify.** Probes win and lose a strike and a defence at each of the three kinds, and a co-op suite
sees the same result on host and guest. A session that only flies past a fort lists none of its guns as a target.

**⚠ Traps.** `GeneratedSites.PinsFor` pins the airfield for every strike, which changes the fill, so a
strike at a piece must not pin it or its world is not the seed table's. No other offer on a board may
move, so the conversion draws on its own stream. The loss
share of a ground defence was set for placed buildings and may need its own value.

## E15 ☑ Recon and patrol past a piece, and its words

**Landed.** A recon about a piece passes it first. A patrol about one flies its circuit, with the piece as its area and the first
wave on the ring. The briefing names the piece and its works, and each marker in flight names the building it stands on.
Seventy hand-written lines in `career_prose.json` tell the stories, per piece and job. They are English, as all the career's text is.

**Verified.** `SetPieceJobsTests` flies all four jobs over every world of the table on three seeds each, and reads every
story with its slots filled. The reading by the user is owed.

**Original approach (kept for reference).**

**Goal.** A recon or a patrol can name any piece, and the board, briefing and story say which.

**Evidence (confidence: lead-only).** Recon flies `MissionSpec.Waypoints`, and patrols fly landmark
circuits.

**Approach.** Offer the pieces to both. Add the place names to the career's text.

**Model recommendation.** Medium.

**Verify.** A probe of each job on each kind. A reading of the lines by the user.

**⚠ Traps.** Interface lines go into en, de and ja; the career's prose is English only.

# Wave F, close

## F16 ◐ Shares, cost, documentation

**Goal.** The shares match decision 8, the pieces are affordable on the Steam Deck, and the
documentation describes them.

**Landed.** Of seeds 1 to 40, a dam stands on 23 of Appalachia's worlds, a harbour on 19 of the islands' and 14 of the
desert coast's, and a ruin on 22 of every biome's. A fort stands on 15 of every biome's but the islands', which hold 8.
The two low counts are worlds whose shore or flat ground fits no such piece.

| Pose | Desktop GPU ms at 1920x1080, with and without | Steam Deck GPU ms at 1280x800, with and without | Deck fps with |
|---|---|---|---|
| dam, Appalachia 9 | 1.98, 1.80 | 16.6, 16.3 | 60 |
| harbour, islands 1 | 2.49, 2.46 | 15.8, 15.1 | 56 |
| fort, plains 11 | 1.60, 1.43 | 13.3, 12.3 | 75 |
| ruin, plains 11 | 1.72, 1.60 | 13.7, 12.9 | 73 |

Each number is the mean of two runs, in the order on, off, off, on. The Deck ran in Game Mode with its own option set. The
harbour's two Deck pairs differ by 1.3 and 0.1 ms, so its cost is the least certain. The median solve grows by 41 ms in
Appalachia (3.3 s), by 131 ms on the islands (187 to 318 ms) and by at most 24 ms elsewhere. The slowest island world
goes from 0.6 to 2.4 s.

**Verified.** The complete battery on the branch, before a merge with main: 11864 unit tests, 642 suites and 13 goldens,
301 s. No golden shows a generated world. Owed: the same run on the merged tree, at the landing.

**Evidence (confidence: direction-sound).** The base pads' cost was measured the same way (#451).

**Approach.** Count the shares over seeds 1 to 40. Measure frame cost and solve time with the pieces
on and off. Update `docs/generated-biomes.md`, regenerate B5's tables, and run the complete battery.

**Model recommendation.** Medium.

**Verify.** The counts, the measurements and a green complete `RunTests.ps1` on the merged tree.

**⚠ Traps.** Tell the user before a run on the Steam Deck starts and when it ends.
