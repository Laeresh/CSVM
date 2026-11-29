# Generated biomes, a biome profile and an island world

**ACTIVE PLAN** (written 2026-11-28). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it once it starts. When every item lands,
the closing commit deletes this file, records the completion in its message, and clears the
"Current status" pointer; any live prose linking this file by path is unlinked in the same commit.

The generated desert (PLAN-generated-worlds) built its methods biome-neutral: the tile solver, the
seam and tile format, the world-space fields in `Grid`, the coast and sea, the sites and missions
taken from the solved grid, normal maps, stones, clutter density and map pictures. What it did not
build is a way to make a second biome: the desert's chapter, textures, ground kinds, vegetation sets
and tuning values are written into `GeneratedWorld.cs`, and its landform vocabulary into
`desert_tiles.py`. This plan lifts the per-biome parts into a biome profile, splits the tile
generator into a shared core and per-biome landforms, adds an in-game lab to retune a biome, and
proves the split with an island biome over C3.

PLAN-generated-worlds is closed and its work sits on the career branch; this plan branches from
there (Decision 4). A third biome, mixed biomes in one world and multiplayer for
generated worlds are out of scope. No `backlog` issues are drawn.

## Milestone goal

- A biome is a profile, a landform generator and its ground textures; the shared core reads the
  profile and holds no biome's names or values.
- The desert is the first profile and draws exactly as before.
- `--stage=generated:<biome>[-coast],<seed>` launches any biome.
- A biome lab retunes a biome's runtime values live and saves them into its profile.
- An island biome over C3: an archipelago with volcanic peaks, sea cliffs and ridges, reefs and
  lagoons, and jungle valleys, which the career's missions fly over.

**One biome per world.** Transitions between biomes inside one world are a different solver
problem (mixed seam sets) and wait for a plan that needs them.

## Decisions (2026-11-28)

| # | Question | Decision |
|---|---|---|
| 1 | The second biome, the one that proves the split | **C3 islands**, borrowing C3's world, sky, sea, palms and canopy |
| 2 | How an island world lays out its sea | **An archipelago**: the border all sea, several islands of different sizes from 2D noise over the whole map |
| 3 | The island landforms | **All four**: volcanic peaks, sea cliffs and ridges, reefs and lagoons, jungle valleys; the base terrain (beaches, coastal plain, hills) in every case |
| 4 | When the plan runs | **After PLAN-generated-worlds closes**, branching from the career branch its work lands on; the desert's values have stopped moving, so the profile lift copies a settled desert |
| 5 | How a biome is retuned | **An in-game biome lab** that changes the runtime values live, re-meshing the world, and saves them into the profile; tile-generator values still need a regeneration |
| 6 | Biomes per world | **One**, carried from PLAN-generated-worlds decision 10 |
| 7 | How a biome's missions are reached | **CLI first, the board after**, as PLAN-generated-worlds decision 24; on the board as its decision 25 settles for the desert: a port of the biome's own plus occasional contracts on neighbouring boards |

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

### Wave A, the biome profile

1. ☑ The desert's runtime values move into a biome profile, drawing exactly as before
2. ☑ The tile generator splits into a shared core and the desert's landforms
3. ☑ The ground texture generator takes a biome
4. ☑ Any biome launches by name
5. ☑ A biome lab retunes a biome live and saves its profile

### Wave B, the island biome

6. ☑ The island profile and ground over C3
7. ☑ An archipelago sea
8. ☑ The island base terrain: beaches, coastal plain, hills
9. ☑ Sea cliffs and ridges
10. ☑ Volcanic peaks
11. ☑ Reefs and lagoons
12. ☑ Jungle valleys

### Wave C, missions over the islands

13. ☑ Career missions fly over a generated island world
14. ☑ The board offers island contracts
15. ☑ Base pads in three sizes, on both biomes

## Dependency and parallelism notes

The plan starts after PLAN-generated-worlds closes. A1 blocks everything: every later item reads the
profile. A2 needs A1's profile schema (the generator reads the same file); A3, A4 and A5 need A1 and
can run beside A2. A1 and A2 are gated on the desert drawing byte-identical, so nothing else
changes the desert while they run. Wave B needs Wave A. B6 comes first, then B7 (the sea layout every
island tile meets), then B8 (the base terrain every landform sits in). B9 to B12 can then run in
parallel only with a stated file boundary: B9 and B10 both edit the island tile generator and B11
edits the sea code in `GeneratedWorld.cs` that B7 wrote. C13 needs B8; C14 needs C13 and follows
Barstow, the desert's port (PLAN-generated-worlds D12).

## Biome rules

A starting point for any new biome, drawn from the user's verdicts on this plan's montages. Every item agent
reads them; at the plan's close they move into a lasting doc.

**The reference.** Every biome is built against a reference the user has agreed to before any landform item starts.

- A biome a chapter already shows (the islands over C3) takes that chapter as its reference: its measured
  numbers, its textures, objects and effects, and its look in the montages.
- A biome no chapter shows (snow, forest, canyon) gets a look brief instead, which its first item writes and the user
  signs off. The brief holds:
  - a description of the land in the user's words;
  - target numbers for height, slope, relief, the ground shares and the highest point, taken from real landforms
    of that kind;
  - pictures the user supplies or points to, which stay outside the repo.
  - The target numbers stand where a chapter's measured numbers would, and the user's pictures stand in the montages
    where the chapter's shots would.
- A brief can still borrow. A chapter can lend parts without being the reference: C1's buildings, C3's smoke, a
  chapter's sky or sea state.
- What no chapter has is generated, never copied: ground pictures from `ground_textures.py` recipes, plants and
  objects from the Blender generators beside the vegetation and city models.
- The first montage of a briefed biome is a look check of its ground pictures and palette, before any landform
  item. A wrong palette is cheap to fix there and costly once every later shot carries it.

**How a biome is built**

- Measure the reference first: land height, slope and relief percentiles, cliff-shore share, ground shares,
  highest point. Every item reports a table of now, the previous item and the reference.
- Look is the user's. Every item ends with a montage beside the reference at the same framing: overviews,
  Enhanced obliques, Rich on and off. A number near the reference does not settle a look.
- Other biomes do not move. A1's hash harness gives the desert's hash before and after. A new profile group
  gets values in every other profile that lay nothing.
- Borrow from the chapters and decode before building. A volcano, a surf strip or a building comes from the
  reference's own data, read through the existing loaders. Search every naming family before calling a thing
  absent (C3's surf is `shore1`, not `srf*`).
- Cost a shape in tiles before choosing it. A new corner class or seam multiplies the guaranteed-solve set; a
  world-space field held off pins costs none (B8's inland rise, B9's highlands, B10's cones).
- Every tunable is a profile key, so the biome lab can retune it live.

**How a biome looks**

- No grid lines in natural areas. A ground edge (beach, rock, crater, forest) never follows the 64 m quads or
  the 1 km tiles; it follows the height, the waterline or a noise.
- Natural forms are rounded. Crests, summits and cone tops are broad and smooth, never mesh-faceted pyramids.
- Vegetation covers the land as it does on the reference. Bare rock shows only where the reference shows it
  (C3: sea cliffs and the crater), not on every steep slope.
- Material borders blend. Use a texture's own fade (C3's `crateredge` fades to forest) and draw no overlay band
  where two grounds meet.
- Map a texture the way the reference maps it (a crater radially round its vent).
- Features never stack. A cone keeps off a highland, a field lays over the ground with a maximum, and the map's
  top stays near the reference's highest point.
- With Rich off, the land still carries the reference's sparse plants (C3's palms on its beaches).
- The shore uses the reference's own surf texture and foam width.
- Some features appear on only some seeds (the volcano on about half), so worlds differ.

**What a biome offers missions**

- Landmarks a mission can name (a volcano for a patrol waypoint or a zeppelin's circuit), exposed read-only
  from the solved world.
- Flat pads for bases in three sizes (about 100 m, 300 m, and a 1 km patch on a 2 x 2 tile set piece), zero to a
  few of each per world, flat by the career's placement rule. Natural flats count, such as a dormant caldera's
  floor or a cone's top.
- A pinned set piece (the airfield) stays level: every field is held off pins.

---

# Wave A, the biome profile

## A1 ☑ The desert's runtime values move into a biome profile, drawing exactly as before

**Landed.** The desert's names and numbers left the code for `CSVM/data/generated_tiles/desert_profile.json`,
read by `BiomeProfile` (`src/Mech3/BiomeProfile.cs`). It holds the biome's name and borrowed chapter, the spawn
altitude and lane clearance, each ground kind's names (the chapter texture it answers, its generated texture, its
bare name and edge overlay), the rock rule and beach top, and the surf, sea layout, tone, density, swell, hill,
channel, plant, stone and map numbers. `GeneratedWorld` reads it through `GeneratedWorld.Profile`, and a `Grid`
keeps the profile it was laid with for its fields; `GeneratedStones`' rates and sizes, `GeneratedMap`'s ground
files, sea colour and bed shade, and `GeneratedSites.LaneClearance` read it too. The mechanics' own values stay in
code: the grid geometry (`ChunksPerSide`, `ChunkMetres`, `MeshMetres`, `Centre`), the texture repeats, the baked sun
and shade floor, the surf ring's cuts, `DryAbove`, the stones' fade band and the noise shapes' inline constants.
`GeneratedWorld.Parse` still accepts exactly `desert` and `desert-coast`. The two design questions:

- **The ground kinds stay a fixed set of six roles, and a biome names what each draws.** The code treats every kind by
  role: water is the chapter's sea and its surf; paved is the airfield, its paints and `PavedNear`; beach is marked
  at run time below `beach_top`; rock is what the rock rule makes, mapped at the cliff repeat, ringed by scree and
  refused to strike targets; scrub edges over sand, and both go bare under the density noise. B6's kinds fit with no
  shared-code change: grass on sand's role, jungle floor on scrub's, volcanic rock on rock's, the island's sand as
  the beach, and the reef shallows a sea feature (B11). A per-biome list would rewrite every switch for no second
  user; it is needed only when a biome wants a third open ground or a second rock, and the profile's `grounds`
  object, keyed by role, takes that without a format change.
- **The format is JSON, documented in the module's architecture entry.** One snake_case `<biome>_profile.json`
  beside `<biome>.json`, every key required and an unknown one refused, numbers written as the shortest decimal
  naming the float the code had (Python's `json` reads it as is). It is our own format, so its schema lives in
  `docs/architecture/Mech3.md` on `src/Mech3/BiomeProfile.cs`, as `VegetationSidecar`'s does, with each tune
  record's doc comment saying what its values do; `docs/formats/` is for the original's formats.

**Verified.** On the merged tree `RunTests.ps1 -Quick` passes (units 1,756, engine 13) and the
Generated, BiomeProfile, TileSolver, SeamTile, Career and Site filters pass 917; the complete battery and the
goldens run before the work goes to the career branch. A temporary engine-free test hashed, for seeds 1 to 40
landlocked and coastal, the chunk meshes and materials `Apply` builds, every grid sample's height and bed weight,
every quad's ground, density, tone, hill and shore distance, the placements, objects, paths and pins, the stones,
the site catalogue with borrowed hulls, a strike's pinned world and its catalogue, the vegetation entry, bed plants
and density mask, and the names and numbers read only in the engine (the ground texture map, the map's files, sea
colour and bed shade, the stone rates and the lane clearance). Its overall hash, `e1818f31ebeaf8a8`, is the same
before and after, with no line of the 109 different. Five `--det` freecam shots of `generated:desert,1` and
`generated:desert-coast,24` are byte-identical before and after. The test host's solve and apply times did not
grow (Debug medians before 119 to 121 ms and 444 to 479 ms, after 98 to 115 ms and 375 to 419 ms).
`BiomeProfileTests` pins the load's strictness, the shipped ground pictures and that every number reads as its
literal.

**Original approach (kept for reference).**

**Goal.** `GeneratedWorld` and the code around it read the biome's chapter, textures, ground kinds,
vegetation and clutter sets and tuning values from a profile file; the desert is that file, and
every desert world draws as it did.

**Evidence (confidence: direction-sound).** A survey of the generated-worlds tree: `GeneratedWorld.cs`
names the desert 28 times and holds about 36 `const float` tuning values or TUNE comments, among
them `Chapter = "C2"`, `Biome = "desert"`, `CoastBiome = "desert-coast"`, the texture map from C2's
`terpat04`/`terpat01`/`cliff01` to `desert_sand`/`desert_scrub`/`desert_rock`, the edge, paved and
beach textures, the bare grounds and the `desert_scrub` set. `SeamTiles.cs` (9), `GeneratedSites.cs`
(8), `SessionSpec.cs` (5), `GeneratedMap.cs` (3), `GeneratedStones.cs` (2) and the career pages name
it too. The ground kinds (sand, scrub, rock, water, paved, beach) are an enum.

**Approach.** One profile file per biome beside its tiles, read by both the C# runtime and the
Python generator (A2). It carries the borrowed chapter, the ground kinds with their textures and
overlay edges, the vegetation and clutter sets, and every runtime tuning value: swell, hill field,
beach, surf, sea layout knobs, rock rule, lane clearance, spawn altitude. The fields' mechanics stay
in `Grid`; only their numbers move. The ground-kind enum stays a fixed set of roles with per-biome
names (see Landed). The profile is JSON, its schema documented in `docs/architecture/Mech3.md`.

**Model recommendation.** high, a wide refactor whose whole proof is that nothing changes.

**Verify.** Before and after, over `GeneratedWorld.Solve` seeds 1 to 40, landlocked and coastal:
equal placements, equal vertex height hashes (`GeneratedMap`'s `MapKey`), equal ground codes, equal
object and site lists. Golden shots identical; the 8-chapter regression; one probe each of
`desert,1` and `desert-coast,24` compared pixel for pixel against the pre-lift build.

**⚠ Traps.** Engine-free tests load tiles through `TileSolverTests.Desert`; `SeamTiles.LoadDesert()`
reads through the engine and crashes the test host. A float constant moved into a file can round
differently once parsed; compare hashes, not looks.

## A2 ☑ The tile generator splits into a shared core and the desert's landforms

**Landed.** The tool is two files in `CSVM/data/generated_tiles/`: `tile_core.py`, the shared core, and
`desert_tiles.py`, the desert's landform module, which stays the entry point (`python desert_tiles.py` hands itself
to `tile_core.write`). The core holds the tile format and every mechanism a biome shares: the grid and the ground
role codes, the seam grammar (`reverse`, and `parse`, whose flag letters are the module's own), `profile`, which
reads a seam from the one of it and its reverse that sorts first, the noise and geometry helpers, pinning, the
seam-shared relief and erosion (`settle`), multi-cell footprints (`outer_edges`), the guaranteed-solve enumeration
(`patterns`, with `coarse` and `shares` to split a weight among crossing positions), objects, paint, paths and the
writer, which seeds tile k with 100 + k. The desert's module holds its corner classes (basin `L`, mesa `H`, and how
each meets the sea `S`), its crossings (cliffs, the `w` arroyo seams, shores) and their profiles, its interior
features, sea cut, upper mesas, base and airfield, its ground rule, weights, objects and paint, and its values. It
reads one value from `desert_profile.json`, `rock_slope` as `CLIFF_SLOPE`, the rock rule the game's hills apply
too; no profile key was added. The two design questions:

- **The module interface is a set of names, listed in `tile_core.py`'s docstring.** The core reads off the
  landform module `BIOME` and `BASE_SEAM` (the file's stem and header), `seam_names(a, b)` (the crossings an edge
  between two corner classes may carry), `seam_profile(n, s)` (height and wash along a seam), the relief's
  `RELIEF_HEIGHT` and `RELIEF_WAVE`, erosion's `EROSION_PASSES`, `TALUS_SLOPE` and `EROSION_RATE`, the paths'
  `PATH_HIGH`, `PATH_LOW` and `PATH_FLOOR`, `OBJECTS`, `PAINT`, and `jobs()`: the tiles in seed order, each a name,
  footprint, seams, weight and a `make(seed)` returning heights and ground. A module draws its landforms with the
  core's helpers, finishes each tile with `settle`, and hands `patterns` every corner assignment the game can lay.
  The sea corner `S` is the one class name every biome shares, since `GeneratedWorld` lays it; the other letters are
  the module's. The sea cut (`coast`) stays the desert's, since it reads the desert's heights to tell a beach from a
  sea cliff.
- **`desert_map.py` does not split.** It is PLAN-generated-worlds C10's offline paper-map exploration, superseded by
  the game's own map pictures (`GeneratedMap`), which draw any biome from its tiles and profile. It shares no code
  with the generator (its own `reverse`, `smoothstep` and a stand-in fill over basin and mesa corners) and reads only
  `desert.json` and the desert's ground palettes, so it keeps working as it is and stays the desert's.

**Verified.** The change is Python alone and the tile file is unchanged, so no runtime check moves. `python desert_tiles.py` writes 396 tiles, 3,021,610 bytes, SHA-256
`0836bb2ec2f476b6afaee348d3713eb3dd00059409d6f1b7e73c88783c3f6858`, before and after the split; that is the committed blob (`git hash-object` `b51d03c5`), and the
checkout's copy differs only by the CRLF ending `core.autocrlf` gives it, so `git status` shows `desert.json`
unchanged. Run time: 58 s before alone; in back-to-back pairs whichever ran second was slower (old 66 s then new
77 s; new 62 s then old 89 s), so the split's cost is inside the machine's load noise. The TileSolver, SeamTile and
Generated test filters pass 64.

**Original approach (kept for reference).**

**Goal.** A shared generator core writes any biome's tile file; `desert_tiles.py` becomes the
desert's landform module, and the regenerated `desert.json` is byte-identical.

**Evidence (confidence: direction-sound).** `desert_tiles.py` holds about 70 module-level constants
and the landform vocabulary itself: basin, mesa and sea corner classes, cliffs (`CLIFF_AT`),
arroyos (`ARROYO_*`, `WASH_*`, the `w` seams), basin features, upper tiers, the airfield, paths
(`port_at`, `add_paths`), the guaranteed-solve set (decision 9 of PLAN-generated-worlds) and the
JSON writer. PLAN-generated-worlds B14 measured that a new seam family (tongue seams) cost 399 tiles
and 5.5 MB.

**Approach.** The core keeps what every biome shares: seam naming and profiles, corner classes as
data, the guaranteed-solve enumeration, rotations, multi-cell footprints and overlays, pins, paths,
paint, objects and the writer. A landform module supplies the corner classes' heights and grounds,
its seam crossings, its interior features and its set pieces, reading its values from the A1
profile. The module interface and `desert_map.py`'s place are settled in Landed. The profile is `desert_profile.json` beside `desert.json`, plain JSON with
snake_case keys; its `rock_slope` is the tool's `CLIFF_SLOPE`. `BiomeProfile` refuses an unknown key, so a
generator-only group added there is declared in `BiomeProfile` in the same change.

**Model recommendation.** high, the interface decides how cheap every later biome is.

**Verify.** `python desert_tiles.py` writes a `desert.json` byte-identical to the committed one; the
tool's run time before and after.

**⚠ Traps.** Every seam family multiplies the tile count through the guaranteed-solve set; a
landform that needs a new crossing kind is costed in tiles before it is built.

## A3 ☑ The ground texture generator takes a biome

**Landed.** `CSVM/data/generated_ground/ground_textures.py` is the shared generator and `desert_ground.py` the
desert's recipe, split as the vegetation generators are (`brush1.py` calls `veg_rosette.main`). A biome is chosen by
running its recipe, `python desert_ground.py [--sheet <path>]`; the island's is `island_ground.py`. The generator
reads the biome's profile for the file names: each kind's `texture` stem takes its picture and a `<texture>_normal`
map, each `edge` stem an edge overlay of that picture, and a `bare` name is no file. It keeps what every biome
shares: the noise and painting helpers (`band`, `rank`, `paint`, `relief`), the normal maps, the edge overlay's 4:1
strip, the 1024 px set in `hd/` and its box-filtered 256 px copy, and the contact sheet. The two design questions:

- **A ground kind's recipe is a Python function; the rest of a biome's recipe is module data.** A recipe gives
  `BIOME`, `SEED`, `GROUNDS` (per profile ground kind, a function from a noise generator to its picture and the
  height field its normal map is cut from), `RELIEF` (each kind's normal map strength), `PALETTES`, `EDGE` (the edge
  overlays' ramp and patch noise) and `GROUPS`, the drawing order; `ground_textures.py`'s docstring lists them. The
  desert's five kinds compose their noise five ways (ridged cracks, clipped speckles, bush clumps over a clumping
  field), so a declarative list of noise layers would need an operator vocabulary with one user per operator; a
  function over the shared helpers is shorter and keeps the desert's bytes. The values stay in Python, and the
  profile gains no key.
- **The drawing order is data, since it decides the bytes.** Each group in `GROUPS` draws from its own generator,
  seeded `SEED` plus its index: its kinds' pictures in order, then the edge overlays of the kinds whose profile
  names an `edge`. The desert's `(("sand", "scrub", "rock"), ("paved",), ("beach",))` is the order the old script
  drew in, paving and the beach having come later on generators of their own. `main` refuses a recipe whose groups
  do not draw exactly the profile's ground kinds.

**⚠ Traps.**

- `desert_map.py` loads `desert_ground.py` by path for `PALETTES` (sand, scrub, rock). The recipe keeps them, puts
  its own folder on `sys.path` so that load finds `ground_textures`, and writes only under `__main__`; a recipe that
  wrote on import would regenerate every picture whenever the map is drawn.
- The drawing order is the bytes. A band call added to a function, a kind moved or reordered within a group, or an
  edge given to a kind of an existing group changes every picture drawn after it from that group's generator. A
  new kind goes in a new group.
- Every biome writes into the one folder, and the profile's stems are the only names, so an island stem must not
  repeat a desert one (`island_*`); nothing checks across biomes.
- A recipe function paints with its own module's `PALETTES`: borrowing the desert's `paved` into another recipe
  borrows its colours as well.
- The strip's 4:1 shape and the 1024 and 256 px sizes are the runtime's (the world lays an edge 256 m along a
  border and 64 m across; the HD packs are 1024 px), so they stay in the core. A recipe sets only the edges' ramp
  and patches, one shape for all its edges.

**Verified.** The change is Python alone and the pictures are unchanged, so no runtime check moves. Before the change: SHA256 of all 26 `.png.bin` files (13 in
`generated_ground/`, 13 in `hd/`), and the unchanged script reproduced them in 18.5 s. After it, `python
desert_ground.py --sheet` wrote all 26 byte-identical, and an identical contact sheet; the old script, run from a
scratch copy, wrote the same 26. Run times on a loaded machine: old 18.5 and 20.7 s, new 12.5 and 17.7 s.
`desert_map.py` still loads `PALETTES` through its path import, with the same map tints. `git status` shows no
`.png.bin` change, and the `BiomeProfile|GeneratedWorld` unit filter passes 31. No C# reader or test names a moved
file: the pictures keep their names, and `GeneratedWorld.AddTextures` reads `<texture>_normal` as before.

**Original approach (kept for reference).**

**Goal.** `desert_ground.py` becomes a generator that takes a biome's ground kinds and palette and
writes its textures, normal maps and edge overlays; the desert's output is byte-identical.

**Evidence (confidence: lead-only).** The desert's grounds are `data/generated_ground/desert_*.png.bin`:
sand, scrub, rock, beach and paved, each with a normal map, plus scrub, rock and beach edges, all
written by `desert_ground.py` (12 desert mentions).

**Approach.** (The recipe per ground kind is settled under Landed.) The names it writes are the profile's
`grounds`: each kind's `texture` and `edge` stems (a `bare` name is no file; the runtime draws the kind's own
picture under it).

