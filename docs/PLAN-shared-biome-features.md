# Shared biome features: one catalogue and shared placement inputs for every generated biome (#539)

**ACTIVE PLAN** (written 2026-12-12). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan makes the generated biomes' features shared building blocks that any biome's profile can
turn on. It is a restructure with no visible result: every world a shipped biome lays stays the
same. #539 was read open on 2026-12-12 and the ties it describes were checked against the code the
same day. The original maps are out of scope (#614), as are the Plains' new farm look (#613), rivers
and creeks on land without ridges (#452) and plane and weapon effects (#495).

## Milestone goal

- One catalogue holds the generated models, their effects and the kits built from them, with no biome in its names.
- A biome's profile names the kits each feature is built from, with a share for each.
- A placer finds its ground through shared inputs, so it runs on any land that has what it needs.
- Every placer records the ground it takes in one place and keeps off what the others took.
- Tests lay mixed biomes, such as the Plains with valley-style farms and the desert with a coal town.

**No shipped world changes.** A step that cannot keep the worlds identical stops and goes back to the
user. Visible uses of the shared features are issues of their own.

## Decisions (2026-12-12)

| # | Question | Decision |
|---|---|---|
| 1 | What the plan delivers | **An invisible restructure first.** Visible changes are later issues |
| 2 | Techniques that exist twice (farms, fields, dirt roads) | **Shared inputs and outputs.** Both layouts stay as styles a profile picks; they share their ground sources, kits, field kinds and one record of what they place |
| 3 | Proof that a feature can move | **Test-only mixed profiles**, plus one montage per mix for the user's information. Nothing of them ships |
| 4 | Where camps, hideouts and farms find ground without valley lines | **The pads' search-and-level step, plus lines.** Camps and hideouts search for ground of their own with any footprint and never take a mission's pad. Farms follow named lines that exist: valley floors, rivers, rails, section lines. Appalachia keeps its valley search |
| 5 | How a profile chooses models | **Named kits**, each a set of models with its layout, and a share for each kit. No swapping of single models |
| 6 | Original maps and other game modes | **A separate issue** (#614). This plan only moves the effects into the shared catalogue |
| 7 | Which features must be portable | **All except rivers and creeks**, which wait for #452 |
| 8 | Landing | **Each step lands on local main** through `Land.ps1` once its hashes match |
| 9 | Stage order and random streams | **Unchanged** |
| 10 | What identical means | **Shapes, positions and pictures.** File, texture and material names may change |
| 11 | A profile asking for what its world cannot hold | **Refused with a clear error** where the profile alone shows it, such as coal towns with no rail |
| 12 | The hash check | **Runs during the plan only**, outside the permanent battery |
| 13 | Splitting up `GeneratedWorld.cs` | **Not a goal** |

## What the code holds

No code path asks for a biome by name; every profile carries every feature group, at 0 where unused.
Four ties stood before the waves; B2 removed the first, B3 the second and C4 the fourth. D6 freed the farms and D7 the camps of the third, so none is left:

| Tie | Where |
|---|---|
| Two model sets split by an `Appalachia` flag, an `ap_` texture prefix and a folder each; the effects' sprites in `appalachia_models/effects` | `GeneratedModels.cs:45`, `:253`, `:256`, `:306`; `GeneratedEffects.cs:195` |
| Model names, layouts and footprints in the placers | `GeneratedModels.Complexes`; `GeneratedSettlements.cs:30`; `GeneratedCoalTowns.cs:45`; `GeneratedFarms.cs:40`; `GeneratedCamps.cs:69` |
| Farms and camps run only where `ValleyLines` is filled, which only the parallel ridges do | `GeneratedWorld.cs:2937`, `:2945` |
| Placers check the other placers they know by name | `GeneratedFarms.cs:793`; `GeneratedCamps.cs:139`, `:228`, `:294`, `:423` |

No picture or species of a biome is named in the placers' code any more. E8 moved the tree belts' species into the
profile, and E9 the forest floor's picture.

The grid lays its features in this order, after the landforms and pads: survey fields, settlements, rail
viaducts and tunnels, coal towns, camps, farms, then the roads that link them.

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

### Wave A, Baseline

1. ☑ A1 World hashes of all four biomes, with everything a placer lays

### Wave B, Catalogue and kits

2. ☑ B2 One model and effect catalogue with no biome in its names
3. ☑ B3 Kits: models with their layout, named by the profile

### Wave C, Shared placement

4. ☑ C4 One record of taken ground
5. ☑ C5 Fields, crops, yards, fences and roads from shared inputs

### Wave D, Ground sources

6. ☑ D6 Named lines for farms to follow
7. ☑ D7 A shared search that finds and levels ground for any footprint

### Wave E, The remaining features

8. ☑ E8 Towns, coal towns and tree belts in any biome that can hold them
9. ☑ E9 The closed forest cover in any biome

### Wave F, Proof

10. ☑ F10 Mixed biomes in tests, a montage each, and the guide

## Dependency and parallelism notes

Items run in listed order, one at a time: nearly all edit `GeneratedWorld.cs` or `BiomeProfile.cs`. A1
blocks everything. B3 needs B2. C5, D6, D7, E8 and E9 need C4's record. F10 needs all of them.

Each item lands before the next starts. When another branch changes a shipped world on main, take a new
baseline from main before the next item's check.

---

# Wave A, Baseline

## A1 ☑ World hashes of all four biomes, with everything a placer lays

**Goal.** One command hashes every shipped biome's worlds and compares them with a saved baseline.

**Landed.** `pwsh -File .scratch\shared-features\hash\HashWorlds.ps1` in the plan's worktree hashes the desert (landlocked and coastal), the islands, the Plains and Appalachia on seeds 1 to 40 and compares them with `baseline.txt` beside it, made from `dc1a1bf32`. It prints each line that differs and exits 1 on a difference, 2 when the run failed. `-Tree <checkout>` hashes another checkout, `-Fast` takes seeds 1 to 6, `-Worlds plains,appalachia` takes some worlds, and `-Save` writes a new baseline. The full set takes 5 to 6 minutes, over half of it Appalachia; `-Fast` takes about 90 seconds. Copies of the script, its test, the rename map and the baseline are in `Z:\CSVM\.scratchKeep\shared-features-hash\`. The test is copied into `CSVM.Tests/` for each run and removed after it.

Each world has one line a part. The parts are the mesh, the placed models as the world draws them, materials, heights, grounds, landforms, pads, objects, rivers, the rail with its viaducts and tunnels, survey fields and tracks, yards, settlements, coal towns with footprints and heaps, camps with plots, keeps and strips, farms with fields, hedges and yards, roads, sites, stones, plants, tree belts, fences, the forest's cuts, mask and every tree, the track and water meshes, and the grounds the map lays. The solved parts are hashed again under a strike's pins. Lines that belong to no seed cover every picture, every model file's geometry and its materials, each model's spec and effects, each kit's layout, the supply dumps, the tree belts' species and every profile value. A new profile value is listed but is not a difference.

`renames.txt` beside the script maps old names to new ones (`texture|model|effect|folder <old> <new>`), and every name is hashed as its old one. Each rename in a later item adds its line there. When an item changes an API the test reads, adapt the read in `WorldHashScratchTests.cs.txt` and leave what it writes, so the baseline stands.

**⚠ What it cannot see.** These need the engine: a derelict's built wreck with its `_derelict` paint, which is looked up by file name; the drawn forest cells and the forest floor's picture name, fixed in `GeneratedForest.cs`; the map's tile pictures, object marks and river lines; shaders, colliders, the border copies of the map edge and the models' animation definitions; and picture names fixed in the code that creates the track, water and fence materials. B2 and E9 change some of these, so their shots have to show them.

**Verified.** The orchestrator ran the command again on seeds 1 to 6 (5942 lines): no line differs. No code changed, so no battery ran.

**Original approach (kept for reference).**

**Evidence (confidence: traced).** The test the Appalachia plan used is kept at `Z:\CSVM\.scratchKeep\appalachia-brief\g20\hashes\G20OtherBiomeHashTests.cs.txt`. It covers the desert (landlocked and coastal), the islands and the Plains on seeds 1 to 40: mesh, grid with its placed objects, stones, sites, a strike's pinned world and plants. It leaves out Appalachia, the farms' plots and lanes, camps, coal towns, tree belts, fences and the forest cover.

**Approach.** Restore it as a temporary test in the plan's worktree. Add Appalachia and the missing outputs. Pass file, texture and material names through a rename map, so a rename shows no difference and a wrong picture still does. Compare picture bytes by content.

**Model recommendation.** <TODO: capability tier, not settled in the grilling>

**Verify.** Two runs on unchanged main match. A one-value change to a profile and a swapped picture each show as a difference. Record the run time.

**⚠ Traps.** It writes render-side parts (trees, fences, forest) that no world hash covered before. A part that differs between two runs of the same build must be fixed or left out before it can prove anything. The test never lands on main.

---

# Wave B, Catalogue and kits

## B2 ☑ One model and effect catalogue with no biome in its names

**Goal.** Every generated model, effect and shared ground picture is found in one place, whichever biome uses it.

**Landed.** `CSVM/data/generated_models/` holds every generated model: `models/` the files and their pictures, `effects/` the effects' sprites, and one generator script per group, named for what it builds (`farm_town.py`, `coal_town.py`, `farms.py`, `setpieces.py`, `sortie.py`, `effects.py`). `GeneratedModels` has one `Folder`. The `Appalachia` flag is gone: a stem with a `.jpg.bin` is a baked atlas and takes its `_n` normal map, any other is a tiling PNG, and a gun gets a gunner's site where its `Rig` names one (`Site`). The career's `flak_battery` names none, since `FlakBattery` binds it by its root.

Renamed: the baked pictures lost `ap_` (the flak pit's are `flak_pit*`, after its model, as a rebake writes them), the effects are `genfx_*`, and the ground pictures more than one biome draws are `field_wheat_ripe`, `field_wheat_young`, `field_fallow`, `field_stubble`, `farm_yard`, `dirt_track_edge`, `dirt_track_junction` and `airfield_paved`, each with its whole family. Model names, tile names and the pictures one biome draws stay, so no saved career or scenario names anything that moved. The material names were rewritten inside the `.glb.bin` files; their geometry chunks and every picture keep their bytes. `renames.txt` beside the hash script holds every rename.

`ground_textures.py` again writes the shared recipes' pictures: it stopped on the `detail` number that every profile's `grounds` holds. `GeneratedCatalogueTests` checks that every model's pictures, the derelict wrecks' paints included, are there.

**⚠ For B3 and later.** A new picture may not take the stem of a chapter texture named `pm_<stem>` (`cock`, `damage`, `gun`, `winglet`), and no stem may have both a `.jpg.bin` and a `.png.bin`.

**Verified.** The world hashes match over every biome on seeds 1 to 40 through the rename map, and the orchestrator's own run matches on seeds 1 to 6 (5942 lines). The shots of every model, standing and destroyed, the derelict wrecks and every effect class are pixel-identical before and after. Shots of a forested world need time to settle: taken at 30 frames they differ between two runs of one build, and settled they match.

**Original approach (kept for reference).**

**Evidence (confidence: traced).** See the first tie above. The Appalachia set's textures are JPEG with a normal map each; the Plains set's are PNG with none (`GeneratedModels.cs:418-426`). Both sets' tests and the Blender scripts name the folders.

**Approach.** Merge `plains_models/` and `appalachia_models/` into one folder, the generator scripts with them. Replace the `Appalachia` flag with what it really selects: the texture format and the gun site. Drop `ap_` and `apfx_` from names. Rename a ground picture only where more than one biome draws it. Model names stay. Update `TestData`, the model tests, the generator scripts, `docs/tooling.md` and `docs/architecture/Mech3.md`.

**Model recommendation.** <TODO: capability tier, not settled in the grilling>

**Verify.** A1's hashes match through the rename map. `--debug-models=` shots of every model before and after are identical.

**⚠ Traps.** Material names sit inside the `.glb.bin` files, so a texture rename must rewrite them; rebuilding in Blender may change bytes that should not move. `ap_` is also a prefix in the original game's data (`ap_ground_effect`, `ap_radiotwr`), so never rename by search and replace. `Landmark` specs carry the flag too. A derelict's wreck finds its `_derelict` paint by asking for the file in `GeneratedModels.Folder`, and a wrong folder or name falls back to the plain paint without an error. A1's hashes do not see that, so the shots must include the four derelicts' wrecks. A farm's yard edge picture is named in code as the profile's `yard_texture` plus `_edge` (`GeneratedWorld.cs:331`, `:1031`), and a ground's normal map and levels are its name plus `_normal`, `_1` and `_2` (`:222-224`), so a ground picture's whole family is renamed together.

## B3 ☑ Kits: models with their layout, named by the profile

**Goal.** A profile says which farmsteads, towns, camps and bases a biome gets, and how often each.

**Landed.** `GeneratedKits` holds every layout under a name with no biome in it, one table per kind of feature. `farmstead`, `lumber_camp`, `hideout` and `mine` keep their names, which `--debug-models` takes. New names: `timber_farm_row`, `timber_farm_ell` and `timber_farm_square` for the survey grid's three farmsteads, `tent_camp` for what a pirate base adds to one, `fly_through_barn`, `grain_town` and `coal_town`. The two towns stay rules in their placers, and their kits name the model that fills each role.

Each feature group in a profile names its kits with a share: `settlements.farm_kits`, `base_kits`, `town_kits` and `barn_kits`, `coal_towns.kits`, `farms.kits`, `camps.camp_kits` and `hideout_kits`, `{}` where the biome lays none. `BiomeProfile.Parse` refuses an unknown name with the profile, the group and the name, a share not above 0, and a group that lays its feature from no kit. `GeneratedKits.Pick` draws nothing for one kit and one number for more, and equal shares pick what the survey grid's draw among its three plans picked. The biome lab shows a refused value's reason and keeps its edit.

A model's footprint is stated once, on its `Specs` entry (`Footing`, read by `FootingOf`). Four models disagreed: a hideout keeps a reach of 1 m about `crate` and 3 m about `crate_stack`, `tent_wall` and `tent_bell`, more than their boxes' 0.6, 2.5, 2.5 and 2.6 m. That second value stands beside the box (`Camp`) and only camps read it.

**⚠ For C4 and later.** A footprint is about the point its placer puts the model by: the file's origin in a coal town, the box's middle elsewhere. The models only camps and valley farms lay state a square about a hand-rounded reach, not their box. A kit that lays a model of the other placement must check both. `GeneratedSettlements.Lays` answers for the settlement kits' models alone.

**Verified.** The world hashes match over every biome on seeds 1 to 40, and the orchestrator's own run matches on seeds 1 to 6. The ten new profile values are the only new lines. The hash does not see the layouts `--debug-models` stands; their parts and offsets were compared with the old table instead.

**Original approach (kept for reference).**

**Evidence (confidence: traced).** `GeneratedModels.Complexes` already holds four such layouts (mine, farmstead, lumber camp, hideout). The Plains' farmstead layouts, its base and its towns are tables in `GeneratedSettlements`, and the coal town's rows and buildings are in `GeneratedCoalTowns.LayTown`. Footprints are typed by hand in four tables.

**Approach.** Put footprints on the catalogue's models, one per model. Move each layout into a kit in the catalogue. Each feature group in the profile names its kits and shares, and the four profiles name what they lay today. A test checks that every named kit exists and that its models do.

**Model recommendation.** <TODO: capability tier, not settled in the grilling>

**Verify.** A1's hashes match.

**⚠ Traps.** The four footprint tables use different forms (half sizes, boxes, radii) and may disagree for one model; the values in use must survive. Choosing a kit must draw no random number where a profile names only one, or every later draw moves. The kit layout of `farmstead` is repeated in `farms.py`.

---

# Wave C, Shared placement

## C4 ☑ One record of taken ground

**Goal.** Every placer keeps off what any other placer took, without knowing which one it was.

**Landed.** `Grid.Taken` (`TakenGround`) is the record. `Places` holds the survey grid's settlements and the coal towns, which state where they stand and leave the clearance to whoever asks: `Near(p, metres)`, or `Bounds` for the whole ground. `Kept` holds plots whose clearance is inside them (camps, quiet ground, then fields, yards and hedges), and `Crossed` the plots a lane may cross. The grid enters a pass's features when the pass is done, so a rejected one leaves nothing.

Every existing pair keeps its number and its measure:

| Asker | Keeps off | By |
|---|---|---|
| Valley farm | a place's buildings | `town_keep`, 60 m, to the footprint or heap |
| Valley farm | a camp's kept and quiet ground, its track | 1 m to the plot; the valley lane crosses a track |
| Camp's levelled ground | a place's buildings | `TownKeep`, 80 m |
| Lumber camp | a place's whole ground | their bounds do not meet |
| Camp track, camp or town road | a place's buildings | `KeepMargin`, 12 m; `StreetKeep`, 2 m, in a road's home town |
| Hideout | a town | `hideout_keep`, 1800 m; half of it marks a valley busy |
| Tree belt | a place's whole ground | 10 m to its bounds |

Pairs that never met take what the asker keeps off its other neighbours. A coal town keeps off a settlement as off a pinned box, 30 m for a building and 60 m round a heap. Camps, roads and valley farms keep off a settlement by the numbers above. A hideout keeps `hideout_keep` from a main-street town only; a lone farmstead, base or barn must lie outside its quiet ground, as a valley farm must, since the Plains have a farm in every section. A tree belt keeps 10 m off every camp and farm plot and a coal town's bounds.

These stay by name: the roads that run into their home town's streets; each placer's own features, which it keeps apart while it lays them (a survey grid's claims, hideout spacing, a camp's box and strip approach, the farms' own plot index); roads over the plots as drawn (`PlotsOn`); yard quads (`YardAt`), which were a shared record already; and the forest's clearing, where each feature has its own frayed shape. `ForestCover` is unchanged.

**⚠ For later items.** A valley block that finds no field leaves its yard's margin in the farms' own index, and a later block may keep off it in a shipped world, so that index is not the record. The survey grid's fields and tracks stand apart from `Kept` in a list of their own (`Survey`, C5), since a settlement stands on the fields and clears them and a belt grows on them. The forest keeps off a settlement's yard quads but not a barn's approach (E9). A feature laid before the camps that enters `Kept` or `Crossed` is not asked by them: they ask `Places` alone (D7).

**Verified.** The world hashes match over every biome on seeds 1 to 40, and the orchestrator's own run matches on seeds 1 to 6. `TakenGroundTests` lays coal towns on the Plains, and camps and valley farms among settlements; each of its checks fails with the record's answer taken out. Build times stay within the spread between runs. No picture of a mixed world was looked at (F10).

**Original approach (kept for reference).**

**Evidence (confidence: traced).** See the fourth tie above. Settlements mark whole quads (`YardAt`), coal towns answer `Distance`, camps hand plots to the farms.

**Approach.** A record on the grid takes each feature's ground as plots with the clearance others must keep. Placers ask it in place of their checks by name. Each existing pair keeps its clearance and its distance rule.

**Model recommendation.** <TODO: capability tier, not settled in the grilling>

**Verify.** A1's hashes match. A unit test lays two features that never met before and finds no overlap.

**⚠ Traps.** Clearances differ by pair and by purpose (`TownKeep`, `KeepMargin`, `StreetKeep`, `HideoutKeep`), so one distance per feature changes worlds. Some ground may be crossed but not built on, such as a camp's track. Heights are levelled while placing, and a rejected hideout restores them.

## C5 ☑ Fields, crops, yards, fences and roads from shared inputs

**Goal.** Either field layout grows any crop, and either can have the other's yards, fences and tracks.

**Landed.** Most inputs were shared already, so no key moved and no saved profile or career changes. Both layouts take a field's kind from the `fields` shares and its picture from `grounds`. `BiomeProfile.TrackPicture` is the one picture of a survey track and of a road, named by `fields.track_edge` or `roads.texture`; two different names are refused. `BiomeProfile.FarmYard` is a valley farmstead's yard, `farms.yard_texture` or else `grounds.yard`. It stays two keys because Appalachia's `grounds.yard` is the coal towns' waste.

Both layouts say what they laid in one form. `Grid.LaidAt(x, z)` gives the crop, lane, yard or camp dirt at a point, and the map reads it. `Grid.Farmsteads` lists every farmstead as a `GeneratedFarms.Farmstead`: its kind, its yard, front and gate in the yard's own frame, and its plots. The fences and trees iterate it, so a turned valley yard takes the survey yard's rules. A new key, `fences`, stands in `settlements` and in `farms`: true for the Plains' settlements, false everywhere else. Yard trees and belts follow the `trees` counts, which Appalachia holds at 0.

A profile lays camps without farms. It needs no crop and no yard, only the dirt, the fringe and a road's width and picture. `Grid.Taken.Survey` holds the survey's fields and tracks on a world with valley lines, with the 1 m a valley farm keeps off another field; the farms, the camps and their roads keep off it, and no valley lane crosses a survey track.

**What stays in two forms.**

- The mesh reads whole quads for a survey field and cut plots for a valley one (`FieldAt` and `PlotsOn` in `BuildChunk`). One form would cut each survey quad along its sides for nothing.
- The ground cover reads pictures, not layouts. The survey's tracks and yards are paint over a field's own polygons, so `Grid.Bare` masks them, and a plot's yard is ground of its own.
- A track beside a point stays a quad side or a plot's middle line (`GeneratedMap.RoadDistance`).
- A fringe edges valley fields and camp dirt alone. A survey field has no soft rim.

**⚠ For later items.** Stones keep off a survey field and stand on a valley one, and a sortie's supply dump reads the survey's grounds alone (`GeneratedStones`, `SupplyDump.OneGround`). Both are what Appalachia ships, so asking `LaidAt` there changes its worlds. Yard trees and belts are one `trees` group: a profile with both layouts gives them to both. A survey field lies only on a tile's own sand (`SettleClear`), which few of Appalachia's valley floors are, so a mix of both on ridges has little survey ground. In a world with survey settlements and coal towns the waste needs a ground of its own, `grounds.waste` (E8). D6's lines along a survey's section lines would be refused by `Taken.Survey`, wherever a track runs on one.

**Verified.** The world hashes match the baseline on seeds 1 to 40 over all biomes, and again on seeds 1 to 6 in the orchestrator's own run. Unit tests: 10805 passed. The 13 golden shots are identical, and two Plains farms and one Appalachia farm captured before and after are pixel-identical.

**Original approach (kept for reference).**

**Evidence (confidence: traced).** Field grounds are already shared: Appalachia draws the Plains' wheat, fallow and stubble, and `field_corn` and `field_hay` belong to no biome. `GeneratedRoads` knows no biome. The survey grid's fields are whole 64 m quads (`LayFields`); the farms' are cut plots (`GeneratedFarms.Plot`). Profile validation ties groups together (`BiomeProfile.cs:198-211`).

**Approach.** Both layouts read their crop shares from one place and write what they laid in one form, so the mesh, map, cover, fences and trees ask one question. Keep both layouts and both ways of drawing them. A camp no longer needs farms in its profile.

**Model recommendation.** <TODO: capability tier, not settled in the grilling>

**Verify.** A1's hashes match.

**⚠ Traps.** The survey grid's fields and tracks are not in `Grid.Taken`, so a valley farm laid on a survey grid keeps off its settlements but not off those. A technique on whole quads does not fit cut plots without being extended; copying it makes a second one beside the first. `BiomeProfile.cs:208` refuses camps without farms because camps draw in the farms' lane ground.

---

# Wave D, Ground sources

## D6 ☑ Named lines for farms to follow

**Goal.** Valley-style farms can be laid along any line a world already has.

**Landed.** `GeneratedFarms.Lines` is the one list of lines by kind: `valley_floors`, `rivers`, `rails` and `section_lines`. The new key `farms.lines` names the kinds a biome's farms follow, in order. Appalachia names `valley_floors`, and the biomes with no farms name none. `BiomeProfile.Parse` refuses an unknown kind, a kind named twice, farms with no kind, and a kind the profile's worlds can never hold, with the profile, the key and what is missing. It refuses that last one with `farms_max` at 0 too.

Every line is handed over as a valley's floor is: points 64 m apart, each with the height of the low ground there.

- **Height over the floor.** The rule measures a field's height over the straight chord between a block's two end points, and it caps only the ground above. Beside a rail the points stand at the lower of the natural ground past the earthwork on either side (132 m out, where a cut's easing ends), so a formation on a fill or in a cut does not count. A section line's points stand on the ground, so fields lie up to `floor_above` over it and anywhere below. A river's stand at its water.
- **Bridges, viaducts and tunnels.** The rail is cut into pieces between them, so no block spans one.
- **Point spacing.** The farm code turns a block's length into a count of points 64 m apart, needs five points for a line, and bends a chain by the points' normals. It needs no fall. A rail and a river are sampled every 64 m along their course. A section line is sampled at the quad corners.
- **Lines close together.** One plot index serves every line, so the first kind named takes the ground and later blocks keep off it.
- **Beside a track.** A block's fields and its lane keep off `Taken.Survey`, so a section line's farms lie either side of its track. A strip a crossing track or field cuts is left out, and no lane crosses a survey track.

A lane's rounded end reaches 3.5 m past its block. On a section line that is past a quad's edge, where rock or a track may begin, so the end is now cut square there too. No shipped world on seeds 1 to 40 changes by it.

**⚠ For later items.** Section lines have room only where `fields.pasture_share` leaves quarter sections open; the Plains' own 0.04 leaves little (F10). A farm's lane runs beside the survey track of its section line, 11.5 m from its middle, as a second dirt road, and 22 of 51 farmsteads on the test's Plains have a lane, where Appalachia's seed 1 has 22 of 37 (F10 should look at both). The farms take 900 m either side of a line, so a grid of one-mile sections fills with blocks: on the Plains with half its land open and every section line followed, the farms take about 3.5 s to lay and cover 61 km2. Set `reach`, or follow fewer kinds (F10). `farms_max` caps the farmsteads, not the blocks. A coal town's road joins the lanes only within `camps.track_reach`, which is 0 in a biome without camps (E8).

**Verified.** The world hashes match the baseline on seeds 1 to 40 over all biomes, and again on seeds 1 to 6 in the orchestrator's own run. Unit tests: 10814 passed. The 13 golden shots are identical. Nobody has looked at these farms in the game (F10).

**Original approach (kept for reference).**

**Evidence (confidence: direction-sound).** `GeneratedFarms.Lay` walks `ValleyLines` and reads only each valley's floor points (`GeneratedFarms.cs:72-79`), so any line of points can stand in. Rivers, creeks and rails are in `GeneratedLines`, section lines in `SurveyX` and `SurveyZ`. How farms look along a rail or a section line has not been tried.

**Approach.** One list of lines by kind. The profile's farm group names the kinds it follows, and Appalachia names valley floors alone.

**Model recommendation.** <TODO: capability tier, not settled in the grilling>

**Verify.** A1's hashes match. A unit test lays farms along a rail and along a section line.

**⚠ Traps.** The farm rules measure height over the valley floor (`floor_above`), which means something else beside a raised rail. A floor runs downhill at even steps; another line may not. The survey grid's fields already cover the ground at section lines.

## D7 ☑ A shared search that finds and levels ground for any footprint

**Goal.** Camps and hideouts find their own site in a biome with no valleys or forest.

**Landed.** Two keys in `camps` name where each kind looks for ground: `camp_search` is `cut_overs` or `open_ground`, `hideout_search` is `valley_floors` or `open_ground`. Appalachia names the first of each, and the biomes that lay none name `""`. `BiomeProfile.Parse` refuses an unknown search, a missing one where the kind is laid, and one the profile's worlds can never hold (cut-overs need a closed forest with cuts and a river or rail, valley floors need parallel ridges), that last one with the maxima at 0 too.

`open_ground` is the pads' walk: `Grid.SeededSites` gives points 256 m apart in a seeded hash order, and `FieldPads`, the camps and the hideouts each use it on a layer of their own. It draws nothing from the camps' stream. The two levelling steps stay apart. A pad is round and takes one height. A camp's ground is a set of boxes on a tilted plane and was already written for any footprint. Joining them would move shipped pads or only add code.

Every sample that moves must be ground a pad may take (`Grid.OpenAt`): 5 m over the beach, off channel beds, rock, water and paving. It also keeps off a cone's, the butte's and a mesa's foot, and 80 m (`TownKeep`) off a pin, a large pad's box and every standing model. The camps' own test keeps it off all pads, places, lines, survey fields and tracks, as in a valley. Nothing moves a pad. Sites go into C4's record as before.

- **A lumber camp with no cut-over.** Spots within `track_reach` of the rail come first. Such a camp faces the rail and must have a track to it. A track may not cross a survey track. Any other camp faces downhill with its logs uphill, as below a cut-over, and has no track unless a valley floor is in reach. Camps stand `track_reach` apart.
- **A hideout with no valley.** It keeps `hideout_keep` off towns, the rail and lumber camps, and `hideout_spacing` off the next. Its strip runs along the contour, else across it or at 45 degrees. Both approaches must be open, by the same test read every 4 m instead of 16. No model may stand in its quiet ground and no camp's dirt may reach into it. Survey fields may lie there, since on the Plains they cover almost everything, but never on the strip, the overruns or the yard.
- **Plants.** Appalachia's forest clears its camps. Where no forest lays, `DensityMask` keeps plants off the camps and the strips' departure runs, or the islands' jungle would stand on them.
- **Other readers.** `GeneratedSites`, the mission generator, the career, `Link` and the farms read a camp's kind, strip and plots, and none assumes a valley. They needed no change.

How many of seeds 1 to 20 find room, with Appalachia's `camps` values except where named:

| Biome | Worlds with a hideout | Hideouts | Worlds with a lumber camp | Camps, with a track |
|---|---|---|---|---|
| Plains | 12 | 23 | 20 | 49, 4 |
| Desert | 20 | 60 | 20 | 49, 16 |
| Islands (`strip_cut` 16, `strip_grade` 0.03, `hideout_keep` 900) | 9 | 13 | 20 | 49, 0 |

**⚠ For later items.** On the Plains the fields fill most of the land, so 8 of 20 worlds have no hideout, and the search then tries the whole map: a solve takes about 1.6 s on average where it took 0.65 s (F10). With Appalachia's own values only 1 of 20 island worlds gets a hideout. `strip_cut` 25, `strip_grade` 0.03 and `hideout_keep` 900 gave 18, at the cost of deeper cuttings (F10). Where a rail bends round a camp, two of its points lie about as near, and the track may leave by the camp's side (one world in 400). A mission that needs a hideout must still allow for a world with none. A camp without a track stays off the roads, since `Link` joins tracks. Where a forest lays in another biome it must clear the camps as Appalachia's does, since `DensityMask` leaves that to it (E9). Nobody has looked at these camps in the game (F10).

**Verified.** The world hashes match the baseline on seeds 1 to 40 over all biomes, pads included, and again on seeds 1 to 6 in the orchestrator's own run. Unit tests: 10820 passed. The 13 golden shots are identical.

**Original approach (kept for reference).**

**Evidence (confidence: direction-sound).** `FieldPads`, `PadLevel` and `Level` (`GeneratedWorld.cs:4403-4491`) search in a seeded order for even, dry ground and level it inside a round rim. A hideout needs a 480 m strip with 150 m overrun, open approaches and buildings beside it. A lumber camp stands at a forest cut-over (`GeneratedCamps.cs:78`).

**Approach.** Lift the search out of `FieldPads` so it takes a footprint. The profile says whether camps and hideouts use today's search or the shared one. Appalachia keeps today's. Sites go into C4's record.

**Model recommendation.** <TODO: capability tier, not settled in the grilling>

**Verify.** A1's hashes match, pads included. A unit test finds hideout sites on the Plains and the desert over seeds 1 to 20 and reports how many worlds get one.

**⚠ Traps.** Never place on an existing pad: a world has 1 to 6 and strikes and ground defences use them. Pads are laid before the fields and the rail's sites, and a later search must not move them. Levelling a long strip across a slope needs a grade, not one height.

---

# Wave E, The remaining features

## E8 ☑ Towns, coal towns and tree belts in any biome that can hold them

**Goal.** A profile with a rail can lay coal towns, and one with fields can lay Plains-style towns and tree belts.

**Landed.** Two additions to a profile, both optional, and no shipped key moved. `grounds.waste` is a coal town's ground; where it is empty the town draws `grounds.yard`, as Appalachia's does. `trees.middle_tree`, `outer_tree` and `dead_tree` name each role's model folder, model, far stand-in and width. The Plains name the cottonwood, cedar and dead tree that stood in code.

- **Waste beside yards.** The ground mesh, the plant cover and the edge overlays pick the picture by quad (`Grid.WasteAt`). A town's works lay no gravel within two quads of a farmstead's, so no quad needs both.
- **What a coal town keeps off.** The survey's fields and tracks (`Taken.Survey`), and washes, landforms and standing models (`Grid.UnbuiltAt`), besides what it kept off already. A heap's quads may hold no field or track, since they are cut and cleared whole. The tipple's floors are tested every 4 m, because its feet alone stepped over a wash (the desert's seed 102). Where no forest lays, `DensityMask` keeps plants off a town, and no stone stands in a house.
- **On flat ground.** A town's uphill side is the side of its siding away from the main line. The rail decides it from the seed on open country, so it is the same on every solve. The rises a profile allows are limits, not needs, and level ground passes them. The mine portal brings its own mound.
- **Roads.** A coal town joins the camps' and farms' roads only where they exist. Without them it has no road and stands at its rail.
- **Settlements and belts on the desert.** The desert has no `ground_edges` length, and the field that keeps survey fields off rock and scrub divided by it, so no field was laid there. It now reads no warp at length 0.
- **Refusals.** `BiomeProfile.Parse` refuses coal towns with no rail, no siding or no ground of their own, settlements and section-line belts with no survey grid, and a tree role the counts need that names no model. A named file that is missing draws none and is named in the log.
- **Other readers.** `GeneratedSites` lists a coal town as a town with no biome in the rule, and elevators come from survey towns alone. Neither needed a change. `Taken.Places` already held both kinds of town.

How many of seeds 1 to 20 hold a coal town, with Appalachia's `coal_towns` values:

| Biome | Worlds with a rail | Worlds with a coal town | Towns, at sidings |
|---|---|---|---|
| Plains | 16 | 15 | 25, at 44 |
| Desert | 13 | 13 | 25, at 37 |
| Desert with the Plains' survey grid | 13 | 12 | 20, at 37 |

**⚠ For later items.** A world with no rail has no coal town, so a mission that needs one must allow for that. On the desert's seed 58 one heap on a slope falls at 38.6 degrees, past the 38 the tests allow; the Plains and the desert with a survey grid hold the rules on seeds 1 to 120. Where a forest lays in another biome it must clear the coal towns as Appalachia's does, since `DensityMask` leaves that to it (E9). Nobody has looked at these towns, belts or grounds in the game (F10).

**Verified.** The hash check over seeds 1 to 40 reports no line differs, and the orchestrator's own run over seeds 1 to 6 agrees. Units pass (10825), `-Quick` passes and the 13 goldens are identical. Each new rule but `Taken.Near` in the coal towns was taken out once and failed a test; the survey record covers that one on the seeds tried.

**Original approach (kept for reference).**

**Evidence (confidence: direction-sound).** Coal towns need only the rail's sidings (`GeneratedCoalTowns.Lay`), and the Plains and the desert lay a rail with sidings on some worlds. Settlements run only on a survey grid, and tree belts use its lines. The belts' species are fixed in code.

**Approach.** Move the species into the profile. Remove what else ties these to their biome, with B3's kits and C4's record in place. Refuse a profile with coal towns and no rail.

**Model recommendation.** <TODO: capability tier, not settled in the grilling>

**Verify.** A1's hashes match, tree belts included.

**⚠ Traps.** Coal towns look up the slope for their works and house rows; on a flat plain that direction is arbitrary. #601 plans to change the house rows, which moves Appalachia's worlds on purpose: land it before this item or after the plan, never between a baseline and its check.

## E9 ☑ The closed forest cover in any biome

**Goal.** A profile that names a tree set gets a closed forest with its own forest floor.

**Landed.** `forest.floor` names the picture that darkens the ground under the trees, and Appalachia names the one that stood in code (`appalachia_litter`). It is the only new key. A profile that names `models`, `floor` and a `seed_share` above 0 gets a forest on any land.

What the forest no longer needs of ridges and valleys:

- **Where it closes.** The height over the lowest ground in `floor_window` works on any land. On flat land no height closes it, so a profile raises `woodlot_share` and `woodlot_metres` and gets patches with edges of their own, or sets `open_below` far below 0 for a forest everywhere. Both keys were there.
- **The heading.** Fencerows run along the world's axes where no ridges give a strike, which is how a survey grid lies. A cut-over runs along its own slope there.
- **The crown colours.** They are tuned on a survey of the forest, taken round the middle crest. Without ridges it was taken round the world's middle, which may be sea or bare, and every class then rose to its most, the dead trees with it. It is now taken round the best covered of points 1 km apart.
- **The tree set.** A set without red, bronze or gold crowns draws. The weights still know oak, maple, poplar, pine, hemlock and chestnut by name, as `palette.json` writes them; any other species weighs by its share. These are names of trees, not of a biome, and a role key would have changed the shipped file.

**What it clears.** Coal towns, camps, strips with their departure runs, valley farms, roads, the rail, beds, pads and pins cleared already and need nothing of Appalachia. New are:

- the survey's fields and tracks, asked of `Taken.Survey`, which is now also entered where a forest lays;
- every settlement's whole ground with a barn's approach (`Settlement.Area`), with an edge frayed outward;
- dry washes, and the beach by height, so its edge follows a contour;
- the models the tiles stand, and a volcanic cone's pad.

Trees may stand on a mesa, a butte or a cone off its rock. An airfield stands only where a pin puts it, and the pin clears it. The grid records no race gate, so there is none to ask; a course's gates stand where its author put them. Cut-overs keep off settlements, fields, tracks, washes and the beach, so a cut slope's brush is drawn on none.

**Beside other plants.** The biome's own plants thin by the forest's cover (`DensityMask`). They also keep off camps, strips and coal towns under a forest: before this, D7's and E8's rule left that to the forest, which clears only its own trees. Appalachia grows no plant of its own, so its mask is the same. A belt stands only where the cover is at most a half. With Rich vegetation off nothing of the forest is drawn within 250 m, as in Appalachia, and there the chapter's own plants stand everywhere.

**Refusals.** `BiomeProfile.Parse` refuses a forest with no tree set, no floor picture, a length that divides at 0, no far canopy distance for a 3D Scenery word, or cut-overs with no rail or river to lie by.

**Cost to lay**, seeds 1 and 2, on a desktop that other work was loading:

| World | Cover | Trees | Cover built | Canopy mask |
|---|---|---|---|---|
| Appalachia | 61 %, 63 % | 5.0 M, 5.2 M | 0.1 s | 0.4 to 0.6 s |
| Plains, patches | 26 %, 22 % | 2.1 M, 1.7 M | 0.1 s | 0.2 s |
| Plains, closed everywhere | 53 %, 44 % | 4.3 M, 3.5 M | 0.2 to 0.3 s | 0.2 s |
| Desert, patches and slopes | 67 %, 66 % | 5.5 M, 5.3 M | 0.1 s | 0.2 to 0.3 s |
| Desert, closed everywhere | 82 %, 81 % | 6.7 M, 6.6 M | 0.1 s | 0.2 s |
| Islands, patches and slopes | 15 %, 16 % | 1.3 M | 0.1 s | under 0.1 s |

The trees are counted over the whole map; a frame draws those near the camera. The densest 252 m square holds 2,120 to 2,150 trees in every one of these worlds, so no view is denser than Appalachia's. The plants' mask takes 0.2 to 0.5 s more where the biome grows plants.

**⚠ For later items.** F10: the Plains test world holds one barn in open fields, so a montage of a barn's approach through forest wants the desert. Without a `rock_face` the rock's edge is its 64 m quads', and the forest's edge shows their steps; `rock_wobble` 32 breaks them up where Appalachia's 12 does not, and lets a few trees stand up to 32 m onto drawn rock. The Plains have almost no slope steep enough for a cut-over (3 on seeds 1 to 12), so their lumber camps use `open_ground`. A survey track through the forest is a 9 m gap, and the far canopy, whose mask has 16 m texels, may close over it. The map draws no forest in any biome: Appalachia's shows its woodland ground, another biome's shows nothing. The forest's frame cost was measured on the Steam Deck for Appalachia alone. `ForestCover` picks crown colours for autumn; another season needs a tree set of its own. Seven clearings and two high views of a Plains and a desert world were drawn in the engine and look right (`.scratch/shared-features/E9/mix/`, made by `mix.ps1`, which swaps `SharedForestTests.Patchy`'s profile in and back); nobody has flown one.

**Verified.** The hash check over seeds 1 to 40 reports no line differs, Appalachia's forest cover, trees and cut-overs included, and the orchestrator's own run over seeds 1 to 6 agrees. Units pass (10828), `-Quick` passes and the 13 goldens are identical. Each of 19 clearing rules was taken out once and failed a test. The forest tour's shots prove nothing: two renders of the same code differ in 26 of 29, and so do the shots before and after, by similar amounts.

**Original approach (kept for reference).**

**Evidence (confidence: direction-sound).** The profile's `forest` group already names the model folder. The litter picture is fixed in code, and the heading falls back to 0 without ridges (`ForestCover.cs:91`, `:113`).

**Approach.** Take the litter picture from the profile. Find and remove any other dependence on ridges or valley floors, such as the height over the valley floor that opens the forest. Clear a fly-through barn's approach, which the forest does not know.

**Model recommendation.** <TODO: capability tier, not settled in the grilling>

**Verify.** A1's hashes match, forest cover included. Appalachia shots at the forest tour's poses are identical before and after.

**⚠ Traps.** The forest is render-side, so a world hash alone never showed a change in it. Its frame cost was accepted for Appalachia on the Steam Deck, not for any other biome.

---

# Wave F, Proof

## F10 ☑ Mixed biomes in tests, a montage each, and the guide

**Goal.** Each shared feature is shown working in a biome that never had it.

**Landed.** Three mixed biomes are tested and were drawn in the engine, and `docs/generated-biomes.md` is written around the shared features.

**The mixes** (`CSVM.Tests/MixedBiomes.cs`), each solved once and shared by every test class:

| Mix | World | What it adds |
|---|---|---|
| Plains, seed 7 | farms along the rail and section lines, corn and hay, fences, a forest in patches | beside its own survey grid and settlements |
| Desert, seed 2 | coal town, lumber camps, hideouts, the Plains' survey grid and settlements, a closed forest | everything that shares its ground |
| Islands, seed 7 | farms along section lines, hideouts | on hills, with jungle of its own |

`AssertApart` checks every pair of features for shared ground, in place of the pair checks older items wrote. `ManySeedsHoldTheRules` runs the mixes on seeds 1 to 8 in the release tier.

**Faults the mixes found**, all fixed, none in a shipped world:

- A hideout's levelled ground lay over a survey track, which is narrower than the 16 m the search samples by. `Fits` asks the survey for the whole box.
- The islands' jungle grew over farm fields and lanes. `DensityMask` clears a farm's plots.
- On desert scrub a camp's dirt and a landing strip took the scrub's edge picture over them and read as camouflage. A plot's ground takes no such strip.

**Removed clearances.** Each of these was taken out once and failed an everyday test: farms off places, farms off the survey, camps off the survey, the strip's box against a narrow track, coal towns off the survey, the forest off the survey, the jungle off the farms. `Taken.Near` for coal towns and for camps was taken out over 16 desert seeds and failed nothing: the survey's fields, the standing models and the other rules keep them apart there first. The scrub strip is held by a release test.

**Test time.** The everyday tests of the plan's six classes take 13 s one after another, where they took 44 s; summed over a run of all units, 50 s against 99. All everyday units took 66 s against 72 s, on a machine under other load both times. What left the everyday tier runs in the release tier, except `TheForestClearsWhatThePlainsHold`, whose world `ManySeedsClearTheirGround` solves there already.

**Frame cost.** A forested desert costs what Appalachia does: 13.6 and 13.7 ms of GPU time against 13.9 and 14.0 over seven poses (four at 60 m, two at 300 m, one at 900 m, each over the densest forest of its world), by pose 10.1 to 16.8 against 12.0 to 16.0. Measured with the forest tour rig at 5120x1440, Enhanced, Rich on, two interleaved rounds on the desktop. The GPU was busy with other work, so the two worlds compare but the milliseconds are too high. The Steam Deck and Rich off were not measured.

**⚠ Left as it is.** A camp's dirt has a straight edge where it meets scrub. The Plains' break earth still ends in square corners beside the forest. A belt of pine and hemlock draws almost black beside the same trees in the forest. A coal town or a camp with no farm or rail near has no road. On the desert's seed 58 a heap falls at 38.6 degrees against the 38 the tests allow.

**Verified.** The hash check over seeds 1 to 40 reports no line differs, and the orchestrator's own run over seeds 1 to 6 agrees. Units pass (10826), the touched classes' release tier passes (26), `-Quick` passes and the 13 goldens are identical. The orchestrator viewed all three montages.

**Original approach (kept for reference).**

**Evidence (confidence: lead-only).** Agreed in the grilling; no mix has been laid yet.

**Approach.** Tests build a profile from a shipped one with other groups switched on. The mixes: the Plains with valley-style farms, the stone farm kit, corn and a forest; the desert with a coal town, a hideout and a lumber camp; the islands with farms and a hideout. They check that the features are laid, stand on valid ground and do not overlap. Make one montage per mix. Rewrite `docs/generated-biomes.md` around the shared features, close #539 and unblock #613.

**Model recommendation.** <TODO: capability tier, not settled in the grilling>

**Verify.** The mixed tests pass and can fail: a removed clearance breaks one. The complete battery passes.

**⚠ Traps.** The montages inform and gate nothing. Passing tests show correct placement, not a good look. Keep each test near 5 s and share one solved world per class; sweeps over many seeds go to the release tier. No mixed profile goes into `generated_tiles/`, where `BiomeProfile.Known` would offer it as a biome.