**Model recommendation.** medium.

**Verify.** The desert's `.png.bin` files byte-identical after regeneration.

## A4 ☑ Any biome launches by name

**Landed.** A stage's biome is a value that flows from the spec to every reader. `BiomeProfile.Known` lists the biomes
a stage can name, one per `<biome>_profile.json` in `data/generated_tiles` (listed through Godot's `DirAccess`, so B6
adds a biome by adding its files; no code list to edit), and `BiomeProfile.Named` finds one in any case and keeps it.
`GeneratedWorld.Parse` returns a `GeneratedStage` (biome, seed, coast), null for an unknown biome or a refused coast.
`WorldSpec` carries the biome as `GeneratedBiome` beside `GeneratedSeed` and `GeneratedCoast` (a career sortie's from its
`GeneratedStage`) and takes the chapter from the profile; an unknown biome's warning lists the known ones.
`SeamTiles.Load(biome)` replaces `LoadDesert`: it reads `<biome>.json` and attaches the profile (`SeamTiles.Profile`).
`Solve` and `Apply` take the profile from the tile set into the `Grid` (`Grid.Profile`), and every former desert static
takes the profile or the grid: `GeneratedWorld.BorderCells(profile)`, `SeaCorners`, `DensityFactor`, `Vegetation`,
`ToneAt` and `AddTextures(grid)`; `GeneratedStones.PerHectare` and `Place`; `GeneratedMap`'s ground files, sea colour,
bed shade, map file name and `Dump(biome, ...)`; `GeneratedSites.Solve(biome, ...)` (was `Desert`), `PinsFor` (border
and coast cells from the tiles' profile) and `Clear`/`Build` with the grid's `lane_clearance`. `PlacementSpec` and
`GameSession` read the stage's `spawn_altitude`, `CareerPorts.Parse` checks each biome port against its own profile's
chapter, `CareerSorties.ResolveSpec` keeps the spec's chapter (the stage set it), and the briefing (`CareerSortiePages`)
loads the contract's biome and uses the contract's chapter, as the flight does. `GeneratedWorld.Chapter`, `Biome`,
`CoastBiome`, `SpawnAltitude`, `CoastCells`, `BorderCells`, `Profile`, `BeachTop`, `SurfRingMetres` and
`BiomeProfile.Desert` are gone, and no shared code names the desert. Tests bind `BiomeProfile.Folder` to the repo's
folder in `TestData`; `TileSolverTests.Desert` parses its set with the desert's profile (`TileSolverTests.DesertProfile`).

- **The tile set carries its profile; `Solve` and `Apply` take no profile argument.** The profile and the tile file are
  one biome's pair, found by one name, so attaching the profile at load makes a world laid with another biome's numbers
  impossible and leaves every `Solve`/`Apply` caller unchanged (35 test call sites and A1's hash harness). A set parsed
  without a profile is never laid (`Fits` refuses it).
- **The coast (the TODO): the profile declares the sea layouts its biome offers.** `sea.layouts`, declared in
  `BiomeProfile.SeaTune`, is the desert's `["landlocked", "coast"]`, each known layout at most once. A plain `<biome>`
  stage lays the first; `<biome>-coast` asks for `coast` and is refused where the list lacks it. The stage keeps its one
  `Coast` flag, so career saves (`generated.coast`) and every reader of `GeneratedCoast` stand. The islands list
  `["archipelago"]`, so `islands-coast` is refused with no further code. The suffix stays a launch choice, not a profile
  field, because a biome may offer both layouts (the desert does) and a stage still picks one.

**Verified.** On the merged tree with A2 and A3, `RunTests.ps1 -Quick` passes (units 1,757, engine 13) and the same
filters pass 1217. A1's hash harness (seeds 1 to 40, landlocked and coastal) gives `e1818f31ebeaf8a8`
before and after, all 109 lines identical. Its per-world section changed only to call `Vegetation(grid.Profile, entry)`;
its named section reads the moved values from the desert's profile and the methods that now take it (`GroundTextures`,
`GroundFiles`), printed as A1's reflection printed the statics they replaced. The build has no warning, and `dotnet test`
filtered to Generated, BiomeProfile, TileSolver, SeamTile, Career, Site and SessionSpec passes 1217. A `--det --freecam`
shot of `generated:desert,1` at (-6144, 600, -6144) facing (1, -0.4, 0.6) has pixmd5 `b22f02f9264e2c00f55cb8fd5866e6d4`,
its PNG byte-identical to A1's. `--stage=generated:plains,3` logs "is not generated:<biome>[-coast][,<seed>] over a known
biome (desert) offering that sea; ignoring" and builds the chapter's world. `GeneratedWorldTests.TheSpecNamesAKnownBiomeAndItsSeed`
pins the parse, a coast refused where a profile offers none included; `BiomeProfileTests` pins the layouts' strictness,
the lookup by name and every known biome's tile set beside its profile.

**⚠ Traps.** The borrowed chapter decides `BorderCells` (`MapEdgeExtender.DefaultBlockCells`: 2 on C1, C2 and C4, 1
elsewhere), so an island set over C3 solves with a 1-cell edge repeat and its guaranteed-solve set must hold for that.
`GeneratedWorld.Centre` is C2's `world1` middle and stays in code; B6 checks C3's area. `GeneratedSites.BaseTile`
(`airfield`) is a career constant: a biome's tile set names its strike base so, or a strike pins nothing.
`Port.StageFor` rolls a coast at `GeneratedCoastShare` whatever the profile offers (career-owned, left as it was; see C14).

**Original approach (kept for reference).**

**Goal.** `--stage=generated:<biome>,<seed>` and `generated:<biome>-coast,<seed>` load the named
profile and tile set; an unknown biome is refused with the known names.

**Evidence (confidence: direction-sound).** `GeneratedWorld.Parse` accepts `desert` and
`desert-coast` only and refuses `plains,3` (`GeneratedWorldTests.TheSpecNamesTheDesertAndItsSeed`);
`SeamTiles.LoadDesert`, `GeneratedSites.Desert` and the career pages name the desert.

**Approach.** The biome name selects the profile; the loaders take it. The name finds
`data/generated_tiles/<biome>_profile.json` and `<biome>.json`: `BiomeProfile.Desert` and `SeamTiles.LoadDesert`
become loads by name, `GeneratedWorld.Profile` the stage's profile, and a `Grid` already keeps the one it was
laid with. `GeneratedWorld.Chapter`, `Biome` and `BorderCells` then follow the stage, and so must
`CareerPorts.Parse`'s check. <TODO: whether the coast
suffix stays a launch choice per biome or becomes a profile field, since an archipelago is always
sea-bordered>

**Model recommendation.** medium.

**Verify.** The parse test extended to a profile list; a probe of `desert,1` unchanged.

**⚠ Traps.** <TODO>

## A5 ☑ A biome lab retunes a biome live and saves its profile

**Landed.** The biome lab (`src/UI/Labs/BiomeLab.cs`, Shift+F6, `--freecam` over a generated world alone) puts every
number of the world's biome profile on a slider beside the value its file holds, and `--debug-biome=<key>:<value>,...
[,apply][,save][,open]` is its scripted twin. The three design questions:

- **The framework is the ocean lab's.** A panel down the right edge built on first open, sliders with no keyboard focus,
  a `--debug-*` twin filtered by `LabSpec` at launch, and Save into the source tree's file (`res://` globalised, refused
  with a warning in an exported build), as `OceanLab` and `--xr-tune` do. The rows are not a hand-kept table:
  `BiomeProfile.Numbers` finds every number of the profile's records by reflection, so the island's profile and any
  later key get a slider with no lab edit. A slider runs from one step to twice the applied value.
- **An apply restarts the session; the ground is not re-laid in place.** `GeneratedWorld.Apply` rewrites a decode of the
  chapter's gamez before `WorldSession.Build`, so everything built from the ground is built from that gamez: chunk meshes
  and colliders, the tile objects stood on the ground (destructible world content in the anim runtime), stones,
  clutter, Rich plants and bed plants, the sea sheet and surf ring, the map edge's copies of the border cells, the
  ocean's shore mask and the coast spray. Re-laying them in place means re-running most of the session build beside a
  live anim runtime. The Launcher's restart path already frees a session and builds one from the same spec behind the
  load screen, so Apply puts the edit in place of the read profile (`BiomeProfile.Replace`) and calls it. Every later
  reader (`SeamTiles.Load`, `GeneratedSites`, the next solve) takes the profile from `Named`, so none is left stale. The
  camera pose (`SpectatorCamera.Pose`, exact) and the open panel carry across, and the script never reruns after an
  apply. The cost is a restart, about 4.3 s on the desert behind the load screen.
- **The writer patches the file's own text.** The profile is hand-laid (inline ground objects, wrapped hill rows, `2.0`
  and `0.30` tokens), which a serializer would have to restate. `BiomeProfile.Write` keeps every byte of the file and
  replaces only the number tokens whose value changed, each in its shortest round-trip form (a whole key an integer), and
  refuses a profile that differs in more than numbers. So an unedited profile writes its file back byte for byte, line
  endings included, and a save is a one-token diff.

Values the tile generator owns: `rock_slope` alone (A2), which the runtime hills read too, so it applies live and its row
notes that the tool's cliffs follow only once `<biome>_tiles.py` regenerates the tiles. `GeneratedMap.MapKey` now hashes the
profile (`BiomeProfile.ToJson`), since the map draws its tone, sea colour and bed shade, which the drawn heights do not
carry. Each apply and save logs one `biome lab:` line naming the changed keys, the save line its path.

**Verified.** On the merged tree `RunTests.ps1 -Quick` passes (units 1,760, engine 13) and `-Suite biome-lab` passes. The build has no warning; `dotnet test` over Generated, BiomeProfile, TileSolver
and SeamTile and the two lab-twin spec tests passes 73. `BiomeProfileTests` pins that writing the parsed
`desert_profile.json` gives back its exact bytes (the checkout's CRLF) and its LF text, that an edit rewrites only its
own tokens (`"depth": 200`, `0.3`, `"coast_cells": 7`) and reads back, and that a chapter change is refused. The
`biome-lab` engine suite passes (an applied hill edit replaces the read profile and the next solve of seed 1 lays higher
ground at 4096 sample points, none lower; one restart asked; the next lab stands its camera at the carried pose; Save to a
scratch copy changes one token and reads back; no save path refuses Save and leaves the file alone). Probes at
(-6144, 600, -6144) facing (1, -0.4, 0.6): the unedited `generated:desert,1` has pixmd5 `b22f02f9264e2c00f55cb8fd5866e6d4`
(A4's). `--debug-biome=hills.depth:200,apply,save` logs the apply, the restart and the save (one line changed,
`"depth": 130` to `200`), and its shot lands on sim frame 14 with pixmd5 `7015464f831397abfcdf4d6d4ceb4149`; a fresh launch
reading the saved file, `--frames=14`, gives `7015464f831397abfcdf4d6d4ceb4149`. The profile was restored from its backup
and `git status` shows it unchanged.

**⚠ Traps.** A shot after a scripted apply lands one sim frame early (the first session's frame counts toward
`--frames`), so its fresh-launch twin takes `--frames` one lower. Apply re-solves the world, so a career sortie's saved
grid lays as before but its hills follow the edit.

**Original approach (kept for reference).**

**Goal.** In a generated world, a lab panel changes the profile's runtime values (hill height and
spacing, swell, beach width, surf, rock rule, vegetation and clutter density), rebuilds the world's
ground in place, and saves the values into the biome's profile file.

**Evidence (confidence: lead-only).** Decision 5. The chapters already retune in labs (the cloud lab,
the livery lab). A desert world's mesh build takes about 300 to 450 ms (`meshes ms` in the generated
world's log line); stones, clutter and vegetation are built from the ground after it.

**Approach.** <TODO: which lab framework to reuse, read off the cloud lab> <TODO: what a live rebuild
must redo: chunk meshes, colliders, stones, clutter, vegetation, the ocean mask, map pictures>
Values the tile generator owns are shown but marked as needing a regeneration.

**Model recommendation.** high, a live rebuild touches every system built from the ground.

**Verify.** Change a hill value in the lab, save, relaunch: the relaunched world matches the live
one. <TODO: the capture>

**⚠ Traps.** A lab tune is not saved until it is on disk: check `git status` and the lab's log line
before committing on it. Map pictures are cached by `MapKey`; a live rebuild must change the key or
the briefing map shows the old ground.

# Wave B, the island biome

## B6 ☑ The island profile and ground over C3

**Landed.** `--stage=generated:islands,<seed>` launches a low island plain under hills over C3, from
`CSVM/data/generated_tiles/islands_profile.json`, the tile set `islands.json` that `island_tiles.py` writes on
`tile_core.py`, and the pictures `island_ground.py` writes on `ground_textures.py` (`island_*` stems, 256 px and `hd/`
1024 px). The desert's bytes stand: A1's hash harness gives `e1818f31ebeaf8a8` before and after with no line different,
and `desert.json` and every `desert_*.png.bin` are untouched.

- **C3, measured** (a temporary engine-free test over C3's gamez: every textured `world1` triangle by
  `VegetationGround.PaintedSurface`, and a 64 m height grid from the textures over 0.3 km², the highest at a sample).
  `world1` is -16384..0 on both axes, 16 x 16 cells of 1024 m. Of the 66,045 samples 90.8 % are sea; the land is
  24.8 km² in two islands (13.2 km², top 504 m, 43 km of coast; 11.1 km², top 367 m) and five islets. Land height
  p10/p25/p50/p75/p90/p99 27/54/121/199/276/438 m, slope p10/p50/p90/p99 0.16/0.40/0.80/1.81, 15.3 % steeper than 0.7,
  relief within 512 m p10/p50/p90 103/211/364 m (C2's 72/113/184). Ground by area: `forest1` 10.5 km² (mean height
  166 m, slope 0.40), `forest1-128` 8.1, `cliff1` 3.4 (69 m, 0.59), `cliff1_toptrans` 2.5, `cliff1_sandtrans` 0.93
  (1 m, flat: the beach palm stand), `hilltrans2` 0.84 (slope 1.6), `cliff1_sidetrans` 0.74, `sand128` 0.49 (the beach),
  `falls-128` 0.37, `rockbase` 0.29 (slope 0.85), `rocktop128` 0.16, the shore strips `shore1`/`shore2` and
  `cliff1_watertrans*` at y = 0, the sea `wtr00000`. Its one clutter template is `cliff1_sandtrans` (six `palmtree1`).
  Its Rich entry (`vegetation.json`) lists `palmtree1` to `3` as the `palms` set, 23.55 a hectare, canopy, picked on
  `forest1`, `forest1-128`, `cliff1`, `cliff1_toptrans` and `cliff1_sidetrans`, and is the Thicken brush.
- **The ground roles.** Grass on sand's role `replaces` `cliff1`, jungle floor on scrub's `forest1` (both picked
  `palms`, so `Vegetation` grows C3's palms on both at the profile's rates), volcanic rock on rock's `rockbase` (no
  pick, as the desert's rock), the beach is `island_beach` (no `replaces`), paving `island_paved`. Palettes (k-means,
  k = 5, sampled colours) from `cliff1`, `forest1`, `rockbase`, `sand128` and `gravelroad` (C3's packed road). The two
  greens are close, since C3's are: grass is drawn as meadow sweeps and tussocks, jungle as lit crowns over dark gaps.
- **The profile's values.** Measured: `chapter`, the four `replaces`, `plants.scrub_per_ha` 23.55 (C3's `palms`),
  `bed_tree_models` (C3's palms), `map.sea_colour` (0.32, 0.49, 0.48, `wtr00000`'s mean). Tuned against C3 over Solve
  seeds 1 to 10 (a temporary test, 64 m samples inside the border): `hills` `metres` 800, `depth` 300, `region_above`
  0.42, `basin` 75, `sea_high` 50 give height p10/p50/p90/max 53/210/348/381 m, slope p10/p50/p90/p99
  0.02/0.23/0.84/1.45 with 15.5 % past 0.7, relief p10/p50/p90 13/183/290 m, and grounds grass 55 %, jungle 21 %, rock
  24 %; C3's broad hilliness (slope p50 0.40) is not reached, its peaks and cliffs being B9's and B10's. `swell.depth`
  12, since 25 swelled the plain under `beach_top` and marked 1.9 % of an inland world beach. Every other value is the
  desert's, TUNE: `spawn_altitude`, `lane_clearance`, `rock_slope`, `beach_top`, `surf`, the unused `sea` knobs, `tone`,
  `density`, `channels` (no island ground reaches their 240 m plateau tops), the other `plants` rates and `stones`.
  `sea.layouts` is `["landlocked"]`: the code lays no archipelago until B7, which changes it.
- **The island tile set** is the plain alone: one corner class, the coastal plain `L` at 60 m (`PLAIN`, TUNE, between
  C3's land p25 and p50 and 40 m over `beach_top`), one seam `LL` and four variants of the all-`LL` tile, the relief and
  erosion as the desert's. Jungle floor is where a second seam-shared relief field passes `JUNGLE_ABOVE`, so its patches
  cross tile edges; rock past `rock_slope`. 4 tiles, 24,607 bytes, written in 0.5 s. The hill field makes the hills.
  The module names its classes in `CLASSES` and their crossings in `seam_names` and `seam_profile`, so B8 adds sea
  corners and shores there and appends its tiles to `jobs()`, keeping these seeds. No base or airfield.
- **`GeneratedWorld.Centre` is derived from the chapter.** `CentreOf(profile)` gives C3 (-8192, -8192) and every other
  chapter (-6144, -6144), as `BorderCells` derives the edge repeat from the chapter; the `Grid` keeps it (`Grid.Centre`),
  and `Apply`, the chunks, the density mask, `GeneratedStones`, `GeneratedMap`'s tone and marks
  (`GeneratedMap.ExtentOf(grid)`) and the spawn over the middle (`GameSession`, `PlacementSpec`) read it. The area is the
  chapter's fact, not a tuning value, and a career sortie solves its grid before any gamez is read, so a table beside
  `BorderCells` is the read that needs nothing loaded. The static `Centre` stays the 12 km chapters' middle for the readers
  without a grid, among them career code this item leaves alone (`GeneratedSites.From`'s lane area,
  `GeneratedMap.Extent` and `MapPixel` on the briefing map), which over the islands sit 2 km off; C13 moves them to the grid's.

**Verified.** On the merged tree `RunTests.ps1 -Quick` passes (units 1,760, engine 13).. In the worktree: the build has no warning; `dotnet test` over Generated,
BiomeProfile, TileSolver, SeamTile, Career and Site passes 921, `BiomeProfileTests` among them checking the islands'
tile set and pictures. `--det --freecam` probes of `generated:islands,1`, `7` and `24` build at solve ms 128 to 161 and
meshes ms 268 to 330 (10 of 10 ground textures, 7 with normal maps); an overview at (-8192, 1400, -4000) and a low oblique
from (-9500, 500, -9500) each, beside the same kinds of pose over C3 itself, in a montage for the user's judgement.

**⚠ Traps.** With one seam every tile edge carries the same `LL` relief field, so the plain's gentle relief and its jungle
patches repeat along every 1 km edge; the hill field and the density noise hide it, and B8's seams break it. The island
greens are near each other because C3's are; the look is the user's call. A biome over C3 lays 2 km off any reader still
on the static `Centre`.

**Original approach (kept for reference).**

**Goal.** An island profile borrowing C3's world, sky, sea, palms and canopy, with its own ground
kinds and textures (sand, jungle floor, grass, volcanic rock, reef shallows <TODO: the list>).

**Evidence (confidence: lead-only).** Decision 1. C3's Enhanced vegetation (crowns, palms and brush
under Thicken) exists on main. <TODO: C3's ground textures and vegetation sets, read off its world>

**Approach.** A profile (A1) and a ground texture recipe (A3); measure C3's own relief, as
PLAN-generated-worlds B19 measured C2's, before tuning heights. The recipe is `island_ground.py` beside
`desert_ground.py`: a function per role (grass on sand, jungle floor on scrub, volcanic rock on rock, the island's
sand as the beach, its paving), palettes read off the C3 textures the kinds `replace` as the desert's were off C2's,
`RELIEF`, `EDGE` and one group, under `island_*` stems; the reef shallows are a sea feature (B11) it does not draw. <TODO>

**Model recommendation.** high.

**Verify.** <TODO>

**⚠ Traps.** <TODO>

## B7 ☑ An archipelago sea

**Landed.** `--stage=generated:islands,<seed>` lays an all-sea border round three to five islands with beaches. `archipelago`
is a known layout (`BiomeProfile.Archipelago`), `islands_profile.json`'s `sea.layouts` is `["archipelago"]`, so
`islands-coast` is refused with no further code, and `GeneratedWorld.LayoutOf(profile, coast)` names the layout a stage
lays: `coast` for a `-coast` stage, else the profile's first. `SeaAllowed` lays it (`SeaCorners` for a coast,
`IslandCorners` for an archipelago), and `Apply`'s sea checks and log follow the layout rather than the `-coast` flag.
`--dump-generated-map` draws an island map with no change.

- **Why not a threshold on noise alone.** A first prototype thresholded 2D noise over the whole lattice (as `SeaCorners`
  does over its strip) at 15 to 18 % of the corners, with `TidySea`'s rules. On the 1 km lattice inside a 1-cell border
  (13 x 13 corners that may be land) the land merged: a median of two islands, one alone on 10 % or more of 100 seeds, at
  every knot spacing (3 to 6 corners) and octave weight tried. A tidy that only sinks land kept them apart but still
  gave a median of two.
- **The algorithm (`IslandCorners`).** The island count is drawn in `islands_min..islands_max`; island j takes
  `size_spread`^j of the land, so sizes fall by a fixed ratio. Each lays a cone (1 at a seeded centre, 0 at a radius from
  its share, plus half a corner) on a rank field that starts as the sea noise (a knot every `knot_corners`, weighed by
  `noise_gain`); a centre is redrawn (up to 100 tries) until its cone clears every earlier one by 1.5 corners. The first
  island's middle holds `StrikeCorners`, the airfield's 4 x 3 corners (either way round), ranked infinite. The highest
  ranked corners inside the border and `margin_cells` become land, as many as leave `land_share` of the 17 x 17 corners
  after `TidyIslands`; the count grows until they do. `TidyIslands` (a sibling of `TidySea`) sinks a one-wide land corner,
  sinks the lower ranked of two land corners across a one-wide sea corner (so islands never join), sinks the lower
  ranked land corner of a cell holding two opposite corners alone, and fills sea not joined to the border.
- **The knobs, in the profile's `sea` group, TUNE.** `land_share` 0.18 of the corners, which draws 19.8 % land (p50); C3
  is 9.2 %. More, because the lattice cannot draw an islet under about 3.4 km² (an island is at least 2 x 2 corners), so
  C3's five islets cannot be drawn and its share would sit in fewer, smaller islands; and a strike needs a 3 x 2 km airfield on land with targets clear of it, and the other
  jobs need ground sites, which a fifth of the map gives on two or three islands besides the base's. `islands_min` 3 and
  `islands_max` 5 for "several"; `size_spread` 0.6, so the second is about 0.6 of the first, as C3's 11.1 km² is 0.84 of its
  13.2; `margin_cells` 0, so land comes within 2 km of the map's edge (1 km of open sea and the shore cut beyond the
  repeated border); `knot_corners` 2 and `noise_gain` 0.8, between 0.6 and 1.0, which gave like counts in the prototype
  (four islands the median); the shapes they draw are the user's to judge. The
  desert carries the five new knobs unread, as the islands carry the coast's: every key is required.
- **The island tile set.** `tile_core.coast` is the desert's sea cut moved into the core with its cliff weight as an
  argument (`desert_tiles.py` passes its old mesa-height smoothstep; `desert.json` regenerates byte-identical, SHA256
  `0836bb2e...`, blob `b51d03c5`). `island_tiles.py` adds the sea corner `S` and the beach shores `LS5`/`LS6`
  (`BEACH_AT`, the desert's beach constants, `cliff` 0) and one `shore` tile per rotation class of the 15 sea-holding
  corner patterns over `L` and `S`, appended to `jobs()`: 23 new tiles (27 in all, `SS-SS-SS-SS` the open sea),
  163,364 bytes (was 24,607, +0.14 MB), written in 6.7 s. No cliff, reef or lagoon.
- **Where a strike's airfield pin goes (rule for C13).** The pin goes on the `StrikeCorners` block of land corners that
  `IslandCorners(seed, profile)` holds on the largest island, its 3 x 2 cells all-land, so `SeaAllowed` (which admits a
  multi-cell tile only where no corner is sea) and the tile's `LL` seams both fit. `TheIslandCornersLayAnArchipelago`
  proves the block on 200 of 200 seeds. `GeneratedSites.PinsFor` cannot pin it today: it reads rows past the coast cells,
  and `islands.json` has no `airfield` tile.

**Verified.** On the merged tree `RunTests.ps1 -Quick` passes (units 1,762, engine 13).

In the worktree: A1's hash harness gives `e1818f31ebeaf8a8` before and after, all lines identical. The build has no warning;
`dotnet test` over Generated, BiomeProfile, TileSolver, SeamTile, Career and Site passes 923 (B6's 921 and two new:
`TheIslandCornersLayAnArchipelago`, 200 seeds of border sea, no one-wide corner, no lone opposite pair, no lake, the share
reached, two to six islands and the airfield block; `AnIslandWorldSolvesItsArchipelago`, 8 seeds solved, every link
matching, the border open sea). `BiomeProfileTests` and `GeneratedWorldTests` pin the new keys, the island count range's
refusal and `islands-coast`'s.

**Evidence.** Seeds 1 to 100 over `GeneratedWorld.Solve` (a temporary test; land is ground above y = 0 at 64 m samples
over the 16 km grid; coast is land-sea sample edges times 64 m times pi/4; min/p10/p50/p90/max):

| Measure | Value |
|---|---|
| Maps solved | 100 of 100 |
| Islands per map (2/3/4/5) | 3/22/55/20 |
| Land share, % | 19.2/19.4/19.8/20.4/22.2 |
| Island area, km² (all) | 3.4/3.8/12.0/25.1/45.5 |
| Largest island, km² | 15.1/18.2/24.1/33.8/45.5 |
| Second island, km² | 5.9/10.0/14.3/18.6/23.5 |
| Coast per island, km | 7.5/8.8/16.0/25.7/42.3 |
| Solve, ms | 78/86/119/167/578 (the first is JIT) |

No islet under 0.25 km² and no stray shore scrap appears. Probes of `islands,1`, `7`, `24` and `42`: `--dump-generated-map`
and a `--det --freecam --no-fog` overview from (-8192, 7000, 3000) facing (0, -0.8, -1), C3's fog hiding the map from any
height that shows it (a fogged shot from 2500 m shows one shore). The game logs seeds 7 and 42 at solve ms 246 and 173,
meshes ms 222 and 133, about 52,200 water quads and 1,845 and 2,098 beach quads. The montage is `.scratch/b7/b7_montage.png` in the worktree, for
the user's judgement. C3 draws no surf ring material, so the islands have none (the log's "surf ring none").

**⚠ Traps.** The coasts are smoother than C3's: its 13.2 km² island has 43 km of coast, an island of 12 km² here about
16 km, since the shore wanders only within each 1 km cell. `TidyIslands` fills every sea not joined to the border, so
B11's lagoons need their own rule. The map's sea draws grey under the world tone, a `GeneratedMap` look the user has not
judged. The two-to-six count: a bump finding no room in 100 tries drops an island, and the noise can raise one islet more
(one map in 200).

**Original approach (kept for reference).**

**Goal.** An island world's border is all sea, and several islands of different sizes stand in it,
laid from 2D noise over the whole map.

**Evidence (confidence: lead-only).** Decision 2. The desert's coast lays the sea along one strip
from 2D noise (`GeneratedWorld.SeaCorners(seed)` and `TidySea`, `CoastCells` 6), with the outer 2
cells repeating at the map edge (PLAN-generated-worlds decision 7).

**Approach.** Generalise `SeaCorners` from a strip to the whole map, with the border forced to sea. The island profile's
`sea.layouts` is `["archipelago"]` (A4): add `archipelago` to `BiomeProfile`'s known layouts, and have `SeaAllowed` lay
it for a plain stage whose profile lists it first. B6 left `islands_profile.json` at `["landlocked"]`; this item makes it `["archipelago"]`, and its grid centre is C3's (-8192, -8192), not C2's.
<TODO: the island count and size distribution, TUNE> <TODO: where a strike's airfield pin goes when
land is scarce>

**Model recommendation.** high.

**Verify.** Over many seeds: island count, size and coastline length distributions; every map
solves; captures of maps.

**⚠ Traps.** `TidySea` turns sea not joined to the open sea into land; B11's lagoons are water inside
a reef, so the rule must know a lagoon from a stray pool.

## B8 ☑ The island base terrain: beaches, coastal plain, hills

**Landed.** An island now reads as a coastal plain that climbs from its beaches to hills inland. The desert draws as
before: A1's hash harness gives `e1818f31ebeaf8a8` before and after with no line different, and `desert.json` and every
`desert_*.png.bin` are untouched (`tile_core.py` did not change). The four design questions:

- **The coastal plain is a world-space field, not an upland corner class.** A second class `H` with plain-to-upland seams
  multiplies the guaranteed-solve set again (the corner patterns over `L`, `H` and `S` with their crossings), and its
  height is fixed per lattice corner, so a 3 km island would rise in 1 km steps wherever the archipelago happened to lay
  `H` corners. The runtime already has what the rise needs: `Grid.BoxShare` (the hills' clear rule) gives, per sample,
  the share of ground within a box that is land. `swell.inland_rise` and `swell.inland_metres` (new profile keys) lift
  the land by `inland_rise` times a smoothstep of that share from 0.5 (a straight shore) to 1 (no sea within
  `inland_metres`), riding with the swell: faded out below `above_sea` on the tile height, so the shore ramp and the
  beach stay, and held at a pin's centre value with the swell, so a pinned box stays level. The hill field grows in by
  the same share (`Inward`), so the coast is plain and the hills stand inland; before it, the hills ran full height to
  the shore ramp and fell over its 200 to 400 m, which put the slope's p90 at 1.2. A small island stays low, a large
  one rises in its middle. The desert's `inland_rise` is 0, which skips the field; `BiomeProfileTests`' every-number check covers both keys.
- **Seam variants: three plain seams, `LL`, `LLa` and `LLb`.** Each carries its own seam-shared relief and jungle field
  (both keyed by the seam's name), so neighbouring cells differ and no one field repeats along every edge. Cost through
  the guaranteed-solve set: 1 seam 24 patterns (1 plain, 23 coast), 2 seams 45, 3 seams 87 (24 plain, 63 coast), 4
  seams 165. Three it is: 90 tiles (B7's 27 kept first with their names and seeds, 63 appended; the shore tiles' heights follow the narrower beach ramp below), 546,553 bytes (B7 163,364, so
  +0.38 MB), written in about 8 s. Over 100 seeds the solver lays 80 of the 90. The all-`LL` plain tile's four variants
  now weigh a quarter each, so all-`LL` counts as one pattern.
- **The surf is C3's own `shore1`.** B7's "C3 has no surf ring material" was a lookup miss: `SceneBuilder.IsSurfTexture`
  matches names starting `srf` (C1B's `srf0001`..`srf0016`, C2's `srf0001`), and C3 draws its foam with `shore1`, a
  painted coast strip (`TextureArchive`'s soft-alpha and painted coastlines; `CoastProfileTests`: U axis, water at 0,
  crossing 0.188). Read off C3's gamez: 487 `shore1` polygons flat at y = 0, 50 m a U across and 127 m a V along, the
  sand side at U 1 (its high-U corner nearer land on 390 of 480); its picture is transparent water, a band of breaking
  foam and then sand. `shore2` (1,030 polygons, 38 m a U) is C3's painted shallows with faint foam, on the sea. The
  profile's `surf` gains `texture` (a chapter texture stem; empty takes the `srf` lookup), `shore_u` and `sea_u` (the
  ring's U at the waterline and at its seaward edge). The islands' are `shore1`, 0.5 and 0, with `ring_metres` 25 and
  `along_metres` 127: the generated ring lies on the sea from the drawn waterline out, and land rises from y = 0
  behind it, so the strip's sand edge (U 0.5) sits at the waterline and its foam band lies in the first metres of sea,
  where C3 lays it flat. The desert's are empty, 0 and 1, and its U is written `f * (sea - shore) - (0 - shore)`, since
  adding a zero turned a -0 U at the waterline into +0 and moved the coastal desert's mesh hash.
- **The hills, tuned toward C3 over the archipelago's land.** `hills.metres` 800 to 650, `depth` 300 to 250,
  `region_above` 0.42 to 0.3 (more of the land is hill country), `swell.inland_rise` 40, `inland_metres` 800 (TUNE). A
  sweep of 30 seeds per setting first: `inland_metres` 1600 left most islands too small to reach a share of 1, so the
  hills faded away (slope p50 0.17); 800 with a 90 m rise put land height p50 at 194 m. The beach ramp inside a shore
  tile (`island_tiles.py` `BEACH_METRES`) is 220 m, not the desert's 380, which marked about 18 % of the land quads
  beach; C3's beaches are narrow strips.

The airfield block (B7's `StrikeCorners`): the inland rise and the hills are held over a pinned tile as the swell and
hills already are (level within 0.7 of its half-size), so the 3 x 2 km block C13 pins is flat; its middle is the
largest island's, where the rise is near its top and changes least. Unpinned, the block carries the hills as the rest
of the island does, which is why C13 must pin it.

**Verified.** On the merged tree `RunTests.ps1 -Quick` passes.

In the worktree: the build has no warning; `dotnet test` over Generated, BiomeProfile, TileSolver, SeamTile, Career and
Site passes 924 (B7's 923 and `AnIslandsLandRisesInlandAndItsPlainEdgesVary`: seeds 1 to 4, land in all-land cells
stands more than 40 m over land in shore cells, and every plain seam variant is laid).

**Evidence.** Seeds 1 to 100 over `GeneratedWorld.Solve` (a temporary engine-free test measuring as B6 measured C3:
land is a 64 m sample above 0.5 m inside the repeated border, slope the central difference over 128 m, relief the span
within 256 m of every second land sample, the lowest clamped at 0):

| Measure | Islands, B8 | B7's hills, no rise, 380 m ramp (30 seeds) | C3 |
|---|---|---|---|
| Maps solved | 100 of 100 | 30 of 30 | |
| Land height p10/p25/p50/p75/p90/p99, m | 30/79/164/271/326/355 | 24/56/163/302/345/368 | 27/54/121/199/276/438 |
| Highest, m | 371 | 380 | 504 |
| Slope p10/p50/p90/p99 | 0.10/0.36/0.77/1.35 | 0.03/0.29/1.18/2.65 | 0.16/0.40/0.80/1.81 |
| Steeper than 0.7 | 13.2 % | 23.0 % | 15.3 % |
| Relief within 512 m p10/p50/p90, m | 97/205/275 | 37/228/354 | 103/211/364 |
| Beach, % of land quads, min/p10/p50/p90/max | 12.4/13.3/15.3/16.9/18.5 | 11.9/12.6/14.0/15.8/16.7 | |
| Grounds grass/jungle/rock/sea/beach, % of the map | 6.4/6.1/5.2/79.2/3.2 | 6.0/5.5/5.8/79.8/2.9 | |
| Solve ms min/p10/p50/p90/max (Debug test host) | 82/88/94/101/137 | | |

The land stands higher than C3's in the middle (p50 164 m against 121 m) and lower at the top (no peak past 371 m; C3's
500 m summits are B10's); slope and relief sit within a few hundredths and metres of C3's at the median and p90, with
the steep tail (p99) short of C3's cliffs (B9). The probes log solve ms 128 to 226 and meshes ms 417 to 518 (B7's 133 and 222), 1,701 to 2,424 beach quads, and "surf ring in shore1.tif material 239, 25 m" on every seed.

Probes (`--det --freecam`) of `generated:islands,1`, `7`, `24` and `42`: a no-fog overview at B7's pose and a low oblique
from 300 m toward the shore nearest the middle, beside C3 at the same overview pose and a low oblique, in
`.scratch/b8/b8_montage.png`, for the user's judgement.

**⚠ Traps.** `inland_metres` is a box half-width over the 32 m samples: an island narrower than about twice it never
reaches a share of 1, so its hills stay small; raising it flattens small islands. The rise and the hills' fade read the
tile heights below 0 as sea, so a lagoon (B11) or a cliff foot below 0 counts as sea too. The ring's `shore1` is a land
strip in the original (`ClassifySurface` calls it land, the ocean mask splits it at its crossing and gives it the
breakers' swash), drawn here on the sea. In the probes it draws a thin white line along every waterline, where C3's own shore shows a band of foam and shallows some tens of metres wide (`c3_low` in the montage); widening it (`ring_metres`, `shore_u`) or adding `shore2` seaward of it is the user's call and B11's shallows. The meshes take about twice B7's time; the ring's 16 m parts over a longer, more ragged waterline are the likely cost, not measured apart.
A seam flag letter is the landform's own; the islands' `a` and `b` mean nothing to the runtime.

**Original approach (kept for reference).**

**Goal.** Island tiles carry beaches, a coastal plain and hills; with B7 an island world solves and
flies.

**Evidence (confidence: lead-only).** The desert's beach (`Ground.Beach`, `BeachTop` 20 m), surf
ring, swash and hill field are biome-neutral mechanisms (PLAN-generated-worlds B4, B19).

**Approach.** The island landform module (A2) with low and coastal corner classes; the hill field
tuned in the island profile. The module (`island_tiles.py`) defines the names `tile_core.py`'s docstring lists and
calls `tile_core.write` on itself; the desert's sea cut (`coast`) reads the desert's heights, so it moves into the
core with those as arguments if the island's shores cut the same way, the desert regenerating byte-identical. B6 left the module with one class, the plain `L` at `PLAIN` 60 m, one seam `LL` and four plain tiles; add the sea corner `S` and its shores in `CLASSES`, `seam_names` and `seam_profile`, and append the new tiles to `jobs()` so the plain tiles keep their seeds. The 60 m plain stands 40 m over `beach_top`, so a beach comes from the shore cut, not the plain. B7 added `S`, the beach shores `LS5`/`LS6` and 23 shore tiles on the core's `coast` (the desert's cut, moved), so an island world already solves and flies with beaches; B8 tunes them and the plain, keeping the shore tiles' seeds by appending. <TODO>

**Model recommendation.** high.

**Verify.** <TODO>

**⚠ Traps.** <TODO>

## B9 ☑ Sea cliffs and ridges

**Landed.** Parts of the islands now stand as rounded, forested highlands that meet the sea in cliffs (235 to 345 m at each probed seed's tallest), where
the rest keep B8's beaches and coastal plain. The desert draws as before: A1's hash harness gives `e1818f31ebeaf8a8`
before and after with no line different, `tile_core.py`, `island_tiles.py`, `desert.json` and `islands.json` are untouched.

- **The highlands are a world-space field, not a corner class.** A ridge class `R` beside `L` and `S` would turn the
  guaranteed-solve set from patterns over two classes (B8's 87 tiles, 0.55 MB) into patterns over three: every corner
  pattern of `L`, `R` and `S` times each edge's seam choices (three plain seams, the plain-to-ridge crossings, two
  shore positions on each of `LS` and `RS`), several hundred tiles and megabytes, and the solver would lay `R` corners
  wherever it pleased, as 1 km steps (B8's objection to an upland class). The runtime already has the shape: the hill
  field's crests. `Grid.Highland` reads the profile's new `ridges` group (`BiomeProfile.RidgeTune`): where a region
  noise of `region_metres` passes `region_above`, the land stands `lift` metres higher and carries ridges up to `depth`
  high, in the hills' crest shape on their own noise channels (16 to 19; `Hill` and `Highland` share `Crests`, and the
  hills' floats are unchanged). No tile byte changes, so the cost is 0 MB.
- **A cliff, the desert's way at runtime.** The desert cuts a sea cliff in the tile tool where a mesa corner meets a sea
  corner (`tile_core.coast`, cliff weight 1: the land keeps its height to within `SEA_CLIFF_METRES` of the sea). The
  highlands do the same over any island shore their region reaches: they grow in over the first `cliff_tile` metres of
  tile height above y = 0 instead of by the inland share (`Inward`), which the hills follow. In a shore tile the ramp
  climbs its first 40 m within about 100 m of the waterline, so the lift rises over three 32 m samples, a face of 150 m
  or more at a slope near 1.5 to 2. A first `cliff_tile` of 3 m put the whole rise between two samples: the waterline
  snapped to the sea samples and the cliff edge drew as 64 m stairs seen from the overview (`ct3_*` shots), for the same
  distribution (30 seeds, slope p99 1.46 against 1.50). Under a highland the rock rule tips steep sand and scrub to rock only on a quad
  whose lowest corner stands below `beach_top` plus `cliff_tile` (60 m): the sea cliff, which draws as rock rather than
  as the beach its low corner would make it. The slopes above keep their jungle and grass, as C3's mountains are forested
  to the top and its `cliff1` family lies on its coasts. Off a highland the hill rule stands, and beyond a highland's
  region the coast keeps its beach and plain. A first cut that tipped every steep highland quad to rock drew the
  highlands as grey rock, which the user turned down beside C3 (the `v1_*` shots).
- **Pins and the airfield block.** The highlands are held off pinned tiles as the hills are (`Hold` with
  `hills.hold_beyond`), so B7's `StrikeCorners` block stays level once C13 pins it; unpinned, it carries a highland as
  it carries the hills. A highland under the block would leave a pinned airfield in a pit (the hills do the same).
- **Rounded crests, tuned toward C3** (TUNE, the look is the user's), over 30-seed sweeps: `ridges` `lift` 50,
  `cliff_tile` 40, `metres` 1500, `depth` 160, `warp` 150, `ridge_width` 2.4, `region_metres` 3000, `region_above` 0.6,
  `region_soft` 0.04, and `hills.depth` 250 to 190, so a hill crest, a ridge crest and the lift together stop near
  C3's top. A `ridge_width` near the hills' 2.6 and a wavelength twice the hills' give broad, rounded crests; the first
  cut's 0.55 at 700 m meshed as sharp pyramids at 64 m quads, which the user turned down. The wider crests also lift the
  slope's p99 to C3's (1.82), since broad high ground meets the cliffs. The desert's `ridges` carry the same numbers
  with `lift` and `depth` 0, which lay none.
- **Coast spray.** `OceanStage` gave the cliff spray `,quays` (the bare sites a generated coast's cliffs are) only for
  a `-coast` stage. It now gives it for any generated world whose layout lays sea: a `-coast` stage, or a biome whose
  first `sea.layouts` entry is not `landlocked` (the archipelago). A landlocked world is unchanged. The islands still
  draw no spray: their probes log `ocean: spray sites cliff=0 bare=0 drawn=0 mechanism=Sprites quays off by the sea`.
  C3's sea state sprays nothing (C3 itself logs `cliff=22 bare=771 drawn=22 ... off by the sea`), and the island
  cliffs give the mask no site, where `desert-coast,2` logs `bare=199 drawn=199`. Why no site is a lead only: the
  islands' surf ring is `shore1`, a painted coast the mask reads as `Coast`, and a bare site is rock off every painted
  coast.
- **B8's mesh time, measured.** The meshes went from B7's 133 to 222 ms to B8's 417 to 518 ms because B8 gave the
  islands a surf ring (`shore1`) where B7 drew none. A temporary engine-free test over a hand-built C3 world (Debug test
  host, best of three) times `Apply` with and without the ring material: 424 to 504 ms against 196 to 225 ms on seeds 1,
  7, 24 and 42, the ring 228 to 279 ms of it. Building the waterline is 8 to 17 ms. `AddSurf` reads `ShoreDistance` at
  the four corners of every sea quad before its early out, about 52,000 quads and 5 million quad lookups, 73 to 175 ms;
  the 1,000 to 1,400 quads near a shore then cut 16 parts each, the rest. The desert's coast pays 74 to 192 ms for its
  ring over its smaller sea. It is cost, not a defect. `AddSurf` now first asks `Grid.NoWaterlineNear` whether any
  waterline piece lies in the quads the four corner reads would scan (a 6 x 6 block) and, if none does and all four
  corners stand under the sea, returns before them, since each read would be `float.MaxValue`. The mesh does not
  change: A1's harness stays `e1818f31ebeaf8a8` with no line different, and the islands' chunk meshes over seeds 1, 7, 24
  and 42 (the harness's mesh hash over the hand-built C3 world) hash the same before and after. The ring then cost 150
  to 309 ms (from 228 to 336 ms on the same, loaded machine); the timings are noisy and the gain is the early-out's share.

**Verified.** The user judged the rework's montage beside C3 and kept it as it is, sheer sea cliffs included (taller
and steeper than C3's coasts). `RunTests.ps1 -Quick` passes on the item's tree (units 1,764, engine 13).

In the worktree: the build has no warning; `dotnet test` over Generated, BiomeProfile, TileSolver, SeamTile, Career
and Site passes 925 (B8's 924 and `AnIslandsHighlandsMeetTheSeaInCliffs`: seeds 1 to 4 each have a highland shore with
land 100 m up within 128 m of the waterline, no steep highland quad is beach, and the desert's `Highland` is 0).

**Evidence.** Seeds 1 to 100 over `GeneratedWorld.Solve`, measured as B8 measured (a temporary engine-free test; land
a 64 m sample above 0.5 m inside the repeated border, slope the central difference over 128 m, relief the span within
256 m of every second land sample). A cliff shore is a land sample with a sea 4-neighbour whose land within 128 m (a
5 x 5 window of 64 m samples) stands 100 m or more; C3's from the 64 m grid B6 built from its ground textures, by the
same rule:

| Measure | Islands, B9 | Islands, B8 | C3 |
|---|---|---|---|
| Maps solved | 100 of 100 | 100 of 100 | |
| Land height p10/p25/p50/p75/p90/p99, m | 39/94/185/266/329/465 | 30/79/164/271/326/355 | 27/54/121/199/276/438 |
| Highest, m (per map min/p50/max) | 357/498/519 | 353/367/373 | 504 |
| Slope p10/p50/p90/p99 | 0.10/0.34/0.78/1.82 | 0.10/0.36/0.77/1.35 | 0.16/0.40/0.80/1.81 |
| Steeper than 0.7 | 12.8 % | 13.2 % | 15.3 % |
| Relief within 512 m p10/p50/p90, m | 98/183/297 | 97/205/275 | 103/211/364 |
| Cliff shores, land 100 m up within 128 m (50 m up) | 41.2 % (83.4 %) | 20.5 % (76.1 %) | 50.2 % (92.6 %) |
| Grounds grass/jungle/rock/sea/beach, % of the map | 7.9/7.5/2.9/79.2/2.6 | 6.4/6.1/5.2/79.2/3.2 | |
| Tiles laid, of 90 | 80 | 80 | |
| Solve ms min/p10/p50/p90/max (Debug test host) | 122/140/175/252/631 | 92/96/108/138/243 | |

The summits reach C3's (per-map p50 499 m, C3 504 m) and height p99 is near it (465 m, C3 438 m); the cliff shores
double toward C3's; slope p90 and p99 sit at C3's (0.78 and 1.82 against 0.80 and 1.81) and the share past 0.7 two
points under it. Rock falls from B8's 5.2 % of the map to 2.9 %, the highland slopes drawing jungle and grass. The middle of the land stands higher than C3's, as in B8. The highland noise adds about
40 to 60 ms to the solve (p50 175 ms on a loaded machine, B8's 108). Tiles and bytes are B8's: 90 tiles, 546,553 bytes.

Probes (`--freecam`) of `generated:islands,1`, `7`, `24` and `42`: B8's no-fog overview from (-8192, 7000, 3000) facing
(0, -0.8, -1), and a `--graphics=enhanced` oblique from 300 m, 700 m out to sea, facing the highest cliff near the middle;
then `--graphics=enhanced --vegetation-quality=rich` low obliques of seeds 1 and 7 from 250 m over jungle floor, and the
same of seed 1 with `--vegetation-quality=original`. C3 is shot at the overview pose, a 500 m oblique of an island
coast and a low oblique with Rich on and off. Earlier island shots were `--det` in Original graphics, so they drew
neither the wave ocean nor the Rich plants. The montage is `.scratch/b9/b9_montage.png` in the worktree, for the
user's judgement: overviews, the cliff obliques with C3's, and Rich on for seeds 1 and 7 and C3 beside two first-cut
cliff shots (`v1_*`, the sharp crests and the grey rock flanks the user turned down). The `ct3_*` shots are the first
`cliff_tile` of 3 m. With Rich off the islands carry no
plants: the original clutter places 0 stamps (`clutter uv lattice: placed=0`, C3 707), since C3's one template is on
`cliff1_sandtrans`, which no island ground answers. What the shots show beside C3: rounded highlands with jungle to
their tops, ending at the sea in rock walls up to 345 m high, taller and sheerer than C3's coasts, where its `cliff1`
family runs down to a beach or a shelf.

**⚠ Traps.** A highland reaches the sea wherever its region noise crosses a coast, so which shores are cliffs is the
region's draw, not the island's shape; a small island inside a region is a cliffed block. The cliff rises over about three 32 m samples; the surf ring and the swash still run along its foot, and a
low quad at its foot can draw as a scrap of beach. A highland is held off a pin as the hills are, so a pinned airfield inside one sits in a pit until C13 keeps
the highlands off the strike block or holds them at the pin's centre as the inland rise is held. `Grid.Highland` reads
tile height below 0 as sea, as the rise and the hills do: a lagoon (B11) or a reef flat below 0 takes no highland. The
highlands read `hills.hold_beyond` for their hold, not a key of their own.

**Original approach (kept for reference).**

**Goal.** Steep ridged highlands that meet the sea in cliffs.

**Evidence (confidence: lead-only).** Decision 3. The desert has cliff coasts where a mesa corner
meets a sea corner (PLAN-generated-worlds B4).

**Approach.** <TODO: a ridged high corner class, or a world-space ridge field as the hill field>
A ridged corner class is a new letter in the island module's `seam_names`, `seam_profile` and the corner
assignments it hands `tile_core.patterns`, with no core change; count its tiles first (A2's trap). B8 made the plain three seams (`LL`, `LLa`, `LLb`): a ridge class meeting the plain crosses all three, so each plain-to-ridge crossing kind is counted against B8's 87 patterns; the hills grow in by the inland share (`Inward`), so a cliff coast needs its own height at the shore, not the hill field.

**Model recommendation.** high.

**Verify.** <TODO>

**⚠ Traps.** <TODO>

## B10 ☑ Volcanic peaks

**Landed.** Up to three volcanic cones stand in the islands' middles, off the highlands, and on 43 of 100 seeds the
first is an active volcano that runs C3's own smoke at its vent. The desert draws as before: A1's hash harness gives
`e1818f31ebeaf8a8` before and after with no line different, and no tile file or tile tool changes.

- **C3's volcano, decoded.** It is the terrain node `volcano1` (model 751, a 1 km cell, x -5121..-4096, z
  -7168..-6144, up to 490.3 m), with two children: `tags` (model 750, four decal triangles in `rocktop128`,
  `crateredge` and `forest1`) and `zwfall01` (no model). The crater's rim stands 471 to 490 m up, 112 m from the vent at
  (-4480, 394, -6400), and the bowl falls straight from the rim to the vent. The flanks fall about 0.7 to the sea 770 to
  810 m out (380 m at 256 m, 277 m at 384 m, 126 m at 640 m). `crateredge` paints the crater out to 181 m, `cliff1_toptrans`
  128 to 405 m, `forest1` the rest, and `falls-128` a waterfall down one flank. The effect is the def `volcano1`
  (`ACTIVATION ON_STARTUP`, root node `volcano1`), from C3's reader `volcanosmoke.zrd`: one sequence `bigsmoke` with a
  `PUFFER_STATE bigsmoke1` `AT_NODE world1` at (-4480, 390, -6400), every 5 s, world velocity (0, 50, 0), acceleration
  (2, 5, 0), friction 0.9, wind 0.1, size 34.5 to 44.2 growing to 2.5, life 40 to 65 s, textures `fire_f01` to
  `fire_f06`, colours white for the first 5 % of a puff's life, then grey 0.1 fading to black and clear, `NEAR_FADE` 1
  to 75 m and `FAR_FADE` 2000 to 3000 m (the install's one `FAR_FADE` spelling), looping for ever. The glow is the puff's
  first 5 %, its fire frames drawn white; the def carries no light, sound or effect. The compiled def is in the
  `mis_anim` of IA1, M01, M04, M05 and MP1 to MP3, not M02 or M03; M01's objectives 26 and 30 wait on it as `EXECUTED`.
  C3 builds it as any world puffer: the log says `puffer 'bigsmoke1' on 'world1' built ... [def volcano1]`.
- **Why it never ran on an island world.** The generated world drops every partition entry with geometry, `volcano1`
  among them, so the def finds no root and never starts: an island probe at C3's vent logs no `bigsmoke1`, where C3's
  logs it among 11 puffer emitters.
- **Cones are a world field, as the hills and highlands are.** No tile byte changes. `Grid` tries samples 256 m apart in
  a seeded order and keeps up to `volcanoes.cones` of them: all tile ground within the foot land (`BoxShare`), no
  `Highland` at the middle or at 64 points round half the foot and the foot, clear of every pin by the foot and
  `hills.hold_beyond`, and `spacing` from earlier cones. A cone stands over the ground beneath it (`Math.Max`) up to
  `summit`, its flanks at `slope` from its rim; one with a crater sinks inside a `crater_metres` rim to a vent
  `crater_depth` below, as model 751 is shaped. A cone with no crater rounds its top over the crater's width into the
  flanks' slope: a first cut ran the flanks to a point, which the 64 m mesh drew as a sharp pyramid (the `pre_islands3_cone` shot),
  the look the user turned down for B9's first ridges. The numbers are C3's: `summit` 490, `slope` 0.7, `crater_metres`
  112, `crater_depth` 90, so a crater cone's foot is 812 m out and a plain cone's 852 m (with its pad, below). Since a cone tops out at C3's summit
  and never stands on a highland, nothing stacks: no map's top passes B9's 519 m, and the lowest map top rises from
  357 m to 488 m.
- **Ground.** A crater's lip square is rock ground drawn in C3's own `crateredge` material (`volcanoes.crater_texture`,
  `Grid.CraterVent`, `Grid.CraterAt`). The square is the crater's radius in whole 64 m quads each way from the vent
  (`Grid.CraterLip`, 128 m for 112 m), which is the square C3's `crateredge` spans: model 751 lays the texture four
  ways mirrored round the vent, UV (1, 1) at the vent and (0, 0) at the square's corners 181 m out, and the chunk
  mesh lays it the same way, `u = 1 - |dx| / 128`, `v = 1 - |dz| / 128`. The texture runs from dark rock at (1, 1) to
  forest green at (0, 0), so the lip fades to the jungle round it, and the quads round the square take no island rock
edge overlay (`AddEdges`), which had drawn a grey band round it (the `v3_*` shots). A first cut drew the crater in the island rock (the
  `pre_islands1_crater` and `pre_islands2_caldera` shots, pale grey), and a second drew `crateredge` top-down over a
  disc 1.6 rim radii across, which the 64 m quads cut into a ragged ring with blocks of jungle at the lip (the
  `v2_islands1_crater` shot); the user turned both down. A cone's flanks keep the tile's grass and jungle, off the hills'
  steep-rock rule, as C3's flanks are forest. The map's rock falls from 2.9 % to 2.5 %, where a cone covers a hill
  region's steep quads. The funnel keeps C3's 90 m from rim to vent: the 64 m mesh holds the vent and the ring 64 to
  91 m out (451 to 462 m), as model 751 holds only the vent and its 112 m rim.
- **Pads for bases.** A dormant cone's top, and a dormant caldera's floor, are level out to `volcanoes.pad_metres` (96 m)
  at the summit (490 m) or the vent (400 m); the rounded top or the funnel begins past it, and a caldera's pad stops at
  0.9 of its rim. On the 64 m mesh every vertex within 91 m of the middle stands level, so the four quads round it, a
  128 m square, are flat: a 100 m footprint rises 0 m, where the career's placement rule (`GroundPlacer.Fits`,
  `CareerTunes.MaxPlacementSlopeDeg` 8 degrees) allows 14 m across 100 m. Without the pad a rounded top rose 13 m over
  the first 64 m and a funnel was a point. The active volcano has no pad. The pad widens a plain cone's foot from 756 m
  to 852 m, and the site test reads the wider foot, so a few seeds lose a cone (3 maps of 100 lay none, 43 seeds carry a
  volcano where 45 did).
- **The active volcano.** `active_share` 0.5 of the seeds make their first cone the volcano, always with a crater;
  `caldera_share` 0.5 of the other cones carry a crater too. On a volcano seed `Apply` adds an empty node named `anim`
  (`volcano1`) in the vent's cell, so C3's def binds and runs, and `WorldSession` gives `AnimRuntime.PufferMove` the vent:
  the def's `PUFFER_STATE` offset is a world point off `world1` at the origin, so the vent replaces it whole (one copy
  of the payload kept per event, as the def re-asserts each frame). A seed without a volcano adds no node, so the def
  stays idle. Nothing of the game's files enters the repo: the def, the puffer and its textures are read from the
  install at runtime.
- **The landmark.** `Grid.Landmarks` lists the cones as `Landmark(Kind, Position, Radius, PadRadius)`, the volcano
  first: `GeneratedWorld.VolcanoKind` at its vent (400 m on every volcano seed), `ConeKind` at a dormant cone's top or
  vent, the foot's radius, and the pad's radius (96 m on a dormant cone, 0 on the volcano), level at the position's
  height. `Grid.Volcano` is the active one or null. It is read-only: the career's site catalogue, the
  patrol waypoint or a zeppelin's circuit round it, is C13's to wire.

**Verified.** The user judged the montages beside C3. They asked for the crater to be smoothed (radial `crateredge`, no
jungle blocks at the lip) and for the grey rock band round it to go, and kept about half the seeds active. `RunTests.ps1
-Quick` passes on the item's tree (units 1,765, engine 13).

In the worktree: the build has no warning; `dotnet test` over Generated, BiomeProfile, TileSolver, SeamTile, Career
and Site passes, with `AnIslandsConesStandOffHighlandsAndSomeSeedsCarryAVolcano`: seeds 1 to 8 each lay one to three
cones on land, 300 m up or more, with no highland at their middles or round half their feet and their feet; the
volcano seeds among them (1, 5, 6, 8) have the vent 90 m under the summit in a `crateredge` rock crater with a rim
above it and no pad, the others (2, 3, 4, 7) none; every dormant cone's pad is 50 m or more and level across 100 m by
the career's 8 degree rule; the desert, landlocked and coastal, lays no cone. `BiomeProfileTests` lists `volcanoes.cones`
among the whole numbers.

**Evidence.** Seeds 1 to 100 over `GeneratedWorld.Solve`, measured as B8 and B9 measured (a temporary engine-free test;
land a 64 m sample above 0.5 m inside the repeated border, slope the central difference over 128 m, relief the span
within 256 m of every second land sample, a cliff shore a land sample with a sea 4-neighbour whose land within 128 m
stands 100 m or more). The B9 column is the same tree with `volcanoes.cones` 0, which reproduces B9's table to the
digit; C3's is B9's:

| Measure | Islands, B10 | Islands, B9 | C3 |
|---|---|---|---|
| Maps solved | 100 of 100 | 100 of 100 | |
| Land height p10/p25/p50/p75/p90/p99, m | 39/95/190/271/346/471 | 39/94/185/266/329/465 | 27/54/121/199/276/438 |
| Highest, m (per map min/p50/max) | 488/498/519 | 357/498/519 | 504 |
| Slope p10/p50/p90/p99 | 0.10/0.35/0.76/1.81 | 0.10/0.34/0.78/1.82 | 0.16/0.40/0.80/1.81 |
| Steeper than 0.7 | 12.5 % | 12.8 % | 15.3 % |
| Relief within 512 m p10/p50/p90, m | 103/191/312 | 98/183/297 | 103/211/364 |
| Cliff shores, land 100 m up within 128 m (50 m up) | 41.2 % (83.4 %) | 41.2 % (83.4 %) | 50.2 % (92.6 %) |
| Grounds grass/jungle/rock/sea/beach, % of the map | 8.1/7.6/2.5/79.2/2.6 | 7.9/7.5/2.9/79.2/2.6 | |
| Cones per map 0/1/2/3 | 3/15/35/47 | | one volcano |
| Seeds with an active volcano | 43 of 100 | | |
| Solve ms min/p10/p50/p90/max (Debug test host) | 112/121/145/163/238 | 101/106/138/202/288 | |

The volcano seeds are 1, 5, 6, 8, 11, 16 to 20, 22, 24 to 26, 28, 33, 36 to 39, 41, 45 to 47, 50, 55, 56, 77, 78, 80
to 84, 88, 89, 91, 93 to 97 and 100. Every cone keeps off the highlands (0 of 64 points round each foot and half foot on
a highland, over all 226 cones). The land's upper half rises a little (p90 329 to 346 m) and the relief with it; the
summits, the slope tail and the cliff shores stay B9's. The cones add about 10 to 30 ms to the solve on a loaded
machine (an earlier back-to-back pair gave p50 160 ms against 138 ms).

Probes (`--freecam`): B9's no-fog overview of `generated:islands,1` and `5` (volcano seeds), `2` and `7` (none) and
C3; `--graphics=enhanced` obliques 1800 m west of the landmark and 250 m above it, facing east, of the volcanoes of
seeds 1 and 6 after 15 s, the dormant cone of seed 3 and caldera of seed 2, and C3's volcano at the same framing; then
the plume after 40 s from 600 m off the vent of seeds 1 and 8 and C3, and the crater from 300 m over its west rim after
10 s on seed 1 and C3. On every volcano seed the log reads `puffer 'bigsmoke1' on 'world1' built ... [def volcano1]`
and `1 puffer emitter(s): bigsmoke1`; seed 8's plume and C3's draw alike. The montage is `.scratch/b10/b10_montage.png`
in the worktree, for the user's judgement, with the first cuts as `pre_*` and `v2_*` shots. Row 1's far overviews
predate the crater mapping and the pads, which they are too far out to show; a close overview of seed 1's volcano from
1.9 km up (`islands1_close`) and the seed 1 volcano, seed 1 crater, seed 3 cone and seed 2 caldera shots are taken
on the final tree.

**⚠ Traps.** The landmark is the volcano's vent in its crater, 90 m under the rim, not the summit: a waypoint flown at
the landmark's height flies into the crater wall, so a mission's circuit wants the foot's radius out and the rim's height
up. The def runs only in a mission whose `mis_anim` carries it: IA1 (the career's `CareerDirector.HostMission`), M01,
M04, M05 and MP1 to MP3, not M02 or M03. `PufferMove` assumes `world1` stands at the origin, as every chapter's does, and
names the def by its anim name, which for C3's is also its root node's. A cone stands over the ground with `Math.Max`, so
a hill rising past a cone's flank shows through it, and the hills' steep-rock rule is off under a cone's foot. The map
(`GeneratedMap`) draws a cone by its shade only, not its crater's runtime rock, as it skips the hills' rock. Ground targets
(`GeneratedSites`) are not kept off a cone or its crater. A dormant caldera's pad is crater rock, which the catalogue's
ground candidates refuse (`!rock`), so C13 offering it as a base reads `Landmark.PadRadius` rather than the rock rule; a
dormant dome's pad keeps the tile's grass or jungle. A pad is level only on the chunk mesh's vertices within 91 m of the
middle: a footprint wider than the 128 m square round it reaches the rounded top or the crater wall. `Grid.Highland` reads tile height below 0 as sea and the cones
need all land within the foot, so a lagoon (B11) inside an island's middle keeps a cone off it.

**Original approach (kept for reference).**

**Goal.** A few tall cones or calderas give an island a summit. One of them may be an active volcano,
borrowed from C3, which has one: its crater and the effects C3 runs on it, read off C3's world and anim
data rather than invented. Only some seeds carry
one, and it is a landmark the site catalogue names, so a mission can send the flight to it (a patrol
waypoint, a zeppelin's circuit round it); C13 wires that.

**Evidence (confidence: lead-only).** Decision 3. Multi-cell set pieces are laid after the fill by
`TileSolver.Overlay` with no world re-rolls (PLAN-generated-worlds B18).

**Approach.** B8's inland rise and hills are world fields held off pins; a cone field keyed on the same inland share (`BoxShare` of land) would stand peaks in island middles with no tile cost. B9's highlands already put each map's top near C3's (per-map p50 499 m, land p99 417 m): a cone standing on a highland adds to its lift and ridges, so B10 keeps cones off highland regions (`Grid.Highland` above 0) or lowers `ridges` and `hills.depth` to make room, and re-measures B9's table.

**Model recommendation.** high.

## B11 ☑ Reefs and lagoons

**Landed.** An island's grounds now meet along the waterline, the height and noise-warped edge fields instead of the
64 m quads, its sea lightens over the shallows as C3's does, and on about half the seeds a reef stands off some beach
coasts with a lagoon of shallows inside it and surf on the reef, where nothing grows. The desert draws as
before: A1's hash harness gives `e1818f31ebeaf8a8` before and after with no line different, and no tile file or tile
tool changes.

- **Why the beach stepped.** Two causes, both per quad. B10's `ConeTop` floored a cone at 0 past its foot, and the cone
  stands over the ground with `Math.Max`, so on every seed with a cone (97 of 100) every sea sample stood at y = 0
  instead of the tile's -8 m floor. No quad dipped under the sea, `AboveSea` cut nothing, and the land ended where the
  tile's ground code said water: the sand's sea edge stepped along the quads. `ConeTop` now runs its flanks on below the
  sea, so the floor keeps its depth and the shore is cut at y = 0 along the triangles. Inland, beach was a whole quad
  whose lowest corner stood below `beach_top`, so its upper edge stepped too.
- **The beach is cut along the height (`beach_blend`, a new top-level profile key).** Above 0, a beach quad is cut along
  `beach_top` per triangle (`Cut`, as `AboveSea` cuts at y = 0): sand below, the tile's own grass or jungle above
  (`Grid.TileGroundAt`, the ground before the beach rule). A sea quad with a corner above y = 0 draws its land as beach,
  so the waterline follows the height there too. The beach's edge overlay fades from the cut over `beach_blend` metres
  across the ground on every grass and jungle piece (`AddFade`, V from the height over the slope, a 64 m repeat along
  the diagonal), in place of the per-side overlay `AddEdges` lays. A first cut read V from the height alone, which
  packed the overlay's patches into a few metres on a steep shore and drew as a comb. The islands' `beach_blend` is 16 m; the desert's is 0, which keeps
  its per-quad beach. This was the cheapest of the four ways: a per-vertex blend weight or a shader blend needs a new
  material path, and a UV-mapped shore strip as C3 lays needs a strip mesh; the cut reuses `Keep`.
- **Inland borders follow edge fields (`ground_edges`, a new profile group).** Grass and jungle come from the tile
  file's ground code per quad and rock from the slope rule per quad, so neither has a height to cut along. Each gets a
  field instead (`Grid.EdgeField`, built on first use): at each mesh vertex the share of its four quads that are rock
  (crater rock left out) or tile jungle, less a half, plus a noise of `metres` (200 m) a cell and `noise` (0.3) deep,
  held under a half so no ground appears where none of its quads is. Rock, jungle and grass quads are cut per triangle
  along the rock field and then the jungle field (`Natural`, `Split`), as the beach is cut along its top, and each
  fades into its neighbour by its own edge overlay over `fade` (16 m) across the border (`AddFade`, the field over its
  slope, `FieldMetres`), in place of `AddEdges`' per-side bands. 16 m across matches the overlay's 64 m repeat along,
  so its patches stay round. `GroundAt` stays per quad, so stones, sites and the rock rule read as before. A crater's
  lip square is not cut and counts as no rock, so no rock rings it. The desert's `metres` is 0, per quad. A bare
  quad (the density noise) is still chosen per quad; it draws the same picture under another name, so it shows only as
  plant cover.
- **The sea's shallows (`shallows`, a new profile group).** C3's turquoise band off its coasts under Enhanced is its
  sea sheet's vertex colour: the ocean mask rasterises the base sheet's vertex colours into its tint texture
  (`OceanMask.TintImage`), and the ocean draws the texture's mean times that tint. C3's `--dump-ocean-mask` tint is
  about (170, 182, 202) in open sea and white at its coasts, the mean falling from about 225 within 200 m of land to
  185 by 700 to 800 m. The generated sea drew every vertex at the chapter's mean tint (0.72, 0.76, 0.82). Now each sea
  vertex's tint lightens toward white with `Grid.Shallowness`: full within `near_metres` (150 m) of the coast,
  reading the land share within `far_metres` (700 m) as a distance, out to nothing by `far_metres`, and full over a
  lagoon (`reefs.fade_metres` past the reef line). Original's sea sheet shows it too, as C3's does.
- **No plants on open sand.** C3's beaches in Enhanced from 1.5 km are bare sand below the forest's edge. The islands'
  sand carried the same brush palms as the reef. With a blended beach, `DensityMask` is also 0 on land below
  `beach_top`, so plants start where the beach ends.
- **No plants on the reef.** The dark clumps on seed 24's reef were the Thicken brush's palms (`VegetationScatter.Brushed`):
  it stands its set on any texture no pick names and that is not sea, and the surf strips' `shore1` is a painted coast,
  not sea, under a density mask whose noise ran over the sea too. With a reef, `DensityMask` is 0 over the sea and on a
  lagoon's islets (`Grid.LagoonIsletAt`: land pieces of up to 32 mesh vertices with a vertex inside the reef line). The
  Rich picks key on grass and jungle and the original clutter places none on an island world, so neither reaches the
  reef.
- **The reef is a world field, as the hills, highlands and cones are.** No tile byte changes. `Grid.ReefDistance` reads
  a field built on first use (`Reefs`): the share of land within `reefs.metres` (500 m) round each sample, less
  `reefs.share` (0.1), as metres off a straight shore, so the reef line lies about 400 m off a straight coast and
  closes over coves. Where a region noise (channel 20, `region_metres` 4000, `region_above` 0.5, `region_soft` 0.06)
  passes, the reef stands; off it, and before the highlands' region begins, the field falls below 0, so the reef runs
  ashore smoothly and keeps off the cliffs. `seed_share` 0.5 of the seeds lay reefs at all, so worlds differ.
  `Grid.LagoonAt` is the lagoon: under the sea and inside the reef line.
- **The lagoon is open sea, not lattice corners.** It is laid in the sea the archipelago already has, joined to the open
  sea under the reef, so `TidyIslands` never meets it and needs no exemption. A lagoon cut into an island's corners
  would have been a lake to the tidy and a new corner class to the tile set.
- **Drawn with C3's own strips.** Over every sea quad near a reef, `AddReef` cuts 16 m parts (as `AddSurf` does) to the
  sea and lays two flat strips at y = 0. The lagoon draws C3's `shore2` (`reefs.shallows_texture`, painted shallows) at
  priority 1, its U fading in from the reef line over `fade_metres` (60 m) and then rippling across the texture's opaque
  middle, every `shallows_metres` (38 m, C3's metres a U). The reef's surf draws the surf ring's `shore1` at priority 2,
  `surf_metres` (12 m) each side of the line, U `surf_u` (0.45, the foam) on the line and 0 (open water) at both edges.
  The plan's earlier trap line, that C3 draws no surf ring material, was B7's lookup miss: C3's surf is `shore1` (B8).
- **Cost.** The reef, the edge fields and the shallows add no solve time: each field is built on the first mesh read.
  The meshes take 821 to 1,247 ms in the final probes (B10's overviews 1,177 to 1,206 ms). With the sea floor below 0
  again, `AddSurf`'s early out for a sea quad with no waterline near fires as B9 meant it to, which took the beach-only
  tree to 480 to 966 ms; the edge-field cuts put back about 350 ms of it. A hand-built C3 world's `Apply` takes 1.0 to
  2.1 s on the Debug test host (seeds 1 to 20).

**Verified.** The user judged three rounds of montages beside C3. After the first they asked for the inland edges,
C3's Enhanced shallows and a reef without plants. After the second they asked for the beach fade's comb to go and for
the sand to be bare in Enhanced. They landed the third, with the sand/rock saw teeth and grass specks left as traps.
`RunTests.ps1 -Quick` passes on genworld with the item merged.

In the worktree: the build has no warning; `dotnet test` over Generated, BiomeProfile, TileSolver, SeamTile, Career
and Site passes 928, with two new tests. `AnIslandsGroundsFollowTheirFieldsAndItsReefDrawsOnSomeSeeds`
(`GeneratedWorldTests`, over a hand-built C3 world): on seeds 1 and 7 under 30 % of the beach's, rock's and jungle's
outline lies along a 64 m quad line, where over 45 % does with `beach_blend` and `ground_edges.metres` 0; seed 24
draws `shore2` shallows and a priority-2 `shore1` reef, seed 1 neither, and on both the sea's tint spans over 0.2;
the desert's `beach_blend`, `ground_edges.metres` and `shallows.far_metres` are 0. `SomeIslandSeedsLayAReefWhoseLagoonIsOpenSea` (`TileSolverTests`): of seeds 1
to 8 some lay a lagoon and some none, every lagoon point is under the sea and joined to the map's edge through it, and
none lies on a highland; the desert lays none.

**Evidence.** Seeds 1 to 100 over `GeneratedWorld.Solve`, measured as B8 to B10 measured (a temporary engine-free test).
The beach outline is the share, by length, of the beach material's outline edges (edges no second beach polygon
shares) that lie along a 64 m quad line, over seeds 1 to 20 applied to a hand-built C3 world. A lagoon point is a 64 m
mesh vertex inside the repeated border where `LagoonAt` holds; a coast with a lagoon is a land vertex beside the sea
with a lagoon point within 128 m. The B10 column is B10's table; its beach outline is this tree with `ConeTop`'s floor
put back and `beach_blend` 0, B10's drawing, and its rock and jungle outlines this tree with `ground_edges.metres` 0:

| Measure | Islands, B11 | Islands, B10 | C3 |
|---|---|---|---|
| Maps solved | 100 of 100 | 100 of 100 | |
| Land height p10/p25/p50/p75/p90/p99, m | 39/95/190/271/346/471 | 39/95/190/271/346/471 | 27/54/121/199/276/438 |
| Highest, m (per map min/p50/max) | 488/498/519 | 488/498/519 | 504 |
| Slope p10/p50/p90/p99 | 0.10/0.35/0.77/1.82 | 0.10/0.35/0.76/1.81 | 0.16/0.40/0.80/1.81 |
| Steeper than 0.7 | 12.6 % | 12.5 % | 15.3 % |
| Relief within 512 m p10/p50/p90, m | 103/191/312 | 103/191/312 | 103/211/364 |
| Cliff shores, land 100 m up within 128 m (50 m up) | 41.2 % (83.4 %) | 41.2 % (83.4 %) | 50.2 % (92.6 %) |
| Grounds grass/jungle/rock/sea/beach, % of the map | 8.1/7.6/2.6/79.2/2.6 | 8.1/7.6/2.5/79.2/2.6 | |
| Beach outline on quad lines, min/p50/max (seeds 1 to 20) | 15.7/19.4/25.5 % | 100/100/100 % | none, its coasts are painted strips |
| Rock outline on quad lines, min/p50/max | 10.2/13.5/16.4 % | 88.7/93.7/97.4 % | |
| Jungle outline on quad lines, min/p50/max | 3.7/4.9/6.4 % | 100/100/100 % | |
| Sea tint (ocean mask, sRGB) open/coast, seed 24 | 183,193,209 / 255; 10 % of the mask brighter than 230 | 183,193,209 everywhere | about 170,182,202 / 255, the mean 225 within 200 m falling to 185 by 800 m |
| Seeds with a lagoon of 0.5 km² or more | 51 of 100 | none | no reef; 1.2 km² of `shore2` in 15 runs |
| Lagoon per map, km² min/p10/p50/p90/max | 0/0/1.92/6.94/9.91 | none | |
| Lagoon, % of the sea | 1.7 % | none | |
| Coast with a lagoon within 128 m | 14.9 % | none | |
| Solve ms min/p10/p50/p90/max (Debug test host) | 109/112/121/145/175 | 112/121/145/163/238 | |

The land's numbers are B10's: the reef changes no height, and the sea floor's return to -8 m moves only the slope at
the coast (p90 0.76 to 0.77) and tips a few shore quads to rock (2.5 % to 2.6 %). With the floor back but the beach
drawn per quad, 51 to 53 % of the outline lies on quad lines (the waterline is cut, the beach top still steps). The
reef seeds are 2, 4, 9, 12, 13, 17, 23 to 25, 27 to 30, 32, 35, 38 to 40, 43 to 45, 47, 50, 52, 53, 57 to 64, 67, 69,
71 to 74, 78, 79, 82, 85, 88, 91, 94 to 96 and 98 to 100 (a lagoon of 0.5 km² or more); seeds 1, 7 and 42 carry none.

Probes (`--freecam`): a no-fog overview from B7's pose of `generated:islands,1`, `7`, `24` and `42` and C3; seeds 1 and 7
from 1.5 km up over a beach coast with the inland borders in view, seed 1 also in Enhanced, beside a C3 beach in Enhanced
from 1.5 km (`c3_beach_a`, from (-7800, 1500, -3700) facing (0, -1.6, -1)) (the first cut's before
shots are `pre_*`); seed 24's reef and lagoon from 2.5 km up and in
an oblique from 300 m, 1.5 km out to sea, both in Original and `--graphics=enhanced`, beside C3's coast at the same
framing. The montages are `.scratch/b11/beach_montage.png` and `.scratch/b11/b11_montage.png` in the worktree, single
shots in `.scratch/b11/shots`, for the user's judgement. In them rock patches round off and grass and jungle meet in warped lines, the sea lightens toward the coasts in Original, the lagoon reads lighter than the open sea in Enhanced, the reef, its islets and the beach sand carry no plant. The probes log `lagoon shallows in shore2.tif material 238`
on every island seed.

**⚠ Traps.** Under Enhanced the lagoon reads by its tint alone: `SceneBuilder.FadeFor` fades painted shallows (`shore2`)
out whole there, as it does C3's, so `shore2` draws only in Original. The tint is per 64 m sea vertex; a lagoon
narrower than that tints only partly. The edge fields cut every natural quad into up to six pieces, which costs mesh
time and vertices; a quad of one ground is rebuilt from new vertices too. A bare quad is still chosen per quad. Where a beach meets a rock quad the sand's edge keeps small saw teeth, since
the beach below its top is not cut along the rock field. A vertex standing just over `beach_top` in the sand draws a
speck of grass. The reef's field reads land as the final ground above y = 0, so a cone's flank
reaching the sea moves the reef with it. `GeneratedMap` draws no reef or lagoon. A lagoon is sea to every reader
(`WaterAt`, the sites, the inland share), so nothing stands in it. `ReefDistance` is `float.MinValue` with no reef
in the profile and -1e9 on a seed without one.

**Original approach (kept for reference).**

**Goal.** Shallow water inside a reef ring, with surf breaking on the reef. First, the beaches lose their blocks
(the user's direction): seen from above, the sand's edge steps along the 64 m ground quads (B7 to B10 overviews).
The beach should follow the waterline and the height smoothly, as C3's painted coasts do.

**Evidence (confidence: lead-only).** Decision 3. The sea is flat at y = 0 and the surf ring follows
the drawn waterline (`Grid.ShoreDistance`, PLAN-generated-worlds B4).

**Approach.** A reef line as a world field off the beach coasts, with the shallows in C3's `shore2` and a second surf
strip in `shore1` along it; the beach cut along the height and the waterline. B8 draws the shore's surf with C3's `shore1` through `surf.texture`; C3's `shore2` (painted shallows, 38 m a U) is the candidate for the shallows band. The inland share reads every tile height below 0 as sea, so a lagoon counts as sea and the plain beside it stays low. B9's highlands also read tile height below 0 as sea and meet it in a cliff with no beach, so a reef belongs off the beach coasts; a reef laid off a highland shore runs at a cliff's foot.

**Model recommendation.** high.

**Verify.** Over many seeds: the beach outline's share on quad lines, the lagoon's area and the seeds that carry one;
the desert's hash; overviews and obliques of a reef beside C3's coast.

**⚠ Traps.** See B7: lagoons are water the sea tidy must keep. `TidyIslands` fills every lattice corner of sea not
joined to the border, so a lagoon laid on corners needs an exemption there; one inside a tile (below the 1 km lattice)
never meets it. C3's surf is `shore1` (B8), so a reef's surf borrows the surf ring's material.

## B12 ☑ Jungle valleys

**Landed.** An island's valley floors and low inland ground are now jungle, its Rich canopy stands about as thick as
C3's, and with Rich off its beaches carry C3's own palm stand along their tops. The desert draws as before: A1's hash
harness gives `e1818f31ebeaf8a8` before and after with no line different, and no tile file or tile tool changes.

- **C3, measured** (a temporary engine-free test over C3's gamez: every textured `world1` triangle above 0.5 m, Rich
  density 23.55 a hectare on a picked texture times `vegetation/C3.bin`, binned by height, slope, valley position (the
  height less the mean within 512 m, the sea as 0) and the land share within 800 m). C3's canopy is nearly even: about
  21 plants a hectare on 89 % of its land, 20 to 22 in every height, valley and inland band. It thins only on slopes past
  1 (12.8 a hectare), where its unpicked `hilltrans2` and `rockbase` lie, and in the coastal band (17.9). Its brush mask
  is neutral (mean 0.998 over land), and its grass `cliff1` is picked at the jungle's full rate. Its jungle floor
  (`forest1` and `forest1-128`) is 66 % of the land, 41 % on valley floors more than 40 m under the mean and 68 to 86 %
  elsewhere. So C3 does not thin its canopy up the slopes; the plan's goal is read as valleys at C3's density and grass
  slopes somewhat thinner. C3's palm stand is its one clutter template, on `cliff1_sandtrans`: 0.93 km², about 16 km of
  strip some 57 m wide at a mean 1.3 m up, the sand below the grass, at 7,062 m² a texture repeat, 707 palms placed.
- **Jungle valleys are a world field (`jungle`, a new profile group).** `Grid.Jungle` reads how far the land stands under
  the mean height within `valley_metres` (400 m, `BoxShare` over the final heights, the sea as 0), past `valley_below`
  (0), in units of `valley_soft` (20 m). A sand quad whose middle reads 0 or more is scrub; and B11's scrub edge field
  takes the larger of its own value and this one, so the valley's jungle border follows the height, not the 64 m quads.
  The tile's own jungle stands as before. Valley floors include B9's highland floors between crests and the coastal
  lowland under a high interior.
- **The canopy toward C3's.** `density.bare_below` 0.45 to 0.35 (bare quads 28 % to 11 % of the land; C3 has none bare)
  and `plants.sand_per_ha` 6 to 12 (TUNE: C3's grass grows 23.55; half keeps the grass slopes thinner than the jungle
  floors, as the goal asks). A slope thinning of the mask was tried and dropped: the rock rule already takes 64 % of
  the land past slope 1, more than C3's steep textures, so it moved the islands away from C3.
- **Rich off: a palm strip the template stamps (`beach_palms`, a new profile group).** The beach answers no chapter
  texture, so no template stamped it. Each beach piece's last `metres` (57) across below `beach_top`, measured as the
  beach fade measures, goes into `Grid.TemplateGround`, mapped top-down at `repeat_metres` (84 m, C3's 7,062 m²), and
  `ClutterBuilder.TemplateGround` hands those triangles to C3's template on `texture` (`cliff1_sandtrans`) after the
  world's polygons. Nothing draws them. So C3's six palms a repeat stand on the sand along the beach top, under Original
  and Rich alike, as C3's do. The strip holds only where a noise of `clump_metres` (150 m, channel 23) passes
  `clump_above` (0.57), about a third of it, so the palms stand in groups along some stretches: 310 to 680 a world over
  seeds 1, 2, 7, 24 and 42 (seed 1 524; its probe logs `clutter uv lattice: placed=544`), near C3's 707, where the even strip laid about 1,800. Two earlier cuts were
  turned down: the strip on the grass above the beach top, where the palms hid against the grass at 200 m, and an even
  row along every beach, which the user found too regular beside C3.
- **The desert's values lay nothing**: `jungle.valley_metres` 0 and `beach_palms.texture` empty. Every key is required.

**Verified.** The user kept the canopy as the first montage drew it, asked for the beach palms to stand sparser and
in groups rather than in an even row, and landed the second montage. `RunTests.ps1 -Quick` passes on genworld with the
item merged.

In the worktree: the build has no warning; `dotnet test` over Generated, BiomeProfile, TileSolver, SeamTile, Career,
Site and Vegetation passes 1,020, with two new tests in `GeneratedWorldTests`.
`AnIslandsValleyFloorsCarryDenserCanopyThanItsUpperSlopes`: on seeds 1 and 7 every sand or scrub quad whose `Jungle`
reads 0 or more is scrub, and the Rich plants a hectare (the ground's rate times `DensityMask`) on quads 20 m or more
under the mean stand over 1.1 times those on quads 40 m or more over it; the desert's `Jungle` is `float.MinValue`.
`AnIslandsBeachTopsCarryAPalmStripTheTemplateStamps`: seed 1 lays a strip in `cliff1_sandtrans.tif`, owned by its
chunks, on the sand between y = 0 and `beach_top`, at 84 m squared a repeat, 200 to 1,500 palms; the desert lays none.

**Evidence.** Seeds 1 to 20 over `GeneratedWorld.Solve` (a temporary engine-free test, 64 m quads inside the border; a
quad's Rich plants are its ground's rate times `DensityMask`, 0 on a bare quad; valley position as C3's). The B11 column
is this tree with B11's values (`jungle.valley_metres` 0, `bare_below` 0.45, `sand_per_ha` 6), which reproduces B11's
mask to the digit. "Plantable" leaves out rock and beach quads.

| Measure | Islands, B12 | Islands, B11 | C3 |
|---|---|---|---|
| Rich plants a hectare of land | 15.7 | 8.8 | 20.8 |
| Land with plants | 68 % | 51 % | 89 % |
| Jungle floor, % of land | 51 % | 38 % | 66 % |
| Plants a hectare of plantable land | 19.7 | 11.1 | 20.8 |
| Valley floor, more than 40 m under the mean (plantable) | 22.2 | 10.4 | 20.1 |
| Upper ground, more than 40 m over the mean (plantable) | 17.9 | 11.1 | 21.2 |
| Height 60 to 120 / 200 to 300 / over 300 m (plantable) | 22.3 / 19.2 / 16.9 | 11.9 / 11.2 / 9.3 | 21.9 / 21.1 / 22.0 |
| Slope past 1 (all land) | 6.8 | 3.8 | 12.8 |
| Rock / beach / bare quads, % of land | 13 / 8 / 11 | 13 / 8 / 28 | |
| Template palms a world (seeds 1, 7, 24, from the strip's repeats) | 524 / 313 / 614 | 0 | 707 placed |
| Template palms a km inside a clump | about 48 | none | about 48 |
| `DensityMask` ms (Debug test host) | 40 to 73 | 40 to 92 | |

The islands' land below 60 m stays sparser than C3's (its 0 to 20 m band is the bare beach B11 made, where C3's forest
reaches the shore) and its rock share is B9's and B10's; neither is this item's.

**Cost (desktop).** `--freecam --graphics=enhanced --vegetation-quality=rich --perf --no-vsync` over the middle of
seeds 1, 7 and 24 from 1.5 km, B11's values against B12's on one build (before the palm clumps, which only cut stamps), the mean of the last ten 60-frame windows:
the Rich stamps kept rise from 26,622 / 24,570 / 22,515 to 68,340 / 64,535 / 62,141; frame ms 2.87 / 2.85 / 3.00 to
2.80 / 2.78 / 2.93 and GPU ms 1.48 / 1.52 / 1.48 to 1.57 / 1.60 / 1.53, so about 0.1 ms of GPU; the clutter's start-up
2,077 / 1,227 / 2,086 ms to 2,297 / 1,959 / 2,433 ms. Solve (about 183 ms) and meshes (735 to 999 ms) are unchanged
within noise. The Steam Deck check is owed.

Probes (`--freecam --graphics=enhanced`): obliques about 400 m over a jungle valley floor of seeds 1 (from (-13152,
571, -8392) facing (0, -0.4, 1)) and 7 (from (-6301, 536, -5149) facing (-0.71, -0.4, -0.71)), Rich on and off, beside
C3 at B9's Rich pose; the same valleys with B11's values; seed 1's beach from 1.5 km (B11's pose), from 200 m and from
60 m with Rich off, beside C3's. The montage is `.scratch/b12/b12_montage.png` in the worktree, single shots in
`.scratch/b12/shots`, for the user's judgement.

**⚠ Traps.** `Jungle` reads the sea as 0 in the mean, so the coastal lowland under a high interior reads as a valley and
turns jungle; a lagoon is sea there too. The field is read at a quad's middle for `GroundAt` and at mesh vertices for
the drawn border, so a quad's per-quad ground and its drawn jungle can disagree near the border, as B11's fields do.
The palm strip is never drawn, so nothing shows where its stamps come from; `GeneratedMap` does not mark it. Its stamps
ignore the density mask (the original's never read it), so they stand on bare sand and on a lagoon's sandy islets
where the Rich brush grows none. Its owner is the chunk node, so a mission script switching a chunk off hides them. The
grass's 12 a hectare is a TUNE, half C3's. B11's sand/rock saw teeth and grass specks are untouched: this item's cuts
do not reach them.

**Original approach (kept for reference).**

**Goal.** Dense canopy on valley floors and low ground, thinning up the slopes.

**Evidence (confidence: lead-only).** Decision 3. Rich plants and clutter key on the ground
textures (PLAN-generated-worlds B19: new rock grows none).

**Approach.** A jungle ground kind keyed on height and slope, or density from a field. B8's jungle floor follows a seam-shared relief field per tile (three plain seams now); the inland share (`Inward`) is a ready field for keying canopy to low inland ground. B9's highland ridges (`Grid.Highland`, the hills' crest shape) leave floors between crests, the valleys to key on; under a highland only the sea cliff is rock, so its slopes keep jungle and grass and the Rich plants that pick them.

**Model recommendation.** medium.

# Wave C, missions over the islands

## C13 ☑ Career missions fly over a generated island world

**Landed.** All nine career jobs (patrol, strike, bounty, duel, ground defence, client defence, escort, zeppelin
assault and cargo raid) generate, place and win over `--stage=generated:islands,<seed>`; A20 had landed, so the zeppelin
jobs fly too. The desert draws and places as before: A1's hash harness gives `e1818f31ebeaf8a8` before and after with no
line different.

- **The airfield.** `island_tiles.py` appends `airfield`: the desert's 3 x 2 layout (`desert_tiles.py`'s pad, paving,
  paint and buildings, imported until the core holds set pieces in C15) on the plain at `PLAIN`, `LL` on its ten outer
  edges, weight 0, grass on the pad. It adds one tile and no seam, so the guaranteed-solve set is unchanged (B8's 87
  patterns): 91 tiles, 584,417 bytes (B8 546,553, +38 KB), the first 90 equal to the committed file's (parsed). Its
  buildings with no chapter of their own name C2, the desert's borrowed chapter, since the islands borrow C3.
- **The pin.** `GeneratedSites.PinsFor(contract, tiles, coast, world)` pins it over an archipelago on
  `GeneratedWorld.StrikeBlock(seed, profile)`, the cells `IslandCorners` holds whole on the largest island, turned by the
  contract's drawn rotation or the next so it lies along the block. The world seed is the call's (`GameSession`,
  `Launcher`'s map dump, `GeneratedSites.Solve`), else the contract's `Generated.Seed` (the briefing's draft); with
  neither it pins nothing. The desert keeps its row rule.
- **The pit, measured and filled.** B9's trap held: the hills and highlands are held flat over a pin and rise round it.
  Over seeds 1 to 100 (strike seed 8, a temporary engine-free test; land within 800 m of the box, sea left out, relative to
  the pad's middle) the median of that land stood +65 m over the pad (per-seed medians p10/p50/p90/max -2/65/121/182 m) and
  95 of 100 boxes had a highland within 800 m. A new profile key, `hills.hold_mean`, holds the hills and highlands over a
  pin at that share of their mean over the land in the band one `hold_beyond` past the hold's fade, in place of 0. The
  islands' is 1, the desert's 0 (the old flat hold, bit for bit). A first cut took the mean over the held box itself, which
  is the island's high middle: the pad stood over its surroundings (per-seed medians -96/-43/-8/15 m). The band's mean
  gives -62/-11/26/43 m: the pad stands at the level of the land round it, which runs on up or down into hills past the
  fade. Held flat the pads stood 82 to 118 m up; now seeds 91 to 100 stand 156 to 279 m up and world 1 at 209 m.
- **The lanes.** `GeneratedSites.From` lays its route windows over `Grid.Centre`, so an island world's lanes cover its
  16 km and not a 12 km square 2 km off. The tiles' path pieces run over the sea too (the islands have no `PATH_HIGH`
  class), so lanes cross open water at the lane clearance; a ground candidate is still only a lane point `Fits` passes,
  which refuses water. The other static-`Centre` readers in career code are the briefing chart's (fenced, below).
- **Landmarks.** `SiteCatalogue.Landmarks` (`LandmarkSite`: kind, middle, foot radius, circling route) names
  `Grid.Landmarks`, the volcano first. The volcano gets `gen_volcano`: the lane route passing nearest it joined by a link
  to a ring round its foot (at least 8 points, legs within `MaxLeg`, each `Clear` of its ground), added after the hulls
  and bases so they place as before. `MissionGenerator.Patrol` flies that route where the catalogue has one, after its
  route draw, so every later draw stands; its first wave spawns on the lane's leading points and the net carries it round
  the volcano. Cones are named with no route.
- **The place.** `CareerPorts.PlaceOf` gives a biome no port flies the name of the port flying its borrowed chapter:
  "Kapuai Islands" for the islands until C14's port, so the title card and the briefing's "Over ..." line name it.
- **Spawns and targets.** No new rule was needed: `Fits` refuses water (a lagoon is under y = 0, so `WaterAt`) and
  slopes past 8 degrees (cliffs), rock is refused as a candidate, and `Lift` clears every aircraft. The new tests pin it.

**Verified.** The user judged the probe montage (each job's opening, the airfield plateau, the volcano waypoint) and
landed it. The complete `RunTests.ps1` passes on genworld with the item merged.

In the worktree: the build has no warning; `dotnet test` over Generated, BiomeProfile, TileSolver, SeamTile, Career,
Site and Mission passes 1,147, three of them new in `IslandSitesTests`. `AnIslandStrikePinsItsAirfieldOnTheLargestIsland`:
worlds 1 to 6 pin on the strike block, turned along it, no sea in the box, paving level within 0.5 m, the land round
within 60 m of the pad, every placed target on the base; no world seed pins nothing. `TheCareersJobsFlyOverIslands`: the
nine first-offer jobs of career seeds 1 to 30 generate on worlds 1 and 2, every lane point over the grid's middle, the
start and every enemy at the lane clearance, and the placer drops no target and stands each off the sea and lagoons and
level across its footprint. `APatrolOverAVolcanoWorldCirclesIt`: world 1's catalogue names its landmarks, the volcano's
route rings its foot clear of the ground, the patrol's first wave flies it; world 2 flies a lane, the desert names none,
and the islands' place is Kapuai Islands.

**Evidence.** A throwaway engine suite (reverted) through `RunProbe.ps1 --run-tests`, each `--career-seed=` sortie on
`--stage=generated:islands,<world>` built and forced to a win with the career suites' own endings (`Win`, `FlyBounty`,
`DefendTheSite`, `DefendTheClient`, `EscortPastEveryRaider`, `BoardAtTheBay`, `RaidTheTransport`, and every enemy
crashed for the patrol and duel):

| Job (career seed) | World 1 (volcano) | World 2 |
|---|---|---|
| Patrol (10) | won, route `gen_volcano`, 9 enemies | won, route `gen_lane_2_1` |
| Strike (8) | won, 9 of 9 targets placed on the pad at 209 m | won, 9 of 9 placed (box turned) |
| Bounty (3) | won, ace on `gen_lane_2_2` | won |
| Duel (2) | won | won |
| Ground defence (4) | won, 5 of 5 placed | won, 5 of 5 placed |
| Client defence (1) | won | |
| Escort (5) | won | |
| Zeppelin assault (30) | won, boarded at the bay | |
| Cargo raid (7) | won, boarded | |

Every run logged 0 engine errors. The catalogue on world 1 holds 37 routes and 23 ground candidates (38 and 7 on the
base with the strike's pin) and 3 zeppelin starts. Shots in `.scratch/c13/shots` and the montage
`.scratch/c13/c13_montage.png` in the worktree: each job's opening on world 1, the airfield from 700 m and from 250 m on
worlds 1 and 2, world 1's map with the airfield, the volcano and a patrol plane at its ring waypoint. The suite's
off-screen camera draws no sky (the grey), as the career suites' photographs do.

**⚠ Traps.** `PinsFor` needs the world seed over an archipelago; a caller that passes none and whose contract carries no
`Generated` stage pins nothing, so the strike's candidates fall back to every lane point. The airfield's layout is
imported from `desert_tiles.py`, so a change to the desert's airfield regenerates both sets. `hills.hold_mean` lifts the
pad with its surroundings: the airfield stands up to about 280 m, and a pin among the highest ground stands highest.
The volcano's route is the patrol's whenever the catalogue has one, so every patrol on a volcano seed flies it. The
patrol's centre (`RouteSite.Centre`) is the mean of the lane and the ring, so the player's approach heads between them.
Lanes cross open sea. The ring sits at the cone's foot, so its points fly about 150 m over the lower flank, well under the
490 m summit. A base on world 6 offers three ground candidates, fewer than the desert's four or more on its tested seeds; the
cause (the turned box's buildings or paving over the 400 m candidate lattice) is not measured.

**Fenced change needed (briefing chart).** `CareerSortieDraft.GeneratedChart` (`CSVM/src/UI/Campaign/CareerSortiePages.cs`)
centres its window and crops the map over the static `GeneratedMap.Extent`, 2 km off an island grid's, so the chart
shows the wrong window and its picture sits 128 px off the marks. The fix passes the grid's extent:
`GeneratedChart(MapFor(...)?.Bitmap, file, GeneratedMap.ExtentOf(grid))` in `Open`, a parameter `Rect2? world = null`
before `pixels`, `var extent = world ?? GeneratedMap.Extent;`, and both crops through `GeneratedMap.MapPixel(extent, ...)`,
now public. The desert's chart is unchanged (its extent is the static one).

**Suggested next (not built).** Patrols with more than one encounter: a patrol route of several waypoints (lane hubs,
the volcano, a cone's pad) with a wave held at each, released as the flight nears it, in place of one centre. A zeppelin
circuit round the volcano for the cargo raid and escort hulls (`Hulls` places them on lane loops today). A dormant
caldera's or cone's pad as a strike or ground-defence site (C15).

**Original approach (kept for reference).**

**Goal.** Patrol, strike, bounty, duel and ground defence fly and resolve over an island world, and
the zeppelin jobs if PLAN-generated-worlds A20 landed.

**Evidence (confidence: lead-only).** On the desert those five jobs load, place and win
(PLAN-generated-worlds, the career merge's probes); sites come from the solved grid, and spawns
are lifted to 150 m over their ground (`GeneratedSites.Lift`).

**Approach.** The airfield's place (B7): `GeneratedSites.PinsFor` pins the base on the
`StrikeCorners` block of land that `GeneratedWorld.IslandCorners(seed, profile)` holds whole on the largest island (4 x 3
corners, either way round), so its 3 x 2 cells have no sea corner. Its row rule (past the coast cells) does not hold over
an archipelago. `islands.json` needs an `airfield` tile with `LL` seams first, and `GeneratedSites.From`'s lane area moves
to the grid's centre (B6). The volcano (B10), where a seed has one, is a landmark the site catalogue names, so a
patrol can take it as a waypoint and a zeppelin can circle it; the career's mission builders (career-owned) decide
when to use it. Base pads in sizes are C15; C13 places a strike's buildings as the desert does today.

**Model recommendation.** medium.

## C15 ☑ Base pads in three sizes, on both biomes

**Landed.** A generated world lays flat base pads in three sizes on both biomes, and a strike or a ground defence asks for
the sizes it needs and stands its buildings on them.

- **The cost decided the shapes.** The small (about 100 m) and medium (about 300 m) pads are no tiles: a 1 km tile holds
  either many times over, and a world-space levelling held like a pin costs no seam or tile. The large pad is the 2 x 2
  tile set piece the desert already carried as `base-flat` (weight 0, unused since the airfield took the strike), its
  level pad about 1.3 km across with C2's outpost on it. The islands gain the same tile on their plain with `LL` on its
  eight outer edges: one tile, no seam, so the guaranteed-solve set is unchanged (B8's 87 patterns). `islands.json` is
  92 tiles, 608,912 bytes (C13 584,417, +24 KB), its first 91 tiles equal to the committed file's (parsed). The desert's
  tile file does not change.
- **The core holds the set pieces.** `tile_core.py` now holds the flat base and the airfield (cells, pad shapes, objects
  and paint), which `desert_tiles.py` and `island_tiles.py` both import, so the islands no longer import the desert. The
  desert's two set pieces regenerate byte-identical (heights, ground, objects and paint checked against `desert.json`).
- **Large pads after the fill.** `TileSolver.Lay` puts a count of `base-flat` (the profile's `pads.large_min` to
  `large_max`, drawn on its own seeded stream) over a solved grid. A box needs a ring of one-cell cells round it off the
  border, the pins and other multi-cell tiles, and no sea corner in it. Each neighbour across an outer edge takes the
  one-cell tile with its own seams but `LL` facing the box. The islands' three plain seams would leave a box whose eight
  edges are all `LL` in about 1 in 6,500 blocks, so overlaying where the fill already matched (as `Overlay` lays the upper
  mesas) would almost never lay one; re-seaming the ring needs no new tile, since every corner-consistent seam set has
  one. Only the box and its ring change. The grid holds the swell, hills, highlands and channels off a large pad as off a
  pin, and a cone keeps its foot off its box (pins keep their wider hold).
- **Small and medium pads in a world-space field.** After the fields, `Grid.FieldPads` tries sites 256 m apart in a
  seeded order, medium first. A site's ground out to 1.3 times its radius plus `fade_metres` must stand 5 m over the beach,
  off tile rock, water, paving and channel beds, its levelled part rising no more than `relief` and its fade's ring within
  twice that of the level, clear of held boxes, cones' feet and `spacing` from other pads. `Level` sets the ground to the
  middle's mean inside a noise-ragged rim (1 to 1.3 times the radius), easing back over the fade, so no edge follows the
  quads, and turns the tile's scrub inside the rim to sand, a clearing the scrub edge field blends (B11's fields).
  The Rich density mask is 0 on every pad, large ones included (`Grid.PadAt`), so the brush stands no plant there. No jungle valley turns
  a pad's sand to scrub.
- **The profile's `pads` group** (both biomes): `small` 1 to 3, `medium` 0 to 2, `large` 0 to 1, radii 60, 170 and 500 m,
  `spacing` 1,500 m. The desert's `fade_metres` 150 and `relief` 30; the islands' 200 and 50, since their hills left a
  medium pad on 22 of 100 worlds at 30 m (now 53).
- **The catalogue offers them.** `SiteCatalogue.Pads` (`PadSite`: size, middle, level radius, the height a flight clears
  it at). `GeneratedSites.Build` offers the grid's pads, each pinned base (the strike's airfield) as a large pad of
  `BaseRadius`, and each landmark with a `PadRadius` (a dormant cone's top or caldera floor, 96 m) as a small pad. A
  caldera floor is crater rock, so it comes from its pad radius, not through the `!rock` ground rule.
- **The mission's request.** `MissionGenerator.PadsFor(contract)`, on its own `"pads"` stream: a strike asks one or two
  pads of different sizes, a ground defence one small or medium, every other job none. `OnPads` takes, per size, a pad of
  that size or the next larger, the first drawn and the rest the nearest within `CareerTunes.PadReach` (5 km), and puts
  `CareerTunes.PadTargets` of each size's targets (2 to 3, 3 to 4, 4 to 5) round a ring at 0.6 to 1 of the pad's room;
  the flak stays 200 m off a target as before. A catalogue with no pads (every chapter's) flies the old cluster and draws
  as before. The strike still pins its airfield, which is offered as a large pad.

**Verified.** The user judged the montage (islands clearings, desert pads, caldera floor) and landed it. Targeted runs pass with 0 warnings; A1's harness gives the desert's old hash with every pad count at 0. Career strikes on two-size pads won on islands and desert world 2, and a caldera-floor strike won; every probe logged 0 engine errors.

In the worktree: the build has no warning; `dotnet test` over Generated, BiomeProfile, TileSolver, SeamTile, Career, Site
and Mission passes 1,151, four of them new in `GeneratedPadsTests`. `APadMovesOnlyItsOwnGround`: desert worlds 1 to 4,
landlocked and coastal, against the same profile with every count 0: every moved cell lies in a large pad's box or ring,
every moved height within a large pad's box plus 1,624 m (its ring and the hills' 600 m look) or a field pad's fade, and
elsewhere under a millimetre (the running box sums' rounding); every link still matches. `EveryPadIsLevelDryAndSpaced`:
both biomes' worlds 1 to 10, every pad level within 2 m on the 64 m mesh, dry, holding a supply dump by `GroundPlacer.Fits`,
spaced, counts within the profile, a large pad's cells `base-flat`, all three sizes seen. `AStrikeAsksForPadsAndBuildsOnThem`:
`PadsFor`'s rules over 200 seeds; a two-size strike over worlds 1 to 4 per biome stands every building on a pad, on two pads
on at least one world each, the placer dropping none; a patrol's enemies equal with and without pads. `ACalderaFloorHoldsABase`:
island worlds 1 to 8 offer each cone's pad as a small pad at its level top, a caldera among them, and a strike sent there
stands on it. The C13 tests now check the strike's buildings on the offered pads (the airfield among them), the valley
floor test skips pads (a clearing, no jungle) and the density mask test reads 0 on pads.

**Evidence.**

The desert's hash (A1's harness, `.scratch/c15/A1LiftHashTests.cs.txt` in the worktree, seeds 1 to 40 landlocked and coastal): with every pad
count 0 it gives `e1818f31ebeaf8a8`, as before. With the shipped counts it gives `35da5d6565c21c63`: every one of the 80
world lines moves, since every desert world lays at least one small pad. The parts that move are the mesh, grid and
pinned grid on all 80, the stones on 79, the plants (the density mask, 0 on pads) on 75, the sites on 67 and the pinned
sites on 70. The cell-level test above
shows what moves inside them.

Pad counts over seeds 1 to 100 (worlds with 0, 1, 2, 3 of a size; `GeneratedWorld.Solve` with no pins):

| | Small | Medium | Large | Cones (0, 1, 2, 3) |
|---|---|---|---|---|
| Desert | 0, 34, 33, 33 (mean 1.99) | 33, 34, 33 (1.00) | 53, 47 (0.47) | none |
| Islands | 0, 34, 33, 33 (1.99) | 47, 32, 21 (0.74) | 49, 51 (0.51) | 5, 22, 37, 36 (no large pad: 3, 15, 35, 47) |

A throwaway engine suite (reverted) through `RunProbe.ps1 --run-tests`, each `--career-seed=` strike on
`--stage=generated:<biome>,<world>` built and forced to a win with the career suites' `Win`:

| Career seed, world | Asks | Buildings stood on | Result |
|---|---|---|---|
| 70, islands 2 | medium + small | 4 on the medium pad at (-12352, -8768), 3 on a dormant cone's top at (-13568, -8192), 490 m | won |
| 70, desert 2 | medium + small | 4 on the medium pad at (-1408, -9600), 3 on the small pad at (-3840, -7680) | won |
| 155, islands 2 | small | 2 on the caldera floor at (-11008, -9216), 400 m, crater rock, and 3 flak there | won |
| 229, islands 2 | small | 3 on the same caldera floor | won |

Every run logged 0 engine errors. Seed 102 (a threat 1 strike, also on the caldera) ended with no ending under `Win`, and
fails the same way on plain C3 with no stage, so the harness's threat 1 case, not the pads, is at fault (not chased).
Shots in `.scratch/c15/shots` and the montage `.scratch/c15/c15_montage.png` in the worktree: each pad size from the air
on islands and desert, the caldera, and the strike openings (two of them launch inside the moored zeppelin's hangar).

**⚠ Traps.** The 64 m mesh draws a 60 m pad's rim between level and eased vertices, so a pad reads level within about
1 m in its middle and up to 2.6 m across its whole radius (islands, worst of 100 worlds), under the placer's 5.3 m over a
supply dump. A large pad takes island land a cone could have stood on: 5 of 100 island worlds lay no cone (3 without large
pads). Any world laying a large pad changes every height after it in its rows and columns by float rounding (the box
sums), so a hash moves even where the ground does not. The desert's strike always pins its airfield, which is a large
pad, so a desert strike asking a large pad mostly flies to the airfield. `PadReach` keeps a second pad within 5 km of the
first; past it the strike flies one base. The pads' field runs after the hills, so a later field added after it must keep
off `Grid.Pads`. A ground defence on pads raids the pad, not the mooring.

**Fenced change needed (not built).** None for the pads to fly: the briefing's `CareerSortieDraft.Open` calls
`GeneratedSites.From`, which now offers the pads, so its mission matches the flight's. The briefing chart could mark each
pad the strike hits (`MissionSpec.Targets` already holds the points); that is a `CareerSortiePages.cs` change left out.

**Suggested next (not built).** A board's generated strike could roll its request against the world it names (C14's port),
so a contract offers "two bases" or "a town" in its text. C2's own city blocks on the large pad in place of the outpost.

**Original approach (kept for reference).**
**Goal.** Bases (the user's direction): the tiles gain flat-ground pad tiles, laid in several places per world, on
which a strike's buildings are placed at random within a radius as a strike already places them on a chapter map's
flat ground; several pads let a strike hit more than one base. Pads come in sizes (the user's direction): a few
buildings on about 100 x 100 m, a settlement on about 300 x 300 m, and a small city on a 2 x 2 tile set piece holding a
1 km x 1 km flat patch, as C2's city tiles on the Hollywood map do. A mission states the pad sizes it needs, and the
map lays tiles that offer them. The desert gains the same pads beside its airfield (the user's direction), so the pad
tiles and the mission's size request are built biome-neutral in the tile core and the site catalogue. A world lays
zero to a few pads of each size. A mission with no ground target, flown where there is no human activity on the
ground, needs no pads. A dormant caldera's floor or a dormant cone's top can hold a base too, where it is flat enough
(the user's direction): B10's `Grid.Landmarks` names them (`PadRadius`), and the catalogue offers them as pads of the
size their flat ground allows. A caldera's pad is crater rock, which `GeneratedSites`' rock rule refuses as a ground
candidate, so the catalogue offers it from `PadRadius` instead.

**Evidence (confidence: lead-only).** The user's direction. Flatness is judged by the career's `GroundPlacer.Fits`
(`CareerTunes.MaxPlacementSlopeDeg` 8).

**Approach.** Pad tiles per size in the tile core, the mission's size request in the site catalogue. Cost each pad
tile's seams in tiles first (Biome rules). Needs C13.

**Model recommendation.** high.

**Verify.** A strike asking two sizes on each biome, a caldera strike, pad counts over seeds 1 to 100, a montage.

**⚠ Traps.** See the landed record above.

## C14 ☑ The board offers island contracts

**Landed.** Waimea, on Kauai in the Hawaii region, is the islands' port: its board offers only contracts over the
generated islands, and Kapuai's board adds one as Hollywood's and Catalina's add a desert one. No generated-world code
changed, so the desert draws as before.

- **The port.** `career_ports.json` appends `waimea` after Barstow (Waimea, C3, Hawaii, 21.96 -159.67, no shipyard,
  Kingdom of Hawaii, `islands`, "the Garden Isles"), so every saved port and map index stands. Its pin lies inside the
  kingdom's polygon and draws in the 4:3 map's Hawaii inset and on the logbook chart. `CareerTunes.CargoPortGoods` gives it
  dear machine parts and cheap liquor, provisional as the other ports' are.
- **The place.** The position is chosen so the logbook chart's tags fit: Kapuai's tag hangs above and right of its pin over
  the main islands from Oahu east, so a pin there (Hilo, Lahaina) is covered by it and fails `TheHubsPaper_CoversNoPin`.
  Kauai lies just west of that tag, and Waimea's own tag hangs right-below, clear of the figures note.
- **No coast.** `Port.StageFor` rolls a coast only where the biome's profile lays one (`sea.layouts` holds `coast`). The
  islands lay an archipelago only, so no island contract is coastal; the desert's draws are unchanged.
- **The neighbour.** `ContractBoard.Refresh` already offers the generated port of a board's own region, so Kapuai, the start
  port, gains island offers with no code change, on the same stream and chance (0.25, at most 2 standing, ids below 0).
- **The name.** `CareerPorts.PlaceOf` now names island worlds "the Garden Isles"; it takes an optional port table, and
  without Waimea C13's fallback still gives "Kapuai Islands".

**Verified.** The user chose Waimea on Kauai, "the Garden Isles", from three proposals, and kept Kapuai's island
offer rate. `RunTests.ps1 -Quick` passes on genworld with the item merged; the complete battery runs before the next
hand-over.

In the worktree, on genworld with the career's logbook changeover: the build has no warning. `dotnet test` over Career,
Port, Board, Contract, Generated, Site, Mission, Original, Logbook, Biome and TileSolver passes 1,983. New in `CareerGeneratedWorldsTests`:
`Waimea_IsTheIslandsPortInHawaii_WithNoShipyard_AndNeverFliesACoast` (2,000 contract seeds, none coastal, the desert still
coastal), `WaimeasBoard_OffersOnlyTheIslands_AndEveryJobC3Flies` (200 days, every offer its stage, every job C3 flies),
`Kapuai_OffersAnIslandContractAboutOneInSix_AfterItsOwn` (40 seeds x 150 days, own offers first, share 0.15 to 0.185) and
`AnIslandWorld_IsNamedAfterWaimea_OrAfterKapuaiWithoutAnIslandPort`; `TheDesertDraw_MovesNoOwnOffer_OnAnyBoard` now covers
Kapuai (more than 500 island offers seen, every own offer unchanged).

**Evidence.** A throwaway sweep (reverted), 300 seeds x 150 days on each board as the captain sees it:

| Board | Offers shown | Island | Desert | Coastal | Day-1 boards with an island offer |
|---|---|---|---|---|---|
| Waimea | 225,000 | 225,000 (100 %) | 0 | 0 | 300 of 300 |
| Kapuai | 270,649 | 45,649 (16.9 %) | 0 | 0 | 227 of 300 |
| Hollywood, Catalina | 270,649 | 0 | 45,649 (16.9 %) | 15,425 | 0 |
| Barstow | 225,000 | 0 | 225,000 (100 %) | 76,520 | 0 |
| Neah Bay, La Push, Astoria, Sky Haven, Manhattan | 225,000 | 0 | 0 | 0 | 0 |

A throwaway engine suite (reverted) through `RunProbe.ps1 --run-tests`: a scratch career (seed 70) moored at Waimea, waited
to day 11 for a strike, accepted it and flew it the menu's way (`SessionSpec.FromCareer` with the flight check order).
The session laid `generated islands 1894035974 over C3` (not coastal), the threat 4 strike placed 8 of 8 targets on the
airfield, the suite's `Win` ending met the primary, and `CompleteSortie` paid the fee and closed the contract on the save;
0 engine errors. Board on day 11: escort, ground defence, client defence, escort, strike, each "Over the Garden Isles".
Shots in `.scratch/c14/shots`: the opening from the moored zeppelin, the strike's airfield, the logbook chart and the 4:3
map with Waimea's pin on Kauai.

**⚠ Traps.** Kapuai is the start port, so a new career's first board shows an island contract about three times in four
(each of its five offers brings one at 0.25). The pin position is held by the chart's tag rule: a port east of about
159.6 W lies under Kapuai's tag, and Waimea clears it by under 2 px. The neighbour rule takes the first generated port of
a region, so a second one in Hawaii would never be offered on Kapuai's board.

**UI change wanted (career-owned UI).** A `contracts-waimea` pose in `CareerPoseAid` (as `contracts-barstow`) and its
`docs/cli.md` entry, for a capture of the board. No UI test needs a change on the logbook UI.

**Original approach (kept for reference).** As PLAN-generated-worlds D12 builds it for the desert (its decision 25): an
island port in the Hawaii region whose board offers only generated island contracts, plus an occasional island contract
on neighbouring boards. `Port.StageFor` rolls a coast only where the port's biome profile offers `coast` (A4's
`sea.layouts`), so an island contract is never coastal.

**Model recommendation.** medium.
